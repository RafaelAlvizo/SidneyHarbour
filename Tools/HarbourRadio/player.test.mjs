// Exercise the browser bridge without a network or a running game.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import vm from "node:vm";

function player() {
  const html = readFileSync(new URL("./player.html", import.meta.url), "utf8");
  const events = [], calls = [];
  let command, handlers, options, watchdog, instances = 0;
  const context = {
    location: { origin: "https://monexus.sidneyharbour" },
    window: { chrome: { webview: {
      postMessage(status) { events.push(status); },
      addEventListener(_, callback) { command = callback; },
    } } },
    setTimeout(fn) { watchdog = fn; return fn; }, clearTimeout(fn) { if (watchdog === fn) watchdog = null; }, setInterval() {},
    YT: {
      PlayerState: { ENDED: 0, PLAYING: 1, PAUSED: 2, BUFFERING: 3 },
      Player: function (_, config) {
        instances++;
        options = config;
        handlers = options.events;
        return {
          setVolume: n => calls.push("volume " + n),
          setLoop: value => calls.push("loop " + value),
          playVideoAt: index => calls.push("start " + index),
          playVideo: () => calls.push("resume"),
          seekTo: index => calls.push("seek " + index),
          pauseVideo: () => calls.push("pause"),
          stopVideo: () => calls.push("stop"),
          getPlaylist: () => [1, 2], getPlaylistIndex: () => 1,
          isMuted: () => false, getVolume: () => 50,
        };
      },
    },
  };
  vm.runInNewContext(html.split("<script>")[1].split("</script>")[0], context);
  context.onYouTubeIframeAPIReady();
  return { events, get instances() { return instances; }, get handlers() { return handlers; }, get options() { return options; }, calls,
    expire: () => watchdog?.(), send(data) {
      const first = !handlers;
      command({data});
      if (first) handlers.onReady();
    }
  };
}

test("ordered playlist, volume changes, game focus pause, resume and repeat", () => {
  const bridge = player();
  const {send, calls, events} = bridge;
  const play = "play|32|1|videos|M7lc1UVf-VE,dQw4w9WgXcQ";
  send(play);
  assert.equal(bridge.options.videoId, "M7lc1UVf-VE");
  assert.equal(bridge.options.playerVars.playlist, "dQw4w9WgXcQ");
  assert.deepEqual(calls, ["volume 32", "resume", "loop true"]);
  bridge.handlers.onStateChange({data: 1});
  assert.equal(events.at(-1), "playing");
  send(play.replace("|32|", "|20|"));
  assert.equal(calls.at(-2), "volume 20");
  send(play.replace("play", "pause"));
  assert.equal(calls.at(-1), "pause");
  send(play);
  assert.equal(calls.at(-2), "resume");
  send(play.replace("play", "pause"));
  assert.equal(calls.at(-1), "pause");
  send(play);
  bridge.handlers.onStateChange({data: 0});
  assert.equal(calls.at(-1), "start 0");
  assert.equal(bridge.instances, 1);
});

test("public playlist, autoplay block, unavailable item and stop at end", () => {
  const bridge = player();
  const {send, calls, events} = bridge;
  send("play|40|0|list|PL1234567890");
  assert.equal(bridge.options.playerVars.list, "PL1234567890");
  assert.equal(calls[1], "resume");
  bridge.handlers.onAutoplayBlocked();
  bridge.handlers.onError();
  bridge.handlers.onStateChange({data: 0});
  assert.deepEqual(events.slice(-3), ["blocked", "error", "ended"]);
});

test("unplayable tracks advance once and a failed playlist stops", () => {
  const bridge = player();
  const {send, calls, events} = bridge;
  send("play|32|1|videos|M7lc1UVf-VE,dQw4w9WgXcQ");
  bridge.handlers.onError();
  assert.equal(calls.at(-1), "start 0");
  bridge.handlers.onError();
  assert.equal(calls.at(-1), "stop");
  assert.equal(events.at(-1), "error");
});

test("single tracks initialize with a video id, and a stalled player releases game music", () => {
  const bridge = player();
  bridge.send("play|22|1|videos|M7lc1UVf-VE");
  assert.equal(bridge.options.videoId, "M7lc1UVf-VE");
  assert.equal(bridge.calls[1], "resume");
  bridge.expire();
  assert.equal(bridge.calls.at(-1), "stop");
  assert.equal(bridge.events.at(-1), "error");
});
