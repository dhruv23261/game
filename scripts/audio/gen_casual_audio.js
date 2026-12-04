// gen_casual_audio.js
// -----------------------------------------------------------------------------
// Generates the game's "casual / Mob-Control-style" sound set 100% procedurally.
// No samples, no third-party audio, no presets: every sound below is built from
// sine/triangle/square waves + filtered noise in this file. That makes all output
// original work owned by the project -> no licence, credit or copyright risk.
//
// Usage:  node gen_casual_audio.js [outDir]
// Default outDir: ../unity/Assets/Resources/Audio/Casual
// The output is deterministic (seeded RNG), so re-running gives identical files.
// -----------------------------------------------------------------------------
'use strict';
const fs = require('fs');
const path = require('path');

const SR = 44100;
const TAU = Math.PI * 2;
const OUT = process.argv[2] || path.join(__dirname, '../../unity/Assets/Resources/Audio/Casual');
fs.mkdirSync(OUT, { recursive: true });

// ---------------------------------------------------------------- helpers
let seed = 20261127;
function rnd() { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; }
function rr(a, b) { return a + (b - a) * rnd(); }
function mtof(m) { return 440 * Math.pow(2, (m - 69) / 12); }
function buf(sec) { return new Float32Array(Math.ceil(sec * SR)); }

function wave(type, p) {
  p -= Math.floor(p);
  switch (type) {
    case 'sine': return Math.sin(TAU * p);
    case 'tri': return 1 - 4 * Math.abs(p - 0.5);
    case 'sq': return Math.tanh(Math.sin(TAU * p) * 3.5) * 0.85;           // soft (rounded) square
    case 'saw': {                                                         // 10-harmonic band-limited saw
      let s = 0; for (let k = 1; k <= 10; k++) s += Math.sin(TAU * k * p) / k;
      return s * 0.55;
    }
  }
  return 0;
}

// One oscillator voice added into b. Exponential pitch glide f0 -> f1 over `glide` seconds.
// Envelope: linear attack, then sustain + (1-sustain)*exp decay, short linear release at the end.
function tone(b, o) {
  const t = o.t || 0, dur = o.dur, f0 = o.f0, f1 = o.f1 == null ? f0 : o.f1;
  const glide = o.glide || dur, type = o.type || 'sine', amp = o.amp == null ? 1 : o.amp;
  const att = o.att == null ? 0.002 : o.att, dec = o.dec, sus = o.sus || 0, rel = o.rel == null ? 0.01 : o.rel;
  const vibF = o.vibF || 0, vibD = o.vibD || 0, vibStart = o.vibStart || 0;
  const s0 = Math.floor(t * SR), n = Math.floor(dur * SR);
  let ph = o.phase || 0;
  for (let i = 0; i < n; i++) {
    const idx = s0 + i; if (idx >= b.length) break;
    const tt = i / SR;
    let f = f0 * Math.pow(f1 / f0, Math.min(1, tt / glide));
    if (vibD > 0 && tt > vibStart) f *= Math.pow(2, (vibD / 12) * Math.sin(TAU * vibF * (tt - vibStart)) * Math.min(1, (tt - vibStart) / 0.15));
    ph += f / SR;
    let e = tt < att ? tt / att : (dec ? sus + (1 - sus) * Math.exp(-(tt - att) / dec) : 1);
    const rem = dur - tt; if (rem < rel) e *= Math.max(0, rem / rel);
    b[idx] += wave(type, ph) * e * amp;
  }
}

// Filtered noise burst. 2-pole low-pass sweeping lp0 -> lp1, plus 1-pole high-pass at hp.
function noise(b, o) {
  const t = o.t || 0, dur = o.dur, amp = o.amp == null ? 1 : o.amp;
  const att = o.att == null ? 0.001 : o.att, dec = o.dec, rel = o.rel == null ? 0.005 : o.rel;
  const lp0 = o.lp0 || o.lp || 18000, lp1 = o.lp1 || lp0, lpGlide = o.lpGlide || dur, hp = o.hp || 0;
  const s0 = Math.floor(t * SR), n = Math.floor(dur * SR);
  let y1 = 0, y2 = 0, hpY = 0, hpX = 0;
  const hpA = hp > 0 ? Math.exp(-TAU * hp / SR) : 0;
  for (let i = 0; i < n; i++) {
    const idx = s0 + i; if (idx >= b.length) break;
    const tt = i / SR;
    const fc = lp0 * Math.pow(lp1 / lp0, Math.min(1, tt / lpGlide));
    const a = 1 - Math.exp(-TAU * Math.min(fc, 20000) / SR);
    const x = rnd() * 2 - 1;
    y1 += a * (x - y1); y2 += a * (y1 - y2);
    let v = y2;
    if (hp > 0) { const h = hpA * (hpY + v - hpX); hpX = v; hpY = h; v = h; }
    let e = tt < att ? tt / att : (dec ? Math.exp(-(tt - att) / dec) : 1);
    const rem = dur - tt; if (rem < rel) e *= Math.max(0, rem / rel);
    b[idx] += v * e * amp;
  }
}

