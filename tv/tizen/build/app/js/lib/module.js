/*
 * Tiny module helper. The app runs from local files on the TV, where ES modules can't be loaded, so each file
 * registers itself on window.PhotoTv and, under Node (for the tests), also exports itself.
 */
(function (root) {
  "use strict";
  root.PhotoTv = root.PhotoTv || {};
  root.PhotoTv.define = function (name, value) {
    root.PhotoTv[name] = value;
    return value;
  };
})(typeof window !== "undefined" ? window : globalThis);
