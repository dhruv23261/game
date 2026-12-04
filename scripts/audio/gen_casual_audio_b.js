// gen_casual_audio_b.js — SOUND SET "B" (Arcade / synth-pop style) for A/B comparison with set A.
// -----------------------------------------------------------------------------
// Same rules as set A: 100% procedural, no samples / presets / third-party audio,
// original melodies -> no licence, credit or copyright risk.
// Same file names as set A so the game can switch sets by folder.
//
// Usage:  node gen_casual_audio_b.js [outDir]
// Default outDir: ../unity/Assets/Resources/Audio/CasualB
// -----------------------------------------------------------------------------
'use strict';
const fs = require('fs');
const path = require('path');

const SR = 44100;
const TAU = Math.PI * 2;
const OUT = process.argv[2] || path.join(__dirname, '../../unity/Assets/Resources/Audio/CasualB');
fs.mkdirSync(OUT, { recursive: true });

// ---------------------------------------------------------------- helpers
let seed = 77001234;
function rnd() { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; }
function rr(a, b) { return a + (b - a) * rnd(); }
function mtof(m) { return 440 * Math.pow(2, (m - 69) / 12); }
function buf(sec) { return new Float32Array(Math.ceil(sec * SR)); }

function wave(type, p) {
  p -= Math.floor(p);
  switch (type) {
    case 'sine': return Math.sin(TAU * p);
    case 'tri': return 1 - 4 * Math.abs(p - 0.5);
    case 'sq': return Math.tanh(Math.sin(TAU * p) * 3.5) * 0.85;
    case 'pulse': { let s = 0; for (let k = 1; k <= 9; k += 2) s += Math.sin(TAU * k * p) / k; s *= 0.9; // band-limited square
      return s + 0.25 * Math.sin(TAU * 2 * p); }                                                     // + a bit of 2nd -> "pulse" colour
    case 'saw': { let s = 0; for (let k = 1; k <= 10; k++) s += Math.sin(TAU * k * p) / k; return s * 0.55; }
  }
  return 0;
}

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

// Saw/pulse through a 2-pole low-pass whose cutoff decays cut0 -> cut1 (classic synth "pluck").
function pluck(b, o) {
  const t = o.t || 0, dur = o.dur, f = o.f, amp = o.amp == null ? 1 : o.amp, type = o.type || 'saw';
  const cut0 = o.cut0 || 5000, cut1 = o.cut1 || 400, fdec = o.fdec || 0.08;
  const att = o.att == null ? 0.002 : o.att, dec = o.dec || 0.2, sus = o.sus || 0, rel = o.rel == null ? 0.02 : o.rel;
  const det = o.detune || 0;
  const s0 = Math.floor(t * SR), n = Math.floor(dur * SR);
  let p1 = rnd(), p2 = rnd(), y1 = 0, y2 = 0;
  for (let i = 0; i < n; i++) {
    const idx = s0 + i; if (idx >= b.length) break;
    const tt = i / SR;
    p1 += f / SR; p2 += f * Math.pow(2, det / 1200) / SR;
    let x = wave(type, p1); if (det) x = (x + wave(type, p2)) * 0.6;
    const fc = cut1 + (cut0 - cut1) * Math.exp(-tt / fdec);
    const a = 1 - Math.exp(-TAU * Math.min(fc, 18000) / SR);
    y1 += a * (x - y1); y2 += a * (y1 - y2);
    let e = tt < att ? tt / att : sus + (1 - sus) * Math.exp(-(tt - att) / dec);
    const rem = dur - tt; if (rem < rel) e *= Math.max(0, rem / rel);
    b[idx] += y2 * e * amp;
  }
}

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

// Glassy chime (different partial set from set A's bell).
function glass(b, t, f, amp, dec) {
  [[1, 1, 1], [2.32, 0.35, 0.5], [4.25, 0.18, 0.3], [6.63, 0.08, 0.18]].forEach(([r, a, d]) => {
    if (f * r < 19000) tone(b, { t, dur: dec * 5, f0: f * r, amp: amp * a, att: 0.001, dec: dec * d, rel: 0.02 });
  });
}
// Electric-piano-ish tone: two slightly detuned sines + soft tine.
function epiano(b, t, f, amp, dur) {
  tone(b, { t, dur, f0: f * 1.0015, amp: amp * 0.6, att: 0.004, dec: 0.9, sus: 0.15, rel: 0.12 });
  tone(b, { t, dur, f0: f * 0.9985, amp: amp * 0.6, att: 0.004, dec: 0.9, sus: 0.15, rel: 0.12 });
  tone(b, { t, dur: Math.min(dur, 0.4), f0: f * 2, amp: amp * 0.18, att: 0.002, dec: 0.15 });
  tone(b, { t, dur: 0.08, f0: f * 7.1, amp: amp * 0.05, att: 0.0005, dec: 0.015 });
}
function woodblock(b, t, f, amp) {
  tone(b, { t, dur: 0.07, f0: f, f1: f * 0.94, amp, att: 0.0005, dec: 0.018 });
  tone(b, { t, dur: 0.03, f0: f * 2.7, amp: amp * 0.25, att: 0.0005, dec: 0.006 });
  noise(b, { t, dur: 0.008, amp: amp * 0.25, dec: 0.002, hp: 3000 });
}

