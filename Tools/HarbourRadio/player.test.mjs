// Exercise the browser bridge without a network or a running game.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import vm from "node:vm";

function player() {
  const html = readFileSync(new URL("./player.html", import.meta.url), "utf8");
  const events = [], calls = [];
  let command, handlers;
  const context = {
    location: { origin: "https://monexus.sidneyharbour" },
    window: { chrome: { webview: {
      postMessage(status) { events.push(status); },
      addEventListener(_, callback) { command = callback; },
    } } },
    setTimeout() {}, clearTimeout() {}, setInterval() {},
    YT: {
      PlayerState: { ENDED: 0, PLAYING: 1, PAUSED: 2, BUFFERING: 3 },
      Player: function (_, options) {
        handlers = options.events;
        return {
          setVolume: n => calls.push("volume " + n),
          setLoop: value => calls.push("loop " + value),
          loadPlaylist: ({list}) => calls.push("load " + JSON.stringify(list)),
          playVideoAt: index => calls.push("start " + index),
          playVideo: () => calls.push("resume"),
          pauseVideo: () => calls.push("pause"),
          getPlaylist: () => [1, 2], getPlaylistIndex: () => 1,
          isMuted: () => false, getVolume: () => 50,
        };
      },
    },
  };
  vm.runInNewContext(html.split("<script>")[1].split("</script>")[0], context);
  context.onYouTubeIframeAPIReady();
  handlers.onReady();
  return { events, handlers, calls, send: data => command({data}) };
}

test("ordered playlist, volume changes, pause, focus, resume and repeat", () => {
  const {send, calls, events, handlers} = player();
  const play = "visible|play|32|1|videos|M7lc1UVf-VE,dQw4w9WgXcQ";
  send(play);
  assert.deepEqual(calls, ["volume 32", 'load ["M7lc1UVf-VE","dQw4w9WgXcQ"]', "loop true"]);
  handlers.onStateChange({data: 1});
  assert.equal(events.at(-1), "playing");
  send(play.replace("|32|", "|20|"));
  assert.equal(calls.at(-2), "volume 20");
  send(play.replace("visible", "hidden"));
  assert.equal(calls.at(-1), "pause");
  send(play);
  assert.equal(calls.at(-2), "resume");
  send(play.replace("play", "pause"));
  assert.equal(calls.at(-1), "pause");
  send(play);
  handlers.onStateChange({data: 0});
  assert.equal(calls.at(-1), "start 0");
  assert.equal(calls.filter(c => c.startsWith("load")).length, 1);
});

test("public playlist, autoplay block, unavailable item and stop at end", () => {
  const {send, handlers, calls, events} = player();
  send("visible|play|40|0|list|PL1234567890");
  assert.equal(calls[1], 'load "PL1234567890"');
  handlers.onAutoplayBlocked();
  handlers.onError();
  handlers.onStateChange({data: 0});
  assert.deepEqual(events.slice(-3), ["blocked", "error", "ended"]);
});
