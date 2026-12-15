/* Saved settings, sign-in and the photo list, in the app's local storage on the TV. Never throws. */
(function (root) {
  "use strict";

  function Storage(backend) {
    this._backend = backend || (typeof localStorage !== "undefined" ? localStorage : null);
  }

  Storage.prototype.get = function (key, fallback) {
    try {
      var text = this._backend && this._backend.getItem(key);
      return text ? JSON.parse(text) : fallback;
    } catch (e) {
      return fallback;
    }
  };

  Storage.prototype.set = function (key, value) {
    try {
      if (this._backend) this._backend.setItem(key, JSON.stringify(value));
      return true;
    } catch (e) {
      return false;
    }
  };

  Storage.prototype.remove = function (key) {
    try {
      if (this._backend) this._backend.removeItem(key);
    } catch (e) {
      /* ignore */
    }
  };

  /** An in-memory backend, for tests and as a fallback. */
  Storage.memory = function () {
    var data = {};
    return new Storage({
      getItem: function (k) { return Object.prototype.hasOwnProperty.call(data, k) ? data[k] : null; },
      setItem: function (k, v) { data[k] = String(v); },
      removeItem: function (k) { delete data[k]; },
    });
  };

  root.PhotoTv.define("Storage", Storage);
  if (typeof module === "object" && module.exports) module.exports = Storage;
})(typeof window !== "undefined" ? window : globalThis);