function saturate(b, drive) { for (let i = 0; i < b.length; i++) b[i] = Math.tanh(b[i] * drive) / Math.tanh(drive); }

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
    for (let i = 0; i < out.length; i++) { const bv = line[p]; const x = out[i]; line[p] = x + bv * 0.5; out[i] = bv - x; p = (p + 1) % d; }
  }
  return out;
}
function withVerb(b, mix, opt) { const w = reverb(b, opt); const o = new Float32Array(b.length); for (let i = 0; i < b.length; i++) o[i] = b[i] + w[i] * mix; return o; }
// Short slap echo (arcade feel) — returns new buffer.
function echo(b, delay, fb, mix) {
  const d = Math.floor(delay * SR), o = new Float32Array(b.length), line = new Float32Array(b.length);
  for (let i = 0; i < b.length; i++) { const e = i >= d ? line[i - d] : 0; line[i] = b[i] + e * fb; o[i] = b[i] + e * mix; }
  return o;
}

function writeWav(name, data, { peakDb = -1, trim = true, fadeOut = 0.006 } = {}) {
  const chans = Array.isArray(data) ? data : [data];
  let n = chans[0].length;
  if (trim) {
    let last = 0, pk = 0; const thr = 0.0006;
    for (const c of chans) for (let i = 0; i < n; i++) pk = Math.max(pk, Math.abs(c[i]));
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
    for (let c = 0; c < nc; c++) { const v = Math.max(-1, Math.min(1, chans[c][i] * g * f)); bb.writeInt16LE(Math.round(v * 32767), o); o += 2; }
  }
  fs.writeFileSync(path.join(OUT, name + '.wav'), bb);
  console.log(`${name}.wav  ${(n / SR).toFixed(2)}s  ${nc}ch`);
}

