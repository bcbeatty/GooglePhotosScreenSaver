/*
 * Copies of the same photo kept in more than one OneDrive folder are shown once. Same rule as the Windows apps'
 * DuplicatePhotos: two photos are the same when their names match, ignoring the extension and a copy marker such
 * as " (1)" or " - Copy", and either both have a date taken and the dates are equal to the second (so a JPG
 * converted from a HEIC matches its HEIC), or a date is missing on either side but both are the same format and
 * the same size. Camera names repeat every 10,000 shots, so a matching name alone is never enough.
 */
(function (root) {
  "use strict";

  var COPY_MARKER = /(\s*\(\d+\)|\s+-\s+copy)$/i;
  var HEIC = /\.(heic|heif)$/i;

  function extension(name) {
    var dot = name.lastIndexOf(".");
    return dot > 0 ? name.slice(dot).toLowerCase() : "";
  }

  /** "img_0001" for "IMG_0001 (2).JPG", "IMG_0001 - Copy.jpg" or "IMG_0001 - Copy (3).jpeg". */
  function stem(name) {
    var dot = name.lastIndexOf(".");
    var original = (dot > 0 ? name.slice(0, dot) : name).trim();
    var s = original;
    var previous;
    do {
      previous = s;
      s = s.replace(COPY_MARKER, "").replace(/\s+$/, "");
    } while (s.length > 0 && s !== previous);
    return (s.length > 0 ? s : previous).toLowerCase();
  }

  /** What tells copies apart, from a Graph.listPhotos record: name, size ("s") and date taken ("t" unless "c"). */
  function identity(photo) {
    return {
      name: photo.n || "",
      size: typeof photo.s === "number" ? photo.s : null,
      taken: !photo.c && typeof photo.t === "string" ? photo.t.slice(0, 19) : null,
    };
  }

  function areCopies(a, b) {
    if (stem(a.name) !== stem(b.name)) return false;
    if (a.taken && b.taken) return a.taken === b.taken;
    return a.size !== null && a.size === b.size && extension(a.name) === extension(b.name);
  }

  /**
   * The photos with every later copy left out, in their original order. Of each set of copies the one kept is a
   * non-HEIC file before a HEIC one, then the first in the list.
   */
  function remove(photos) {
    var order = photos.map(function (photo, index) { return index; });
    order.sort(function (x, y) {
      var hx = HEIC.test(photos[x].n || "") ? 1 : 0;
      var hy = HEIC.test(photos[y].n || "") ? 1 : 0;
      return hx - hy || x - y;
    });

    var kept = Object.create(null);
    var dropped = Object.create(null);
    var any = false;
    order.forEach(function (index) {
      var id = identity(photos[index]);
      var key = stem(id.name);
      var same = kept[key] || (kept[key] = []);
      if (same.some(function (other) { return areCopies(id, other); })) {
        dropped[index] = true;
        any = true;
      } else {
        same.push(id);
      }
    });

    return any ? photos.filter(function (photo, index) { return dropped[index] !== true; }) : photos.slice();
  }

  var Duplicates = { stem: stem, identity: identity, areCopies: areCopies, remove: remove };
  root.PhotoTv.define("Duplicates", Duplicates);
  if (typeof module === "object" && module.exports) module.exports = Duplicates;
})(typeof window !== "undefined" ? window : globalThis);
