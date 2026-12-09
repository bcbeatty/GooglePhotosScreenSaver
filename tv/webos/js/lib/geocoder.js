/*
 * Offline "where was this photo taken": the nearest town from GeoNames' list of every place with 1,000+ people
 * (CC BY 4.0, https://www.geonames.org/), the same list and rules as the Windows apps. Bigger places reach
 * further (0.05 km per square root of thousands of people, at most 10 km), so a photo in Manhattan isn't named
 * after a small town across the river. Photo locations are never sent anywhere.
 */
(function (root) {
  "use strict";

  var EARTH_KM = 6371;
  var MAX_REACH_KM = 10;

  function reachKm(population) {
    return Math.min(MAX_REACH_KM, 0.05 * Math.sqrt(Math.max(population || 0, 1000) / 1000));
  }

  function distanceKm(lat1, lon1, lat2, lon2) {
    var rad = Math.PI / 180;
    var dLat = (lat2 - lat1) * rad;
    var dLon = (lon2 - lon1) * rad;
    var a = Math.sin(dLat / 2) * Math.sin(dLat / 2) +
      Math.cos(lat1 * rad) * Math.cos(lat2 * rad) * Math.sin(dLon / 2) * Math.sin(dLon / 2);
    return 2 * EARTH_KM * Math.asin(Math.min(1, Math.sqrt(a)));
  }

  function cellKey(lat, lon) {
    return (lat + 90) * 361 + (lon + 180);
  }

  /** places: array of { lat, lon, city, region, country, population }. */
  function Geocoder(places) {
    this._places = places;
    this._grid = {};
    for (var i = 0; i < places.length; i++) {
      var key = cellKey(Math.floor(places[i].lat), Math.floor(places[i].lon));
      (this._grid[key] || (this._grid[key] = [])).push(i);
    }
  }

  Object.defineProperty(Geocoder.prototype, "count", { get: function () { return this._places.length; } });

  /** The place a photo was taken in, or null if nothing is within maxDistanceKm (default 100). */
  Geocoder.prototype.find = function (lat, lon, maxDistanceKm) {
    maxDistanceKm = maxDistanceKm || 100;
    if (typeof lat !== "number" || typeof lon !== "number" || isNaN(lat) || isNaN(lon) || Math.abs(lat) > 90 || Math.abs(lon) > 180) {
      return null;
    }

    var searchKm = maxDistanceKm + MAX_REACH_KM;
    var latCells = Math.ceil(searchKm / 111);
    var cosLat = Math.max(Math.cos(lat * Math.PI / 180), 0.01);
    var lonCells = Math.min(180, Math.ceil(searchKm / (111 * cosLat)));
    var centerLat = Math.floor(lat);
    var centerLon = Math.floor(lon);
    var best = null;
    var bestScore = Infinity;

    for (var dLat = -latCells; dLat <= latCells; dLat++) {
      var cLat = centerLat + dLat;
      if (cLat < -90 || cLat > 90) continue;
      for (var dLon = -lonCells; dLon <= lonCells; dLon++) {
        var cLon = (((centerLon + dLon + 180) % 360) + 360) % 360 - 180;
        var cell = this._grid[cellKey(cLat, cLon)];
        if (!cell) continue;
        for (var k = 0; k < cell.length; k++) {
          var p = this._places[cell[k]];
          var d = distanceKm(lat, lon, p.lat, p.lon);
          if (d > maxDistanceKm) continue;
          var score = d - reachKm(p.population);
          if (score < bestScore) {
            bestScore = score;
            best = p;
          }
        }
      }
    }

    return best;
  };

  /** Reads the tab-separated list written by tools/geodata/build_places.py (already decompressed). */
  Geocoder.fromTsv = function (text) {
    var places = [];
    var lines = text.split("\n");
    for (var i = 0; i < lines.length; i++) {
      var line = lines[i];
      if (!line || line.charAt(0) === "#") continue;
      var parts = line.split("\t");
      if (parts.length < 5) continue;
      var lat = parseFloat(parts[0]);
      var lon = parseFloat(parts[1]);
      if (isNaN(lat) || isNaN(lon)) continue;
      places.push({ lat: lat, lon: lon, city: parts[2], region: parts[3], country: parts[4], population: parseInt(parts[5], 10) || 0 });
    }
    return new Geocoder(places);
  };

  /** Loads the gzip-compressed list bundled with the app (data/places.tsv.gz). */
  Geocoder.load = function (url) {
    return new Promise(function (resolve, reject) {
      // XMLHttpRequest rather than fetch(): the TV loads the app from local files, where fetch() may be refused.
      var xhr = new XMLHttpRequest();
      xhr.open("GET", url, true);
      xhr.responseType = "arraybuffer";
      xhr.onload = function () {
        if (xhr.status !== 0 && xhr.status !== 200) return reject(new Error("Couldn't load " + url));
        resolve(xhr.response);
      };
      xhr.onerror = function () { reject(new Error("Couldn't load " + url)); };
      xhr.send();
    }).then(function (buffer) {
      var stream = new Blob([buffer]).stream().pipeThrough(new DecompressionStream("gzip"));
      return new Response(stream).text();
    }).then(Geocoder.fromTsv);
  };

  var api = { Geocoder: Geocoder, reachKm: reachKm, distanceKm: distanceKm };
  root.PhotoTv.define("Geo", api);
  if (typeof module === "object" && module.exports) module.exports = api;
})(typeof window !== "undefined" ? window : globalThis);
