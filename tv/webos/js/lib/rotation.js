/*
 * Chooses the next photo. In shuffle mode every photo is shown once per cycle in random order, and a new cycle
 * never starts with the photo that ended the previous one. With featured photos ("on this day"), those have a cycle
 * of their own and that share of the picks comes from it until each has been shown once that day; the other picks,
 * and every pick after that, come from the remaining photos. (Same rules as the Windows apps' RotationPlanner.)
 */
(function (root) {
  "use strict";

  /** One set of photos, shown once per cycle, in order or shuffled. */
  function Cycle(items, current) {
    this.items = items;
    this.queue = [];
    this.index = current == null ? -1 : items.indexOf(current);
  }

  Cycle.prototype.next = function (shuffle, random, current) {
    if (!shuffle) {
      this.index = (this.index + 1) % this.items.length;
      return this.items[this.index];
    }
    if (this.queue.length === 0) this.refill(random, current);
    return this.queue.shift();
  };

  Cycle.prototype.peek = function (shuffle, random, current) {
    if (!shuffle) return this.items[(this.index + 1) % this.items.length];
    if (this.queue.length === 0) this.refill(random, current);
    return this.queue[0];
  };

  Cycle.prototype.refill = function (random, current) {
    var order = this.items.slice();
    for (var i = order.length - 1; i > 0; i--) {
      var j = Math.floor(random() * (i + 1));
      var t = order[i];
      order[i] = order[j];
      order[j] = t;
    }

    if (order.length > 1 && order[0] === current) {
      var first = order[0];
      order[0] = order[order.length - 1];
      order[order.length - 1] = first;
    }

    this.queue = order;
  };

  /**
   * @param random  returns a number in [0, 1); defaults to Math.random
   * @param today   returns the current Date, for tests; the featured photos are shown once per day of it
   */
  function Rotation(random, today) {
    this._random = random || Math.random;
    this._today = today || function () { return new Date(); };
    this._shownDay = null;
    this._shown = Object.create(null);   // featured photos already shown today
    this._files = [];
    this._shuffle = true;
    this._featured = [];
    this._percent = 0;
    this._main = new Cycle([], null);
    this._special = null;
    this._pick = null;       // the cycle the next photo comes from, decided early so peek() and next() agree
    this._history = [];
    this.current = null;
  }

  function toSet(items) {
    var set = Object.create(null);
    items.forEach(function (item) { set[item] = true; });
    return set;
  }

  function sameList(a, b) {
    return a.length === b.length && a.every(function (item, i) { return item === b[i]; });
  }

  Rotation.prototype.setItems = function (items, shuffle) {
    var changed = shuffle !== this._shuffle || !sameList(items, this._files);
    this._files = items.slice();
    this._shuffle = shuffle;
    if (changed) this._rebuild();
  };

  /**
   * The photos to show more often, and what share of the picks (0-100) come from them. Photos not in the list
   * set by setItems are ignored. An empty list (or 0) shows all photos evenly.
   */
  Rotation.prototype.setFeatured = function (items, percent) {
    var files = toSet(this._files);
    var featured = items.filter(function (item) { return files[item] === true; }).sort();
    this._percent = Math.min(Math.max(percent || 0, 0), 100);
    if (sameList(featured, this._featured)) return;
    this._featured = featured;
    this._rebuild();
  };

  Object.defineProperty(Rotation.prototype, "count", { get: function () { return this._files.length; } });
  Object.defineProperty(Rotation.prototype, "featuredCount", {
    get: function () { return this._special ? this._featured.length : 0; },
  });

  Rotation.prototype._rebuild = function () {
    var featured = toSet(this._featured);
    var rest = this._files.filter(function (item) { return featured[item] !== true; });

    // When every photo is featured, there's nothing else to show between them.
    if (rest.length === 0) rest = this._files.slice();
    this._special = this._featured.length > 0 && rest.length < this._files.length
      ? new Cycle(this._files.filter(function (item) { return featured[item] === true; }), this.current)
      : null;
    this._main = new Cycle(rest, this.current);
    this._pick = null;
  };

  /**
   * True when a featured photo not shown yet today is up next, moving the featured cycle past any already shown.
   * Two passes over the cycle are enough to reach every photo whatever point the cycle is at.
   */
  Rotation.prototype._featuredLeft = function () {
    var day = this._today().toDateString();
    if (day !== this._shownDay) {
      this._shownDay = day;
      this._shown = Object.create(null);
    }

    var special = this._special;
    for (var attempt = 0; attempt < special.items.length * 2; attempt++) {
      if (this._shown[special.peek(this._shuffle, this._random, this.current)] !== true) return true;
      special.next(this._shuffle, this._random, this.current);
    }
    return false;
  };

  Rotation.prototype._choose = function () {
    if (!this._pick) {
      var featured = this._special && this._random() * 100 < this._percent && this._featuredLeft();
      this._pick = featured ? this._special : this._main;
    }
    return this._pick;
  };

  Rotation.prototype.next = function () {
    if (this._files.length === 0) {
      this.current = null;
      return null;
    }

    if (this.current != null) this._history.push(this.current);
    if (this._history.length > 50) this._history.shift();
    var cycle = this._choose();
    this._pick = null;
    this.current = cycle.next(this._shuffle, this._random, this.current);
    if (cycle === this._special) this._shown[this.current] = true;
    return this.current;
  };

  /** Goes back to the photo shown before the current one (remote's Left button). */
  Rotation.prototype.previous = function () {
    var before = this._history.pop();
    if (before === undefined) return this.current;
    this.current = before;
    if (!this._shuffle) {
      [this._main, this._special].forEach(function (cycle) {
        var i = cycle ? cycle.items.indexOf(before) : -1;
        if (i >= 0) cycle.index = i;
      });
    }
    return before;
  };

  /** The photo that next() will return, without moving on (used to fetch it in advance). */
  Rotation.prototype.peek = function () {
    if (this._files.length === 0) return null;
    return this._choose().peek(this._shuffle, this._random, this.current);
  };

  root.PhotoTv.define("Rotation", Rotation);
  if (typeof module === "object" && module.exports) module.exports = Rotation;
})(typeof window !== "undefined" ? window : globalThis);
