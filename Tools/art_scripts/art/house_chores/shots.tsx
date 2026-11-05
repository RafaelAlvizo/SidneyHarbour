// What render_vectors.mjs captures from the web chores.  A shot mounts a chore (game) or a custom arrangement of its
// art components (render), can run actions (toggle classes to show a state), hide elements, or isolate some (only
// they are drawn, on a transparent page).  pieces become sprites; rects are recorded (as fractions of the scene) to
// lay the Unity chore out exactly like the web one.
import type { ReactNode } from 'react';
import GarmentArt from '@chores/minigames/laundry/GarmentArt';
import { BasketBack, BasketFront } from '@chores/minigames/laundry/BasketArt';
import { generateRound as laundryRound } from '@chores/minigames/laundry/laundryData';
import { PipeScene, TurnGuide, WrenchArt } from '@chores/minigames/fixLeaks/FixLeaksArt';
import { generateRound as leaksRound } from '@chores/minigames/fixLeaks/fixLeaksData';
import '@chores/minigames/laundry/LaundryGame.css';
import '@chores/minigames/fixLeaks/FixLeaksGame.css';

interface Piece { name: string | ((el: Element, i: number) => string); sel: string; index?: number; each?: boolean; pad?: number; fmt?: 'png' | 'jpg'; scale?: number; own?: boolean }
interface Ref { name: string; sel: string; all?: boolean; text?: boolean }
export interface Shot { name: string; game?: string; render?: () => ReactNode; w?: number; h?: number; seed?: number; css?: string; hide?: string; isolate?: string; scene?: string; actions?: () => void; pieces?: Piece[]; rects?: Ref[] }

const $ = (s: string) => Array.from(document.querySelectorAll<HTMLElement>(s));
const slug = (s: string) => s.toLowerCase().replace(/[^a-z0-9]+/g, '-');

/** A scene box like the web stage (so cqw units resolve the same way). */
function Stage({ w, h, cls, children }: { w: number; h: number; cls: string; children: ReactNode }) {
  return (
    <div className="game-stage" style={{ width: w, height: h, maxWidth: 'none', maxHeight: 'none', position: 'absolute', left: 0, top: 0 }}>
      <div className={`game-scene ${cls}`}>{children}</div>
    </div>
  );
}

// ------------------------------------------------------------------ Fuse Box
const fuse: Shot[] = [
  {
    name: 'fuse_scene', game: 'fuseBox', w: 1500, h: 1000,
    hide: '.fb-switch,.fb-room__icon,.fb-room__label,.fb-state,.fb-main-status,.fb-down-hint',
    pieces: [{ name: 'Fuse/scene', sel: '.game-scene', pad: 0, fmt: 'jpg', own: true }],
    rects: [
      { name: 'panel', sel: '.fb-panel' }, { name: 'circuit', sel: '.fb-circuit', all: true }, { name: 'track', sel: '.fb-switch-track', all: true },
      { name: 'icon', sel: '.fb-room__icon', all: true }, { name: 'label', sel: '.fb-room__label', all: true }, { name: 'state', sel: '.fb-state', all: true },
      { name: 'status', sel: '.fb-main-status' }, { name: 'switch', sel: '.fb-switch', all: true }, { name: 'switchLabel', sel: '.fb-switch-label', all: true },
    ],
  },
  { name: 'fuse_switch', game: 'fuseBox', w: 1500, h: 1000, isolate: '.fb-circuit:first-child .fb-switch', pieces: [{ name: 'Fuse/switch', sel: '.fb-switch', pad: 10 }] },
  {
    name: 'fuse_icons_on', game: 'fuseBox', w: 1500, h: 1000, isolate: '.fb-room__icon',
    actions: () => $('.fb-room').forEach((e) => e.classList.add('is-powered')),
    pieces: [{ name: (el) => 'Fuse/icon-' + slug(el.closest('.fb-room')!.querySelector('.fb-room__label')!.textContent!) + '-on', sel: '.fb-room__icon', each: true, pad: 6 }],
  },
  {
    name: 'fuse_icons_off', game: 'fuseBox', w: 1500, h: 1000, isolate: '.fb-room__icon',
    actions: () => $('.fb-room').forEach((e) => e.classList.remove('is-powered')),
    pieces: [{ name: (el) => 'Fuse/icon-' + slug(el.closest('.fb-room')!.querySelector('.fb-room__label')!.textContent!) + '-off', sel: '.fb-room__icon', each: true, pad: 6 }],
  },
];

