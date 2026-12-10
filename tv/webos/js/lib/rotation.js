/*
 * Chooses the next photo. In shuffle mode every photo is shown once per cycle in random order, and a new cycle
 * never starts with the photo that ended the previous one. (Same rules as the Windows apps' RotationPlanner.)
 */
(function (root) {
  "use strict";

  function Rotation(random) {
    this._random = random || Math.random;
    this._files = [];
    this._queue = [];
    this._shuffle = true;
    this._index = -1;
    this._history = [];
    this.current = null;
  }

  Rotation.prototype.setItems = function (items, shuffle) {
    var changed = shuffle !== this._shuffle || items.length !== this._files.length ||
      items.some(function (item, i) { return item !== this._files[i]; }, this);
    this._files = items.slice();
    this._shuffle = shuffle;
    if (!changed) return;
    this._queue = [];
    this._index = this.current == null ? -1 : this._files.indexOf(this.current);
  };

  Object.defineProperty(Rotation.prototype, "count", { get: function () { return this._files.length; } });

  Rotation.prototype.next = function () {
    if (this._files.length === 0) {
      this.current = null;
      return null;
    }

    if (this.current != null) this._history.push(this.current);
    if (this._history.length > 50) this._history.shift();
    this.current = this._shuffle ? this._nextShuffled() : this._nextInOrder();
    return this.current;
  };

  /** Goes back to the photo shown before the current one (remote's Left button). */
  Rotation.prototype.previous = function () {
    var before = this._history.pop();
    if (before === undefined) return this.current;
    this.current = before;
    if (!this._shuffle) this._index = this._files.indexOf(before);
    return before;
  };

  /** The photo that next() will return, without moving on (used to fetch it in advance). */
  Rotation.prototype.peek = function () {
    if (this._files.length === 0) return null;
    if (!this._shuffle) return this._files[(this._index + 1) % this._files.length];
    if (this._queue.length === 0) this._refill();
    return this._queue[0];
  };

  Rotation.prototype._nextInOrder = function () {
    this._index = (this._index + 1) % this._files.length;
    return this._files[this._index];
  };

  Rotation.prototype._nextShuffled = function () {
    if (this._queue.length === 0) this._refill();
    return this._queue.shift();
  };

  Rotation.prototype._refill = function () {
    var order = this._files.slice();
    for (var i = order.length - 1; i > 0; i--) {
      var j = Math.floor(this._random() * (i + 1));
      var t = order[i];
      order[i] = order[j];
      order[j] = t;
    }

    if (order.length > 1 && order[0] === this.current) {
      var first = order[0];
      order[0] = order[order.length - 1];
      order[order.length - 1] = first;
    }

    this._queue = order;
  };

  root.PhotoTv.define("Rotation", Rotation);
  if (typeof module === "object" && module.exports) module.exports = Rotation;
})(typeof window !== "undefined" ? window : globalThis);
