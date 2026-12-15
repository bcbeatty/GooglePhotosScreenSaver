/*
 * OneDrive sign-in for a TV: Microsoft's "device code" flow. The TV shows a short code; the user enters it at
 * microsoft.com/devicelogin on a phone or computer. The TV then keeps a refresh token in its local storage and
 * stays signed in. Read-only access to files ("Files.Read"); nothing in OneDrive is ever changed.
 */
(function (root) {
  "use strict";

  var SCOPES = "Files.Read offline_access";
  var TOKEN_KEY = "onedrive.tokens";

  function SignInRequiredError(message) {
    this.name = "SignInRequiredError";
    this.message = message;
    this.stack = new Error(message).stack;
  }
  SignInRequiredError.prototype = Object.create(Error.prototype);
  SignInRequiredError.prototype.constructor = SignInRequiredError;

  /**
   * @param options.clientId  Application (client) ID of the app registration ("Allow public client flows" on).
   * @param options.tenant    "common" (default), "consumers", "organizations" or a tenant ID.
   * @param options.storage   PhotoTv.Storage for the tokens.
   * @param options.fetch     fetch() to use (tests pass a fake).
   * @param options.now       Clock in milliseconds (tests pass a fake).
   * @param options.sleep     Waits between polls (tests pass a fake).
   */
  function DeviceCodeAuth(options) {
    this.clientId = (options.clientId || "").trim();
    this.tenant = (options.tenant || "common").trim() || "common";
    this._storage = options.storage;
    this._fetch = options.fetch || root.fetch.bind(root);
    this._now = options.now || Date.now;
    this._sleep = options.sleep || function (ms) { return new Promise(function (r) { setTimeout(r, ms); }); };
  }

  DeviceCodeAuth.prototype._endpoint = function (path) {
    return "https://login.microsoftonline.com/" + encodeURIComponent(this.tenant) + "/oauth2/v2.0/" + path;
  };

  DeviceCodeAuth.prototype._post = function (path, fields) {
    var body = Object.keys(fields).map(function (k) {
      return encodeURIComponent(k) + "=" + encodeURIComponent(fields[k]);
    }).join("&");
    return this._fetch(this._endpoint(path), {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: body,
    }).then(function (response) {
      return response.json().then(function (json) { return { ok: response.ok, json: json }; });
    });
  };

  DeviceCodeAuth.prototype.isSignedIn = function () {
    var tokens = this._storage.get(TOKEN_KEY, null);
    return !!(tokens && tokens.refreshToken && tokens.clientId === this.clientId);
  };

  /**
   * Starts signing in. Resolves with what to show on screen:
   * { userCode, verificationUri, expiresAt, finished } where finished is a promise that resolves when the
   * user has approved (or rejects if they decline, the code expires, or cancel() is called).
   */
  DeviceCodeAuth.prototype.signIn = function () {
    var self = this;
    if (!self.clientId) return Promise.reject(new Error("No client ID is set."));

    return self._post("devicecode", { client_id: self.clientId, scope: SCOPES }).then(function (r) {
      if (!r.ok || !r.json.device_code) {
        throw new Error(describeError(r.json, "Microsoft didn't start the sign-in."));
      }

      var cancelled = false;
      var interval = Math.max(1, Number(r.json.interval) || 5) * 1000;
      var expiresAt = self._now() + (Number(r.json.expires_in) || 900) * 1000;

      var poll = function () {
        if (cancelled) return Promise.reject(new Error("Sign-in cancelled."));
        if (self._now() > expiresAt) return Promise.reject(new Error("The code expired. Start the sign-in again."));
        return self._sleep(interval).then(function () {
          if (cancelled) throw new Error("Sign-in cancelled.");
          return self._post("token", {
            grant_type: "urn:ietf:params:oauth:grant-type:device_code",
            client_id: self.clientId,
            device_code: r.json.device_code,
          });
        }).then(function (t) {
          if (t.ok && t.json.access_token) {
            self._saveTokens(t.json);
            return true;
          }

          switch (t.json.error) {
            case "authorization_pending":
              return poll();
            case "slow_down":
              interval += 5000;
              return poll();
            case "authorization_declined":
              throw new Error("Sign-in was declined.");
            case "expired_token":
              throw new Error("The code expired. Start the sign-in again.");
            default:
              throw new Error(describeError(t.json, "Sign-in failed."));
          }
        });
      };

      return {
        userCode: r.json.user_code,
        verificationUri: r.json.verification_uri || "https://microsoft.com/devicelogin",
        expiresAt: expiresAt,
        finished: poll(),
        cancel: function () { cancelled = true; },
      };
    });
  };

  /** A current access token, refreshed if needed. Rejects with SignInRequiredError if the user must sign in. */
  DeviceCodeAuth.prototype.getAccessToken = function () {
    var self = this;
    var tokens = self._storage.get(TOKEN_KEY, null);
    if (!tokens || !tokens.refreshToken || tokens.clientId !== self.clientId) {
      return Promise.reject(new SignInRequiredError("Not signed in to OneDrive."));
    }

    if (tokens.accessToken && tokens.expiresAt - 60000 > self._now()) return Promise.resolve(tokens.accessToken);

    if (!self._refreshing) {
      self._refreshing = self._post("token", {
        grant_type: "refresh_token",
        client_id: self.clientId,
        refresh_token: tokens.refreshToken,
        scope: SCOPES,
      }).then(function (r) {
        if (r.ok && r.json.access_token) return self._saveTokens(r.json).accessToken;
        if (r.json.error === "invalid_grant" || r.json.error === "interaction_required") {
          self.signOut();
          throw new SignInRequiredError("The OneDrive sign-in has expired. Sign in again in Settings.");
        }

        throw new Error(describeError(r.json, "Couldn't refresh the OneDrive sign-in."));
      }).then(function (token) {
        self._refreshing = null;
        return token;
      }, function (error) {
        self._refreshing = null;
        throw error;
      });
    }

    return self._refreshing;
  };

  DeviceCodeAuth.prototype.signOut = function () {
    this._storage.remove(TOKEN_KEY);
  };

  DeviceCodeAuth.prototype._saveTokens = function (json) {
    var previous = this._storage.get(TOKEN_KEY, {}) || {};
    var tokens = {
      clientId: this.clientId,
      accessToken: json.access_token,
      // Microsoft may or may not send a new refresh token; keep the old one if not.
      refreshToken: json.refresh_token || previous.refreshToken,
      expiresAt: this._now() + (Number(json.expires_in) || 3600) * 1000,
    };
    this._storage.set(TOKEN_KEY, tokens);
    return tokens;
  };

  function describeError(json, fallback) {
    if (json && json.error_description) return json.error_description.split(/\r?\n/)[0];
    if (json && json.error) return fallback + " (" + json.error + ")";
    return fallback;
  }

  var api = { DeviceCodeAuth: DeviceCodeAuth, SignInRequiredError: SignInRequiredError, SCOPES: SCOPES };
  root.PhotoTv.define("Auth", api);
  if (typeof module === "object" && module.exports) module.exports = api;
})(typeof window !== "undefined" ? window : globalThis);