// ------------------------------------------------------------------ Reset Wi-Fi
const wifi: Shot[] = [
  {
    name: 'wifi_scene', game: 'resetWifi', seed: 777, w: 1300, h: 1000,
    hide: '.rw-cables,.rw-plug,.rw-led__light,.rw-switch,.rw-wifi,.rw-connector',
    pieces: [{ name: 'Wifi/scene', sel: '.game-scene', pad: 0, fmt: 'jpg', own: true }],
    rects: [
      { name: 'port', sel: '.rw-port', all: true }, { name: 'socket', sel: '.rw-port__socket', all: true }, { name: 'led', sel: '.rw-led__light', all: true },
      { name: 'switch', sel: '.rw-switch' }, { name: 'wifi', sel: '.rw-wifi' }, { name: 'plug', sel: '.rw-plug', all: true }, { name: 'connector', sel: '.rw-connector' },
      { name: 'body', sel: '.rw-body' },
    ],
  },
  { name: 'wifi_on', game: 'resetWifi', seed: 777, isolate: '.rw-switch,.rw-wifi', pieces: [{ name: 'Wifi/switch-on', sel: '.rw-switch', pad: 10 }, { name: 'Wifi/wifi-fault', sel: '.rw-wifi', pad: 8 }] },
  {
    name: 'wifi_off', game: 'resetWifi', seed: 777, isolate: '.rw-switch,.rw-wifi', actions: () => $('.rw-switch')[0].click(),
    pieces: [{ name: 'Wifi/switch-off', sel: '.rw-switch', pad: 10 }, { name: 'Wifi/wifi-off', sel: '.rw-wifi', pad: 8 }],
  },
  {
    name: 'wifi_online', game: 'resetWifi', seed: 777, isolate: '.rw-wifi',
    actions: () => { const w = $('.rw-wifi')[0]; w.className = 'rw-wifi rw-wifi--online'; w.querySelector('.rw-wifi__badge')?.remove(); },
    pieces: [{ name: 'Wifi/wifi-online', sel: '.rw-wifi', pad: 8 }],
  },
  {
    name: 'wifi_plugs', game: 'resetWifi', seed: 777, isolate: '.rw-plug.is-static',
    pieces: [{ name: (el) => 'Wifi/plug-' + slug(el.closest('.rw-port')!.querySelector('.rw-port__label')!.textContent!).replace(/-\d$/, ''), sel: '.rw-plug.is-static', each: true, pad: 6 }],
  },
  {
    name: 'wifi_labels', game: 'resetWifi', seed: 777, isolate: '.rw-port__label',
    pieces: [{ name: (el) => 'Wifi/label-' + ({ Power: 'power', Internet: 'wan', 'LAN 1': 'lan1', 'LAN 2': 'lan2' } as Record<string, string>)[el.textContent!.trim()], sel: '.rw-port__label', each: true, pad: 3 }],
  },
  { name: 'wifi_connector', game: 'resetWifi', seed: 777, isolate: '.rw-connector', css: '.rw-connector{--plug-color:#5b9bd5!important}', pieces: [{ name: 'Wifi/connector-lan', sel: '.rw-connector', pad: 8 }] },
  { name: 'wifi_connector2', game: 'resetWifi', seed: 777, isolate: '.rw-connector', css: '.rw-connector{--plug-color:#f2b441!important}', pieces: [{ name: 'Wifi/connector-internet', sel: '.rw-connector', pad: 8 }] },
];

// ------------------------------------------------------------------ Change Batteries
const flat = '.cb-battery{transform:translate(-50%,-50%)!important;filter:none!important}';
const bat = (name: string, sel: string, extra: Partial<Shot> = {}): Shot => ({ name: 'bat_' + slug(name), game: 'changeBatteries', w: 1300, h: 1000, css: flat, isolate: sel, pieces: [{ name: 'Batteries/' + name, sel, pad: 6 }], ...extra });
const batteries: Shot[] = [
  {
    name: 'bat_scene', game: 'changeBatteries', w: 1300, h: 1000, hide: '.game-scene > *',
    pieces: [{ name: 'Batteries/table', sel: '.game-scene', pad: 0, fmt: 'jpg', own: true }],
    rects: [{ name: 'remote', sel: '.cb-remote' }, { name: 'compartment', sel: '.cb-compartment' }, { name: 'cover', sel: '.cb-cover' }, { name: 'tray', sel: '.cb-tray' },
      { name: 'display', sel: '.cb-display' }, { name: 'led', sel: '.cb-led' }, { name: 'slot', sel: '.cb-slot', all: true }, { name: 'battery', sel: '.cb-battery', all: true }],
  },
  bat('remote', '.cb-remote'),
  bat('compartment', '.cb-compartment'),
  bat('cover-down', '.cb-cover'),
  bat('cover-up', '.cb-cover', { actions: () => { $('.cb-cover__arrow')[0].textContent = '▲'; } }),
  bat('tray', '.cb-tray'),
  bat('display-low', '.cb-display'),
  bat('display-on', '.cb-display', { actions: () => $('.cb-display')[0].classList.add('is-on') }),
  bat('led-off', '.cb-led'),
  bat('led-on', '.cb-led', { actions: () => $('.cb-led')[0].classList.add('is-on') }),
  bat('slot-right', '.cb-slot--right'),
  bat('slot-left', '.cb-slot--left'),
  bat('battery-dead', '.cb-battery--dead'),
  bat('battery-fresh', '.cb-battery--fresh'),
];

