/* Suspicion VI — online music engine page (SoundCloud widget, Spotify embed, Spotify Web Playback SDK).
 * Runs inside a hidden 1x1 WebView2. Message contract (v1):
 *   in : { v:1, type:"cmd", cmd, ...fields }
 *   out: { v:1, type:"ev", ev, gen, ...fields }
 * No top-level navigation, no eval, no remote scripts beyond the three endpoints below.
 */
(function () {
  'use strict';

  var VERSION = 1;
  var LOAD_TIMEOUT_MS = 8000;
  var MAX_OUTBOX = 120;

  var SC_API_URL = 'https://w.soundcloud.com/player/api.js';
  var SP_IFRAME_API_URL = 'https://open.spotify.com/embed/iframe-api/v1';
  var SP_SDK_URL = 'https://sdk.scdn.co/spotify-player.js';

  var LIBRARY_ERROR = "That track can't be played here — it may be private or blocked in your region.";
  var SC_NETWORK_ERROR = "Can't reach SoundCloud — check your connection.";
  var SP_NETWORK_ERROR = "Can't reach Spotify — check your connection.";
  var SDK_UNAVAILABLE_ERROR = "Spotify playback isn't available right now — using preview mode.";
  var AUTH_ERROR = 'Spotify session expired — reconnect.';
  var NOT_PREMIUM_ERROR = 'Full Spotify playback needs Premium — playing preview.';
  var RATE_LIMITED_ERROR = "Spotify is rate-limiting this Client ID — wait a moment or paste your own Client ID.";

  // ------------------------------------------------------------------ outbound bridge

  var postFn = null;
  var outbox = [];
  var ignoredSeen = {};

  function rawPost(obj) {
    if (postFn) {
      try { postFn(obj); } catch (e) { /* test hook threw; drop */ }
      return;
    }
    try {
      if (window.chrome && window.chrome.webview && typeof window.chrome.webview.postMessage === 'function') {
        window.chrome.webview.postMessage(obj);
      }
    } catch (e) { /* host gone during teardown */ }
  }

  function send(gen, ev, fields) {
    var msg = { v: VERSION, type: 'ev', ev: ev, gen: gen };
    if (fields) {
      for (var k in fields) {
        if (Object.prototype.hasOwnProperty.call(fields, k) && fields[k] !== undefined) msg[k] = fields[k];
      }
    }
    outbox.push(msg);
    if (outbox.length > MAX_OUTBOX) outbox.shift();
    rawPost(msg);
  }

  function logIgnored(msg) {
    var key = msg && typeof msg === 'object' ? String(msg.type || '?') + ':' + String(msg.cmd || msg.ev || '?') + ':' + String(msg.v) : typeof msg;
    if (ignoredSeen[key]) return;
    ignoredSeen[key] = true;
    try { console.warn('[suspicion-music] ignored message', key); } catch (e) { /* no console */ }
  }

  // ------------------------------------------------------------------ state

  var state = {
    inited: false,
    flags: { soundcloud: true, spotify: true },
    volume: 0.5,
    accent: '#3FE7FF',
    gen: 0,
    mode: null,            // 'soundcloud' | 'spotify' | null
    activeUrl: '',
    autoplay: false,
    spotifyMode: 'embed',  // 'embed' | 'sdk'
    token: { accessToken: '', expiresAt: 0 },
    tokenPending: [],
    lastTokenRequestAt: 0,
    sc: null,
    sp: null,
    loadTimer: null,
    loadTimerGen: -1
  };

  var lastProgressAt = 0;
  var lastProgressGen = -1;
  var initialReadySent = false;

  // ------------------------------------------------------------------ small helpers

  function clamp01(value) {
    var n = Number(value);
    if (!isFinite(n)) return 0;
    return n < 0 ? 0 : n > 1 ? 1 : n;
  }

  function isCurrent(gen) {
    return state.gen === gen;
  }

  function withTimeout(promise, ms) {
    return new Promise(function (resolve, reject) {
      var done = false;
      var timer = setTimeout(function () {
        if (done) return;
        done = true;
        reject(new Error('timeout'));
      }, ms);
      promise.then(function (value) {
        if (done) return;
        done = true;
        clearTimeout(timer);
        resolve(value);
      }, function (err) {
        if (done) return;
        done = true;
        clearTimeout(timer);
        reject(err);
      });
    });
  }

  function injectScript(src, id) {
    return new Promise(function (resolve, reject) {
      var existing = document.getElementById(id);
      if (existing) {
        if (existing.getAttribute('data-loaded') === '1') { resolve(); return; }
        existing.addEventListener('load', function () { resolve(); }, { once: true });
        existing.addEventListener('error', function () { reject(new Error('script-error')); }, { once: true });
        return;
      }
      var s = document.createElement('script');
      s.id = id;
      s.async = true;
      s.src = src;
      s.addEventListener('load', function () { s.setAttribute('data-loaded', '1'); resolve(); }, { once: true });
      // A failed script must leave the DOM: a dead element with no data-loaded would never fire load/error again and poison retries.
      s.addEventListener('error', function () { s.remove(); reject(new Error('script-error')); }, { once: true });
      (document.head || document.documentElement).appendChild(s);
    });
  }

  function emitProgress(gen, ms, durationMs, paused, force) {
    if (!isCurrent(gen)) return;
    var now = Date.now();
    if (!force) {
      if (gen === lastProgressGen && now - lastProgressAt < 500) return;
    }
    lastProgressAt = now;
    lastProgressGen = gen;
    send(gen, 'progress', {
      ms: Math.max(0, Math.round(Number(ms) || 0)),
      durationMs: Math.max(0, Math.round(Number(durationMs) || 0)),
      paused: !!paused
    });
  }

  // ------------------------------------------------------------------ load timeout

  function clearLoadTimer() {
    if (state.loadTimer !== null) {
      clearTimeout(state.loadTimer);
      state.loadTimer = null;
    }
    state.loadTimerGen = -1;
  }

  function armLoadTimer(gen, mode) {
    clearLoadTimer();
    state.loadTimerGen = gen;
    state.loadTimer = setTimeout(function () {
      state.loadTimer = null;
      if (state.loadTimerGen !== gen || state.gen !== gen) return;
      if (mode === 'soundcloud') failLoad(gen, 'network', SC_NETWORK_ERROR);
      else if (mode === 'spotify-embed') failLoad(gen, 'network', SP_NETWORK_ERROR);
      else failLoad(gen, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
    }, LOAD_TIMEOUT_MS);
  }

  // ------------------------------------------------------------------ teardown

  function teardownActive() {
    clearLoadTimer();
    state.tokenPending = [];

    if (state.sc) {
      var sc = state.sc;
      state.sc = null;
      if (sc.widget) {
        try {
          var E = window.SC && window.SC.Widget && window.SC.Widget.Events;
          if (E && typeof sc.widget.unbind === 'function') {
            ['READY', 'PLAY', 'PAUSE', 'FINISH', 'SEEK', 'PLAY_PROGRESS', 'ERROR'].forEach(function (name) {
              if (E[name]) { try { sc.widget.unbind(E[name]); } catch (e) { /* ignore */ } }
            });
          }
        } catch (e) { /* ignore */ }
      }
      if (sc.iframe) {
        try { sc.iframe.src = 'about:blank'; } catch (e) { /* ignore */ }
        try { if (sc.iframe.parentNode) sc.iframe.parentNode.removeChild(sc.iframe); } catch (e) { /* ignore */ }
      }
      sc.widget = null;
      sc.iframe = null;
    }

    if (state.sp) {
      var sp = state.sp;
      state.sp = null;
      if (sp.controller) {
        try { sp.controller.destroy(); } catch (e) { /* ignore */ }
        sp.controller = null;
      }
      if (sp.div && sp.div.parentNode) {
        try { sp.div.parentNode.removeChild(sp.div); } catch (e) { /* ignore */ }
      }
      if (sp.player) {
        try { sp.player.disconnect(); } catch (e) { /* ignore */ }
        sp.player = null;
      }
    }

    var stage = document.getElementById('stage');
    if (stage) {
      while (stage.firstChild) {
        try { stage.removeChild(stage.firstChild); } catch (e) { break; }
      }
    }

    state.mode = null;
    state.activeUrl = '';
    state.autoplay = false;
  }

  function failLoad(gen, code, message) {
    if (!isCurrent(gen)) return;
    clearLoadTimer();
    teardownActive();
    send(gen, 'error', { code: code, message: message });
  }

  // ------------------------------------------------------------------ SoundCloud ----------------------------------------

  var scApiPromise = null;

  function ensureScApi() {
    if (window.SC && typeof window.SC.Widget === 'function') return Promise.resolve();
    if (scApiPromise) return scApiPromise;
    scApiPromise = withTimeout(injectScript(SC_API_URL, 'sc-api').then(function () {
      if (window.SC && typeof window.SC.Widget === 'function') return true;
      return new Promise(function (resolve, reject) {
        // api.js occasionally finishes defining SC on the next task after load.
        setTimeout(function () {
          if (window.SC && typeof window.SC.Widget === 'function') resolve(true);
          else reject(new Error('sc-api-missing'));
        }, 60);
      });
    }), LOAD_TIMEOUT_MS).catch(function (err) {
      scApiPromise = null;
      throw err;
    });
    return scApiPromise;
  }

  function scArtwork(sound) {
    var art = sound && typeof sound.artwork_url === 'string' ? sound.artwork_url : '';
    if (!art) return undefined;
    return art.replace('-large', '-t500x500');
  }

  function loadSoundCloud(gen, url, autoplay) {
    var sc = {
      gen: gen,
      iframe: null,
      widget: null,
      durationMs: 0,
      title: '',
      author: '',
      loaded: false,
      autoplay: !!autoplay
    };
    state.sc = sc;
    armLoadTimer(gen, 'soundcloud');
    ensureScApi().then(function () {
      if (state.gen !== gen || state.sc !== sc) return;
      var iframe = document.createElement('iframe');
      iframe.id = 'sc-player';
      iframe.setAttribute('allow', 'autoplay; encrypted-media');
      iframe.setAttribute('scrolling', 'no');
      iframe.setAttribute('frameborder', '0');
      iframe.setAttribute('title', 'SoundCloud player');
      iframe.src = url;
      var stage = document.getElementById('stage');
      if (!stage) { failLoad(gen, 'load-failed', LIBRARY_ERROR); return; }
      stage.appendChild(iframe);
      sc.iframe = iframe;
      var widget = window.SC.Widget(iframe);
      sc.widget = widget;
      bindScEvents(gen, sc, widget);
    }).catch(function () {
      if (state.gen !== gen || state.sc !== sc) return;
      failLoad(gen, 'network', SC_NETWORK_ERROR);
    });
  }

  function bindScEvents(gen, sc, widget) {
    var E = window.SC.Widget.Events;
    var live = function () {
      return state.gen === gen && state.sc === sc && state.mode === 'soundcloud';
    };
    var loadedTimer = null;
    var loadedEmitted = false;

    function emitLoaded() {
      if (loadedEmitted || !live()) return;
      loadedEmitted = true;
      if (loadedTimer) { clearTimeout(loadedTimer); loadedTimer = null; }
      send(gen, 'loaded', {
        mode: 'soundcloud',
        title: sc.title || undefined,
        author: sc.author || undefined,
        durationMs: sc.durationMs > 0 ? sc.durationMs : undefined
      });
    }

    function bind(name, fn) {
      if (!E || !E[name]) return;
      widget.bind(E[name], function () {
        if (!live()) return;
        try { fn.apply(null, arguments); } catch (e) { /* listener errors never break the bridge */ }
      });
    }

    bind('READY', function () {
      if (sc.loaded) return;
      sc.loaded = true;
      clearLoadTimer();
      try { widget.setVolume(Math.round(state.volume * 100)); } catch (e) { /* ignore */ }
      try {
        widget.getDuration(function (ms) {
          if (!live()) return;
          if (typeof ms === 'number' && ms > 0) sc.durationMs = ms;
        });
      } catch (e) { /* ignore */ }
      try {
        widget.getCurrentSound(function (sound) {
          if (!live() || !sound) return;
          sc.title = typeof sound.title === 'string' ? sound.title : '';
          sc.author = sound.user && typeof sound.user.username === 'string' ? sound.user.username : '';
          if (typeof sound.duration === 'number' && sound.duration > 0 && !(sc.durationMs > 0)) sc.durationMs = sound.duration;
          send(gen, 'meta', {
            title: sc.title || undefined,
            author: sc.author || undefined,
            artworkUrl: scArtwork(sound)
          });
          emitLoaded();
        });
      } catch (e) { /* ignore */ }
      loadedTimer = setTimeout(emitLoaded, 450);
      if (sc.autoplay) {
        try { widget.play(); } catch (e) { /* ignore */ }
      }
    });

    bind('PLAY', function () {
      send(gen, 'play');
      if (!sc.title) {
        try {
          widget.getCurrentSound(function (sound) {
            if (!live() || !sound) return;
            sc.title = typeof sound.title === 'string' ? sound.title : '';
            sc.author = sound.user && typeof sound.user.username === 'string' ? sound.user.username : '';
            if (typeof sound.duration === 'number' && sound.duration > 0 && !(sc.durationMs > 0)) sc.durationMs = sound.duration;
            send(gen, 'meta', { title: sc.title || undefined, author: sc.author || undefined, artworkUrl: scArtwork(sound) });
          });
        } catch (e) { /* ignore */ }
      }
    });

    bind('PAUSE', function () { send(gen, 'pause'); });
    bind('FINISH', function () { send(gen, 'finish'); });

    bind('PLAY_PROGRESS', function (p) {
      var data = p || {};
      var ms = typeof data.currentPosition === 'number' ? data.currentPosition : 0;
      if (!(sc.durationMs > 0)) {
        try {
          widget.getDuration(function (d) {
            if (!live()) return;
            if (typeof d === 'number' && d > 0) sc.durationMs = d;
          });
        } catch (e) { /* ignore */ }
      }
      emitProgress(gen, ms, sc.durationMs, false);
    });

    bind('ERROR', function () {
      clearLoadTimer();
      send(gen, 'error', {
        code: sc.loaded ? 'playback-failed' : 'load-failed',
        message: LIBRARY_ERROR
      });
    });
  }

  // ------------------------------------------------------------------ Spotify shared ------------------------------------

  function toSpotifyUri(url) {
    if (!url) return '';
    var s = String(url).trim();
    if (/^spotify:(track|album|playlist|episode|show):[A-Za-z0-9]{22}$/.test(s)) return s;
    var m = s.match(/open\.spotify\.com\/(?:embed\/)?(track|album|playlist|episode|show)\/([A-Za-z0-9]{22})/);
    if (m) return 'spotify:' + m[1] + ':' + m[2];
    var m2 = s.match(/\/(track|album|playlist|episode|show)\/([A-Za-z0-9]{22})/);
    if (m2) return 'spotify:' + m2[1] + ':' + m2[2];
    return '';
  }

  function sdkError(gen, sp, code, message) {
    if (state.gen !== gen || state.sp !== sp) return;
    send(gen, 'error', { code: code, message: message });
  }

  // Ask the host for a fresh access token (host replies with cmd spotify-token). Throttled per load generation.
  function requestTokenRefresh() {
    var now = Date.now();
    if (state.lastTokenRequestAt && now - state.lastTokenRequestAt < 10000) return;
    state.lastTokenRequestAt = now;
    send(state.gen, 'token-needed', {});
  }

  // ------------------------------------------------------------------ Spotify embed ------------------------------------

  var spIframeApiPromise = null;
  var spIframeApiWaiters = [];

  window.onSpotifyIframeApiReady = function (api) {
    window.__spIframeApi = api || null;
    var waiters = spIframeApiWaiters;
    spIframeApiWaiters = [];
    for (var i = 0; i < waiters.length; i++) {
      try { waiters[i](api); } catch (e) { /* ignore */ }
    }
  };

  function ensureSpotifyIframeApi() {
    if (window.__spIframeApi && typeof window.__spIframeApi.createController === 'function') {
      return Promise.resolve(window.__spIframeApi);
    }
    if (spIframeApiPromise) return spIframeApiPromise;
    spIframeApiPromise = new Promise(function (resolve, reject) {
      var settled = false;
      var timer = setTimeout(function () {
        if (settled) return;
        settled = true;
        reject(new Error('timeout'));
      }, LOAD_TIMEOUT_MS);
      spIframeApiWaiters.push(function (api) {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        if (api && typeof api.createController === 'function') resolve(api);
        else reject(new Error('iframe-api-missing'));
      });
      injectScript(SP_IFRAME_API_URL, 'sp-iframe-api').catch(function (err) {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        reject(err);
      });
    }).catch(function (err) {
      spIframeApiPromise = null;
      throw err;
    });
    return spIframeApiPromise;
  }

  function loadSpotifyEmbed(gen, url, autoplay) {
    var sp = {
      gen: gen,
      kind: 'embed',
      uri: toSpotifyUri(url),
      autoplay: !!autoplay,
      controller: null,
      div: null,
      durationMs: 0,
      loaded: false,
      lastPaused: null,
      started: false,
      lastUri: ''
    };
    state.sp = sp;
    if (!sp.uri) { failLoad(gen, 'no-embed', "This link can't be embedded on Spotify."); return; }
    armLoadTimer(gen, 'spotify-embed');
    ensureSpotifyIframeApi().then(function (api) {
      if (state.gen !== gen || state.sp !== sp) return;
      var stage = document.getElementById('stage');
      if (!stage) { failLoad(gen, 'load-failed', LIBRARY_ERROR); return; }
      var div = document.createElement('div');
      div.id = 'sp-embed';
      stage.appendChild(div);
      sp.div = div;
      api.createController(div, { uri: sp.uri, width: '100%', height: 152 }, function (controller) {
        if (state.gen !== gen || state.sp !== sp) {
          try { controller.destroy(); } catch (e) { /* ignore */ }
          return;
        }
        sp.controller = controller;
        controller.addListener('ready', function () {
          if (state.gen !== gen || state.sp !== sp) return;
          if (!sp.loaded) {
            sp.loaded = true;
            clearLoadTimer();
            send(gen, 'loaded', { mode: 'spotify' });
          }
          if (sp.autoplay) {
            try { controller.play(); } catch (e) { /* ignore */ }
          }
        });
        controller.addListener('playback_started', function (e) {
          if (state.gen !== gen || state.sp !== sp) return;
          var uri = e && typeof e.playingURI === 'string' ? e.playingURI : (e && e.data && typeof e.data.playingURI === 'string' ? e.data.playingURI : '');
          if (uri && uri !== sp.lastUri) {
            sp.lastUri = uri;
            send(gen, 'meta', { uri: uri });
          }
          if (sp.lastPaused !== false) {
            sp.lastPaused = false;
            sp.started = true;
            send(gen, 'play');
          }
        });
        controller.addListener('playback_update', function (e) {
          if (state.gen !== gen || state.sp !== sp) return;
          var d = (e && e.data) || {};
          var uri = e && typeof e.playingURI === 'string' ? e.playingURI : (typeof d.playingURI === 'string' ? d.playingURI : '');
          if (uri && uri !== sp.lastUri) {
            sp.lastUri = uri;
            send(gen, 'meta', { uri: uri });
          }
          var paused = !!d.isPaused;
          if (!sp.loaded) {
            sp.loaded = true;
            clearLoadTimer();
            send(gen, 'loaded', { mode: 'spotify' });
          }
          if (sp.lastPaused === null) {
            sp.lastPaused = paused;
            if (!paused) { sp.started = true; send(gen, 'play'); }
          } else if (paused !== sp.lastPaused) {
            sp.lastPaused = paused;
            if (!paused) sp.started = true;
            send(gen, paused ? 'pause' : 'play');
          }
          var duration = typeof d.duration === 'number' && d.duration > 0 ? d.duration : sp.durationMs;
          if (duration > 0) sp.durationMs = duration;
          emitProgress(gen, d.position, sp.durationMs || duration || 0, paused);
        });
      });
    }).catch(function () {
      if (state.gen !== gen || state.sp !== sp) return;
      failLoad(gen, 'network', SP_NETWORK_ERROR);
    });
  }

  // ------------------------------------------------------------------ Spotify Web Playback SDK -------------------------

  var sdkLoading = null;
  var sdkWaiters = [];

  window.onSpotifyWebPlaybackSDKReady = function () {
    window.__spSdkReady = true;
    var waiters = sdkWaiters;
    sdkWaiters = [];
    for (var i = 0; i < waiters.length; i++) {
      try { waiters[i](); } catch (e) { /* ignore */ }
    }
  };

  function ensureSpotifySdk() {
    if (window.Spotify && typeof window.Spotify.Player === 'function') return Promise.resolve();
    if (sdkLoading) return sdkLoading;
    sdkLoading = new Promise(function (resolve, reject) {
      var settled = false;
      var timer = setTimeout(function () {
        if (settled) return;
        settled = true;
        reject(new Error('timeout'));
      }, LOAD_TIMEOUT_MS);
      sdkWaiters.push(function () {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        if (window.Spotify && typeof window.Spotify.Player === 'function') resolve();
        else reject(new Error('sdk-missing'));
      });
      injectScript(SP_SDK_URL, 'sp-sdk').catch(function (err) {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        reject(err);
      });
    }).catch(function (err) {
      sdkLoading = null;
      throw err;
    });
    return sdkLoading;
  }

  function loadSpotifySdk(gen, url, autoplay) {
    var sp = {
      gen: gen,
      kind: 'sdk',
      uri: toSpotifyUri(url),
      autoplay: !!autoplay,
      player: null,
      connectCalled: false,
      deviceId: '',
      ready: false,
      loaded: false,
      loadedTrackSent: false,
      started: false,
      startPending: false,
      lastPaused: null,
      lastMetaKey: '',
      durationMs: 0,
      lastPos: 0,
      wasPlaying: false,
      finishedSent: false
    };
    state.sp = sp;
    if (!sp.uri) { failLoad(gen, 'no-embed', "This link can't be embedded on Spotify."); return; }
    armLoadTimer(gen, 'sdk');
    ensureSpotifySdk().then(function () {
      if (state.gen !== gen || state.sp !== sp) return;
      createSdkPlayer(gen, sp);
    }).catch(function () {
      if (state.gen !== gen || state.sp !== sp) return;
      failLoad(gen, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
    });
  }

  function connectSdkPlayer(gen, sp) {
    if (state.gen !== gen || state.sp !== sp || !sp.player) return;
    if (sp.connectCalled) return;
    sp.connectCalled = true;
    try {
      var p = sp.player.connect();
      if (p && typeof p.then === 'function') {
        p.then(function () { /* ready listener does the rest */ }).catch(function () {
          sdkError(gen, sp, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
        });
      }
    } catch (e) {
      sdkError(gen, sp, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
    }
  }

  function createSdkPlayer(gen, sp) {
    if (state.gen !== gen || state.sp !== sp || sp.player) return;
    if (!(window.Spotify && typeof window.Spotify.Player === 'function')) {
      failLoad(gen, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
      return;
    }
    var player = new window.Spotify.Player({
      name: 'Suspicion VI',
      getOAuthToken: function (cb) {
        // Refresh a minute early so the SDK never starts a request on a dying token.
        if (state.token.accessToken && state.token.expiresAt > Date.now() + 60000) {
          try { cb(state.token.accessToken); } catch (e) { /* ignore */ }
        } else {
          state.token.accessToken = '';
          state.tokenPending.push(cb);
          requestTokenRefresh();
        }
      },
      volume: state.volume
    });
    sp.player = player;

    player.addListener('ready', function (data) {
      if (state.gen !== gen || state.sp !== sp || sp.player !== player) return;
      sp.deviceId = data && typeof data.device_id === 'string' ? data.device_id : '';
      sp.ready = true;
      if (!sp.loaded) {
        sp.loaded = true;
        clearLoadTimer();
        send(gen, 'loaded', { mode: 'spotify' });
      }
      try {
        var pv = player.setVolume(state.volume);
        if (pv && typeof pv.catch === 'function') pv.catch(function () { /* ignore */ });
      } catch (e) { /* ignore */ }
      if (sp.autoplay) startSdkPlayback(gen, sp);
    });

    player.addListener('not_ready', function () {
      if (state.gen !== gen || state.sp !== sp) return;
      sp.ready = false;
    });

    player.addListener('player_state_changed', function (s) {
      if (state.gen !== gen || state.sp !== sp || sp.player !== player || !s) return;
      onSdkState(gen, sp, s);
    });

    player.addListener('autoplay_failed', function () {
      sdkError(gen, sp, 'playback-failed', LIBRARY_ERROR);
    });
    player.addListener('initialization_error', function () {
      sdkError(gen, sp, 'sdk-unavailable', SDK_UNAVAILABLE_ERROR);
    });
    player.addListener('authentication_error', function () {
      state.token.accessToken = '';
      requestTokenRefresh();
      sdkError(gen, sp, 'auth', AUTH_ERROR);
    });
    player.addListener('account_error', function () {
      sdkError(gen, sp, 'not-premium', NOT_PREMIUM_ERROR);
    });
    player.addListener('playback_error', function () {
      sdkError(gen, sp, 'playback-failed', LIBRARY_ERROR);
    });

    if (state.token.accessToken) connectSdkPlayer(gen, sp);
  }

  function startSdkPlayback(gen, sp) {
    if (state.gen !== gen || state.sp !== sp) return;
    if (!sp.deviceId || !state.token.accessToken) {
      sp.autoplay = true; // retried once the token/ready arrives
      return;
    }
    if (sp.startPending) return;
    sp.startPending = true;
    var uri = sp.uri;
    var parts = uri.split(':');
    var kind = parts.length === 3 ? parts[1] : 'track';
    var body = kind === 'track' || kind === 'episode'
      ? { uris: [uri] }
      : { context_uri: uri, offset: { position: 0 } };
    var url = 'https://api.spotify.com/v1/me/player/play?device_id=' + encodeURIComponent(sp.deviceId);
    fetch(url, {
      method: 'PUT',
      headers: {
        'Authorization': 'Bearer ' + state.token.accessToken,
        'Content-Type': 'application/json'
      },
      body: JSON.stringify(body)
    }).then(function (res) {
      sp.startPending = false;
      if (state.gen !== gen || state.sp !== sp) return;
      if (res.status === 204 || res.status === 200 || res.status === 202) {
        sp.started = true;
        sp.autoplay = true;
        return;
      }
      if (res.status === 403) { sdkError(gen, sp, 'not-premium', NOT_PREMIUM_ERROR); return; }
      if (res.status === 401) { sdkError(gen, sp, 'auth', AUTH_ERROR); return; }
      if (res.status === 404) { sdkError(gen, sp, 'playback-failed', LIBRARY_ERROR); return; }
      if (res.status === 429) { sdkError(gen, sp, 'limited', RATE_LIMITED_ERROR); return; }
      sdkError(gen, sp, 'network', SP_NETWORK_ERROR);
    }).catch(function () {
      sp.startPending = false;
      sdkError(gen, sp, 'network', SP_NETWORK_ERROR);
    });
  }

  function onSdkState(gen, sp, s) {
    var paused = !!s.paused;
    var track = s.track_window && s.track_window.current_track;

    if (track) {
      var artists = Array.isArray(track.artists)
        ? track.artists.map(function (a) { return a && a.name ? a.name : ''; }).filter(Boolean).join(', ')
        : '';
      var art = track.album && Array.isArray(track.album.images) && track.album.images.length
        ? track.album.images[0].url
        : '';
      var duration = typeof s.duration === 'number' && s.duration > 0 ? s.duration : sp.durationMs;
      if (!sp.loadedTrackSent) {
        sp.loadedTrackSent = true;
        sp.loaded = true;
        clearLoadTimer();
        send(gen, 'loaded', {
          mode: 'spotify',
          title: track.name || undefined,
          author: artists || undefined,
          durationMs: duration > 0 ? duration : undefined
        });
      }
      var metaKey = String(track.uri || track.id || '') + '|' + String(track.name || '');
      if (metaKey !== sp.lastMetaKey) {
        sp.lastMetaKey = metaKey;
        send(gen, 'meta', {
          title: track.name || undefined,
          author: artists || undefined,
          artworkUrl: art || undefined
        });
      }
    }

    if (typeof s.duration === 'number' && s.duration > 0) sp.durationMs = s.duration;
    var pos = typeof s.position === 'number' && s.position >= 0 ? s.position : 0;

    // End of track: was playing, now paused at 0 after real progress with no active track position.
    if (paused && pos === 0 && sp.lastPos > 1000 && sp.wasPlaying && !sp.finishedSent) {
      sp.finishedSent = true;
      sp.wasPlaying = false;
      sp.lastPaused = true;
      sp.lastPos = 0;
      emitProgress(gen, 0, sp.durationMs, true, true);
      send(gen, 'finish');
      return;
    }

    if (!paused) {
      sp.finishedSent = false;
      sp.wasPlaying = true;
      sp.started = true;
    } else {
      sp.wasPlaying = false;
    }

    if (sp.lastPaused !== paused) {
      sp.lastPaused = paused;
      send(gen, paused ? 'pause' : 'play');
    }

    if (pos > 0) sp.lastPos = pos;
    emitProgress(gen, pos, sp.durationMs, paused);
  }

  // ------------------------------------------------------------------ commands ------------------------------------------

  function applyVolume() {
    var v = state.volume;
    if (state.sc && state.sc.widget && state.sc.loaded) {
      try { state.sc.widget.setVolume(Math.round(v * 100)); } catch (e) { /* ignore */ }
    }
    if (state.sp && state.sp.kind === 'sdk' && state.sp.player) {
      try {
        var p = state.sp.player.setVolume(v);
        if (p && typeof p.catch === 'function') p.catch(function () { /* ignore */ });
      } catch (e) { /* ignore */ }
    }
  }

  function cmdPlay() {
    if (state.mode === 'soundcloud' && state.sc && state.sc.widget) {
      try { state.sc.widget.play(); } catch (e) { /* ignore */ }
    } else if (state.mode === 'spotify' && state.sp) {
      var sp = state.sp;
      if (sp.kind === 'embed' && sp.controller) {
        try { sp.controller.play(); } catch (e) { /* ignore */ }
      } else if (sp.kind === 'sdk' && sp.player) {
        if (!sp.started) startSdkPlayback(state.gen, sp);
        else { try { var p = sp.player.resume(); if (p && p.catch) p.catch(function () {}); } catch (e) { /* ignore */ } }
      }
    }
  }

  function cmdPause() {
    if (state.mode === 'soundcloud' && state.sc && state.sc.widget) {
      try { state.sc.widget.pause(); } catch (e) { /* ignore */ }
    } else if (state.mode === 'spotify' && state.sp) {
      var sp = state.sp;
      if (sp.kind === 'embed' && sp.controller) {
        try { sp.controller.pause(); } catch (e) { /* ignore */ }
      } else if (sp.kind === 'sdk' && sp.player) {
        try { var p = sp.player.pause(); if (p && p.catch) p.catch(function () {}); } catch (e) { /* ignore */ }
      }
    }
  }

  function cmdToggle() {
    if (state.mode === 'soundcloud' && state.sc && state.sc.widget) {
      try { state.sc.widget.toggle(); } catch (e) { /* ignore */ }
    } else if (state.mode === 'spotify' && state.sp) {
      var sp = state.sp;
      if (sp.kind === 'embed' && sp.controller) {
        try { sp.controller.togglePlay(); } catch (e) { /* ignore */ }
      } else if (sp.kind === 'sdk' && sp.player) {
        if (!sp.started) startSdkPlayback(state.gen, sp);
        else { try { var p = sp.player.togglePlay(); if (p && p.catch) p.catch(function () {}); } catch (e) { /* ignore */ } }
      }
    }
  }

  function handleCommand(msg) {
    if (!msg || typeof msg !== 'object') { logIgnored(msg); return; }
    if (msg.v !== VERSION || msg.type !== 'cmd') { logIgnored(msg); return; }
    var cmd = typeof msg.cmd === 'string' ? msg.cmd : '';
    switch (cmd) {
      case 'init': {
        state.inited = true;
        if (typeof msg.soundcloud === 'boolean') state.flags.soundcloud = msg.soundcloud;
        if (typeof msg.spotify === 'boolean') state.flags.spotify = msg.spotify;
        if (msg.volume !== undefined) state.volume = clamp01(msg.volume);
        if (typeof msg.accent === 'string' && /^#[0-9A-Fa-f]{6}$/.test(msg.accent)) {
          state.accent = msg.accent.toUpperCase();
          try { document.documentElement.style.setProperty('--accent', state.accent); } catch (e) { /* ignore */ }
        }
        applyVolume();
        try { document.body.setAttribute('data-ready', '1'); } catch (e) { /* ignore */ }
        send(state.gen, 'ready', {});
        break;
      }

      case 'load': {
        var mode = msg.mode === 'spotify' ? 'spotify' : msg.mode === 'soundcloud' ? 'soundcloud' : '';
        var gen = typeof msg.gen === 'number' && isFinite(msg.gen) ? Math.floor(msg.gen) : state.gen + 1;
        var url = typeof msg.url === 'string' ? msg.url : '';
        var autoplay = !!msg.autoplay;
        teardownActive();
        state.gen = gen;
        state.mode = mode;
        state.activeUrl = url;
        state.autoplay = autoplay;
        lastProgressAt = 0;
        lastProgressGen = -1;
        state.lastTokenRequestAt = 0;
        if (!mode || !url) {
          failLoad(gen, 'load-failed', LIBRARY_ERROR);
          break;
        }
        if (mode === 'soundcloud') {
          if (!state.flags.soundcloud) { failLoad(gen, 'network', SC_NETWORK_ERROR); break; }
          send(gen, 'loading', { mode: 'soundcloud' });
          loadSoundCloud(gen, url, autoplay);
        } else {
          if (!state.flags.spotify) { failLoad(gen, 'network', SP_NETWORK_ERROR); break; }
          send(gen, 'loading', { mode: 'spotify' });
          if (state.spotifyMode === 'sdk') loadSpotifySdk(gen, url, autoplay);
          else loadSpotifyEmbed(gen, url, autoplay);
        }
        break;
      }

      case 'play':
        cmdPlay();
        break;

      case 'pause':
        cmdPause();
        break;

      case 'toggle':
        cmdToggle();
        break;

      case 'volume': {
        state.volume = clamp01(msg.value);
        applyVolume();
        break;
      }

      case 'seek': {
        var ms = Math.max(0, Number(msg.ms) || 0);
        if (state.mode === 'soundcloud' && state.sc && state.sc.widget) {
          try { state.sc.widget.seekTo(ms); } catch (e) { /* ignore */ }
        } else if (state.mode === 'spotify' && state.sp) {
          if (state.sp.kind === 'embed' && state.sp.controller) {
            try { state.sp.controller.seek(ms / 1000); } catch (e) { /* ignore */ }
          } else if (state.sp.kind === 'sdk' && state.sp.player) {
            try {
              var p = state.sp.player.seek(ms);
              if (p && typeof p.catch === 'function') p.catch(function () { /* ignore */ });
            } catch (e) { /* ignore */ }
          }
        }
        break;
      }

      case 'spotify-token': {
        state.token.accessToken = typeof msg.accessToken === 'string' ? msg.accessToken : '';
        var expiresIn = Number(msg.expiresIn);
        state.token.expiresAt = Date.now() + (isFinite(expiresIn) && expiresIn > 0 ? expiresIn : 3600) * 1000;
        var pending = state.tokenPending;
        state.tokenPending = [];
        for (var i = 0; i < pending.length; i++) {
          try { pending[i](state.token.accessToken); } catch (e) { /* ignore */ }
        }
        if (state.mode === 'spotify' && state.sp && state.sp.kind === 'sdk' && state.sp.player) {
          var sp = state.sp;
          if (!sp.connectCalled && state.token.accessToken) connectSdkPlayer(state.gen, sp);
          if (sp.ready && sp.autoplay && !sp.started) startSdkPlayback(state.gen, sp);
        }
        break;
      }

      case 'spotify-mode': {
        var next = msg.mode === 'sdk' ? 'sdk' : 'embed';
        var changed = next !== state.spotifyMode;
        state.spotifyMode = next;
        if (changed && state.mode === 'spotify' && state.activeUrl) {
          var curGen = state.gen;
          var curUrl = state.activeUrl;
          var curAuto = state.autoplay;
          teardownActive();
          state.gen = curGen;
          state.mode = 'spotify';
          state.activeUrl = curUrl;
          state.autoplay = curAuto;
          send(curGen, 'loading', { mode: 'spotify' });
          if (next === 'sdk') loadSpotifySdk(curGen, curUrl, curAuto);
          else loadSpotifyEmbed(curGen, curUrl, curAuto);
        }
        break;
      }

      case 'teardown': {
        var genNow = state.gen;
        teardownActive();
        send(genNow, 'torn-down', {});
        break;
      }

      default:
        logIgnored(msg);
        break;
    }
  }

  // ------------------------------------------------------------------ inbound bridge + debug hook + ready ---------------

  function onHostMessage(event) {
    var data = event && event.data;
    if (typeof data === 'string') {
      if (data.length > 16384) return;
      try { data = JSON.parse(data); } catch (e) { return; }
    }
    handleCommand(data);
  }

  if (window.chrome && window.chrome.webview && typeof window.chrome.webview.addEventListener === 'function') {
    window.chrome.webview.addEventListener('message', onHostMessage);
  }

  window.__suspicionMusic = {
    version: VERSION,
    dispatch: function (msg) { handleCommand(msg); },
    get mode() { return state.mode; },
    get gen() { return state.gen; },
    get spotifyMode() { return state.spotifyMode; },
    snapshot: function () {
      return {
        inited: state.inited,
        mode: state.mode,
        gen: state.gen,
        volume: state.volume,
        accent: state.accent,
        spotifyMode: state.spotifyMode,
        activeUrl: state.activeUrl,
        soundcloud: state.sc ? { loaded: !!state.sc.loaded, durationMs: state.sc.durationMs || 0 } : null,
        spotify: state.sp
          ? { kind: state.sp.kind, loaded: !!state.sp.loaded, ready: !!state.sp.ready || !!state.sp.controller, deviceId: state.sp.deviceId || '', started: !!state.sp.started }
          : null
      };
    },
    get events() { return outbox.slice(); },
    recentEvents: function (n) { return outbox.slice(-(Number(n) || 30)); },
    clearEvents: function () { outbox.length = 0; },
    setPost: function (fn) { postFn = typeof fn === 'function' ? fn : null; }
  };

  function announceReady() {
    if (initialReadySent) return;
    initialReadySent = true;
    send(state.gen, 'ready', {});
  }

  if (document.readyState === 'complete' || document.readyState === 'interactive') {
    setTimeout(announceReady, 0);
  } else {
    document.addEventListener('DOMContentLoaded', function () { announceReady(); });
  }
})();