// Bell / chime: inharmonic-ish partials with faster-decaying upper partials.
function bell(b, t, f, amp, dec, bright = 1) {
  const parts = [[1, 1, 1], [2, 0.45 * bright, 0.55], [3.01, 0.22 * bright, 0.35], [4.17, 0.12 * bright, 0.22], [5.43, 0.07 * bright, 0.15]];
  for (const [r, a, d] of parts) if (f * r < 19000) tone(b, { t, dur: dec * 5, f0: f * r, amp: amp * a, att: 0.001, dec: dec * d, rel: 0.02 });
}
// Marimba: fundamental + 4th partial (classic bar ratio) with a quick mallet knock.
function marimba(b, t, f, amp, dec = 0.22) {
  tone(b, { t, dur: dec * 5, f0: f, amp, att: 0.002, dec, rel: 0.02 });
  tone(b, { t, dur: dec * 2, f0: f * 3.98, amp: amp * 0.22, att: 0.001, dec: dec * 0.18, rel: 0.01 });
  tone(b, { t, dur: 0.03, f0: f * 9.9, amp: amp * 0.05, att: 0.0005, dec: 0.006 });
}

function saturate(b, drive) { for (let i = 0; i < b.length; i++) b[i] = Math.tanh(b[i] * drive) / Math.tanh(drive); }

// Freeverb-style reverb (8 damped combs + 4 allpass). Returns wet-only buffer of same length.
function reverb(src, { room = 0.78, damp = 0.35, offset = 0 } = {}) {
  const combs = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617].map(d => d + offset);
  const aps = [556, 441, 341, 225].map(d => d + offset);
  const out = new Float32Array(src.length);
  for (const d of combs) {
    const line = new Float32Array(d); let p = 0, lpS = 0;
    for (let i = 0; i < src.length; i++) {
      const y = line[p]; lpS = y * (1 - damp) + lpS * damp;
      line[p] = src[i] * 0.03 + lpS * room; p = (p + 1) % d; out[i] += y;
    }
  }
  for (const d of aps) {
    const line = new Float32Array(d); let p = 0;
    for (let i = 0; i < out.length; i++) {
      const bv = line[p]; const x = out[i]; line[p] = x + bv * 0.5; out[i] = bv - x; p = (p + 1) % d;
    }
  }
  return out;
}
function addInto(dst, src, g = 1, off = 0) { for (let i = 0; i < src.length && i + off < dst.length; i++) dst[i + off] += src[i] * g; }
function withVerb(b, mix, opt) { const w = reverb(b, opt); const o = new Float32Array(b.length); for (let i = 0; i < b.length; i++) o[i] = b[i] + w[i] * mix; return o; }

// Trim trailing silence (SFX only) and write 16-bit PCM WAV, normalised to peakDb.
function writeWav(name, data, { peakDb = -1, trim = true, fadeOut = 0.006 } = {}) {
  const chans = Array.isArray(data) ? data : [data];
  let n = chans[0].length;
  if (trim) {
    let last = 0; const thr = 0.0006;
    let pk = 0; for (const c of chans) for (let i = 0; i < n; i++) pk = Math.max(pk, Math.abs(c[i]));
    for (const c of chans) for (let i = n - 1; i >= 0; i--) if (Math.abs(c[i]) > thr * pk) { last = Math.max(last, i); break; }
    n = Math.min(n, last + Math.floor(0.01 * SR));
  }
  let peak = 0; for (const c of chans) for (let i = 0; i < n; i++) peak = Math.max(peak, Math.abs(c[i]));
  const g = peak > 0 ? Math.pow(10, peakDb / 20) / peak : 1;
  const nc = chans.length, fo = Math.floor(fadeOut * SR);
  const bb = Buffer.alloc(44 + n * nc * 2);
  bb.write('RIFF', 0); bb.writeUInt32LE(36 + n * nc * 2, 4); bb.write('WAVE', 8);
  bb.write('fmt ', 12); bb.writeUInt32LE(16, 16); bb.writeUInt16LE(1, 20); bb.writeUInt16LE(nc, 22);
  bb.writeUInt32LE(SR, 24); bb.writeUInt32LE(SR * nc * 2, 28); bb.writeUInt16LE(nc * 2, 32); bb.writeUInt16LE(16, 34);
  bb.write('data', 36); bb.writeUInt32LE(n * nc * 2, 40);
  let o = 44;
  for (let i = 0; i < n; i++) {
    const f = fo > 0 && i > n - fo ? (n - i) / fo : 1;
    for (let c = 0; c < nc; c++) {
      const v = Math.max(-1, Math.min(1, chans[c][i] * g * f));
      bb.writeInt16LE(Math.round(v * 32767), o); o += 2;
    }
  }
  fs.writeFileSync(path.join(OUT, name + '.wav'), bb);
  console.log(`${name}.wav  ${(n / SR).toFixed(2)}s  ${nc}ch`);
}

