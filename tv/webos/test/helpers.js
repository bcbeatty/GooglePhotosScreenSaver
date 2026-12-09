"use strict";
// Loads the app's library files the way the TV does (each registers itself on PhotoTv).
require("../js/lib/module.js");

/** A fake fetch() answering from a function (url, options) => { status, json?, body?, headers? }. */
function fakeFetch(handler) {
  const calls = [];
  const fn = async (url, options = {}) => {
    calls.push({ url, options });
    const r = await handler(url, options);
    const status = r.status || 200;
    const headers = new Map(Object.entries(r.headers || {}));
    return {
      ok: status >= 200 && status < 300,
      status,
      headers: { get: (k) => headers.get(k) ?? null },
      json: async () => r.json ?? {},
      blob: async () => new Blob([r.body ?? "img"]),
    };
  };
  fn.calls = calls;
  return fn;
}

module.exports = { fakeFetch, noSleep: async () => {} };
