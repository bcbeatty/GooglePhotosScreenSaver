/*
 * Photo Slideshow for webOS TVs: a full-screen slideshow of OneDrive photos with the date (bottom left) and
 * place (bottom right), controlled with the remote. Photos are fetched one at a time, just before they're shown
 * (plus the next one, so it can fade in without a wait).
 */
(function () {
  "use strict";

  var T = window.PhotoTv;
  var APP_ID = "io.github.bcbeatty.photoslideshow";
  var CONFIG = window.PHOTO_TV_CONFIG || {};

  var KEY = {
    LEFT: 37, UP: 38, RIGHT: 39, DOWN: 40, ENTER: 13,
    BACK: 461, ESCAPE: 27, BACKSPACE: 8,
    PLAY: 415, PAUSE: 19, PLAY_PAUSE: 10252, STOP: 413, FAST_FORWARD: 417, REWIND: 412,
  };
  var INTERVALS = [5, 8, 10, 15, 20, 30, 45, 60, 120, 300, 600];
  var LIST_MAX_AGE_MS = 6 * 60 * 60 * 1000;   // list OneDrive again every 6 hours

  var store = new T.Storage();
  var settings = loadSettings();
  var auth = null;
  var graph = null;
  var geocoder = null;
  var rotation = new T.Rotation();
  var photos = [];                 // records from Graph.listPhotos
  var photoByKey = {};
  var screen = null;

  // ------------------------------------------------------------------ settings

  function loadSettings() {
    var saved = store.get("settings", {}) || {};
    return {
      clientId: saved.clientId != null ? saved.clientId : (CONFIG.clientId || ""),
      tenant: saved.tenant || CONFIG.tenant || "common",
      folders: Array.isArray(saved.folders) ? saved.folders : [],
      seconds: INTERVALS.indexOf(saved.seconds) >= 0 ? saved.seconds : 15,
      fill: saved.fill === true,
      shuffle: saved.shuffle !== false,
      showDate: saved.showDate !== false,
      showPlace: saved.showPlace !== false,
      onThisDay: T.OnThisDay.normalize(saved.onThisDay),
    };
  }

  function saveSettings() {
    store.set("settings", settings);
  }

  function connect() {
    auth = new T.Auth.DeviceCodeAuth({ clientId: settings.clientId, tenant: settings.tenant, storage: store });
    graph = new T.Graph.Graph({ getToken: function () { return auth.getAccessToken(); } });
  }

  function keyOf(photo) {
    return photo.d + "/" + photo.i;
  }

  function usePhotos(list) {
    photos = T.Duplicates.remove(list);   // copies kept in two folders are shown once
    photoByKey = {};
    list.forEach(function (p) { photoByKey[keyOf(p)] = p; });
    rotation.setItems(list.map(keyOf), settings.shuffle);
    refreshOnThisDay(true);
  }

  var onThisDayFor = null;   // the day the "on this day" photos were last found for

  /** Finds the photos taken around today's date again when the day changed (or always, with force). */
  function refreshOnThisDay(force) {
    var today = new Date();
    var day = today.toDateString();
    if (!force && day === onThisDayFor) return;
    onThisDayFor = day;
    rotation.setFeatured(T.OnThisDay.find(photos, keyOf, today, settings.onThisDay), settings.onThisDay.percent);
  }

  function sameFolders(a, b) {
    var norm = function (list) { return (list || []).map(T.Graph.Graph.normalizePath).sort().join("\n"); };
    return norm(a) === norm(b);
  }

  /** The saved photo list, if it was made for the current folders. */
  function savedList() {
    var saved = store.get("photoList", null);
    return saved && sameFolders(saved.folders, settings.folders) ? saved : null;
  }

  /** Lists the OneDrive folders (names, dates and GPS only) and saves the list. */
  function refreshList(onProgress) {
    return graph.listPhotos(settings.folders, onProgress).then(function (result) {
      var saved = { folders: settings.folders.slice(), updated: Date.now(), photos: result.photos };
      if (!store.set("photoList", saved)) {
        // Very large libraries may not fit in the TV's storage; the list then just isn't kept between runs.
        store.remove("photoList");
      }
      usePhotos(result.photos);
      return result;
    });
  }

  // ------------------------------------------------------------------ screens

  function show(name) {
    ["slideshow", "settings", "signin", "browser", "clientIdEditor"].forEach(function (id) {
      document.getElementById(id).classList.toggle("active", id === name);
    });
    screen = name;
  }

  var toastTimer = null;
  function toast(text, ms) {
    var el = document.getElementById("toast");
    el.textContent = text;
    el.classList.add("visible");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { el.classList.remove("visible"); }, ms || 4000);
  }

  function describe(error) {
    if (!error) return "Something went wrong.";
    if (error.name === "SignInRequiredError" || error.signInRequired) return "Sign in to OneDrive again in Settings.";
    if (error.name === "TypeError") return "OneDrive couldn't be reached. Check the TV's internet connection.";
    return error.message || String(error);
  }

  // A focusable list of rows, driven by the remote's arrows and OK.
  // Long lists scroll by whole rows: only the rows that fit are drawn, keeping the focused one in view.
  var ROW_PITCH = 64;   // .row height + margins, in CSS pixels (see app.css)

  function Menu(element, rows, focusIndex, firstVisible) {
    this.element = element;
    this.rows = rows;
    this.focus = Math.min(Math.max(focusIndex || 0, 0), Math.max(rows.length - 1, 0));
    while (this.rows[this.focus] && this.rows[this.focus].section) this.focus++;
    this.first = firstVisible || 0;
    this.render();
  }

  Menu.prototype.render = function () {
    var self = this;
    var fits = Math.max(3, Math.floor((self.element.clientHeight || 10 * ROW_PITCH) / ROW_PITCH));
    if (self.focus < self.first) self.first = self.focus;
    if (self.focus >= self.first + fits) self.first = self.focus - fits + 1;
    // Show a section heading together with the row under it when scrolling up to it.
    if (self.first > 0 && self.first === self.focus && self.rows[self.first - 1] && self.rows[self.first - 1].section) self.first--;
    self.first = Math.max(0, Math.min(self.first, Math.max(0, self.rows.length - fits)));
    var last = Math.min(self.rows.length, self.first + fits);

    self.element.innerHTML = "";
    self.element.classList.toggle("more-above", self.first > 0);
    self.element.classList.toggle("more-below", last < self.rows.length);
    self.rows.slice(self.first, last).forEach(function (row, offset) {
      var i = self.first + offset;
      var el = document.createElement("div");
      el.className = "row" + (row.section ? " section" : "") + (row.primary ? " primary" : "") + (i === self.focus ? " focused" : "");
      var label = document.createElement("span");
      label.className = "label";
      label.textContent = row.label;
      el.appendChild(label);
      if (row.value != null) {
        var value = document.createElement("span");
        value.className = "value";
        value.textContent = row.value;
        el.appendChild(value);
      }
      el.addEventListener("click", function () { self.focus = i; self.render(); if (row.enter) row.enter(); });
      self.element.appendChild(el);
    });
  };

  Menu.prototype.key = function (code) {
    var row = this.rows[this.focus];
    if (code === KEY.UP || code === KEY.DOWN) {
      var step = code === KEY.UP ? -1 : 1;
      var i = this.focus;
      do {
        i += step;
      } while (this.rows[i] && this.rows[i].section);
      if (this.rows[i]) this.focus = i;
      this.render();
      return true;
    }

    if (!row) return false;
    if (code === KEY.ENTER && row.enter) { row.enter(); return true; }
    if (code === KEY.LEFT && row.change) { row.change(-1); return true; }
    if (code === KEY.RIGHT && row.change) { row.change(1); return true; }
    return false;
  };

  // ------------------------------------------------------------------ settings screen

  var settingsMenu = null;
  var accountName = null;

  function openSettings(message, focusLabel) {
    stopSlideshow();
    show("settings");
    document.getElementById("settingsMessage").textContent = message || "";
    renderSettings(focusLabel);
    if (auth && auth.isSignedIn() && accountName == null) {
      graph.ownerName().then(function (name) {
        accountName = name;
        if (screen === "settings") renderSettings();
      }, function () { /* shown as "Signed in" */ });
    }
  }

  function renderSettings(focusLabel) {
    var signedIn = !!(auth && auth.isSignedIn());
    var rows = [];

    rows.push({ section: true, label: "OneDrive" });
    rows.push({
      label: "Client ID",
      value: settings.clientId ? settings.clientId : "Not set",
      enter: openClientIdEditor,
    });
    rows.push(signedIn
      ? { label: "Sign out", value: accountName ? "Signed in as " + accountName : "Signed in", enter: signOut }
      : { label: "Sign in to OneDrive", value: settings.clientId ? "" : "Set the client ID first", enter: startSignIn });
    rows.push({ label: "Add a OneDrive folder…", enter: function () { openBrowser("/"); } });
    settings.folders.forEach(function (folder) {
      rows.push({ label: folder, value: "OK to remove", enter: function () { removeFolder(folder); } });
    });

    rows.push({ section: true, label: "Slideshow" });
    rows.push({
      label: "Change every",
      value: "‹ " + describeSeconds(settings.seconds) + " ›",
      change: function (step) {
        var i = INTERVALS.indexOf(settings.seconds) + step;
        settings.seconds = INTERVALS[Math.min(Math.max(i, 0), INTERVALS.length - 1)];
        changed();
      },
    });
    rows.push(toggleRow("Photo size", settings.fill ? "Fill the screen" : "Whole photo", function () { settings.fill = !settings.fill; }));
    rows.push(toggleRow("Order", settings.shuffle ? "Shuffle" : "In order", function () { settings.shuffle = !settings.shuffle; }));
    rows.push(toggleRow("Show the date taken", settings.showDate ? "On" : "Off", function () { settings.showDate = !settings.showDate; }));
    rows.push(toggleRow("Show the place", settings.showPlace ? "On" : "Off", function () { settings.showPlace = !settings.showPlace; }));

    // Photos taken around today's date, in any year, shown more often.
    var otd = settings.onThisDay;
    rows.push({ section: true, label: "On this day" });
    rows.push(toggleRow("Photos taken around today",
      otd.enabled ? "On (" + T.OnThisDay.describe(new Date(), otd) + ")" : "Off",
      function () { otd.enabled = !otd.enabled; }));
    if (otd.enabled) {
      rows.push(stepRow("From", otd.before + (otd.before === 1 ? " day" : " days") + " before today", function (step) {
        otd.before = Math.min(Math.max(otd.before + step, 0), T.OnThisDay.MAX_DAYS);
      }));
      rows.push(stepRow("To", otd.after + (otd.after === 1 ? " day" : " days") + " after today", function (step) {
        otd.after = Math.min(Math.max(otd.after + step, 0), T.OnThisDay.MAX_DAYS);
      }));
      rows.push(stepRow("Show them", otd.percent + "% of the time", function (step) {
        otd.percent = Math.min(Math.max(otd.percent + step * 10, 0), 100);
      }));
    }

    rows.push({ section: true, label: "" });
    rows.push({ label: "Update the photo list", value: photos.length ? photos.length + " photos" : "", enter: updateList });
    rows.push({ label: "Start the slideshow", primary: true, enter: function () { startSlideshow(); } });

    var build = window.PHOTO_TV_BUILD || {};
    rows.push({ section: true, label: "About" });
    rows.push({ label: "Version", value: build.version || "not a packaged build" });
    rows.push({ label: "Built", value: describeBuilt(build.built) });

    var focus = settingsMenu ? settingsMenu.focus : 0;
    if (focusLabel) {
      var found = rows.findIndex(function (r) { return r.label === focusLabel; });
      if (found >= 0) focus = found;
    }
    settingsMenu = new Menu(document.getElementById("settingsMenu"), rows, focus, settingsMenu ? settingsMenu.first : 0);

    function toggleRow(label, value, flip) {
      var act = function () { flip(); changed(); };
      return { label: label, value: "‹ " + value + " ›", enter: act, change: act };
    }

    /** A value changed with Left/Right (step -1 or +1). */
    function stepRow(label, value, apply) {
      return { label: label, value: "‹ " + value + " ›", change: function (step) { apply(step); changed(); } };
    }
  }

  function changed() {
    saveSettings();
    rotation.setItems(photos.map(keyOf), settings.shuffle);
    refreshOnThisDay(true);
    renderSettings();
  }

  /** "December 15, 2026, 1:05 PM" in the TV's time, from the build time scripts/build.js wrote. */
  function describeBuilt(iso) {
    var d = iso ? new Date(iso) : null;
    if (!d || isNaN(d.getTime())) return "unknown";
    var months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October",
      "November", "December"];
    var h = d.getHours() % 12 || 12;
    var m = d.getMinutes() < 10 ? "0" + d.getMinutes() : String(d.getMinutes());
    return months[d.getMonth()] + " " + d.getDate() + ", " + d.getFullYear() + ", " + h + ":" + m +
      (d.getHours() < 12 ? " AM" : " PM");
  }

  function describeSeconds(s) {
    if (s < 60) return s + " seconds";
    return s / 60 + (s === 60 ? " minute" : " minutes");
  }

  function removeFolder(folder) {
    settings.folders = settings.folders.filter(function (f) { return f !== folder; });
    saveSettings();
    usePhotos([]);
    store.remove("photoList");
    renderSettings();
    toast("Removed " + folder + ". Update the photo list to apply.");
  }

  function updateList() {
    if (!auth || !auth.isSignedIn()) return toast("Sign in to OneDrive first.");
    if (settings.folders.length === 0) return toast("Add a OneDrive folder first.");
    toast("Finding your photos…", 60000);
    refreshList(function (count) { toast("Finding your photos… " + count, 60000); }).then(function (result) {
      var text = "Found " + result.photos.length + " photos.";
      if (result.missingFolders.length) text += " Not found: " + result.missingFolders.join(", ");
      toast(text);
      if (screen === "settings") renderSettings();
    }, function (error) {
      toast(describe(error), 8000);
    });
  }

  // ------------------------------------------------------------------ client ID

  function openClientIdEditor() {
    show("clientIdEditor");
    var input = document.getElementById("clientIdInput");
    input.value = settings.clientId || "";
    setTimeout(function () { input.focus(); }, 50);   // the TV's on-screen keyboard opens for a focused field
  }

  function saveClientId() {
    var value = document.getElementById("clientIdInput").value.trim();
    document.getElementById("clientIdInput").blur();
    if (value !== settings.clientId) {
      settings.clientId = value;
      saveSettings();
      accountName = null;
      connect();
    }
    openSettings(value ? "" : "A client ID is needed to sign in.", "Client ID");
  }

  // ------------------------------------------------------------------ sign-in

  var pendingSignIn = null;

  function startSignIn() {
    if (!settings.clientId) return openClientIdEditor();
    connect();
    show("signin");
    document.getElementById("signinCode").textContent = " ";
    document.getElementById("signinStatus").textContent = "Getting a code…";

    auth.signIn().then(function (started) {
      pendingSignIn = started;
      document.getElementById("signinUrl").textContent = started.verificationUri.replace(/^https?:\/\//, "");
      document.getElementById("signinCode").textContent = started.userCode;
      document.getElementById("signinStatus").textContent = "Waiting for you to sign in…";
      return started.finished;
    }).then(function () {
      pendingSignIn = null;
      accountName = null;
      openSettings("Signed in. Add a OneDrive folder, then start the slideshow.",
        settings.folders.length ? "Start the slideshow" : "Add a OneDrive folder…");
    }, function (error) {
      if (screen !== "signin") return;   // cancelled with Back
      pendingSignIn = null;
      openSettings("Sign-in didn't complete: " + describe(error));
    });
  }

  function cancelSignIn() {
    if (pendingSignIn) pendingSignIn.cancel();
    pendingSignIn = null;
    openSettings();
  }

  function signOut() {
    auth.signOut();
    accountName = null;
    usePhotos([]);
    store.remove("photoList");
    openSettings("Signed out.", "Sign in to OneDrive");
  }

  // ------------------------------------------------------------------ folder browser

  var browserMenu = null;
  var browserPath = "/";

  function openBrowser(path) {
    if (!auth || !auth.isSignedIn()) return toast("Sign in to OneDrive first.");
    browserPath = T.Graph.Graph.normalizePath(path);
    show("browser");
    document.getElementById("browserPath").textContent = (browserPath === "/" ? "OneDrive" : browserPath) + "  —  loading…";
    browserMenu = new Menu(document.getElementById("browserMenu"), [], 0);

    graph.listFolders(browserPath).then(function (folders) {
      if (screen !== "browser") return;
      document.getElementById("browserPath").textContent = browserPath === "/" ? "OneDrive" : browserPath;
      var rows = [];
      if (browserPath !== "/") {
        rows.push({ label: "✓  Use this folder", primary: true, enter: function () { addFolder(browserPath); } });
      }
      folders.forEach(function (f) {
        rows.push({ label: "📁  " + f.name, value: f.hasChildren ? "›" : "", enter: function () { openBrowser(f.path); } });
      });
      if (rows.length === 0) rows.push({ label: "No folders here", value: "BACK to go up" });
      browserMenu = new Menu(document.getElementById("browserMenu"), rows, 0);
    }, function (error) {
      document.getElementById("browserPath").textContent = describe(error);
    });
  }

  function browserBack() {
    if (browserPath === "/") return openSettings();
    var parent = browserPath.slice(0, browserPath.lastIndexOf("/")) || "/";
    openBrowser(parent);
  }

  function addFolder(path) {
    if (settings.folders.indexOf(path) < 0) settings.folders.push(path);
    saveSettings();
    openSettings("Added " + path + ". Finding the photos…", "Start the slideshow");
    updateList();
  }

  // ------------------------------------------------------------------ slideshow

  var layers = null;
  var front = 0;
  var timer = null;
  var paused = false;
  var running = false;
  var showToken = 0;
  var urls = {};          // photo key -> object URL (the current photo and the next one only)
  var releaseScreenSaver = null;

  function screenSize() {
    var ratio = window.devicePixelRatio || 1;
    return {
      width: Math.max(640, Math.round(window.innerWidth * ratio)),
      height: Math.max(360, Math.round(window.innerHeight * ratio)),
    };
  }

  function startSlideshow() {
    if (!settings.clientId || !auth || !auth.isSignedIn()) return openSettings("Sign in to OneDrive first.", "Sign in to OneDrive");
    if (settings.folders.length === 0) return openSettings("Add a OneDrive folder first.", "Add a OneDrive folder…");

    show("slideshow");
    document.getElementById("slideshow").classList.toggle("fill", settings.fill);
    running = true;
    paused = false;
    if (!releaseScreenSaver) {
      releaseScreenSaver = T.TvPower.holdScreenSaver(APP_ID, function () { return running && !paused; });
    }

    // The place list loads in the background; captions get the place once it's ready.
    if (settings.showPlace && !geocoder) {
      T.Geo.Geocoder.load("data/places.tsv.gz").then(function (g) { geocoder = g; }, function () { /* dates still show */ });
    }

    var saved = savedList();
    if (saved && saved.photos.length) {
      usePhotos(saved.photos);
      next();
      if (Date.now() - saved.updated > LIST_MAX_AGE_MS) refreshList().catch(function () { /* keep the saved list */ });
      return;
    }

    toast("Finding your photos…", 60000);
    refreshList(function (count) { toast("Finding your photos… " + count, 60000); }).then(function (result) {
      if (!running) return;
      if (result.photos.length === 0) return openSettings("No photos were found in those OneDrive folders.");
      toast("Found " + result.photos.length + " photos.", 2500);
      next();
    }, function (error) {
      openSettings(describe(error));
    });
  }

  function stopSlideshow() {
    running = false;
    clearTimeout(timer);
    showToken++;
    if (releaseScreenSaver) {
      releaseScreenSaver();
      releaseScreenSaver = null;
    }
  }

  function schedule() {
    clearTimeout(timer);
    if (running && !paused) timer = setTimeout(next, settings.seconds * 1000);
  }

  function next() {
    refreshOnThisDay(false);
    show_(rotation.next());
  }

  function previous() {
    show_(rotation.previous());
  }

  /** An object URL for a photo, downloading it (sized for the screen) only if it isn't already here. */
  function urlFor(key) {
    if (urls[key]) return urls[key];
    var size = screenSize();
    urls[key] = graph.fetchPhoto(photoByKey[key], size.width, size.height).then(function (blob) {
      return URL.createObjectURL(blob);
    });
    urls[key].catch(function () { delete urls[key]; });
    return urls[key];
  }

  /** Frees downloaded photos other than the ones still needed. */
  function release(keep) {
    Object.keys(urls).forEach(function (key) {
      if (keep.indexOf(key) >= 0) return;
      var pending = urls[key];
      delete urls[key];
      pending.then(function (url) { URL.revokeObjectURL(url); }, function () { /* never loaded */ });
    });
  }

  function show_(key, attempt) {
    attempt = attempt || 0;
    clearTimeout(timer);
    if (!key || !photoByKey[key]) return;
    var token = ++showToken;

    urlFor(key).then(function (url) {
      if (token !== showToken) return;
      var layer = layers[1 - front];
      layer.onload = function () {
        if (token !== showToken) return;
        layers[front].classList.remove("shown");
        layer.classList.add("shown");
        front = 1 - front;
        setCaption(photoByKey[key]);

        // Fetch just the next photo, so it can fade in without a wait; drop everything older.
        var upcoming = rotation.peek();
        release([key, upcoming]);
        if (upcoming && photoByKey[upcoming]) urlFor(upcoming).catch(function () { /* tried again when due */ });
        schedule();
      };
      layer.onerror = function () { skip(); };
      layer.src = url;
    }, function (error) {
      if (token !== showToken) return;
      if (error && (error.name === "SignInRequiredError" || error.signInRequired)) {
        return openSettings(describe(error), "Sign in to OneDrive");
      }
      skip();
    });

    function skip() {
      if (token !== showToken) return;
      // A photo that can't be fetched or decoded: try the next one, but don't spin if the network is down.
      if (attempt < 3) return show_(rotation.next(), attempt + 1);
      toast("Photos can't be loaded right now. Trying again soon.", 6000);
      schedule();
    }
  }

  function setCaption(photo) {
    var caption = T.Captions.captionFor(photo, geocoder, {
      showDate: settings.showDate,
      showPlace: settings.showPlace,
      locale: navigator.language || "en-US",
    });
    document.getElementById("captionDate").textContent = caption.date || "";
    document.getElementById("captionPlace").textContent = caption.place || "";
  }

  var badgeTimer = null;
  function badge(text, ms) {
    var el = document.getElementById("badge");
    el.textContent = text;
    el.classList.add("visible");
    clearTimeout(badgeTimer);
    if (ms) badgeTimer = setTimeout(function () { el.classList.remove("visible"); }, ms);
  }

  function togglePause() {
    paused = !paused;
    if (paused) {
      clearTimeout(timer);
      badge("Paused");
    } else {
      badge("Playing", 1500);
      schedule();
    }
  }

  // ------------------------------------------------------------------ keys

  function exitApp() {
    stopSlideshow();
    try {
      if (window.PalmSystem && window.PalmSystem.platformBack) return window.PalmSystem.platformBack();
    } catch (e) {
      /* fall through */
    }
    window.close();
  }

  document.addEventListener("keydown", function (event) {
    var code = event.keyCode;
    var back = code === KEY.BACK || code === KEY.ESCAPE || (code === KEY.BACKSPACE && screen !== "clientIdEditor");
    var handled = true;

    switch (screen) {
      case "slideshow":
        if (back || code === KEY.STOP) openSettings();
        else if (code === KEY.RIGHT || code === KEY.FAST_FORWARD) next();
        else if (code === KEY.LEFT || code === KEY.REWIND) previous();
        else if (code === KEY.ENTER || code === KEY.PLAY_PAUSE || code === KEY.PAUSE || code === KEY.PLAY) togglePause();
        else if (code === KEY.UP || code === KEY.DOWN) {
          var current = photoByKey[rotation.current];
          if (current) badge(current.f + "/" + current.n, 4000);
        } else handled = false;
        break;
      case "settings":
        if (back) exitApp();
        else handled = settingsMenu.key(code);
        break;
      case "signin":
        if (back) cancelSignIn();
        else handled = false;
        break;
      case "browser":
        if (back) browserBack();
        else handled = browserMenu.key(code);
        break;
      case "clientIdEditor":
        if (code === KEY.ENTER) saveClientId();
        else if (code === KEY.BACK || code === KEY.ESCAPE) {
          document.getElementById("clientIdInput").blur();
          openSettings("", "Client ID");
        } else handled = false;
        break;
      default:
        handled = false;
    }

    if (handled) event.preventDefault();
  });

  // Coming back to the app (e.g. after switching inputs) resumes the slideshow; leaving it pauses downloads.
  document.addEventListener("visibilitychange", function () {
    if (screen !== "slideshow") return;
    if (document.hidden) clearTimeout(timer);
    else schedule();
  });

  // ------------------------------------------------------------------ start

  function start() {
    layers = [document.getElementById("layerA"), document.getElementById("layerB")];
    connect();
    var saved = savedList();
    if (saved) usePhotos(saved.photos);

    if (!settings.clientId) return openSettings("Welcome! Enter the client ID of your app registration to begin.", "Client ID");
    if (!auth.isSignedIn()) return openSettings("Sign in to OneDrive to begin.", "Sign in to OneDrive");
    if (settings.folders.length === 0) return openSettings("Add a OneDrive folder to show.", "Add a OneDrive folder…");
    startSlideshow();
  }

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start);
  else start();
})();