// ------------------------------------------------------------------ Fix Leaks
function leakRound(layout: string, mirrored: boolean) {
  for (let i = 0; i < 400; i++) { const r = leaksRound(); if (r.layoutId === layout && r.mirrored === mirrored) return r; }
  throw new Error('no round ' + layout);
}
const leakScenes: Shot[] = [];
for (const layout of ['wall-run', 'floor-run', 'step-run'])
  for (const m of [false, true])
    leakScenes.push({
      name: `leaks_${layout}_${m ? 'm' : 'n'}`, w: 1200, h: 900,
      render: () => <Stage w={1200} h={900} cls="fl-scene"><PipeScene round={leakRound(layout, m)} /></Stage>,
      pieces: [{ name: `Leaks/pipes-${layout}-${m ? 'm' : 'n'}`, sel: '.game-scene', pad: 0, fmt: 'jpg', own: true }],
    });
const fittingTypes = ['elbow', 'coupling', 'valve', 'sinkJoint'];
const Fittings = ({ leaking }: { leaking: boolean }) => (
  <Stage w={1200} h={900} cls="fl-scene">
    {fittingTypes.map((t, i) => (
      <button key={t} type="button" data-type={t} className={`fl-fitting fl-fitting--${t}${leaking ? ' is-leaking' : ''}`} style={{ left: `${15 + i * 22}%`, top: '50%', ['--wet' as never]: 1 }}>
        <span className="fl-fitting__ring" />
        <span className="fl-fitting__turn">{t === 'valve' ? <><span className="fl-fitting__wheel" /><span className="fl-fitting__hub" /></> : <span className="fl-fitting__nut" />}</span>
      </button>
    ))}
  </Stage>
);
const leaks: Shot[] = [
  ...leakScenes,
  { name: 'leaks_rings', w: 1200, h: 900, render: () => <Fittings leaking={false} />, isolate: '.fl-fitting__ring', pieces: [{ name: (el) => 'Leaks/ring-' + (el.closest('[data-type]') as HTMLElement).dataset.type, sel: '.fl-fitting__ring', each: true, pad: 10 }], rects: [{ name: 'fitting', sel: '.fl-fitting', all: true }] },
  { name: 'leaks_rings_wet', w: 1200, h: 900, render: () => <Fittings leaking />, isolate: '.fl-fitting__ring', pieces: [{ name: (el) => 'Leaks/ring-' + (el.closest('[data-type]') as HTMLElement).dataset.type + '-wet', sel: '.fl-fitting__ring', each: true, pad: 16 }] },
  { name: 'leaks_turns', w: 1200, h: 900, render: () => <Fittings leaking={false} />, isolate: '.fl-fitting__turn', pieces: [{ name: (el) => 'Leaks/turn-' + (el.closest('[data-type]') as HTMLElement).dataset.type, sel: '.fl-fitting__turn', each: true, pad: 6 }] },
  {
    name: 'leaks_wrench', w: 1200, h: 900, isolate: '.fl-wrench__art,.fl-turn-guide',
    render: () => (
      <Stage w={1200} h={900} cls="fl-scene">
        <div className="fl-wrench" style={{ left: '30%', top: '50%' }}><WrenchArt /><span className="fl-wrench__jaw" /></div>
        <TurnGuide className="fl-turn-guide" style={{ left: '75%', top: '50%' }} />
      </Stage>
    ),
    pieces: [{ name: 'Leaks/wrench', sel: '.fl-wrench__art', pad: 2 }, { name: 'Leaks/guide', sel: '.fl-turn-guide', pad: 4 }],
    rects: [{ name: 'wrench', sel: '.fl-wrench' }, { name: 'art', sel: '.fl-wrench__art' }, { name: 'jaw', sel: '.fl-wrench__jaw' }, { name: 'guide', sel: '.fl-turn-guide' }],
  },
];

