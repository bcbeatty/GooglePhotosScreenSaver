"use strict";
const test = require("node:test");
const assert = require("node:assert");
require("./helpers");
const Duplicates = require("../js/lib/duplicates.js");

const taken = "2019-07-04T18:30:12Z";

test("stem ignores extension, case and copy markers (same cases as the Windows tests)", () => {
  const cases = {
    "IMG_0001.jpg": "img_0001",
    "IMG_0001 (2).JPG": "img_0001",
    "IMG_0001 - Copy.jpg": "img_0001",
    "IMG_0001 - Copy (3).jpeg": "img_0001",
    "IMG_0001.HEIC": "img_0001",
    "(1).jpg": "(1)",
    "Beach-copy.jpg": "beach-copy",
  };
  for (const [name, stem] of Object.entries(cases)) assert.strictEqual(Duplicates.stem(name), stem, name);
});

test("same name and date taken are copies, even across formats", () => {
  const id = (n, s, t, c) => Duplicates.identity({ n, s, t, c });
  assert.ok(Duplicates.areCopies(id("IMG_0001.HEIC", 3000, taken), id("IMG_0001.jpg", 1200, "2019-07-04T18:30:12.400Z")));
  assert.ok(!Duplicates.areCopies(id("IMG_0001.jpg", 100, taken), id("IMG_0001.jpg", 100, "2021-07-04T18:30:12Z")));
  assert.ok(!Duplicates.areCopies(id("IMG_0001.jpg", 100, taken), id("IMG_0002.jpg", 100, taken)));
});

test("without a date taken the same format and size decide", () => {
  // "c": "t" is when the file was added, so it doesn't count as a date taken.
  const id = (n, s) => Duplicates.identity({ n, s, t: "2024-01-01T00:00:00Z", c: 1 });
  assert.ok(Duplicates.areCopies(id("scan.png", 5000), id("scan.png", 5000)));
  assert.ok(!Duplicates.areCopies(id("scan.png", 5000), id("scan.png", 5001)));
  assert.ok(!Duplicates.areCopies(id("scan.png", 5000), id("scan.jpg", 5000)));
  assert.ok(!Duplicates.areCopies(id("scan.png", undefined), id("scan.png", undefined)));
});

test("remove keeps a non-HEIC copy, in the original order", () => {
  const photos = [
    { i: "1", n: "IMG_0001.HEIC", s: 3000, t: taken },
    { i: "2", n: "a.jpg", s: 10 },
    { i: "3", n: "IMG_0001.jpg", s: 1200, t: taken },
    { i: "4", n: "IMG_0001 (1).jpg", s: 1200, t: taken },
    { i: "5", n: "b.jpg" },
  ];
  assert.deepStrictEqual(Duplicates.remove(photos).map((p) => p.i), ["2", "3", "5"]);
  assert.strictEqual(Duplicates.remove([]).length, 0);
});