// ================================================================ SFX
// Unit pop (enemy killed): bubbly upward "blup" + soft body + tiny click. Cartoon, no gore.
for (let i = 1; i <= 6; i++) {
  const b = buf(0.18), base = rr(340, 520);
  tone(b, { dur: 0.12, f0: base, f1: base * rr(2.3, 2.9), glide: 0.035, amp: 0.95, att: 0.001, dec: 0.032 });
  tone(b, { dur: 0.07, f0: 190, f1: 95, amp: 0.45, att: 0.001, dec: 0.022 });
  noise(b, { dur: 0.014, amp: 0.4, dec: 0.003, lp: 7000, hp: 1500 });
  writeWav(`pop_0${i}`, b);
}
// Gate tick (pitched up per combo in code): short bright pluck.
{
  const b = buf(0.15);
  tone(b, { dur: 0.12, f0: mtof(91), amp: 0.8, att: 0.001, dec: 0.03 });
  tone(b, { dur: 0.06, f0: mtof(103), amp: 0.25, att: 0.001, dec: 0.012 });
  tone(b, { dur: 0.08, f0: mtof(79), type: 'tri', amp: 0.35, att: 0.001, dec: 0.02 });
  writeWav('gate_tick', b);
}
// Gate pass power-up: whoosh + fast major arpeggio of chimes + sparkle.
{
  const b = buf(1.4);
  noise(b, { dur: 0.22, amp: 0.25, att: 0.15, dec: 0.05, lp0: 900, lp1: 9000, hp: 600 });
  [72, 76, 79, 84].forEach((m, k) => {
    bell(b, 0.02 + k * 0.05, mtof(m + 12), 0.55, 0.22);
    tone(b, { t: 0.02 + k * 0.05, dur: 0.09, f0: mtof(m), type: 'sq', amp: 0.18, att: 0.002, dec: 0.03 });
  });
  bell(b, 0.24, mtof(96), 0.4, 0.35, 0.6);
  bell(b, 0.30, mtof(100), 0.25, 0.3, 0.5);
  writeWav('gate_powerup', withVerb(b, 0.35));
}
// Gun shot: soft cartoony "tup" (not a realistic firearm) — sits nicely under rapid fire.
for (let i = 1; i <= 4; i++) {
  const b = buf(0.16), f = rr(210, 270);
  tone(b, { dur: 0.13, f0: f, f1: 78, glide: 0.05, amp: 1, att: 0.001, dec: 0.038 });
  noise(b, { dur: 0.05, amp: 0.45, dec: 0.012, lp0: 4200, lp1: 900 });
  tone(b, { dur: 0.03, f0: rr(950, 1150), f1: 420, glide: 0.02, type: 'tri', amp: 0.22, att: 0.0005, dec: 0.008 });
  saturate(b, 1.4);
  writeWav(`shoot_0${i}`, b);
}
// Heavy (boosted) shot: deeper thump with a little laser-ish zip on top.
for (let i = 1; i <= 3; i++) {
  const b = buf(0.26), f = rr(170, 200);
  tone(b, { dur: 0.22, f0: f, f1: 52, glide: 0.08, amp: 1, att: 0.001, dec: 0.07 });
  noise(b, { dur: 0.09, amp: 0.65, dec: 0.025, lp0: 5500, lp1: 500 });
  tone(b, { dur: 0.06, f0: rr(1300, 1500), f1: 300, glide: 0.05, type: 'sq', amp: 0.2, att: 0.0005, dec: 0.02 });
  saturate(b, 1.6);
  writeWav(`shoot_heavy_0${i}`, b);
}
// Bullet hit: plastic "bonk/tick".
for (let i = 1; i <= 4; i++) {
  const b = buf(0.08), f = rr(680, 960);
  tone(b, { dur: 0.06, f0: f, f1: f * 0.62, glide: 0.03, type: 'sq', amp: 0.45, att: 0.0005, dec: 0.012 });
  tone(b, { dur: 0.05, f0: 230, f1: 150, amp: 0.45, att: 0.0005, dec: 0.015 });
  noise(b, { dur: 0.012, amp: 0.3, dec: 0.003, lp: 7500, hp: 2200 });
  writeWav(`hit_0${i}`, b);
}
// Cartoon explosion: "poof-boom" — kick drop + sweeping noise + crackles.
for (let i = 1; i <= 3; i++) {
  const b = buf(1.1);
  tone(b, { dur: 0.7, f0: rr(105, 125), f1: 36, glide: 0.16, amp: 1, att: 0.002, dec: 0.19 });
  noise(b, { dur: 1.0, amp: 1.0, att: 0.003, dec: 0.2, lp0: rr(4500, 6000), lp1: 220, lpGlide: 0.55 });
  for (let k = 0; k < 26; k++) {
    const t = rr(0.02, 0.45);
    noise(b, { t, dur: 0.012, amp: 0.35 * (1 - t / 0.5), dec: 0.003, lp: 9000, hp: 2500 });
  }
  saturate(b, 1.8);
  writeWav(`explosion_0${i}`, withVerb(b, 0.15));
}
// Heavy impact (boss stomp / base hit).
for (let i = 1; i <= 2; i++) {
  const b = buf(0.8);
  tone(b, { dur: 0.6, f0: rr(75, 90), f1: 30, glide: 0.2, amp: 1, att: 0.001, dec: 0.2 });
  noise(b, { dur: 0.3, amp: 0.6, dec: 0.07, lp0: 2200, lp1: 180 });
  tone(b, { dur: 0.08, f0: 520, f1: 160, glide: 0.05, type: 'tri', amp: 0.2, dec: 0.02 });
  saturate(b, 1.7);
  writeWav(`impact_0${i}`, b);
}
// Coin: two-chime "ding-ding" rising a fifth (original interval/timbre).
[84, 86, 88].forEach((m, k) => {
  const b = buf(0.7);
  noise(b, { dur: 0.01, amp: 0.2, dec: 0.002, hp: 4000 });
  bell(b, 0, mtof(m), 0.6, 0.06, 0.7);
  bell(b, 0.06, mtof(m + 7), 0.85, 0.12, 0.7);
  writeWav(`coin_0${k + 1}`, withVerb(b, 0.18));
});
// Gem / diamond: sparkly 5-note high arpeggio.
[0, 2].forEach((tr, k) => {
  const b = buf(1.2);
  [0, 4, 7, 12, 16].forEach((iv, j) => bell(b, j * 0.035, mtof(88 + tr + iv), 0.6 - j * 0.07, 0.12, 0.6));
  writeWav(`gem_0${k + 1}`, withVerb(b, 0.4));
});
// UI
{
  let b = buf(0.1);
  tone(b, { dur: 0.07, f0: 620, f1: 1150, glide: 0.022, amp: 1, att: 0.001, dec: 0.022 });
  tone(b, { dur: 0.03, f0: 2300, amp: 0.12, att: 0.0005, dec: 0.006 });
  writeWav('ui_click', b);
  b = buf(0.1);
  tone(b, { dur: 0.07, f0: 520, f1: 900, glide: 0.022, amp: 1, att: 0.001, dec: 0.025 });
  writeWav('ui_click_alt', b);
  b = buf(0.12);
  tone(b, { dur: 0.09, f0: 950, f1: 480, glide: 0.035, amp: 1, att: 0.001, dec: 0.028 });
  writeWav('ui_back', b);
  b = buf(0.3);
  tone(b, { dur: 0.09, f0: 196, type: 'sq', amp: 0.6, att: 0.002, dec: 0.05, rel: 0.015 });
  tone(b, { t: 0.11, dur: 0.12, f0: 185, type: 'sq', amp: 0.6, att: 0.002, dec: 0.06, rel: 0.02 });
  writeWav('ui_error', b);
  b = buf(0.3);
  noise(b, { dur: 0.16, amp: 0.25, att: 0.1, dec: 0.04, lp0: 700, lp1: 6000, hp: 500 });
  tone(b, { dur: 0.16, f0: 380, f1: 950, glide: 0.12, amp: 0.6, att: 0.01, dec: 0.08 });
  writeWav('ui_open', b);
  b = buf(1.0);
  [76, 79, 84].forEach((m, k) => marimba(b, k * 0.07, mtof(m), 0.7, 0.16));
  bell(b, 0.21, mtof(96), 0.45, 0.2, 0.6);
  writeWav('ui_upgrade', withVerb(b, 0.3));
}
// Player hurt: soft thud + falling "boing".
for (let i = 1; i <= 2; i++) {
  const b = buf(0.3);
  tone(b, { dur: 0.22, f0: 165, f1: 58, glide: 0.1, amp: 1, att: 0.001, dec: 0.06 });
  tone(b, { dur: 0.17, f0: rr(500, 560), f1: 170, glide: 0.13, type: 'sq', amp: 0.32, att: 0.002, dec: 0.06 });
  noise(b, { dur: 0.05, amp: 0.4, dec: 0.015, lp: 2600 });
  writeWav(`hurt_0${i}`, b);
}
// Zombie bite: cartoon "chomp-chomp".
for (let i = 1; i <= 3; i++) {
  const b = buf(0.22);
  [0, rr(0.06, 0.08)].forEach(t => {
    noise(b, { t, dur: 0.03, amp: 0.7, dec: 0.008, lp: 5500, hp: 900 });
    tone(b, { t, dur: 0.05, f0: rr(280, 330), f1: 170, glide: 0.04, type: 'sq', amp: 0.28, att: 0.001, dec: 0.015 });
  });
  tone(b, { dur: 0.12, f0: 120, f1: 80, amp: 0.4, dec: 0.035 });
  writeWav(`chomp_0${i}`, b);
}
// Zombie grumble: goofy low "uhhh" (filtered saw + wobble), cute rather than scary.
for (let i = 1; i <= 3; i++) {
  const b = buf(0.6), f = rr(95, 125);
  const raw = buf(0.6);
  tone(raw, { dur: 0.5, f0: f, f1: f * 0.8, type: 'saw', amp: 0.8, att: 0.04, dec: 0.3, sus: 0.3, rel: 0.12, vibF: rr(7, 9), vibD: 0.8 });
  // vowel-ish low-pass
  let y1 = 0, y2 = 0; const a = 1 - Math.exp(-TAU * 750 / SR);
  for (let k = 0; k < raw.length; k++) { y1 += a * (raw[k] - y1); y2 += a * (y1 - y2); b[k] = y2 + raw[k] * 0.08; }
  writeWav(`grumble_0${i}`, b);
}
// Boss horn: big brassy low swell for boss entrances.
{
  const b = buf(2.2), raw = buf(2.2);
  [[43.65, 0.5], [43.9, 0.5], [87.3, 0.35], [130.8, 0.2]].forEach(([f, a]) =>
    tone(raw, { dur: 1.8, f0: f * 0.94, f1: f, glide: 0.25, type: 'saw', amp: a, att: 0.12, dec: 0.9, sus: 0.35, rel: 0.4 }));
  let y1 = 0, y2 = 0;
  for (let k = 0; k < raw.length; k++) {
    const t = k / SR; const fc = t < 0.35 ? 250 + 1500 * (t / 0.35) : 1750 * Math.exp(-(t - 0.35) * 1.2) + 300;
    const a = 1 - Math.exp(-TAU * fc / SR); y1 += a * (raw[k] - y1); y2 += a * (y1 - y2); b[k] = y2;
  }
  tone(b, { dur: 0.7, f0: 80, f1: 30, glide: 0.25, amp: 0.9, dec: 0.22 });
  saturate(b, 1.5);
  writeWav('boss_horn', withVerb(b, 0.25));
}

