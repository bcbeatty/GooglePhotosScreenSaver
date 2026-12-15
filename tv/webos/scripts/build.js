#!/usr/bin/env node
/*
 * Assembles the app into build/app (adding the shared offline place list from the Windows project), then, with
 * --package, makes the installable .ipk in dist/ using LG's ares-package.
 *
 *   npm run build      # build/app only
 *   npm run package    # build/app and dist/<id>_<version>_all.ipk
 */
"use strict";
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");

const root = path.resolve(__dirname, "..");
const out = path.join(root, "build", "app");
const places = path.resolve(root, "../../src/PhotoWallpaper.Core/Geo/places.tsv.gz");

fs.rmSync(path.join(root, "build"), { recursive: true, force: true });
fs.mkdirSync(out, { recursive: true });
for (const item of ["appinfo.json", "index.html", "css", "js", "images"]) {
  fs.cpSync(path.join(root, item), path.join(out, item), { recursive: true });
}
fs.mkdirSync(path.join(out, "data"), { recursive: true });
fs.copyFileSync(places, path.join(out, "data", "places.tsv.gz"));

const info = JSON.parse(fs.readFileSync(path.join(root, "appinfo.json"), "utf8"));

// The version and build time for Settings > About.
const build = { version: info.version, built: new Date().toISOString() };
fs.writeFileSync(path.join(out, "js", "build-info.js"),
  "/* Written by scripts/build.js. */\nwindow.PHOTO_TV_BUILD = " + JSON.stringify(build, null, 2) + ";\n");

const config = fs.readFileSync(path.join(root, "js", "config.js"), "utf8");
if (/clientId:\s*""/.test(config)) {
  console.log("Note: js/config.js has no client ID; it can be entered on the TV in Settings.");
}
console.log(`Built ${info.title} ${info.version} in ${path.relative(process.cwd(), out)}`);

if (process.argv.includes("--package")) {
  const dist = path.join(root, "dist");
  fs.mkdirSync(dist, { recursive: true });
  const ares = path.join(root, "node_modules", ".bin", process.platform === "win32" ? "ares-package.cmd" : "ares-package");
  execFileSync(ares, ["--no-minify", "-o", dist, out], { stdio: "inherit", shell: process.platform === "win32" });
}