// ================================================================ SFX (set B)
// Kill pop: water-drop "plip" (falling pitch) + tiny pluck — rounder & wetter than set A's upward blup.
for (let i = 1; i <= 6; i++) {
  const b = buf(0.2), top = rr(1250, 1650);
  tone(b, { dur: 0.09, f0: top, f1: top * 0.28, glide: 0.06, amp: 0.9, att: 0.0008, dec: 0.035 });
  tone(b, { t: 0.012, dur: 0.06, f0: top * 0.5, f1: top * 0.75, glide: 0.03, amp: 0.25, att: 0.001, dec: 0.018 });
  tone(b, { dur: 0.05, f0: 150, f1: 90, amp: 0.4, att: 0.001, dec: 0.015 });
  writeWav(`pop_0${i}`, b);
}
// Gate tick: wood block (pitched up per combo in code).
{ const b = buf(0.12); woodblock(b, 0, 1180, 0.9); writeWav('gate_tick', b); }
// Gate power-up: retro rising pulse sweep with stepped arpeggio + glass sparkle.
{
  const b = buf(1.3);
  const steps = [60, 64, 67, 72, 76, 79, 84];
  steps.forEach((m, k) => tone(b, { t: k * 0.032, dur: 0.05, f0: mtof(m + 12), type: 'pulse', amp: 0.28, att: 0.001, dec: 0.04, rel: 0.008 }));
  tone(b, { dur: 0.25, f0: mtof(60), f1: mtof(84), glide: 0.22, type: 'tri', amp: 0.3, att: 0.005, dec: 0.15 });
  glass(b, 0.23, mtof(96), 0.5, 0.25);
  glass(b, 0.27, mtof(103), 0.3, 0.2);
  writeWav('gate_powerup', withVerb(echo(b, 0.09, 0.3, 0.35), 0.2));
}
// Shot: toy blaster "pew" (falling triangle zap) over a short puff.
for (let i = 1; i <= 4; i++) {
  const b = buf(0.14), f = rr(1300, 1600);
  tone(b, { dur: 0.08, f0: f, f1: f * 0.3, glide: 0.06, type: 'tri', amp: 0.6, att: 0.0008, dec: 0.03 });
  tone(b, { dur: 0.08, f0: 160, f1: 70, glide: 0.04, amp: 0.7, att: 0.001, dec: 0.025 });
  noise(b, { dur: 0.03, amp: 0.3, dec: 0.008, lp: 3000, hp: 300 });
  writeWav(`shoot_0${i}`, b);
}
// Heavy shot: fat "bwomp" with pulse zap.
for (let i = 1; i <= 3; i++) {
  const b = buf(0.25), f = rr(900, 1100);
  tone(b, { dur: 0.14, f0: f, f1: f * 0.2, glide: 0.1, type: 'pulse', amp: 0.35, att: 0.001, dec: 0.05 });
  tone(b, { dur: 0.2, f0: 140, f1: 45, glide: 0.08, amp: 1, att: 0.001, dec: 0.06 });
  noise(b, { dur: 0.07, amp: 0.45, dec: 0.02, lp0: 4000, lp1: 600 });
  saturate(b, 1.5);
  writeWav(`shoot_heavy_0${i}`, b);
}
// Hit: glassy "tink".
for (let i = 1; i <= 4; i++) {
  const b = buf(0.12);
  glass(b, 0, rr(1900, 2500), 0.45, 0.03);
  tone(b, { dur: 0.03, f0: 300, f1: 200, amp: 0.4, dec: 0.01 });
  writeWav(`hit_0${i}`, b);
}
// Explosion: round "boomf" with sub drop, soft noise and a confetti glitter tail (no crackle).
for (let i = 1; i <= 3; i++) {
  const b = buf(1.2);
  tone(b, { dur: 0.8, f0: rr(70, 85), f1: 30, glide: 0.3, amp: 1, att: 0.004, dec: 0.25 });
  noise(b, { dur: 0.7, amp: 0.7, att: 0.01, dec: 0.15, lp0: 2500, lp1: 180, lpGlide: 0.4 });
  for (let k = 0; k < 8; k++) glass(b, 0.12 + k * 0.045 + rr(0, 0.02), mtof(96 + Math.floor(rr(0, 12))), 0.08, 0.05);
  saturate(b, 1.6);
  writeWav(`explosion_0${i}`, withVerb(b, 0.2));
}
// Impact: big tom drum.
for (let i = 1; i <= 2; i++) {
  const b = buf(0.7);
  tone(b, { dur: 0.6, f0: rr(110, 125), f1: 60, glide: 0.12, amp: 1, att: 0.001, dec: 0.17 });
  noise(b, { dur: 0.12, amp: 0.45, dec: 0.03, lp: 1500 });
  saturate(b, 1.4);
  writeWav(`impact_0${i}`, withVerb(b, 0.15));
}
// Coin: quick arcade blip run (root, major third, octave) in pulse wave.
[81, 83, 85].forEach((m, k) => {
  const b = buf(0.5);
  [[0, 0], [0.045, 4], [0.09, 12]].forEach(([t, iv]) => tone(b, { t, dur: iv === 12 ? 0.22 : 0.05, f0: mtof(m + iv), type: 'pulse', amp: 0.4, att: 0.001, dec: iv === 12 ? 0.08 : 0.04, rel: 0.01 }));
  writeWav(`coin_0${k + 1}`, echo(b, 0.07, 0.25, 0.25));
});
// Gem: glass-harp glissando up.
[0, 3].forEach((tr, k) => {
  const b = buf(1.2);
  [0, 2, 4, 7, 9, 12, 14].forEach((iv, j) => glass(b, j * 0.028, mtof(84 + tr + iv), 0.5 - j * 0.04, 0.12));
  writeWav(`gem_0${k + 1}`, withVerb(b, 0.4));
});
// UI
{
  let b = buf(0.1); woodblock(b, 0, 1500, 1); writeWav('ui_click', b);
  b = buf(0.1); woodblock(b, 0, 1150, 1); writeWav('ui_click_alt', b);
  b = buf(0.15); woodblock(b, 0, 1300, 0.9); woodblock(b, 0.05, 900, 0.7); writeWav('ui_back', b);
  b = buf(0.3);
  tone(b, { dur: 0.1, f0: 150, f1: 120, type: 'tri', amp: 0.9, dec: 0.05 });
  tone(b, { t: 0.12, dur: 0.12, f0: 140, f1: 105, type: 'tri', amp: 0.9, dec: 0.06 });
  writeWav('ui_error', b);
  b = buf(0.25);
  noise(b, { dur: 0.2, amp: 0.4, att: 0.08, dec: 0.06, lp0: 1200, lp1: 9000, hp: 800 });
  writeWav('ui_open', b);
  b = buf(1.0);
  [72, 76, 79, 84, 88].forEach((m, k) => tone(b, { t: k * 0.05, dur: 0.12, f0: mtof(m), type: 'pulse', amp: 0.3, dec: 0.06 }));
  glass(b, 0.25, mtof(100), 0.35, 0.2);
  writeWav('ui_upgrade', withVerb(b, 0.25));
}
// Hurt: "oof" — triangle pitch bend down + thump.
for (let i = 1; i <= 2; i++) {
  const b = buf(0.3);
  tone(b, { dur: 0.2, f0: rr(420, 470), f1: 160, glide: 0.15, type: 'tri', amp: 0.6, att: 0.005, dec: 0.08 });
  tone(b, { dur: 0.15, f0: 120, f1: 55, amp: 1, dec: 0.05 });
  writeWav(`hurt_0${i}`, b);
}
// Bite: rubbery "gnam" (two pulse snaps).
for (let i = 1; i <= 3; i++) {
  const b = buf(0.22);
  [0, rr(0.07, 0.09)].forEach((t, k) => {
    tone(b, { t, dur: 0.06, f0: rr(380, 440) * (k ? 0.85 : 1), f1: 200, glide: 0.05, type: 'pulse', amp: 0.4, att: 0.002, dec: 0.02 });
    woodblock(b, t, 700, 0.35);
  });
  writeWav(`chomp_0${i}`, b);
}
// Grumble: kazoo-ish "hmmm" (pulse + nasal band).
for (let i = 1; i <= 3; i++) {
  const b = buf(0.6), f = rr(140, 175);
  const raw = buf(0.6);
  tone(raw, { dur: 0.45, f0: f, f1: f * 0.85, type: 'pulse', amp: 0.7, att: 0.03, dec: 0.3, sus: 0.35, rel: 0.1, vibF: 6, vibD: 0.5 });
  let y1 = 0, y2 = 0, hp = 0, hx = 0; const a = 1 - Math.exp(-TAU * 1300 / SR), ha = Math.exp(-TAU * 300 / SR);
  for (let k = 0; k < raw.length; k++) { y1 += a * (raw[k] - y1); y2 += a * (y1 - y2); const h = ha * (hp + y2 - hx); hx = y2; hp = h; b[k] = h; }
  writeWav(`grumble_0${i}`, b);
}
// Boss: three war-drum hits + low synth stab.
{
  const b = buf(2.2);
  [0, 0.22, 0.44].forEach((t, k) => {
    tone(b, { t, dur: 0.6, f0: 95 - k * 8, f1: 45, glide: 0.15, amp: 1, att: 0.001, dec: 0.2 });
    noise(b, { t, dur: 0.15, amp: 0.4, dec: 0.04, lp: 1800 });
  });
  [38, 45, 50].forEach(m => pluck(b, { t: 0.66, dur: 1.4, f: mtof(m), amp: 0.35, cut0: 3000, cut1: 300, fdec: 0.4, dec: 0.6, sus: 0.2, detune: 12 }));
  saturate(b, 1.5);
  writeWav('boss_horn', withVerb(b, 0.3));
}