// ================================================================ JINGLES (stereo)
function stereoFrom(mono, verbMix, width = 0.25) {
  const wl = reverb(mono, { offset: 0 }), wr = reverb(mono, { offset: 23 });
  const L = new Float32Array(mono.length), R = new Float32Array(mono.length);
  for (let i = 0; i < mono.length; i++) { L[i] = mono[i] + wl[i] * verbMix * (1 + width); R[i] = mono[i] + wr[i] * verbMix * (1 - width + 0.5); }
  return [L, R];
}
// Victory: rising arpeggio -> IV - V - I cadence with a bright sustained chord and sparkles.
{
  const b = buf(3.2);
  [67, 72, 76, 79].forEach((m, k) => { marimba(b, k * 0.09, mtof(m + 12), 0.55, 0.2); tone(b, { t: k * 0.09, dur: 0.12, f0: mtof(m), type: 'sq', amp: 0.2, dec: 0.05 }); });
  const kick = t => tone(b, { t, dur: 0.3, f0: 150, f1: 45, glide: 0.06, amp: 0.8, dec: 0.09 });
  const stab = (t, notes, len, a) => notes.forEach(m => tone(b, { t, dur: len, f0: mtof(m), type: 'saw', amp: a, att: 0.01, dec: len * 0.6, sus: 0.3, rel: 0.08, vibF: 5.5, vibD: 0.08, vibStart: 0.15 }));
  stab(0.42, [53, 57, 60, 65], 0.22, 0.12); kick(0.42);
  stab(0.66, [55, 59, 62, 67], 0.22, 0.12); kick(0.66);
  stab(0.92, [48, 60, 64, 67, 72], 1.9, 0.13); kick(0.92);
  tone(b, { t: 0.42, dur: 0.22, f0: mtof(81), type: 'sq', amp: 0.22, dec: 0.15, sus: 0.5 });
  tone(b, { t: 0.66, dur: 0.22, f0: mtof(83), type: 'sq', amp: 0.22, dec: 0.15, sus: 0.5 });
  tone(b, { t: 0.92, dur: 1.6, f0: mtof(84), type: 'sq', amp: 0.24, att: 0.01, dec: 0.6, sus: 0.4, rel: 0.4, vibF: 5.5, vibD: 0.15, vibStart: 0.25 });
  noise(b, { t: 0.92, dur: 1.6, amp: 0.22, dec: 0.45, hp: 6000 });                      // cymbal
  [96, 100, 103, 108].forEach((m, k) => bell(b, 1.0 + k * 0.08, mtof(m), 0.25, 0.18, 0.5));
  writeWav('jingle_victory', stereoFrom(b, 0.35), { trim: true, fadeOut: 0.05 });
}
// Defeat: gentle descending "wah-wah" with a soft low chord.
{
  const b = buf(3.0);
  [[72, 0], [71, 0.3], [70, 0.6]].forEach(([m, t]) =>
    tone(b, { t, dur: 0.27, f0: mtof(m), type: 'sq', amp: 0.35, att: 0.02, dec: 0.25, sus: 0.6, rel: 0.05 }));
  tone(b, { t: 0.9, dur: 1.4, f0: mtof(69), f1: mtof(67.5), glide: 1.4, type: 'sq', amp: 0.35, att: 0.02, dec: 0.8, sus: 0.4, rel: 0.4, vibF: 4.5, vibD: 0.35, vibStart: 0.2 });
  [45, 52, 57, 60].forEach(m => tone(b, { t: 0.9, dur: 1.8, f0: mtof(m), type: 'tri', amp: 0.18, att: 0.08, dec: 1.0, sus: 0.3, rel: 0.5 }));
  writeWav('jingle_defeat', stereoFrom(b, 0.3), { trim: true, fadeOut: 0.05 });
}
// Star pop (pitched up per star in code).
{
  const b = buf(1.0);
  bell(b, 0, mtof(88), 0.7, 0.16, 0.7);
  bell(b, 0.035, mtof(95), 0.45, 0.2, 0.6);
  tone(b, { dur: 0.08, f0: 300, f1: 900, glide: 0.04, amp: 0.3, dec: 0.02 });
  writeWav('jingle_star', withVerb(b, 0.35));
}

