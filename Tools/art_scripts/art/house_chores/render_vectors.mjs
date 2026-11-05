// House chores: renders the pieces the web chores drew with SVG/CSS, straight from the web code, in headless Chrome.
//
//   node Tools/art_scripts/art/house_chores/render_vectors.mjs <household-chores folder> <work folder>
//
// Bundles capture.tsx (with the shots in shots.tsx) against the chores package using its own esbuild and React,
// serves it on localhost, and for every shot runs Chrome twice with the same seeded randomness: once with
// --dump-dom to read where each piece landed, once with --screenshot (transparent, 2x).  Writes <work>/<shot>.png,
// <work>/manifest.json (crops for make_house_chores.py) and <work>/layout.json (piece and reference rects as
// fractions of the game scene, used to lay the chores out in Unity).
import { createRequire } from 'module';
import fs from 'fs';
import http from 'http';
import path from 'path';
import url from 'url';

const here = path.dirname(url.fileURLToPath(import.meta.url));
const [src, work] = process.argv.slice(2, 4).map((p) => path.resolve(p));
const only = process.argv[4] || '';   // optional: only shots whose name starts with this (the rest keep their last results)
if (!src || !work) { console.error('usage: render_vectors.mjs <household-chores> <work>'); process.exit(1); }
const require = createRequire(path.join(src, 'package.json'));
const esbuild = require('esbuild');
const out = path.join(work, 'bundle');
fs.mkdirSync(out, { recursive: true });

await esbuild.build({
  entryPoints: [path.join(here, 'capture.tsx')],
  bundle: true, outdir: out, format: 'esm', splitting: true, jsx: 'automatic', logLevel: 'error',
  loader: { '.png': 'file', '.jpg': 'file', '.webp': 'file', '.svg': 'file' },
  nodePaths: [path.join(src, 'node_modules')],
  alias: { '@chores': path.join(src, 'src', 'chores') },
  define: { 'import.meta.glob': '__chores_glob', 'process.env.NODE_ENV': '"production"' },
  banner: { js: 'var __chores_glob = () => ({});' },
});
fs.writeFileSync(path.join(out, 'index.html'),
  '<!doctype html><html><head><meta charset="utf-8"><link rel="stylesheet" href="capture.css"><style>html,body{margin:0;background:transparent}</style></head>' +
  '<body><div id="root"></div><pre id="__rects" style="display:none"></pre><script type="module" src="capture.js"></script></body></html>');

const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png', '.jpg': 'image/jpeg', '.webp': 'image/webp', '.svg': 'image/svg+xml' };
const server = http.createServer((q, r) => {
  let p = decodeURIComponent(q.url.split('?')[0]);
  if (p === '/') p = '/index.html';
  fs.readFile(path.join(out, p), (e, d) => {
    if (e) { r.writeHead(404); r.end(); return; }
    r.writeHead(200, { 'Content-Type': types[path.extname(p)] || 'application/octet-stream' }); r.end(d);
  });
});
await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
const port = server.address().port;

const chrome = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe']
  .find((p) => fs.existsSync(p));
if (!chrome) throw new Error('Chrome or Edge is needed');
const base = ['--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=2', '--virtual-time-budget=6000', '--no-first-run'];
const run = (args) => new Promise((ok, fail) => {
  // execFileSync blocks the event loop the server needs, so Chrome runs in a child of its own
  import('child_process').then(({ execFile }) => execFile(chrome, args, { maxBuffer: 64 << 20 }, (e, stdout) => (e && !stdout ? fail(e) : ok(stdout))));
});

const listDom = await run([...base, '--window-size=400,300', '--dump-dom', `http://127.0.0.1:${port}/?list=1`]);
const shots = JSON.parse(listDom.match(/<pre id="__rects"[^>]*>([\s\S]*?)<\/pre>/)[1].replace(/&quot;/g, '"').replace(/&amp;/g, '&'));
const manifest = only && fs.existsSync(path.join(work, 'manifest.json')) ? JSON.parse(fs.readFileSync(path.join(work, 'manifest.json'))).filter((m) => !m.page.startsWith(only)) : [];
const layout = only && fs.existsSync(path.join(work, 'layout.json')) ? JSON.parse(fs.readFileSync(path.join(work, 'layout.json'))) : {};
for (const shot of shots.filter((s) => s.name.startsWith(only))) {
  const u = `http://127.0.0.1:${port}/?shot=${encodeURIComponent(shot.name)}`;
  const size = `--window-size=${shot.w},${shot.h}`;
  const dom = await run([...base, size, '--dump-dom', u]);
  const m = dom.match(/<pre id="__rects"[^>]*>([\s\S]*?)<\/pre>/);
  if (!m || !m[1]) { console.error('shot', shot.name, 'produced no rects'); continue; }
  const info = JSON.parse(m[1].replace(/&quot;/g, '"').replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>'));
  const png = shot.name + '.png';
  await run([...base, size, '--default-background-color=00000000', `--screenshot=${path.join(work, png)}`, u]);
  for (const p of info.pieces) manifest.push({ name: p.name, page: png, rect: p.rect.map((v) => v * 2), fmt: p.fmt || 'png', scale: p.scale || 1 });
  layout[shot.name] = { scene: info.scene, rects: info.rects };
  console.log('shot', shot.name, info.pieces.length, 'pieces');
}
fs.writeFileSync(path.join(work, 'manifest.json'), JSON.stringify(manifest, null, 1));
fs.writeFileSync(path.join(work, 'layout.json'), JSON.stringify(layout, null, 1));
server.close();
