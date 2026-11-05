// The capture page for render_vectors.mjs.  ?list=1 lists the shots; ?shot=<name> mounts one (a web chore, or a
// custom arrangement of its art components), applies the shot's actions and hiding, then writes where every piece
// and reference element landed into <pre id="__rects"> for --dump-dom.  Randomness is seeded so the --dump-dom run
// and the --screenshot run show the same round.
import { Suspense, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import MinigameRunner from '@chores/components/MinigameRunner';
import '@chores/styles/global.css';
import '@chores/styles/minigames.css';
import '@chores/household.css';
import { SHOTS } from './shots';

const q = new URLSearchParams(location.search);
const pre = document.getElementById('__rects')!;

function union(el: Element): DOMRect {
  let r = el.getBoundingClientRect();
  let x0 = r.left, y0 = r.top, x1 = r.right, y1 = r.bottom;
  el.querySelectorAll('*').forEach((c) => {
    const b = c.getBoundingClientRect();
    if (b.width === 0 && b.height === 0) return;
    x0 = Math.min(x0, b.left); y0 = Math.min(y0, b.top); x1 = Math.max(x1, b.right); y1 = Math.max(y1, b.bottom);
  });
  return new DOMRect(x0, y0, x1 - x0, y1 - y0);
}

if (q.get('list')) {
  pre.textContent = JSON.stringify(SHOTS.map((s) => ({ name: s.name, w: s.w ?? 1300, h: s.h ?? 1000 })));
} else {
  const shot = SHOTS.find((s) => s.name === q.get('shot'))!;
  let seed = shot.seed ?? 12345;
  Math.random = () => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; };
  const style = document.createElement('style');
  style.textContent = '*,*::before,*::after{animation:none!important;transition:none!important}' + (shot.css ?? '');
  document.head.appendChild(style);
  const w = shot.w ?? 1300, h = shot.h ?? 1000;
  const content: ReactNode = shot.render ? shot.render() : (
    <Suspense fallback={null}>
      <MinigameRunner gameId={shot.game as never} onExit={() => {}} onComplete={() => {}} />
    </Suspense>
  );
  createRoot(document.getElementById('root')!).render(
    <div className="household-app" style={{ width: w, height: h, background: 'transparent' }}>{content}</div>,
  );
  setTimeout(() => {
    try { shot.actions?.(); } catch (e) { console.error(e); }
    setTimeout(() => {
      let css = '';
      if (shot.isolate) {
        const parts = shot.isolate.split(',').map((s) => s.trim());
        css += `body *{visibility:hidden!important}${parts.map((s) => `${s},${s} *`).join(',')}{visibility:visible!important}`;
        css += 'html,body,.household-app{background:transparent!important}';
      }
      if (shot.hide) css += `${shot.hide}{visibility:hidden!important}`;
      const iso = document.createElement('style');
      iso.textContent = css;
      document.head.appendChild(iso);
      setTimeout(() => {
        const scene = document.querySelector(shot.scene ?? '.game-scene') ?? document.body;
        const sr = scene.getBoundingClientRect();
        const pieces: { name: string; rect: number[]; fmt?: string; scale?: number }[] = [];
        for (const p of shot.pieces ?? []) {
          const els = Array.from(document.querySelectorAll(p.sel));
          const list = p.each ? els : [els[p.index ?? 0]].filter(Boolean);
          list.forEach((el, i) => {
            const r = p.own ? el.getBoundingClientRect() : union(el);
            const pad = p.pad ?? 4;
            const name = typeof p.name === 'function' ? p.name(el, i) : p.name;
            pieces.push({ name, rect: [r.left - pad, r.top - pad, r.width + pad * 2, r.height + pad * 2], fmt: p.fmt, scale: p.scale });
          });
        }
        const rects: Record<string, number[] | number[][]> = {};
        const frac = (r: DOMRect) => [(r.left - sr.left) / sr.width, (r.top - sr.top) / sr.height, r.width / sr.width, r.height / sr.height].map((v) => Math.round(v * 10000) / 10000);
        for (const r of shot.rects ?? []) {
          const els = Array.from(document.querySelectorAll(r.sel));
          rects[r.name] = r.all ? els.map((e) => frac(e.getBoundingClientRect())) : els[0] ? frac(els[0].getBoundingClientRect()) : [];
          if (r.text) rects[r.name + ':text'] = els.map((e) => e.textContent ?? '') as never;
        }
        pre.textContent = JSON.stringify({ scene: [sr.left, sr.top, sr.width, sr.height], pieces, rects });
      }, 200);
    }, 500);
  }, 1200);
}