// ================================================================ MUSIC (stereo, seamless loops)
// Tiny sequencer: each instrument renders into its own mono bus, buses are panned into L/R,
// a reverb send is added, then the tail past the loop end is wrapped onto the start so the
// file loops with no click or gap.
function renderSong(song) {
  const spb = 60 / song.bpm, barLen = spb * 4, loopLen = barLen * song.bars, tail = 2.5;
  const total = loopLen + tail;
  const bus = {}; const B = name => (bus[name] = bus[name] || buf(total));
  const T = (bar, beat) => bar * barLen + beat * spb;

  const kick = (t, a = 1) => { tone(B('kick'), { t, dur: 0.32, f0: 155, f1: 46, glide: 0.055, amp: a, att: 0.001, dec: 0.1 }); noise(B('kick'), { t, dur: 0.006, amp: 0.25 * a, dec: 0.002, hp: 2000 }); };
  const clap = (t, a = 1) => { [0, 0.011, 0.022].forEach((o, k) => noise(B('clap'), { t: t + o, dur: k === 2 ? 0.2 : 0.012, amp: 0.55 * a, dec: k === 2 ? 0.06 : 0.004, lp: 7000, hp: 900 })); tone(B('clap'), { t, dur: 0.06, f0: 210, type: 'tri', amp: 0.25 * a, dec: 0.02 }); };
  const hat = (t, open = false, a = 1) => noise(B('hat'), { t, dur: open ? 0.2 : 0.05, amp: 0.22 * a, dec: open ? 0.07 : 0.014, hp: 7500, lp: 16000 });
  const shaker = (t, a = 1) => noise(B('hat'), { t, dur: 0.06, amp: 0.1 * a, att: 0.015, dec: 0.02, hp: 5000, lp: 12000 });
  const bass = (t, m, len, a = 1) => { tone(B('bass'), { t, dur: len, f0: mtof(m), type: 'tri', amp: 0.75 * a, att: 0.004, dec: song.bassDec || 0.2, sus: 0.25, rel: 0.03 }); tone(B('bass'), { t, dur: len, f0: mtof(m), amp: 0.5 * a, att: 0.004, dec: 0.3, sus: 0.4, rel: 0.03 }); };
  const mar = (t, m, a, bus2 = 'mar') => marimba(B(bus2), t, mtof(m), a, 0.18);
  const lead = (t, m, len, a = 1) => {
    tone(B('lead'), { t, dur: len, f0: mtof(m), type: song.leadType || 'sq', amp: 0.28 * a, att: 0.006, dec: 0.25, sus: 0.45, rel: 0.04, vibF: 5.8, vibD: 0.12, vibStart: 0.12 });
    tone(B('lead'), { t, dur: len, f0: mtof(m + 12), amp: 0.09 * a, att: 0.006, dec: 0.12, sus: 0.2, rel: 0.04 });
  };
  const pad = (t, notes, len, a = 1) => notes.forEach((m, k) => [-0.07, 0.07].forEach(dt =>
    tone(B('pad'), { t, dur: len, f0: mtof(m + dt), type: 'saw', amp: 0.05 * a, att: song.padAtt || 0.01, dec: len * 0.5, sus: 0.45, rel: 0.06, phase: k * 0.31 + dt })));

  song.compose({ T, kick, clap, hat, shaker, bass, mar, lead, pad, barLen, spb });

  // low-pass the pad bus so saws stay soft
  if (bus.pad) { let y1 = 0, y2 = 0; const a = 1 - Math.exp(-TAU * (song.padLp || 1800) / SR); for (let i = 0; i < bus.pad.length; i++) { y1 += a * (bus.pad[i] - y1); y2 += a * (y1 - y2); bus.pad[i] = y2; } }

  const L = buf(total), R = buf(total), send = buf(total);
  const mix = song.mix;
  for (const name in bus) {
    const [g, pan, sendAmt] = mix[name] || [1, 0, 0];
    const gl = g * Math.cos((pan + 1) * Math.PI / 4) * Math.SQRT2, gr = g * Math.sin((pan + 1) * Math.PI / 4) * Math.SQRT2;
    const s = bus[name];
    for (let i = 0; i < total * SR && i < s.length; i++) { L[i] += s[i] * gl; R[i] += s[i] * gr; send[i] += s[i] * g * sendAmt; }
  }
  const wl = reverb(send, { room: 0.8, damp: 0.4 }), wr = reverb(send, { room: 0.8, damp: 0.4, offset: 23 });
  for (let i = 0; i < L.length; i++) { L[i] += wl[i]; R[i] += wr[i]; }
  // wrap tail onto loop start
  const n = Math.round(loopLen * SR);
  const oL = new Float32Array(n), oR = new Float32Array(n);
  for (let i = 0; i < L.length; i++) { oL[i % n] += L[i]; oR[i % n] += R[i]; }
  // gentle master glue
  for (let i = 0; i < n; i++) { oL[i] = Math.tanh(oL[i] * 0.9); oR[i] = Math.tanh(oR[i] * 0.9); }
  return [oL, oR];
}

