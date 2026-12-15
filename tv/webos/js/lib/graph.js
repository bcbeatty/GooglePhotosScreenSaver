/*
 * OneDrive through Microsoft Graph: lists photos in folders (names, dates and GPS only, never the photos) and
 * fetches one photo at a time, at the screen's size, only when it's about to be shown. OneDrive resizes the
 * photo and converts HEIC to JPEG, which the TV's browser can't decode.
 */
(function (root) {
  "use strict";

  var GRAPH = "https://graph.microsoft.com/v1.0";
  var FIELDS = "id,name,size,file,folder,photo,location,createdDateTime,lastModifiedDateTime,parentReference";
  var PHOTO_EXTENSIONS = /\.(jpe?g|jfif|jpe|png|bmp|dib|gif|tiff?|heic|heif|webp)$/i;

  function GraphError(status, message) {
    this.name = "GraphError";
    this.status = status;
    this.message = message;
    this.stack = new Error(message).stack;
  }
  GraphError.prototype = Object.create(Error.prototype);
  GraphError.prototype.constructor = GraphError;

  /**
   * @param options.getToken  Returns a promise of an access token.
   * @param options.fetch     fetch() to use (tests pass a fake).
   * @param options.sleep     Waits before a retry (tests pass a fake).
   */
  function Graph(options) {
    this._getToken = options.getToken;
    this._fetch = options.fetch || root.fetch.bind(root);
    this._sleep = options.sleep || function (ms) { return new Promise(function (r) { setTimeout(r, ms); }); };
  }

  /** "/Pictures/Camera Roll" from "Pictures\\Camera Roll/" etc.; the top of OneDrive is "/". */
  Graph.normalizePath = function (path) {
    var parts = String(path || "").replace(/\\/g, "/").split("/")
      .map(function (p) { return p.trim(); })
      .filter(function (p) { return p.length > 0; });
    return "/" + parts.join("/");
  };

  Graph.childrenUrl = function (folderPath) {
    var path = Graph.normalizePath(folderPath);
    var query = "?$select=" + FIELDS + "&$top=500";
    if (path === "/") return GRAPH + "/me/drive/root/children" + query;
    var escaped = path.slice(1).split("/").map(encodeURIComponent).join("/");
    return GRAPH + "/me/drive/root:/" + escaped + ":/children" + query;
  };

  Graph.isPhotoName = function (name) {
    return PHOTO_EXTENSIONS.test(name || "");
  };

  /** GET with the token, retrying when Graph is throttling (429) or briefly unavailable (503/504). */
  Graph.prototype._get = function (url, attempt) {
    var self = this;
    attempt = attempt || 1;
    return self._getToken().then(function (token) {
      return self._fetch(url, { headers: { Authorization: "Bearer " + token } });
    }).then(function (response) {
      if (response.ok) return response;
      var retryable = response.status === 429 || response.status === 503 || response.status === 504;
      if (retryable && attempt < 4) {
        var seconds = Number(response.headers && response.headers.get && response.headers.get("Retry-After"));
        var wait = (seconds > 0 ? Math.min(seconds, 120) : Math.pow(2, attempt)) * 1000;
        return self._sleep(wait).then(function () { return self._get(url, attempt + 1); });
      }

      var error = new GraphError(response.status, "OneDrive request failed (" + response.status + ").");
      if (response.status === 401) error.signInRequired = true;
      throw error;
    });
  };

  Graph.prototype._getJson = function (url) {
    return this._get(url).then(function (r) { return r.json(); });
  };

  /** Every item in a listing, following Graph's "@odata.nextLink" pages. */
  Graph.prototype._allPages = function (url) {
    var self = this;
    var items = [];
    var next = function (pageUrl) {
      return self._getJson(pageUrl).then(function (page) {
        Array.prototype.push.apply(items, page.value || []);
        return page["@odata.nextLink"] ? next(page["@odata.nextLink"]) : items;
      });
    };
    return next(url);
  };

  /**
   * All photos in the folders and their subfolders, as small records:
   * { d: driveId, i: itemId, n: name, f: folder path, t: date taken (ISO), la/lo: latitude/longitude }.
   * Resolves with { photos, missingFolders }.
   */
  Graph.prototype.listPhotos = function (folders, onProgress) {
    var self = this;
    var photos = [];
    var seen = {};
    var missing = [];
    var unique = [];
    (folders || []).forEach(function (f) {
      var path = Graph.normalizePath(f);
      if (unique.indexOf(path) < 0 && String(f).trim()) unique.push(path);
    });

    var walk = function (url, path, isTop) {
      return self._allPages(url).then(function (items) {
        var subfolders = [];
        items.forEach(function (item) {
          var driveId = (item.parentReference && item.parentReference.driveId) || "me";
          if (item.folder) {
            subfolders.push({
              url: GRAPH + "/drives/" + encodeURIComponent(driveId) + "/items/" + encodeURIComponent(item.id) +
                "/children?$select=" + FIELDS + "&$top=500",
              path: path === "/" ? "/" + item.name : path + "/" + item.name,
            });
          } else if (item.file && Graph.isPhotoName(item.name) && !seen[driveId + "/" + item.id]) {
            seen[driveId + "/" + item.id] = true;
            var record = {
              d: driveId,
              i: item.id,
              n: item.name,
              f: path,
              t: (item.photo && item.photo.takenDateTime) || item.createdDateTime || null,
            };
            // No date taken: "t" is when the file was added, which is fine for the caption but not "on this day".
            if (!(item.photo && item.photo.takenDateTime) && record.t) record.c = 1;
            if (typeof item.size === "number") record.s = item.size;   // for telling copies apart
            if (item.location && typeof item.location.latitude === "number" && typeof item.location.longitude === "number") {
              record.la = item.location.latitude;
              record.lo = item.location.longitude;
            }
            photos.push(record);
          }
        });
        if (onProgress) onProgress(photos.length);

        // One folder at a time keeps the TV responsive and Graph happy.
        return subfolders.reduce(function (chain, sub) {
          return chain.then(function () { return walk(sub.url, sub.path, false); });
        }, Promise.resolve());
      }, function (error) {
        if (isTop && error.status === 404) {
          missing.push(path);
          return undefined;
        }
        throw error;
      });
    };

    return unique.reduce(function (chain, folder) {
      return chain.then(function () { return walk(Graph.childrenUrl(folder), folder, true); });
    }, Promise.resolve()).then(function () {
      photos.sort(function (a, b) {
        return a.f.localeCompare(b.f) || a.n.localeCompare(b.n);
      });
      return { photos: photos, missingFolders: missing };
    });
  };

  /** The folders directly inside a folder, for the folder browser: [{ name, path, hasChildren }]. */
  Graph.prototype.listFolders = function (path) {
    var folder = Graph.normalizePath(path);
    return this._allPages(Graph.childrenUrl(folder)).then(function (items) {
      return items.filter(function (item) { return item.folder; }).map(function (item) {
        return {
          name: item.name,
          path: folder === "/" ? "/" + item.name : folder + "/" + item.name,
          hasChildren: (item.folder.childCount || 0) > 0,
        };
      }).sort(function (a, b) { return a.name.localeCompare(b.name); });
    });
  };

  /** The signed-in user's name, from their OneDrive's owner (needs only Files.Read). */
  Graph.prototype.ownerName = function () {
    return this._getJson(GRAPH + "/me/drive?$select=owner").then(function (drive) {
      var user = drive && drive.owner && drive.owner.user;
      return (user && (user.displayName || user.email)) || "OneDrive";
    });
  };

  /**
   * Fetches one photo sized to fit width x height (OneDrive scales it and turns HEIC into JPEG).
   * Resolves with a Blob. Falls back to the original file if OneDrive has no preview for it.
   */
  Graph.prototype.fetchPhoto = function (photo, width, height) {
    var self = this;
    var base = GRAPH + "/drives/" + encodeURIComponent(photo.d) + "/items/" + encodeURIComponent(photo.i);
    var size = "c" + Math.round(width) + "x" + Math.round(height);
    return self._get(base + "/thumbnails/0/" + size + "/content").then(function (r) {
      return r.blob();
    }, function (error) {
      if (error.status !== 404 || /\.(heic|heif)$/i.test(photo.n)) throw error;
      return self._get(base + "/content").then(function (r) { return r.blob(); });
    });
  };

  var api = { Graph: Graph, GraphError: GraphError };
  root.PhotoTv.define("Graph", api);
  if (typeof module === "object" && module.exports) module.exports = api;
})(typeof window !== "undefined" ? window : globalThis);
