"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { fakeFetch, noSleep } = require("./helpers");
const Storage = require("../js/lib/storage.js");
const { DeviceCodeAuth, SignInRequiredError } = require("../js/lib/auth.js");

function body(options) {
  return Object.fromEntries(new URLSearchParams(options.body));
}

test("device code sign-in: shows the code, waits for approval, saves tokens", async () => {
  let polls = 0;
  const fetch = fakeFetch((url, options) => {
    if (url.endsWith("/devicecode")) {
      assert.strictEqual(body(options).scope, "Files.Read offline_access");
      return { json: { device_code: "dev", user_code: "ABCD-EFGH", verification_uri: "https://microsoft.com/devicelogin", interval: 5, expires_in: 900 } };
    }
    polls++;
    assert.strictEqual(body(options).grant_type, "urn:ietf:params:oauth:grant-type:device_code");
    return polls < 3
      ? { status: 400, json: { error: "authorization_pending" } }
      : { json: { access_token: "at1", refresh_token: "rt1", expires_in: 3600 } };
  });
  const storage = Storage.memory();
  const auth = new DeviceCodeAuth({ clientId: "client", storage, fetch, sleep: noSleep, now: () => 0 });

  const started = await auth.signIn();
  assert.strictEqual(started.userCode, "ABCD-EFGH");
  assert.strictEqual(started.verificationUri, "https://microsoft.com/devicelogin");
  await started.finished;

  assert.strictEqual(polls, 3);
  assert.ok(auth.isSignedIn());
  assert.strictEqual(await auth.getAccessToken(), "at1");
  assert.ok(fetch.calls[0].url.startsWith("https://login.microsoftonline.com/common/oauth2/v2.0/"));
});

test("declined or expired sign-in is reported", async () => {
  const fetch = fakeFetch((url) => url.endsWith("/devicecode")
    ? { json: { device_code: "dev", user_code: "X", interval: 1 } }
    : { status: 400, json: { error: "authorization_declined" } });
  const auth = new DeviceCodeAuth({ clientId: "client", storage: Storage.memory(), fetch, sleep: noSleep });
  const started = await auth.signIn();
  await assert.rejects(started.finished, /declined/);
  assert.ok(!auth.isSignedIn());
});

test("expired access token is refreshed; a new refresh token replaces the old one", async () => {
  let now = 0;
  const fetch = fakeFetch((url, options) => {
    const b = body(options);
    if (b.grant_type === "refresh_token") {
      assert.strictEqual(b.refresh_token, "rt1");
      return { json: { access_token: "at2", refresh_token: "rt2", expires_in: 3600 } };
    }
    return { json: { access_token: "at1", refresh_token: "rt1", expires_in: 3600 } };
  });
  const storage = Storage.memory();
  const auth = new DeviceCodeAuth({ clientId: "client", storage, fetch, sleep: noSleep, now: () => now });
  auth._saveTokens({ access_token: "at1", refresh_token: "rt1", expires_in: 3600 });

  assert.strictEqual(await auth.getAccessToken(), "at1");
  now = 3600 * 1000;                                   // an hour later
  assert.strictEqual(await auth.getAccessToken(), "at2");
  assert.strictEqual(storage.get("onedrive.tokens").refreshToken, "rt2");
});

test("concurrent refreshes share one request", async () => {
  let refreshes = 0;
  const fetch = fakeFetch(() => {
    refreshes++;
    return { json: { access_token: "at2", expires_in: 3600 } };
  });
  const storage = Storage.memory();
  const auth = new DeviceCodeAuth({ clientId: "client", storage, fetch, now: () => 10 * 3600 * 1000 });
  storage.set("onedrive.tokens", { clientId: "client", accessToken: "old", refreshToken: "rt", expiresAt: 0 });

  await Promise.all([auth.getAccessToken(), auth.getAccessToken(), auth.getAccessToken()]);
  assert.strictEqual(refreshes, 1);
  assert.strictEqual(storage.get("onedrive.tokens").refreshToken, "rt");   // kept when no new one is sent
});

test("revoked sign-in asks the user to sign in again", async () => {
  const fetch = fakeFetch(() => ({ status: 400, json: { error: "invalid_grant" } }));
  const storage = Storage.memory();
  storage.set("onedrive.tokens", { clientId: "client", refreshToken: "rt", expiresAt: 0 });
  const auth = new DeviceCodeAuth({ clientId: "client", storage, fetch });

  await assert.rejects(auth.getAccessToken(), SignInRequiredError);
  assert.ok(!auth.isSignedIn());
});

test("a sign-in for another client ID doesn't count", () => {
  const storage = Storage.memory();
  storage.set("onedrive.tokens", { clientId: "old", refreshToken: "rt" });
  assert.ok(!new DeviceCodeAuth({ clientId: "new", storage }).isSignedIn());
});