// Chords used by the casual tracks (I - V - vi - IV and friends; common-practice harmony).
const CH = {
  C: { root: 36, notes: [60, 64, 67] }, G: { root: 43, notes: [59, 62, 67] }, Am: { root: 45, notes: [60, 64, 69] },
  F: { root: 41, notes: [60, 65, 69] }, Dm: { root: 38, notes: [62, 65, 69] }, E: { root: 40, notes: [59, 64, 68] },
};
const CASUAL_PROG = ['C', 'G', 'Am', 'F', 'C', 'G', 'F', 'G'];
// Original melody (bar, beat, midi, length-in-beats).
const CASUAL_MELODY = [
  [0, 0, 76, .5], [0, .5, 79, .5], [0, 1, 84, 1], [0, 2, 83, .5], [0, 2.5, 79, .5], [0, 3, 76, 1],
  [1, 0, 74, .5], [1, .5, 79, .5], [1, 1, 83, 1], [1, 2, 81, .5], [1, 2.5, 79, 1.5],
  [2, 0, 84, .5], [2, .5, 83, .5], [2, 1, 81, 1], [2, 2, 76, 1], [2, 3, 81, .5], [2, 3.5, 83, .5],
  [3, 0, 84, 1.5], [3, 1.5, 81, .5], [3, 2, 77, 1.5],
  [4, 0, 76, .5], [4, .5, 79, .5], [4, 1, 84, .5], [4, 1.5, 88, .5], [4, 2, 86, 1], [4, 3, 84, 1],
  [5, 0, 83, .5], [5, .5, 86, .5], [5, 1, 79, 1], [5, 2, 83, .5], [5, 2.5, 81, .5], [5, 3, 79, 1],
  [6, 0, 81, .5], [6, .5, 84, .5], [6, 1, 89, 1], [6, 2, 88, .5], [6, 2.5, 86, .5], [6, 3, 84, 1],
  [7, 0, 86, 1], [7, 1, 83, .5], [7, 1.5, 79, .5], [7, 2, 86, 2],
];

