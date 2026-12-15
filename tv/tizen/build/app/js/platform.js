/*
 * What's specific to Samsung's Tizen TVs: the remote's key codes (media keys must be registered before the app
 * gets them), keeping the TV's screen saver away, and leaving the app. Replaces the webOS js/platform.js in the
 * Samsung build; js/app.js and js/lib are shared. Every TV call is best effort: outside a Tizen TV (a desktop
 * browser, the tests) it does nothing.
 */
(function (root) {
  "use strict";

  /** Media keys the app uses; Tizen sends them to an app only after it registers them. */
  var MEDIA_KEYS = ["MediaPlayPause", "MediaPlay", "MediaPause", "MediaStop", "MediaFastForward", "MediaRewind"];

  /** How often the screen saver state is brought in line with isShowing(). */
  var CHECK_MS = 15000;

  function appcommon() {
    return root.webapis && root.webapis.appcommon ? root.webapis.appcommon : null;
  }

  /** Turns the TV's screen saver off (false) or lets it run again (true). Never throws. */
  function setScreenSaver(allowed) {
    var api = appcommon();
    if (!api || !api.setScreenSaver || !api.AppCommonScreenSaverState) return;
    try {
      var state = allowed ? api.AppCommonScreenSaverState.SCREEN_SAVER_ON : api.AppCommonScreenSaverState.SCREEN_SAVER_OFF;
      api.setScreenSaver(state, function () {}, function () {});
    } catch (e) {
      /* best effort */
    }
  }

  var Platform = {
    name: "Tizen",

    /** Key codes from the Samsung remote (and a keyboard, for testing in a browser). */
    keys: {
      LEFT: 37, UP: 38, RIGHT: 39, DOWN: 40, ENTER: 13,
      BACK: 10009, ESCAPE: 27, BACKSPACE: 8,
      PLAY: 415, PAUSE: 19, PLAY_PAUSE: 10252, STOP: 413, FAST_FORWARD: 417, REWIND: 412,
      DONE: 65376, CANCEL: 65385,   // the on-screen keyboard's Done and Cancel
    },

    /** Registers the media keys, so ▶︎/❚❚, ■, ◀◀ and ▶▶ reach the app. */
    init: function () {
      var input = root.tizen && root.tizen.tvinputdevice;
      if (!input) return;
      try {
        if (input.registerKeyBatch) {
          input.registerKeyBatch(MEDIA_KEYS, function () {}, function () {});
        } else {
          MEDIA_KEYS.forEach(function (key) { input.registerKey(key); });
        }
      } catch (e) {
        /* a key this remote doesn't have; the others still work */
      }
    },

    /**
     * Keeps the TV's screen saver off while isShowing() is true (the slideshow is running, not paused), and lets it
     * run again otherwise. Returns a function that stops and gives the screen saver back.
     */
    holdScreenSaver: function (isShowing) {
      var last = null;
      var check = function () {
        var showing = !!isShowing();
        if (showing === last) return;
        last = showing;
        setScreenSaver(!showing);
      };
      check();
      var timer = setInterval(check, CHECK_MS);
      return function stop() {
        clearInterval(timer);
        setScreenSaver(true);
      };
    },

    exit: function () {
      try {
        root.tizen.application.getCurrentApplication().exit();
        return;
      } catch (e) {
        /* not on a TV */
      }
      if (root.close) root.close();
    },
  };

  root.PhotoTv.define("Platform", Platform);
  if (typeof module === "object" && module.exports) module.exports = Platform;
})(typeof window !== "undefined" ? window : globalThis);
