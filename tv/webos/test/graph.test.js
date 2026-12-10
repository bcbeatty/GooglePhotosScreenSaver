"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { fakeFetch, noSleep } = require("./helpers");
const { Graph } = require("../js/lib/graph.js");

const token = async () => "tok";

function item(id, name, extra = {}) {
  return Object.assign({ id, name, parentReference: { driveId: "d1" } }, extra);
}
const photo = (id, name, extra) => item(id, name, Object.assign({ file: {} }, extra));
const folder = (id, name, children = 1) => item(id, name, { folder: { childCount: children } });

test("paths are normalised and escaped", () => {
  assert.strictEqual(Graph.normalizePath("Pictures\\Camera Roll/"), "/Pictures/Camera Roll");
  assert.strictEqual(Graph.normalizePath(""), "/");
  assert.ok(Graph.childrenUrl("/Pictures/Camera Roll #2").includes("/me/drive/root:/Pictures/Camera%20Roll%20%232:/children?"));
  assert.ok(Graph.childrenUrl("/").includes("/me/drive/root/children?"));
});

test("lists photos in subfolders across pages, with date and GPS, skipping other files", async () => {
  const fetch = fakeFetch((url) => {
    if (url.includes("root:/Pictures:/children")) {
      return { json: { value: [
        photo("p1", "a.jpg", { photo: { takenDateTime: "2023-07-04T15:30:00Z" }, location: { latitude: 47.6, longitude: -122.3 } }),
        item("n1", "notes.txt", { file: {} }),
        folder("f1", "2024"),
      ], "@odata.nextLink": "https://graph.microsoft.com/v1.0/next" } };
    }
    if (url.endsWith("/next")) return { json: { value: [photo("p2", "b.HEIC", { createdDateTime: "2024-01-01T00:00:00Z" })] } };
    if (url.includes("/drives/d1/items/f1/children")) return { json: { value: [photo("p3", "c.png"), photo("v1", "clip.mp4")] } };
    return { status: 404 };
  });
  const graph = new Graph({ getToken: token, fetch, sleep: noSleep });

  const result = await graph.listPhotos(["Pictures"]);

  assert.deepStrictEqual(result.photos.map((p) => p.f + "/" + p.n), ["/Pictures/a.jpg", "/Pictures/b.HEIC", "/Pictures/2024/c.png"]);
  const a = result.photos[0];
  assert.deepStrictEqual([a.d, a.i, a.t, a.la, a.lo], ["d1", "p1", "2023-07-04T15:30:00Z", 47.6, -122.3]);
  assert.strictEqual(result.photos[1].t, "2024-01-01T00:00:00Z");
  assert.strictEqual(a.c, undefined);              // a real date taken
  assert.strictEqual(result.photos[1].c, 1);       // only when it was added, so not used for "on this day"
  assert.ok(fetch.calls.every((c) => c.options.headers.Authorization === "Bearer tok"));
});

test("a missing top folder is reported and the others are still listed", async () => {
  const fetch = fakeFetch((url) => url.includes("root:/Gone:") ? { status: 404 } : { json: { value: [photo("p1", "a.jpg")] } });
  const result = await new Graph({ getToken: token, fetch }).listPhotos(["/Gone", "/Pictures"]);
  assert.deepStrictEqual(result.missingFolders, ["/Gone"]);
  assert.strictEqual(result.photos.length, 1);
});

test("throttling is retried after Retry-After", async () => {
  let calls = 0;
  const waits = [];
  const fetch = fakeFetch(() => (++calls === 1 ? { status: 429, headers: { "Retry-After": "7" } } : { json: { value: [photo("p1", "a.jpg")] } }));
  const graph = new Graph({ getToken: token, fetch, sleep: async (ms) => waits.push(ms) });
  const result = await graph.listPhotos(["/Pictures"]);
  assert.strictEqual(result.photos.length, 1);
  assert.deepStrictEqual(waits, [7000]);
});

test("401 means sign in again", async () => {
  const fetch = fakeFetch(() => ({ status: 401 }));
  await assert.rejects(new Graph({ getToken: token, fetch }).listPhotos(["/P"]), (e) => e.signInRequired === true);
});

test("folder browser lists only folders, sorted", async () => {
  const fetch = fakeFetch(() => ({ json: { value: [folder("f2", "Vacation"), photo("p", "a.jpg"), folder("f1", "2024", 0)] } }));
  const folders = await new Graph({ getToken: token, fetch }).listFolders("/Pictures");
  assert.deepStrictEqual(folders, [
    { name: "2024", path: "/Pictures/2024", hasChildren: false },
    { name: "Vacation", path: "/Pictures/Vacation", hasChildren: true },
  ]);
});

test("photos are fetched sized for the screen, falling back to the original", async () => {
  const fetch = fakeFetch((url) => (url.includes("/thumbnails/0/c1920x1080/content") ? { status: 404 } : { body: "original" }));
  const blob = await new Graph({ getToken: token, fetch }).fetchPhoto({ d: "d1", i: "p1", n: "a.jpg" }, 1920, 1080);
  assert.strictEqual(await blob.text(), "original");
  assert.deepStrictEqual(fetch.calls.map((c) => c.url.split("/items/p1")[1]), ["/thumbnails/0/c1920x1080/content", "/content"]);
});

test("HEIC has no fallback: the TV can't show the original", async () => {
  const fetch = fakeFetch(() => ({ status: 404 }));
  await assert.rejects(new Graph({ getToken: token, fetch }).fetchPhoto({ d: "d1", i: "p1", n: "a.HEIC" }, 1920, 1080));
  assert.strictEqual(fetch.calls.length, 1);
});