function casualCompose(light) {
  return ({ T, kick, clap, hat, shaker, bass, mar, lead, pad }) => {
    for (let bar = 0; bar < 16; bar++) {
      const ch = CH[CASUAL_PROG[bar % 8]], sec = bar < 8 ? 'A' : 'B';
      // drums
      for (let beat = 0; beat < 4; beat++) {
        if (!light) { kick(T(bar, beat), beat % 2 === 0 ? 1 : 0.8); if (beat === 2) kick(T(bar, 2.75), 0.45); if (beat % 2 === 1) clap(T(bar, beat)); }
        else if (beat === 0 || beat === 2) kick(T(bar, beat), 0.55);
        hat(T(bar, beat + 0.5), !light && sec === 'B' && beat === 3, light ? 0.6 : 1);
        if (!light) hat(T(bar, beat), false, 0.45);
        if (sec === 'B' || light) { shaker(T(bar, beat + 0.25), 0.8); shaker(T(bar, beat + 0.75), 0.8); }
      }
      // bass: bouncy root / octave
      const r = ch.root;
      [[0, r, .5], [.5, r + 12, .25], [1, r, .5], [1.5, r + 12, .25], [2, r, .5], [2.5, r + 12, .25], [3, r + 7, .5], [3.5, r + 12, .25]]
        .forEach(([bt, m, l]) => bass(T(bar, bt), m, l * 0.6 * 2, light ? 0.7 : 1));
      // offbeat marimba chord stabs
      for (let beat = 0; beat < 4; beat++) ch.notes.forEach(m => mar(T(bar, beat + 0.5), m + 12, 0.22));
      // section B: rolling marimba arpeggio instead of the lead
      if (sec === 'B') {
        const arp = [0, 1, 2, 1, 0, 2, 1, 2].map(k => ch.notes[k] + 24 - (k === 0 ? 0 : 0));
        arp.forEach((m, k) => mar(T(bar, k * 0.5), m, k % 2 === 0 ? 0.3 : 0.2, 'arp'));
        pad(T(bar, 0), ch.notes, 4 * (60 / (light ? 104 : 124)), 0.8);
      }
    }
    // lead melody in section A (and again an octave down, softer, in light/menu version's B)
    CASUAL_MELODY.forEach(([bar, beat, m, l]) => {
      lead(T(bar, beat), m, l * (60 / (light ? 104 : 124)) * 0.92, light ? 0.8 : 1);
      if (light) mar(T(bar + 8, beat), m, 0.28, 'arp');
    });
  };
}

const casualMix = { kick: [0.9, 0, 0], clap: [0.5, 0.1, 0.18], hat: [0.45, 0.35, 0.05], bass: [0.75, 0, 0], mar: [0.75, -0.3, 0.25], arp: [0.6, 0.3, 0.3], lead: [0.6, 0.05, 0.3], pad: [0.6, -0.15, 0.3] };
writeWav('music_casual', renderSong({ bpm: 124, bars: 16, compose: casualCompose(false), mix: casualMix }), { trim: false, fadeOut: 0, peakDb: -1.5 });
writeWav('music_menu', renderSong({ bpm: 104, bars: 16, compose: casualCompose(true), mix: casualMix, leadType: 'tri' }), { trim: false, fadeOut: 0, peakDb: -1.5 });

// Boss: A minor, 140 BPM, driving 8th-note bass, four-on-the-floor, saw stabs, minor motif.
{
  const PROG = ['Am', 'F', 'G', 'E', 'Am', 'F', 'Dm', 'E'];
  const BOSS_CH = Object.assign({}, CH, { Am: { root: 45, notes: [57, 60, 64] }, F: { root: 41, notes: [57, 60, 65] }, G: { root: 43, notes: [55, 59, 62] }, E: { root: 40, notes: [56, 59, 64] }, Dm: { root: 38, notes: [57, 62, 65] } });
  const MEL = [
    [0, 0, 81, .5], [0, .5, 76, .5], [0, 1, 81, .5], [0, 1.5, 84, .5], [0, 2, 83, .5], [0, 2.5, 81, .5], [0, 3, 76, 1],
    [1, 0, 77, .5], [1, .5, 81, .5], [1, 1, 84, 1], [1, 2, 86, .5], [1, 2.5, 84, .5], [1, 3, 81, 1],
    [2, 0, 79, .5], [2, .5, 83, .5], [2, 1, 86, 1], [2, 2, 88, .5], [2, 2.5, 86, .5], [2, 3, 83, 1],
    [3, 0, 80, 1], [3, 1, 83, 1], [3, 2, 88, 1.5], [3, 3.5, 86, .5],
    [4, 0, 81, .5], [4, .5, 76, .5], [4, 1, 81, .5], [4, 1.5, 84, .5], [4, 2, 83, .5], [4, 2.5, 81, .5], [4, 3, 76, 1],
    [5, 0, 77, .5], [5, .5, 81, .5], [5, 1, 84, 1], [5, 2, 86, .5], [5, 2.5, 84, .5], [5, 3, 81, 1],
    [6, 0, 77, .5], [6, .5, 81, .5], [6, 1, 86, 1], [6, 2, 84, .5], [6, 2.5, 81, .5], [6, 3, 77, 1],
    [7, 0, 88, .5], [7, .5, 86, .5], [7, 1, 84, .5], [7, 1.5, 83, .5], [7, 2, 80, 1], [7, 3, 76, 1],
  ];
  const spb = 60 / 140;
  const compose = ({ T, kick, clap, hat, bass, lead, pad }) => {
    for (let bar = 0; bar < 16; bar++) {
      const ch = BOSS_CH[PROG[bar % 8]], sec = bar < 8 ? 'A' : 'B';
      for (let beat = 0; beat < 4; beat++) {
        kick(T(bar, beat), 1);
        if (beat % 2 === 1) clap(T(bar, beat), 1);
        for (let s = 0; s < 4; s++) hat(T(bar, beat + s * 0.25), s === 2 && sec === 'B', s === 2 ? 1 : 0.55);
      }
      for (let e = 0; e < 8; e++) bass(T(bar, e * 0.5), ch.root + (e % 4 === 3 ? 12 : 0), 0.45, e % 2 === 0 ? 1 : 0.8);
      [0.5, 1.5, 2.5, 3.5].forEach(bt => pad(T(bar, bt), ch.notes.map(m => m + 12), spb * 0.4, 1.4));
      if (sec === 'B') pad(T(bar, 0), ch.notes, spb * 4, 0.9);
    }
    MEL.forEach(([bar, beat, m, l]) => { lead(T(bar, beat), m, l * spb * 0.9, 1); if (bar < 8) lead(T(bar + 8, beat), m - 12, l * spb * 0.9, 0.55); });
  };
  writeWav('music_boss', renderSong({ bpm: 140, bars: 16, compose, bassDec: 0.12, padLp: 2600, mix: { kick: [1, 0, 0], clap: [0.55, 0.1, 0.15], hat: [0.4, 0.35, 0.03], bass: [0.8, 0, 0], lead: [0.55, 0, 0.28], pad: [0.65, -0.2, 0.2] } }), { trim: false, fadeOut: 0, peakDb: -1.5 });
}

