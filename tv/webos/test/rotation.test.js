"use strict";
const test = require("node:test");
const assert = require("node:assert");
require("./helpers");
const Rotation = require("../js/lib/rotation.js");

const items = ["a", "b", "c", "d"];

test("in order, cycling", () => {
  const r = new Rotation();
  r.setItems(items, false);
  assert.deepStrictEqual([1, 2, 3, 4, 5, 6].map(() => r.next()), ["a", "b", "c", "d", "a", "b"]);
});

test("shuffle shows every photo once per cycle and never repeats across cycles", () => {
  for (let seed = 1; seed < 100; seed++) {
    let s = seed;
    const random = () => ((s = (s * 16807) % 2147483647) / 2147483647);
    const r = new Rotation(random);
    r.setItems(items, true);
    let previous = null;
    for (let cycle = 0; cycle < 5; cycle++) {
      const shown = items.map(() => r.next());
      assert.deepStrictEqual([...shown].sort(), [...items].sort());
      assert.notStrictEqual(shown[0], previous);
      previous = shown[shown.length - 1];
    }
  }
});

test("peek returns what next will", () => {
  const r = new Rotation();
  r.setItems(items, true);
  for (let i = 0; i < 10; i++) {
    const peeked = r.peek();
    assert.strictEqual(r.next(), peeked);
  }
});

test("previous goes back", () => {
  const r = new Rotation();
  r.setItems(items, false);
  r.next(); r.next(); r.next();
  assert.strictEqual(r.previous(), "b");
  assert.strictEqual(r.next(), "c");
});

test("same items keep the place in the cycle", () => {
  const r = new Rotation();
  r.setItems(items, false);
  r.next(); r.next();
  r.setItems(items.slice(), false);
  assert.strictEqual(r.next(), "c");
});

test("empty list gives null", () => {
  const r = new Rotation();
  r.setItems([], true);
  assert.strictEqual(r.next(), null);
  assert.strictEqual(r.peek(), null);
});
