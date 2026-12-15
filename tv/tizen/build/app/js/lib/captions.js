/*
 * Caption text: the date taken ("July 4, 2023", bottom left) and the place ("Seattle, Washington" in the USA,
 * "Paris, Ile-de-France, France" elsewhere, bottom right). Same rules as the Windows apps.
 */
(function (root) {
  "use strict";

  /**
   * OneDrive reports when a photo was taken as the camera's clock time, marked UTC. Formatting it in UTC keeps
   * the day the camera recorded instead of shifting it into the TV's time zone.
   */
  function formatDate(iso, locale) {
    if (!iso) return null;
    var date = new Date(iso);
    if (isNaN(date.getTime()) || date.getUTCFullYear() < 1900) return null;
    return date.toLocaleDateString(locale || "en-US", { month: "long", day: "numeric", year: "numeric", timeZone: "UTC" });
  }

  function countryName(code, locale) {
    if (!code) return "";
    try {
      return new Intl.DisplayNames([locale || "en"], { type: "region" }).of(code.toUpperCase()) || code;
    } catch (e) {
      return code;
    }
  }

  /** "City, State" in the USA; "City, Region, Country" elsewhere; repeated parts are dropped. */
  function formatPlace(place, locale) {
    if (!place) return null;
    var parts = [place.city, place.region];
    if ((place.country || "").toUpperCase() !== "US") parts.push(countryName(place.country, locale));
    var result = [];
    parts.forEach(function (p) {
      var text = (p || "").trim();
      if (text && !result.some(function (r) { return r.toLowerCase() === text.toLowerCase(); })) result.push(text);
    });
    return result.join(", ");
  }

  /** { date, place } for a photo record from Graph.listPhotos; either may be null. */
  function captionFor(photo, geocoder, options) {
    options = options || {};
    var date = options.showDate === false ? null : formatDate(photo.t, options.locale);
    var place = null;
    if (options.showPlace !== false && geocoder && typeof photo.la === "number") {
      place = formatPlace(geocoder.find(photo.la, photo.lo), options.locale);
    }
    return { date: date, place: place };
  }

  var api = { formatDate: formatDate, formatPlace: formatPlace, countryName: countryName, captionFor: captionFor };
  root.PhotoTv.define("Captions", api);
  if (typeof module === "object" && module.exports) module.exports = api;
})(typeof window !== "undefined" ? window : globalThis);