// ================================================================ LEVEL 3 EXTRAS (28 Nov 2026)
// Own seed so the sounds above stay byte-identical when this block changes.
seed = 20261128;

// Helicopter rotor loop: blade "whup" thumps (~11 per s) + low engine drone + soft turbine whine.
// Seamless: every periodic part fits the loop length exactly and the noise tail is cross-faded into the head.
{
  const LOOP = 2.4, XF = 0.25, total = LOOP + XF;
  const b = buf(total);
  const BLADE = 11.25;                                   // 27 thumps per loop
  for (let k = 0; k * (1 / BLADE) < total; k++) {
    const t = k / BLADE, acc = k % 2 === 0 ? 1 : 0.78;  // two-blade swing: alternate strong / weak
    noise(b, { t, dur: 0.075, amp: 0.95 * acc, att: 0.004, dec: 0.026, lp0: 900, lp1: 260, lpGlide: 0.05 });
    tone(b, { t, dur: 0.07, f0: 70, f1: 46, glide: 0.05, amp: 0.75 * acc, att: 0.003, dec: 0.03 });
  }
  tone(b, { dur: total, f0: 55, amp: 0.22, att: 0.001, rel: 0.001 });                 // 132 cycles per loop
  tone(b, { dur: total, f0: 110, type: 'tri', amp: 0.08, att: 0.001, rel: 0.001 });
  tone(b, { dur: total, f0: 1250, amp: 0.025, att: 0.001, rel: 0.001 });              // turbine whine
  noise(b, { dur: total, amp: 0.12, att: 0.001, rel: 0.001, lp: 1800, hp: 400 });     // air rush
  saturate(b, 1.3);
  const n = Math.floor(LOOP * SR), x = Math.floor(XF * SR), out = new Float32Array(n);
  for (let i = 0; i < n; i++) out[i] = b[i];
  for (let i = 0; i < x; i++) { const g = i / x; out[i] = b[i] * g + b[n + i] * (1 - g); }
  writeWav('heli_loop', out, { trim: false, fadeOut: 0, peakDb: -2 });
}

// Boss down: huge cartoon "KA-BOOM" + falling growl + a short bright victory sting on top.
{
  const b = buf(2.6);
  tone(b, { dur: 1.2, f0: 120, f1: 28, glide: 0.35, amp: 1, att: 0.002, dec: 0.32 });          // body drop
  noise(b, { dur: 1.6, amp: 0.9, att: 0.003, dec: 0.32, lp0: 5200, lp1: 160, lpGlide: 0.9 });   // blast
  for (let k = 0; k < 30; k++) { const t = rr(0.02, 0.6); noise(b, { t, dur: 0.014, amp: 0.3 * (1 - t / 0.7), dec: 0.004, lp: 9000, hp: 2400 }); }
  tone(b, { t: 0.05, dur: 0.9, f0: 190, f1: 70, glide: 0.8, type: 'saw', amp: 0.28, att: 0.03, dec: 0.4, vibF: 9, vibD: 0.8 }); // growl falls away
  tone(b, { t: 0.55, dur: 0.6, f0: 70, f1: 32, glide: 0.25, amp: 0.7, att: 0.002, dec: 0.18 });  // body hits the ground
  noise(b, { t: 0.55, dur: 0.4, amp: 0.45, dec: 0.09, lp0: 1800, lp1: 200 });
  saturate(b, 1.6);
  const sting = buf(2.6);
  [[76, 0.75], [79, 0.85], [83, 0.95], [88, 1.15]].forEach(([m, t]) => bell(sting, t, mtof(m), 0.32, 0.26));
  marimba(sting, 1.15, mtof(64), 0.35, 0.3);
  addInto(b, withVerb(sting, 0.4), 0.85);
  writeWav('boss_down', withVerb(b, 0.2), { fadeOut: 0.08 });
}

fs.writeFileSync(path.join(OUT, 'CREDITS.txt'),
  'Casual sound set - ORIGINAL WORK, generated procedurally by game/scripts/audio/gen_casual_audio.js\n' +
  'No samples, recordings, loops or presets from any third party were used. Every sound is synthesised\n' +
  'from basic waveforms (sine/triangle/square/saw) and filtered noise; melodies and arrangements are original.\n' +
  'No licence or attribution is required. Re-run the script to regenerate identical files.\n');
console.log('done ->', OUT);
