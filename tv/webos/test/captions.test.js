"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("node:fs");
const path = require("node:path");
const zlib = require("node:zlib");
require("./helpers");
const { Geocoder, reachKm } = require("../js/lib/geocoder.js");
const Captions = require("../js/lib/captions.js");

// The same place list the Windows apps use; the TV package gets a copy at build time.
const PLACES = path.join(__dirname, "../../../src/PhotoWallpaper.Core/Geo/places.tsv.gz");
const geocoder = Geocoder.fromTsv(zlib.gunzipSync(fs.readFileSync(PLACES)).toString("utf8"));

test("the place list loads", () => {
  assert.ok(geocoder.count > 140000);
});

for (const [name, lat, lon, expected] of [
  ["Space Needle", 47.6205, -122.3493, "Seattle, Washington"],
  ["Times Square", 40.758, -73.9855, "Manhattan, New York"],
  ["Eiffel Tower", 48.8584, 2.2945, "Paris, Ile-de-France, France"],
  ["Sydney Opera House", -33.8568, 151.2153, "Sydney, New South Wales, Australia"],
]) {
  test(`${name} -> ${expected}`, () => {
    assert.strictEqual(Captions.formatPlace(geocoder.find(lat, lon), "en"), expected);
  });
}

test("the middle of the ocean has no place", () => {
  assert.strictEqual(geocoder.find(-30, -140), null);
  assert.strictEqual(geocoder.find(NaN, 0), null);
});

test("reach grows with population, capped at 10 km", () => {
  assert.strictEqual(reachKm(500), 0.05);
  assert.ok(Math.abs(reachKm(8804190) - 4.69) < 0.01);
  assert.strictEqual(reachKm(1e9), 10);
});

test("date is Month day, year, in the camera's own day", () => {
  assert.strictEqual(Captions.formatDate("2023-07-04T23:30:00Z", "en-US"), "July 4, 2023");
  assert.strictEqual(Captions.formatDate(null), null);
  assert.strictEqual(Captions.formatDate("0001-01-01T00:00:00Z"), null);
});

test("places repeat nothing and name the country outside the USA", () => {
  assert.strictEqual(Captions.formatPlace({ city: "Singapore", region: "", country: "SG" }, "en"), "Singapore");
  assert.strictEqual(Captions.formatPlace({ city: "Zurich", region: "Zurich", country: "CH" }, "en"), "Zurich, Switzerland");
});

test("caption respects the show options and missing GPS", () => {
  const photo = { t: "2023-07-04T15:30:00Z", la: 47.6205, lo: -122.3493 };
  assert.deepStrictEqual(Captions.captionFor(photo, geocoder, { locale: "en-US" }), { date: "July 4, 2023", place: "Seattle, Washington" });
  assert.deepStrictEqual(Captions.captionFor(photo, geocoder, { showDate: false, showPlace: false }), { date: null, place: null });
  assert.strictEqual(Captions.captionFor({ t: photo.t }, geocoder, {}).place, null);
});