// ================================================================ JINGLES
function stereoFrom(mono, verbMix) {
  const wl = reverb(mono, { offset: 0 }), wr = reverb(mono, { offset: 23 });
  const L = new Float32Array(mono.length), R = new Float32Array(mono.length);
  for (let i = 0; i < mono.length; i++) { L[i] = mono[i] + wl[i] * verbMix; R[i] = mono[i] + wr[i] * verbMix; }
  return [L, R];
}
// Victory: chiptune fanfare (pulse lead + tri bass + snare roll) — original phrase.
{
  const b = buf(3.0);
  const lead = [[0, 72, .1], [.1, 76, .1], [.2, 79, .1], [.3, 84, .2], [.55, 79, .1], [.65, 84, .1], [.8, 88, .9]];
  lead.forEach(([t, m, d]) => { tone(b, { t, dur: d, f0: mtof(m), type: 'pulse', amp: 0.3, att: 0.002, dec: d * 1.5, sus: 0.6, rel: 0.02, vibF: 7, vibD: d > 0.5 ? 0.15 : 0, vibStart: 0.15 }); });
  [[0, 48], [.3, 55], [.55, 52], [.8, 48]].forEach(([t, m]) => tone(b, { t, dur: t === .8 ? 0.9 : 0.25, f0: mtof(m), type: 'tri', amp: 0.45, dec: 0.3, sus: 0.4 }));
  for (let k = 0; k < 6; k++) noise(b, { t: 0.5 + k * 0.05, dur: 0.05, amp: 0.15 + k * 0.03, dec: 0.02, hp: 1500, lp: 8000 });
  tone(b, { t: 0.8, dur: 0.3, f0: 150, f1: 45, glide: 0.06, amp: 0.8, dec: 0.09 });
  noise(b, { t: 0.8, dur: 1.4, amp: 0.2, dec: 0.4, hp: 6000 });
  [96, 100, 103, 108].forEach((m, k) => glass(b, 1.0 + k * 0.07, mtof(m), 0.2, 0.15));
  writeWav('jingle_victory', stereoFrom(b, 0.3), { fadeOut: 0.05 });
}
// Defeat: slow descending triangle line with a "deflating" bend.
{
  const b = buf(2.8);
  [[0, 67], [.32, 63], [.64, 60]].forEach(([t, m]) => tone(b, { t, dur: 0.28, f0: mtof(m), type: 'tri', amp: 0.5, att: 0.01, dec: 0.3, sus: 0.5 }));
  tone(b, { t: 0.96, dur: 1.2, f0: mtof(55), f1: mtof(50), glide: 1.1, type: 'tri', amp: 0.5, att: 0.01, dec: 0.7, sus: 0.3, rel: 0.3 });
  [43, 50, 55].forEach(m => epiano(b, 0.96, mtof(m), 0.25, 1.6));
  writeWav('jingle_defeat', stereoFrom(b, 0.3), { fadeOut: 0.05 });
}
{ const b = buf(0.9); glass(b, 0, mtof(91), 0.6, 0.2); tone(b, { dur: 0.06, f0: mtof(79), type: 'pulse', amp: 0.25, dec: 0.03 }); writeWav('jingle_star', withVerb(b, 0.35)); }

