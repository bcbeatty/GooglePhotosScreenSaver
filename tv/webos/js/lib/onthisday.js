/*
 * "On this day": photos taken around today's month and day, in any year (this one included), come up more often.
 * Same rule as the Windows apps: from `before` days before today's date to `after` days after, crossing New Year
 * when needed; a Feb 29 photo counts as Feb 28 in other years.
 */
(function (root) {
  "use strict";

  var DAY_MS = 24 * 60 * 60 * 1000;
  var MAX_DAYS = 60;

  function clamp(value, min, max, fallback) {
    var n = typeof value === "number" && isFinite(value) ? Math.round(value) : fallback;
    return Math.min(Math.max(n, min), max);
  }

  /** The settings with defaults filled in and values kept in range. */
  function normalize(saved) {
    saved = saved || {};
    return {
      enabled: saved.enabled !== false,
      before: clamp(saved.before, 0, MAX_DAYS, 3),
      after: clamp(saved.after, 0, MAX_DAYS, 7),
      percent: clamp(saved.percent, 0, 100, 80),
    };
  }

  /**
   * The month and day a photo was taken, from its "t" (OneDrive's takenDateTime, e.g. "2019-12-08T14:30:00Z").
   * That's the camera's local time with a Z added, so the date part is used as it is. Null when the photo has no
   * date taken (record "c": the date is when the file was added, not taken).
   */
  function takenDate(photo) {
    if (!photo || photo.c || typeof photo.t !== "string") return null;
    var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(photo.t);
    return m ? { month: Number(m[2]), day: Number(m[3]) } : null;
  }

  function utcDay(year, month, day) {
    var days = new Date(Date.UTC(year, month, 0)).getUTCDate();   // days in that month
    return Date.UTC(year, month - 1, Math.min(day, days));
  }

  /** True when month/day falls in the window around today (a Date, read in the TV's local time). */
  function inWindow(taken, today, before, after) {
    var now = utcDay(today.getFullYear(), today.getMonth() + 1, today.getDate());
    for (var year = today.getFullYear() - 1; year <= today.getFullYear() + 1; year++) {
      var offset = Math.round((utcDay(year, taken.month, taken.day) - now) / DAY_MS);
      if (offset >= -before && offset <= after) return true;
    }
    return false;
  }

  /** The keys of the photos that match today's window; none when the feature is off. */
  function find(photos, keyOf, today, settings) {
    var s = normalize(settings);
    if (!s.enabled || s.percent === 0) return [];
    var keys = [];
    photos.forEach(function (photo) {
      var taken = takenDate(photo);
      if (taken && inWindow(taken, today, s.before, s.after)) keys.push(keyOf(photo));
    });
    return keys;
  }

  /** "Dec 7 – Dec 17" for today's window. */
  function describe(today, settings) {
    var s = normalize(settings);
    var months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    var label = function (offset) {
      var d = new Date(today.getFullYear(), today.getMonth(), today.getDate() + offset);
      return months[d.getMonth()] + " " + d.getDate();
    };
    var from = label(-s.before);
    var to = label(s.after);
    return from === to ? from : from + " – " + to;
  }

  var OnThisDay = { normalize: normalize, takenDate: takenDate, inWindow: inWindow, find: find, describe: describe, MAX_DAYS: MAX_DAYS };
  root.PhotoTv.define("OnThisDay", OnThisDay);
  if (typeof module === "object" && module.exports) module.exports = OnThisDay;
})(typeof window !== "undefined" ? window : globalThis);