// ------------------------------------------------------------------ Laundry
function allGarments() {
  const seen = new Map<string, ReturnType<typeof laundryRound>['items'][number]>();
  for (let i = 0; i < 600 && seen.size < 27; i++) for (const it of laundryRound().items) if (!seen.has(it.id)) seen.set(it.id, it);
  return Array.from(seen.values());
}
const laundry: Shot[] = [
  {
    name: 'laundry_garments', w: 1400, h: 1100, scene: '#garments',
    render: () => (
      <div id="garments" style={{ position: 'absolute', inset: 0 }}>
        {allGarments().map((it, i) => (
          <div key={it.id} data-garment={it.id} style={{ position: 'absolute', left: (i % 7) * 190 + 10, top: Math.floor(i / 7) * 190 + 10, width: 170, height: 170 }}>
            <GarmentArt item={it} />
          </div>
        ))}
      </div>
    ),
    css: '.garment-art{width:100%;height:100%;display:block}',
    pieces: [{ name: (el) => 'Laundry/garment-' + (el as HTMLElement).dataset.garment, sel: '[data-garment]', each: true, pad: 0, own: true, scale: 0.6 }],
  },
  {
    name: 'laundry_baskets', w: 1000, h: 600, scene: '#baskets',
    render: () => (
      <div id="baskets" style={{ position: 'absolute', inset: 0 }}>
        {(['light', 'dark', 'delicate'] as const).map((c, i) => (
          <div key={c}>
            <div data-basket={'back-' + c} style={{ position: 'absolute', left: i * 320 + 10, top: 10, width: 300, height: 250 }}><BasketBack category={c} /></div>
            <div data-basket={'front-' + c} style={{ position: 'absolute', left: i * 320 + 10, top: 300, width: 300, height: 250 }}><BasketFront category={c} /></div>
          </div>
        ))}
      </div>
    ),
    css: '.basket-art{width:100%;height:100%;display:block}',
    pieces: [{ name: (el) => 'Laundry/basket-' + (el as HTMLElement).dataset.basket, sel: '[data-basket]', each: true, pad: 0, own: true, scale: 0.6 }],
  },
  {
    name: 'laundry_scene', game: 'laundry', w: 1300, h: 1000,
    hide: '.clothing-piece,.laundry-basket,.laundry-dial__knob,.laundry-dial__label,.laundry-washer__time,.laundry-washer__led,.laundry-washer__stages,.laundry-washer__drum,.laundry-washer__door,.laundry-start,.laundry-washer__display',
    pieces: [{ name: 'Laundry/scene', sel: '.game-scene', pad: 0, fmt: 'jpg', own: true }],
    rects: [
      { name: 'pile', sel: '.laundry-pile' }, { name: 'basket', sel: '.laundry-basket', all: true }, { name: 'washer', sel: '.laundry-washer' },
      { name: 'porthole', sel: '.laundry-washer__porthole' }, { name: 'drum', sel: '.laundry-washer__drum' }, { name: 'door', sel: '.laundry-washer__door' },
      { name: 'dial', sel: '.laundry-dial__face' }, { name: 'knob', sel: '.laundry-dial__knob' }, { name: 'dialLabel', sel: '.laundry-dial__label', all: true, text: true },
      { name: 'display', sel: '.laundry-washer__display' }, { name: 'led', sel: '.laundry-washer__led' }, { name: 'stage', sel: '.laundry-washer__stage', all: true },
      { name: 'stages', sel: '.laundry-washer__stages' }, { name: 'start', sel: '.laundry-start' }, { name: 'tag', sel: '.laundry-basket__tag', all: true },
      { name: 'piece', sel: '.clothing-piece', all: true }, { name: 'drawer', sel: '.laundry-washer__drawer' },
    ],
  },
  { name: 'laundry_drum', game: 'laundry', isolate: '.laundry-washer__drum', pieces: [{ name: 'Laundry/drum', sel: '.laundry-washer__drum', pad: 2 }] },
  { name: 'laundry_door_open', game: 'laundry', isolate: '.laundry-washer__door', pieces: [{ name: 'Laundry/door-open', sel: '.laundry-washer__door', pad: 6 }], rects: [{ name: 'door', sel: '.laundry-washer__door' }] },
  {
    name: 'laundry_door_closed', game: 'laundry', isolate: '.laundry-washer__door', actions: () => $('.laundry-washer__porthole')[0].classList.add('is-closed'),
    pieces: [{ name: 'Laundry/door-closed', sel: '.laundry-washer__door', pad: 6 }], rects: [{ name: 'door', sel: '.laundry-washer__door' }],
  },
  {
    name: 'laundry_knob', game: 'laundry', isolate: '.laundry-dial__knob', actions: () => { $('.laundry-dial__knob')[0].style.transform = 'rotate(0deg)'; },
    pieces: [{ name: 'Laundry/knob', sel: '.laundry-dial__knob', pad: 4 }], rects: [{ name: 'knob', sel: '.laundry-dial__knob' }],
  },
  { name: 'laundry_display', game: 'laundry', isolate: '.laundry-washer__display', hide: '.laundry-washer__time,.laundry-washer__led', pieces: [{ name: 'Laundry/display', sel: '.laundry-washer__display', pad: 2 }] },
];

export const SHOTS: Shot[] = [...fuse, ...wifi, ...batteries, ...leaks, ...laundry];