// ================================================================ MUSIC (set B)
function renderSong(song) {
  const spb = 60 / song.bpm, barLen = spb * 4, loopLen = barLen * song.bars, tail = 2.5;
  const total = loopLen + tail;
  const bus = {}; const B = name => (bus[name] = bus[name] || buf(total));
  const sw = song.swing || 0;                               // swing on off-8ths
  const T = (bar, beat) => { const fr = beat - Math.floor(beat); const s = Math.abs(fr - 0.5) < 1e-6 ? sw * spb : 0; return bar * barLen + beat * spb + s; };

  const ins = {
    kick: (t, a = 1) => { tone(B('kick'), { t, dur: 0.3, f0: 140, f1: 48, glide: 0.045, amp: a, att: 0.001, dec: 0.09 }); },
    snare: (t, a = 1) => { noise(B('snare'), { t, dur: 0.2, amp: 0.55 * a, dec: 0.055, lp: 9000, hp: 1200 }); tone(B('snare'), { t, dur: 0.08, f0: 230, f1: 180, type: 'tri', amp: 0.4 * a, dec: 0.03 }); },
    rim: (t, a = 1) => woodblock(B('snare'), t, 1700, 0.35 * a),
    hat: (t, open = false, a = 1) => noise(B('hat'), { t, dur: open ? 0.18 : 0.04, amp: 0.2 * a, dec: open ? 0.06 : 0.012, hp: 8000, lp: 16000 }),
    bass: (t, m, len, a = 1) => pluck(B('bass'), { t, dur: len, f: mtof(m), amp: 0.7 * a, cut0: song.bassCut || 1600, cut1: 250, fdec: 0.07, dec: 0.25, sus: 0.3, type: 'saw' }),
    arp: (t, m, a = 1) => tone(B('arp'), { t, dur: 0.09, f0: mtof(m), type: 'pulse', amp: 0.13 * a, att: 0.001, dec: 0.05, rel: 0.01 }),
    stab: (t, notes, a = 1) => notes.forEach(m => pluck(B('stab'), { t, dur: 0.3, f: mtof(m), amp: 0.16 * a, cut0: 4500, cut1: 500, fdec: 0.06, dec: 0.12, detune: 9 })),
    ep: (t, notes, len, a = 1) => notes.forEach(m => epiano(B('ep'), t, mtof(m), 0.22 * a, len)),
    lead: (t, m, len, a = 1) => {
      tone(B('lead'), { t, dur: len, f0: mtof(m), type: 'pulse', amp: 0.16 * a, att: 0.005, dec: 0.3, sus: 0.55, rel: 0.04, vibF: 6, vibD: 0.15, vibStart: 0.15 });
      tone(B('lead'), { t, dur: len, f0: mtof(m) * 1.004, type: 'saw', amp: 0.08 * a, att: 0.005, dec: 0.3, sus: 0.5, rel: 0.04 });
    },
    bell: (t, m, a = 1) => glass(B('bell'), t, mtof(m), 0.3 * a, 0.35),
    pad: (t, notes, len, a = 1) => notes.forEach((m, k) => [-0.08, 0.08].forEach(dt =>
      tone(B('pad'), { t, dur: len, f0: mtof(m + dt), type: 'saw', amp: 0.045 * a, att: 0.15, dec: len, sus: 0.6, rel: 0.2, phase: k * 0.29 + dt }))),
    hiss: () => noise(B('hiss'), { t: 0, dur: total, amp: 0.02, lp: 5000, hp: 1500, dec: 0 }),
  };
  song.compose(ins, T, spb);

  if (bus.pad) { let y1 = 0, y2 = 0; const a = 1 - Math.exp(-TAU * 1500 / SR); for (let i = 0; i < bus.pad.length; i++) { y1 += a * (bus.pad[i] - y1); y2 += a * (y1 - y2); bus.pad[i] = y2; } }
  if (bus.arp && song.arpEcho) bus.arp = echo(bus.arp, spb * 0.75, 0.3, 0.35);

  const L = buf(total), R = buf(total), send = buf(total);
  for (const name in bus) {
    const [g, pan, sendAmt] = song.mix[name] || [1, 0, 0];
    const gl = g * Math.cos((pan + 1) * Math.PI / 4) * Math.SQRT2, gr = g * Math.sin((pan + 1) * Math.PI / 4) * Math.SQRT2;
    const s = bus[name];
    for (let i = 0; i < s.length; i++) { L[i] += s[i] * gl; R[i] += s[i] * gr; send[i] += s[i] * g * sendAmt; }
  }
  const wl = reverb(send, { room: 0.82, damp: 0.4 }), wr = reverb(send, { room: 0.82, damp: 0.4, offset: 23 });
  for (let i = 0; i < L.length; i++) { L[i] += wl[i]; R[i] += wr[i]; }
  const n = Math.round(loopLen * SR);
  const oL = new Float32Array(n), oR = new Float32Array(n);
  for (let i = 0; i < L.length; i++) { oL[i % n] += L[i]; oR[i % n] += R[i]; }
  for (let i = 0; i < n; i++) { oL[i] = Math.tanh(oL[i] * 0.9); oR[i] = Math.tanh(oR[i] * 0.9); }
  return [oL, oR];
}

