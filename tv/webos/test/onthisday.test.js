"use strict";
const test = require("node:test");
const assert = require("node:assert");
require("./helpers");
const OnThisDay = require("../js/lib/onthisday.js");
const Rotation = require("../js/lib/rotation.js");

const dec10 = new Date(2026, 11, 10, 20, 0, 0);
const md = (month, day) => ({ month, day });

test("window is 3 days before to 7 after, in any year", () => {
  assert.strictEqual(OnThisDay.inWindow(md(12, 7), dec10, 3, 7), true);
  assert.strictEqual(OnThisDay.inWindow(md(12, 6), dec10, 3, 7), false);
  assert.strictEqual(OnThisDay.inWindow(md(12, 17), dec10, 3, 7), true);
  assert.strictEqual(OnThisDay.inWindow(md(12, 18), dec10, 3, 7), false);
});

test("window crosses New Year both ways", () => {
  assert.strictEqual(OnThisDay.inWindow(md(12, 29), new Date(2027, 0, 1), 3, 7), true);
  assert.strictEqual(OnThisDay.inWindow(md(1, 5), new Date(2026, 11, 30), 3, 7), true);
  assert.strictEqual(OnThisDay.inWindow(md(1, 7), new Date(2026, 11, 30), 3, 7), false);
});

test("Feb 29 counts as Feb 28 in other years", () => {
  assert.strictEqual(OnThisDay.inWindow(md(2, 29), new Date(2027, 1, 28), 0, 0), true);
  assert.strictEqual(OnThisDay.inWindow(md(2, 29), new Date(2027, 2, 1), 0, 0), false);
});

test("find uses the date taken, and skips photos that only have the date they were added", () => {
  const photos = [
    { d: "d", i: "1", t: "2018-12-08T23:30:00Z" },     // camera local time: Dec 8, whatever the TV's time zone
    { d: "d", i: "2", t: "2018-07-04T10:00:00Z" },
    { d: "d", i: "3", t: "2026-12-09T10:00:00Z", c: 1 },
    { d: "d", i: "4", t: null },
    { d: "d", i: "5", t: "2026-12-10T08:00:00Z" },     // this year counts too
  ];
  const keyOf = (p) => p.d + "/" + p.i;
  assert.deepStrictEqual(OnThisDay.find(photos, keyOf, dec10, {}), ["d/1", "d/5"]);
  assert.deepStrictEqual(OnThisDay.find(photos, keyOf, dec10, { enabled: false }), []);
  assert.deepStrictEqual(OnThisDay.find(photos, keyOf, dec10, { percent: 0 }), []);
});

test("defaults and description", () => {
  assert.deepStrictEqual(OnThisDay.normalize(undefined), { enabled: true, before: 3, after: 7, percent: 80 });
  assert.deepStrictEqual(OnThisDay.normalize({ before: 500, percent: -3 }), { enabled: true, before: 60, after: 7, percent: 0 });
  assert.strictEqual(OnThisDay.describe(dec10, {}), "Dec 7 – Dec 17");
});

function seeded(seed) {
  let s = seed;
  return () => ((s = (s * 16807) % 2147483647) / 2147483647);
}

test("featured photos get their share and the rest still all come up", () => {
  const items = Array.from({ length: 20 }, (_, i) => "p" + i);
  const r = new Rotation(seeded(11));
  r.setItems(items, true);
  r.setFeatured(["p3", "p11", "not-in-list"], 80);
  assert.strictEqual(r.featuredCount, 2);

  const shown = Array.from({ length: 5000 }, () => r.next());
  const share = shown.filter((p) => p === "p3" || p === "p11").length / shown.length;
  assert.ok(share > 0.77 && share < 0.83, "share " + share);
  assert.strictEqual(new Set(shown.filter((p) => p !== "p3" && p !== "p11")).size, 18);
});

test("peek still returns what next will, with featured photos", () => {
  const items = Array.from({ length: 10 }, (_, i) => "p" + i);
  for (const shuffle of [true, false]) {
    const r = new Rotation(seeded(5));
    r.setItems(items, shuffle);
    r.setFeatured(["p1", "p2"], 50);
    for (let i = 0; i < 200; i++) {
      const peeked = r.peek();
      assert.strictEqual(r.next(), peeked);
    }
  }
});

test("no featured photos, or all of them, shows every photo evenly", () => {
  const items = ["a", "b", "c", "d"];
  const r = new Rotation();
  r.setItems(items, false);
  r.setFeatured([], 80);
  assert.deepStrictEqual([1, 2, 3, 4, 5].map(() => r.next()), ["a", "b", "c", "d", "a"]);
  r.setFeatured(items, 80);
  assert.strictEqual(r.featuredCount, 0);
  assert.deepStrictEqual([1, 2, 3].map(() => r.next()), ["b", "c", "d"]);
});
