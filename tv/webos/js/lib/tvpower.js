/*
 * Keeps the TV's own screen saver from covering the slideshow. webOS asks running apps before it starts its
 * screen saver; answering "no" keeps the photos on screen. Best effort: outside webOS (e.g. a desktop browser)
 * this does nothing.
 */
(function (root) {
  "use strict";

  var SERVICE = "luna://com.webos.service.tvpower/power/";

  function call(method, parameters, onResponse) {
    if (typeof root.PalmServiceBridge === "undefined") return null;
    try {
      var bridge = new root.PalmServiceBridge();
      bridge.onservicecallback = function (text) {
        try {
          if (onResponse) onResponse(JSON.parse(text));
        } catch (e) {
          /* ignore malformed responses */
        }
      };
      bridge.call(SERVICE + method, JSON.stringify(parameters));
      return bridge;
    } catch (e) {
      return null;
    }
  }

  /** Starts declining the TV's screen saver while `isShowing()` returns true. Returns a stop() function. */
  function holdScreenSaver(appId, isShowing) {
    var bridge = call("registerScreenSaverRequest", { subscribe: true, clientName: appId }, function (response) {
      if (!response || !response.timestamp) return;
      call("responseScreenSaverRequest", { clientName: appId, ack: !isShowing(), timestamp: response.timestamp });
    });
    return function stop() {
      try {
        if (bridge && bridge.cancel) bridge.cancel();
      } catch (e) {
        /* ignore */
      }
    };
  }

  var api = { holdScreenSaver: holdScreenSaver };
  root.PhotoTv.define("TvPower", api);
  if (typeof module === "object" && module.exports) module.exports = api;
})(typeof window !== "undefined" ? window : globalThis);