// --- Gameplay track: arcade synth-pop, 128 BPM, vi-IV-I-V in F.
{
  const CH = { Dm: { r: 38, n: [62, 65, 69] }, Bb: { r: 34, n: [62, 65, 70] }, F: { r: 41, n: [60, 65, 69] }, C: { r: 36, n: [60, 64, 67] } };
  const PROG = ['Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C'];
  const MEL = [
    [0, 0, 81, .75], [0, .75, 79, .75], [0, 1.5, 77, .5], [0, 2, 74, 1], [0, 3, 77, .5], [0, 3.5, 79, .5],
    [1, 0, 77, .75], [1, .75, 74, .75], [1, 1.5, 70, .5], [1, 2, 74, 1.5], [1, 3.5, 77, .5],
    [2, 0, 72, .5], [2, .5, 77, .5], [2, 1, 81, 1], [2, 2, 84, .75], [2, 2.75, 81, .75], [2, 3.5, 79, .5],
    [3, 0, 79, 1.5], [3, 1.5, 76, .5], [3, 2, 72, 1], [3, 3, 76, .5], [3, 3.5, 79, .5],
    [4, 0, 81, .5], [4, .5, 86, .5], [4, 1, 84, .5], [4, 1.5, 81, .5], [4, 2, 79, .75], [4, 2.75, 77, .75], [4, 3.5, 74, .5],
    [5, 0, 77, .5], [5, .5, 82, .5], [5, 1, 81, .5], [5, 1.5, 77, .5], [5, 2, 74, 1], [5, 3, 77, .5], [5, 3.5, 81, .5],
    [6, 0, 84, .75], [6, .75, 81, .75], [6, 1.5, 77, .5], [6, 2, 81, .5], [6, 2.5, 84, .5], [6, 3, 89, 1],
    [7, 0, 88, .5], [7, .5, 86, .5], [7, 1, 84, .5], [7, 1.5, 79, .5], [7, 2, 76, 2],
  ];
  const compose = (I, T, spb) => {
    for (let bar = 0; bar < 16; bar++) {
      const ch = CH[PROG[bar % 8]], secB = bar >= 8;
      for (let beat = 0; beat < 4; beat++) {
        I.kick(T(bar, beat), beat === 0 ? 1 : 0.85);
        if (beat % 2 === 1) I.snare(T(bar, beat));
        I.hat(T(bar, beat + 0.5), true, 0.8);
        I.hat(T(bar, beat + 0.25), false, 0.5); I.hat(T(bar, beat + 0.75), false, 0.5);
      }
      [[0, 0, .5], [.75, 0, .4], [1.5, 12, .4], [2, 0, .5], [2.75, 0, .4], [3.5, 7, .4]].forEach(([bt, iv, l]) => I.bass(T(bar, bt), ch.r + iv, l * spb * 2));
      [0, 0.75, 1.5, 2.5, 3.25].forEach(bt => I.stab(T(bar, bt), ch.n, 1));
      const arpN = [0, 1, 2, 1].map(k => ch.n[k] + 24);
      for (let s = 0; s < 16; s++) I.arp(T(bar, s * 0.25), arpN[s % 4] + (s >= 8 ? 12 : 0) * (secB ? 1 : 0), secB ? 1.1 : 0.6);
      if (secB) I.pad(T(bar, 0), ch.n, spb * 4, 1);
    }
    MEL.forEach(([bar, beat, m, l]) => I.lead(T(bar, beat), m, l * spb * 0.92));
  };
  writeWav('music_casual', renderSong({ bpm: 128, bars: 16, compose, arpEcho: true,
    mix: { kick: [0.95, 0, 0], snare: [0.5, 0.05, 0.15], hat: [0.4, 0.3, 0.03], bass: [0.8, 0, 0], stab: [0.6, -0.25, 0.2], arp: [0.5, 0.35, 0.25], lead: [0.6, 0, 0.25], pad: [0.6, -0.2, 0.3] } }),
    { trim: false, fadeOut: 0, peakDb: -1.5 });
}

// --- Menu track: chill lo-fi, 88 BPM, swung, e-piano 7th chords + glass melody.
{
  const CH = [{ r: 41, n: [53, 57, 60, 64] }, { r: 40, n: [52, 55, 59, 62] }, { r: 38, n: [50, 53, 57, 60] }, { r: 36, n: [48, 52, 55, 59] }];
  const MEL = [
    [0, 0, 76, 1], [0, 1.5, 79, .5], [0, 2, 77, 2],
    [1, 0, 76, 1], [1, 1, 74, 1], [1, 2, 71, 2],
    [2, 0, 72, 1], [2, 1.5, 74, .5], [2, 2, 77, 1], [2, 3, 76, 1],
    [3, 0, 74, 2], [3, 2, 71, 1], [3, 3, 67, 1],
  ];
  const compose = (I, T, spb) => {
    I.hiss();
    for (let bar = 0; bar < 16; bar++) {
      const ch = CH[bar % 4];
      I.kick(T(bar, 0), 0.7); I.kick(T(bar, 2.5), 0.5);
      I.rim(T(bar, 1)); I.rim(T(bar, 3));
      for (let e = 0; e < 8; e++) I.hat(T(bar, e * 0.5), false, e % 2 ? 0.35 : 0.55);
      I.bass(T(bar, 0), ch.r, spb * 1.6, 0.8); I.bass(T(bar, 2.5), ch.r + 7, spb * 1.2, 0.6);
      I.ep(T(bar, 0), ch.n, spb * 2.2, 1); I.ep(T(bar, 2.5), ch.n.slice(1), spb * 1.4, 0.6);
    }
    for (const off of [4, 12]) MEL.forEach(([bar, beat, m, l]) => I.bell(T(bar + off, beat), m + 12, 0.8));
  };
  writeWav('music_menu', renderSong({ bpm: 88, bars: 16, swing: 0.12, bassCut: 900, compose,
    mix: { kick: [0.8, 0, 0], snare: [0.6, 0.15, 0.1], hat: [0.3, 0.3, 0.02], bass: [0.75, 0, 0], ep: [0.85, -0.1, 0.25], bell: [0.55, 0.2, 0.4], hiss: [1, 0, 0] } }),
    { trim: false, fadeOut: 0, peakDb: -1.5 });
}

// --- Boss track: driving D minor, 150 BPM.
{
  const CH = { Dm: { r: 38, n: [62, 65, 69] }, Bb: { r: 34, n: [62, 65, 70] }, C: { r: 36, n: [60, 64, 67] }, A: { r: 45, n: [57, 61, 64] } };
  const PROG = ['Dm', 'Bb', 'C', 'A', 'Dm', 'Bb', 'C', 'A'];
  const MEL = [
    [0, 0, 74, .5], [0, .5, 77, .5], [0, 1, 81, .5], [0, 1.5, 77, .5], [0, 2, 86, 1], [0, 3, 84, .5], [0, 3.5, 81, .5],
    [1, 0, 82, 1], [1, 1, 81, .5], [1, 1.5, 77, .5], [1, 2, 74, 1], [1, 3, 77, 1],
    [2, 0, 79, .5], [2, .5, 84, .5], [2, 1, 88, 1], [2, 2, 86, .5], [2, 2.5, 84, .5], [2, 3, 79, 1],
    [3, 0, 81, 1], [3, 1, 85, 1], [3, 2, 88, 1.5], [3, 3.5, 85, .5],
    [4, 0, 74, .5], [4, .5, 77, .5], [4, 1, 81, .5], [4, 1.5, 77, .5], [4, 2, 86, 1], [4, 3, 84, .5], [4, 3.5, 81, .5],
    [5, 0, 82, 1], [5, 1, 81, .5], [5, 1.5, 77, .5], [5, 2, 74, 1], [5, 3, 77, 1],
    [6, 0, 79, .5], [6, .5, 84, .5], [6, 1, 88, 1], [6, 2, 86, .5], [6, 2.5, 84, .5], [6, 3, 79, 1],
    [7, 0, 88, .5], [7, .5, 85, .5], [7, 1, 81, .5], [7, 1.5, 79, .5], [7, 2, 77, .5], [7, 2.5, 76, .5], [7, 3, 73, 1],
  ];
  const compose = (I, T, spb) => {
    for (let bar = 0; bar < 16; bar++) {
      const ch = CH[PROG[bar % 8]], secB = bar >= 8;
      for (let beat = 0; beat < 4; beat++) {
        I.kick(T(bar, beat), 1); if (secB) I.kick(T(bar, beat + 0.75), 0.4);
        if (beat % 2 === 1) I.snare(T(bar, beat), 1.1);
        for (let s = 0; s < 4; s++) I.hat(T(bar, beat + s * 0.25), s === 2, s === 2 ? 0.9 : 0.5);
      }
      if (bar % 4 === 3) for (let s = 0; s < 4; s++) I.snare(T(bar, 3 + s * 0.25), 0.4 + s * 0.15);   // fill
      for (let e = 0; e < 8; e++) I.bass(T(bar, e * 0.5), ch.r + (e % 2 ? 12 : 0), spb * 0.45, e % 2 ? 0.75 : 1);
      const arpN = [0, 1, 2, 1].map(k => ch.n[k] + 12);
      for (let s = 0; s < 16; s++) I.arp(T(bar, s * 0.25), arpN[s % 4] + (s % 8 >= 4 ? 12 : 0), 0.9);
      [0.5, 1.5, 2.5, 3.5].forEach(bt => I.stab(T(bar, bt), ch.n, 0.9));
      if (secB) I.pad(T(bar, 0), ch.n.map(m => m - 12), spb * 4, 1.2);
    }
    MEL.forEach(([bar, beat, m, l]) => I.lead(T(bar, beat), m, l * spb * 0.9));
  };
  writeWav('music_boss', renderSong({ bpm: 150, bars: 16, compose, bassCut: 2200,
    mix: { kick: [1, 0, 0], snare: [0.55, 0.05, 0.12], hat: [0.35, 0.3, 0.02], bass: [0.85, 0, 0], arp: [0.4, 0.35, 0.2], stab: [0.5, -0.3, 0.15], lead: [0.55, 0, 0.22], pad: [0.6, -0.15, 0.25] } }),
    { trim: false, fadeOut: 0, peakDb: -1.5 });
}

fs.writeFileSync(path.join(OUT, 'CREDITS.txt'),
  'Casual sound set B (arcade / synth-pop) - ORIGINAL WORK, generated procedurally by game/scripts/audio/gen_casual_audio_b.js\n' +
  'No samples, recordings, loops or presets from any third party were used. Melodies and arrangements are original.\n' +
  'No licence or attribution is required.\n');
console.log('done ->', OUT);
