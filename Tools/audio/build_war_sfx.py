"""The war's sounds, built offline: explosions, the heavy guns, rockets in flight, bombs coming down.

    python -I Tools/audio/build_war_sfx.py [--out Assets/Resources/Audio/Ordnance] [--textures D:/Alkarama/audio_audit]
                                           [--only blast_rpg] [--report D:/Alkarama/audio_audit/war_sfx_report.txt]

48 kHz mono 16-bit WAV (TPDF-dithered), each one mastered and MEASURED before it is written; Unity encodes them
once (Vorbis) on import. Nothing is downloaded: every sound is built here from physical models, and three CC0
recordings already in the project (Resources/Audio/blast_big, blast_far, blast_mine - see CREDITS.txt) are mixed in
underneath as texture. Everything is deterministic (fixed seeds), so a rebuild gives the same files.

An explosion is five layers (a separate set for each kind, 3-4 takes each, and a far version):
  1 the shock front      a Friedlander N-wave (sharp positive phase, longer shallow negative phase) built at 192 kHz
                         with a 50 us rise, saturated a little and band-limited down to 48 kHz - the slap, not a click
  2 the seismic punch    a sine falling 90-130 Hz -> 20-60 Hz with a 2nd harmonic for small speakers; 22 Hz high-pass
  3 the gas              turbulent roar: noise shaped frame by frame (STFT) by a moving band with organic flutter
  4 the street           a synthetic concrete-street impulse response: slapbacks at ~70 / 135 / 240 ms, near scatter,
                         a diffuse tail decaying faster in the highs (RT60 2-4 s); far takes roll for seconds under 350 Hz
  5 debris & shrapnel    separate files (debris_rain_*, shrapnel_zip_*) the game plays on top of close and mid blasts
Kinds: grenade, rpg (PG-7 HEAT: torn metal), he30 (30 mm HE), mine (buried: soil and stones), carbomb (two stages:
the charge, then the fuel 0.35 s later, sheet metal tearing, heavy debris), airstrike (ground shock then air blast,
a seismic tail of 5 s), s8 (the Mi-24's 80 mm rocket).
Guns and flight: cannon_30mm (BTR 2A42), autocannon_23mm (ZU-23-2), hmg_145 (KPV) close and far; rpg_launch
(the booster's THOOM, the backblast, the sustainer's POP and roar going away); rocket_motor_loop (for Unity's own
Doppler on a flying rocket); rocket_flyby (a pass baked with real Doppler); shell_incoming (a bomb's whistle and
the air tearing, 0.8-1.4 s); slap_concrete (one reflection, for the game's own slapbacks); tinnitus.
"""
import os, sys, json, struct, argparse, subprocess
import numpy as np
from scipy import signal

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import measure_sfx as M

SR = 48000
CEILING_DB = -1.0          # true peak of every file (the gate is -0.5; 0.5 dB kept for Unity's Vorbis encode)


# ---------------------------------------------------------------------------------------------------- basics
def N(sec): return max(1, int(round(sec * SR)))
def ts(n, sr=SR): return np.arange(n) / sr
def sos(kind, f, order=2, sr=SR): return signal.butter(order, f, kind, fs=sr, output="sos")
def lp(x, f, o=2): return signal.sosfilt(sos("low", min(f, SR * 0.45), o), x)
def hp(x, f, o=2): return signal.sosfilt(sos("high", f, o), x)
def bp(x, lo, hi, o=2): return signal.sosfilt(sos("band", [lo, min(hi, SR * 0.45)], o), x)
def smooth01(x): x = np.clip(x, 0, 1); return x * x * (3 - 2 * x)


def place(dst, src, at, g=1.0):
    i = int(round(at * SR))
    if i < 0: src, i = src[-i:], 0
    if i >= len(dst) or len(src) == 0: return
    m = min(len(src), len(dst) - i); dst[i:i + m] += src[:m] * g


def fade(x, fin=0.0005, fout=0.12):
    a, b = N(fin), N(fout)
    if a > 1: x[:a] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
    if b > 1: x[-b:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(b) / b)
    return x


def rms(x): return float(np.sqrt(np.mean(x * x)) + 1e-12)


def tail_off(x, part=0.25):
    """A layer dies away to its end - never cut (a hard edge is heard, and seen in the spectrogram)."""
    n = max(2, int(len(x) * part)); x = x.copy(); x[-n:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(n) / n); return x


def loud(x, win=0.05):
    """Short-term power at its loudest (a 50 ms window): layers are balanced by what the ear gets, not by peak."""
    n = N(win); p = np.convolve(x * x, np.ones(n) / n, mode="valid") if len(x) > n else np.array([np.mean(x * x)])
    return float(np.sqrt(np.max(p)) + 1e-12)


def by_power(x): return x / loud(x)


def tame(x, crest_max):
    """Soft-knee peak control for noise-like sounds whose spikes would leave them too quiet once mastered."""
    for _ in range(12):
        r = M.measure(x[:, None], SR)
        if r["crest"] <= crest_max: break
        pk = np.max(np.abs(x)); k = 1.0 / (pk * 0.55)
        x = np.tanh(k * x) / k
    return x


# ---------------------------------------------------------------------------------------------------- layer 1
def nwave(rng, td_ms, b=1.0, hf=0.35, sat=1.6, lpf=None, tail=6.0):
    """Friedlander blast wave p(t) = (1 - t/td) e^(-b t/td): built 4x over, a 50 us rise, the turbulent front's
    high-frequency grain on top, gently saturated, then band-limited to 48 kHz (no aliasing, no digital click)."""
    os_, fs = 4, SR * 4
    td = td_ms / 1000.0; n = int((td * tail + 0.006) * fs); t = np.arange(n) / fs
    p = (1 - t / td) * np.exp(-b * t / td)
    r = max(2, int(50e-6 * fs)); p[:r] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(r) / r)
    g = rng.standard_normal(n); g = signal.sosfilt(sos("high", 2500, 2, fs), g)
    g *= np.exp(-t / (td * 1.4)) * (t < td * 4)
    p = p + hf * g / (np.max(np.abs(g)) + 1e-9)
    p = np.tanh(sat * p) / np.tanh(sat)
    y = signal.resample_poly(p, 1, os_)
    if lpf: y = lp(y, lpf, 2)
    return y


# ---------------------------------------------------------------------------------------------------- layer 2
def sub_sweep(f0, f1, tau, dur, decay, att=0.003, h2=0.2):
    n = N(dur); t = ts(n)
    f = f1 + (f0 - f1) * np.exp(-t / tau)
    ph = 2 * np.pi * np.cumsum(f) / SR
    env = np.exp(-t / decay) * smooth01(t / att)
    return (np.sin(ph) + h2 * np.sin(2 * ph + 0.4)) * env


# ---------------------------------------------------------------------------------------------------- layer 3
def roar(rng, dur, c0, c1, tauc, width, att, decay, jit=0.55, floor=0.06, swell=0.0, nper=1024):
    """Turbulent gas: white noise reshaped frame by frame - a log-normal band whose centre falls from c0 to c1,
    an envelope, and a flutter of its own in each of 8 bands (not a static filtered noise)."""
    n = N(dur); x = rng.standard_normal(n)
    hop = nper // 4          # zero boundaries both ways: the window never divides by ~0 at the ends (no spike)
    f, tt, Z = signal.stft(x, SR, nperseg=nper, noverlap=nper - hop, boundary="zeros", padded=True)
    F = np.maximum(f, 5.0)[:, None]; T = tt[None, :]
    c = c1 + (c0 - c1) * np.exp(-T / tauc)
    mask = np.exp(-0.5 * (np.log(F / c) / width) ** 2) + floor * np.clip(c / F, 0, 1) ** 0.5
    env = smooth01(T / att) * np.exp(-T / decay) * (1 + swell * np.exp(-((T - decay * 0.6) / (decay * 0.4)) ** 2))
    cent = np.geomspace(40, 9000, 8); fr = tt.size
    J = rng.standard_normal((8, fr)); k = np.ones(7) / 7
    J = np.array([np.convolve(j, k, mode="same") for j in J]); J /= (np.std(J) + 1e-9)
    li = np.interp(np.log(F[:, 0]), np.log(cent), np.arange(8))
    lo = np.floor(li).astype(int).clip(0, 7); hi = (lo + 1).clip(0, 7); w = (li - lo)[:, None]
    Jf = J[lo] * (1 - w) + J[hi] * w
    mask = mask * env * np.clip(1 + jit * Jf, 0.05, None)
    _, y = signal.istft(Z * mask, SR, nperseg=nper, noverlap=nper - hop, boundary=True)
    y = tail_off(y[:n])
    return y / (np.max(np.abs(y)) + 1e-9)


def metal_tear(rng, dur, parts=9, lo=260, hi=2600, glide=-0.14, dmin=0.12, dmax=0.8, onset=0.06, grind=0.7):
    """Sheet metal and the casing tearing: inharmonic partials bending down, chattered by stick-slip."""
    n = N(dur); t = ts(n); y = np.zeros(n)
    for _ in range(parts):
        f = rng.uniform(lo, hi); d = rng.uniform(dmin, dmax); t0 = rng.uniform(0, onset)
        ff = f * (1 + glide * (1 - np.exp(-np.maximum(t - t0, 0) / 0.35)))
        ph = 2 * np.pi * np.cumsum(ff) / SR + rng.uniform(0, 6.28)
        e = np.exp(-np.maximum(t - t0, 0) / d) * (t >= t0)
        y += np.sin(ph) * e * rng.uniform(0.4, 1.0)
    am = np.abs(lp(rng.standard_normal(n), rng.uniform(25, 70), 2)); am /= (np.max(am) + 1e-9)
    y *= (1 - grind) + grind * am
    y += 0.3 * bp(rng.standard_normal(n), lo, hi) * np.exp(-t / (dmax * 0.4))
    y = tail_off(y)
    return y / (np.max(np.abs(y)) + 1e-9)


# ---------------------------------------------------------------------------------------------------- layer 4
def reflection(rng, lo=140, hi=4200):
    """One reflection off rendered concrete: a short band-limited, slightly smeared impulse."""
    k = np.zeros(N(0.012)); k[0] = 1; k[1:] = rng.standard_normal(len(k) - 1) * 0.08 * np.exp(-ts(len(k) - 1) / 0.002)
    return bp(k, lo, hi, 2)


def urban_ir(rng, rt60=2.6, early=((0.070, 0.42), (0.135, 0.30), (0.240, 0.22)), scatter=12, tail=0.16, hf_rt=0.45):
    """A Mediterranean concrete street: the ground and the near walls in the first tens of ms, the three facades'
    slapbacks, a few further off, then a diffuse tail decaying faster in the highs (air and plaster)."""
    L = rt60 * 1.05 + 0.3; ir = np.zeros(N(L))
    for (t, g) in early:
        place(ir, reflection(rng), t + rng.uniform(-0.006, 0.006), g * rng.uniform(0.85, 1.1))
    for _ in range(scatter):
        place(ir, reflection(rng, 100, 6000), rng.uniform(0.008, 0.05), rng.uniform(0.08, 0.25))
    for _ in range(scatter // 2):
        t = rng.uniform(0.3, 0.75); place(ir, reflection(rng, 120, 2500), t, rng.uniform(0.05, 0.16) * np.exp(-t / 0.6))
    n = len(ir); t = ts(n); noise = rng.standard_normal(n)
    on = smooth01((t - 0.02) / 0.08)
    for (lo, hi, k) in ((30, 250, 1.0), (250, 1200, 0.8), (1200, 4000, 0.55), (4000, 12000, hf_rt * 0.7)):
        rt = rt60 * k; ir += tail * bp(noise, lo, hi) * np.exp(-6.91 * t / rt) * on * (1.0 if lo < 4000 else 0.5)
    return ir


def rolling_ir(rng, length=4.0, n_ref=26, rt60=4.2, lpf=330):
    """Far off: the blast comes back off the town and the ground for seconds - a rolling thunder under ~350 Hz."""
    ir = np.zeros(N(length))
    ts_ = np.sort(rng.uniform(0.12, length * 0.8, n_ref))
    for t in ts_:
        place(ir, reflection(rng, 40, 900), t, rng.uniform(0.35, 1.0) * np.exp(-t / (rt60 * 0.32)))
    t = ts(len(ir)); ir += 0.05 * lp(rng.standard_normal(len(ir)), lpf, 2) * np.exp(-6.91 * t / rt60) * smooth01(t / 0.3)
    return lp(ir, lpf, 2)


# ---------------------------------------------------------------------------------------------------- layer 5
def grain(rng, kind):
    if kind == "gravel":
        L = rng.uniform(0.003, 0.012); n = N(L); x = rng.standard_normal(n) * np.exp(-ts(n) / (L * 0.3))
        c = rng.uniform(1800, 6500); return bp(x, c * 0.6, c * 1.5)
    if kind == "dirt":
        L = rng.uniform(0.002, 0.007); n = N(L); return lp(rng.standard_normal(n) * np.exp(-ts(n) / (L * 0.4)), 3200)
    if kind == "stone":
        L = rng.uniform(0.025, 0.07); n = N(L); t = ts(n)
        x = bp(rng.standard_normal(n), 300, 2200) * np.exp(-t / 0.006)
        for _ in range(2): x += 0.6 * np.sin(2 * np.pi * rng.uniform(420, 1500) * t) * np.exp(-t / rng.uniform(0.008, 0.02))
        return x
    if kind == "chunk":
        L = rng.uniform(0.08, 0.18); n = N(L); t = ts(n)
        return np.sin(2 * np.pi * rng.uniform(80, 210) * t) * np.exp(-t / 0.03) + 0.7 * lp(rng.standard_normal(n), 900) * np.exp(-t / 0.012)
    if kind == "glass":
        L = rng.uniform(0.08, 0.3); n = N(L); t = ts(n); x = hp(rng.standard_normal(n), 3000) * np.exp(-t / 0.002) * 0.6
        for _ in range(4): x += np.sin(2 * np.pi * rng.uniform(2200, 7500) * t) * np.exp(-t / rng.uniform(0.03, 0.18)) * rng.uniform(0.3, 1)
        return x
    if kind == "metal":
        L = rng.uniform(0.15, 0.5); n = N(L); t = ts(n); x = bp(rng.standard_normal(n), 400, 4000) * np.exp(-t / 0.004)
        for _ in range(5): x += np.sin(2 * np.pi * rng.uniform(350, 2600) * t) * np.exp(-t / rng.uniform(0.06, 0.35)) * rng.uniform(0.3, 1)
        return x
    raise ValueError(kind)


def debris(rng, dur, mix, start=0.12, peak=0.9, bed=0.25, bed_lp=4500):
    """Earth, stone, concrete, glass and metal coming back down: each piece its own grain, timed by its flight (a
    gamma spread peaking ~0.9 s after the blast), the small ones a hiss of sand underneath."""
    out = np.zeros(N(dur)); dens = np.zeros(N(dur)); T = dur - 0.15
    for kind, (count, gain) in mix.items():
        for _ in range(count):
            t = start + rng.gamma(2.4, max(0.05, (peak - start) / 1.4))
            if t > T: continue
            g = gain * rng.lognormal(0, 0.45) * np.exp(-max(0, t - peak) / 1.4)
            place(out, grain(rng, kind), t, g); place(dens, np.ones(N(0.05)), t, g)
    if bed > 0:
        d = np.convolve(dens, np.ones(N(0.12)) / N(0.12), mode="same"); d /= (np.max(d) + 1e-9)
        out += bed * lp(rng.standard_normal(len(out)), bed_lp, 2) * d * np.max(np.abs(out) + 1e-9)
    return out


def zip_(rng):
    """One fragment going past: a narrow band of noise falling in pitch (Doppler) as it goes by."""
    L = rng.uniform(0.06, 0.16); n = N(L); t = ts(n); u = t / L
    f0 = rng.uniform(2400, 4600); f = f0 * (1.12 - (1.12 - rng.uniform(0.55, 0.75)) * smooth01(u))
    car = np.sin(2 * np.pi * np.cumsum(f) / SR); nb = lp(rng.standard_normal(n), rng.uniform(250, 600), 2)
    y = car * nb * np.sin(np.pi * u) ** 1.5
    if rng.uniform() < 0.35:   # a big tumbling piece: a whirr
        y += 0.5 * car * np.abs(np.sin(2 * np.pi * rng.uniform(60, 180) * t)) * np.sin(np.pi * u)
    return y


def shrapnel(rng, dur=0.6, count=(7, 13)):
    out = np.zeros(N(dur))
    for _ in range(rng.integers(*count)):
        place(out, zip_(rng), rng.uniform(0.0, 0.32), rng.lognormal(0, 0.4))
    return out


# ---------------------------------------------------------------------------------------------------- textures (CC0)
TEX = {}


def load_textures(tex_dir, project):
    rs = lambda x, r: x if r == SR else signal.resample_poly(x, 160, 147) if r == 44100 else signal.resample_poly(x, SR, int(r))
    for name in ("blast_big", "blast_far", "blast_mine"):
        x = None
        npy = os.path.join(tex_dir, name + ".npy")
        if os.path.exists(npy):
            r = int(float(open(os.path.join(tex_dir, name + ".rate")).read())); x = np.load(npy).astype(np.float64)
        elif name == "blast_mine":
            x, r = M.read_wav(os.path.join(project, "Assets/Resources/Audio/blast_mine.wav"))
        if x is None:
            print(f"  (texture {name} not decoded - run Tools/audio/decode_with_blender.py; built without it)"); continue
        m = x.mean(axis=1) if x.ndim > 1 else x
        m = rs(m, r); e = M.envelope(m, SR, 1.0); on = int(np.argmax(e))     # aligned on its own front: one detonation, one front
        m = m[max(0, on - N(0.0015)):].copy(); f = N(0.0015); m[:f] *= np.linspace(0, 1, f)
        TEX[name] = m / (np.max(np.abs(m)) + 1e-9)


def tex(rng, name, dur, hpf=None, lpf=None, pitch=(0.92, 1.06)):
    if name not in TEX: return np.zeros(N(dur))
    x = TEX[name]; p = rng.uniform(*pitch)
    x = x[N(rng.uniform(0.0, 0.15)):]          # each take from its own point in the recording: never the same body twice
    up, down = int(round(1000 / p)), 1000
    y = signal.resample_poly(x, up, down)[:N(dur)]
    if hpf: y = hp(y, hpf, 2)
    if lpf: y = lp(y, lpf, 2)
    out = np.zeros(N(dur)); out[:len(y)] = y
    return out / (np.max(np.abs(out)) + 1e-9)


# ---------------------------------------------------------------------------------------------------- the kinds
# crack: N-wave (td ms range, b, hf grain, saturation, low-pass of the front for buried charges)
# sub:   (f0 range, f1, glide tau, duration, decay) ; roar: (dur, c0, c1, tau, width, attack, decay, swell)
KINDS = {
    "grenade":   dict(td=(1.3, 1.8), b=0.9, hf=0.35, sat=1.7, crack_lp=7000, crack=1.15,          # a frag grenade on the ground: WHUMP-crack, dirty
                      sub=((100, 115), 42, 0.05, 0.5, 0.12), subg=0.8, roar=(0.9, 800, 200, 0.06, 0.95, 0.004, 0.13, 0.0), roarg=1.0,
                      metal=None, tex=("blast_mine", 0.75, 160, None), tex_decay=0.3, spray=dict(dur=0.5, lo=500, hi=3200, decay=0.13, g=0.55), rt=3.0, wet=0.6, close_len=3.2, far_len=3.6, far_rt=3.2, far_lp=420),
    "rpg":       dict(td=(1.2, 1.5), b=0.95, hf=0.8, sat=1.9, crack_lp=None, crack=1.0,       # PG-7V: a shaped charge - a sharp ringing crack
                      sub=((110, 125), 48, 0.05, 0.5, 0.12), subg=0.6, roar=(1.0, 1500, 380, 0.05, 0.95, 0.004, 0.2, 0.0), roarg=1.3,
                      metal=dict(dur=1.6, g=1.0, lo=1100, hi=4800, dmin=0.5, dmax=1.0), tex=("blast_big", 0.25, 500, None), rt=3.1, wet=0.42, close_len=3.4, far_len=4.0, far_rt=3.6, far_lp=420),
    "he30":      dict(td=(0.8, 1.1), b=1.0, hf=0.5, sat=1.8, crack_lp=None, crack=1.0,
                      sub=((125, 140), 62, 0.03, 0.4, 0.08), subg=0.6, roar=(0.8, 2400, 520, 0.05, 0.9, 0.003, 0.15, 0.0), roarg=1.0,
                      metal=None, frag=dict(count=10, window=0.12, g=0.35), tex=None, rt=3.0, wet=0.75, close_len=3.0, far_len=3.0, far_rt=2.8, far_lp=480),
    "mine":      dict(td=(2.8, 3.6), b=0.8, hf=0.2, sat=1.5, crack_lp=3500, crack=0.95,                      # buried: the soil takes the highs, the ground the weight
                      sub=((80, 90), 26, 0.12, 1.1, 0.24), subg=1.0, roar=(1.6, 700, 150, 0.16, 1.05, 0.008, 0.32, 0.25), roarg=1.0,
                      metal=None, tex=("blast_mine", 0.45, 140, 2500), spray=dict(dur=1.2, lo=300, hi=1800, decay=0.3, g=0.45), vent=dict(at=0.025, dur=0.9, c0=600, c1=170, g=0.8),
                      rt=3.0, wet=0.5, close_len=3.8, far_len=4.4, far_rt=3.8, far_lp=380),
    "carbomb":   dict(td=(6.0, 8.5), b=0.75, hf=0.4, sat=1.9, crack_lp=None, crack=1.8,
                      sub=((78, 86), 24, 0.2, 1.5, 0.25), subg=0.6, roar=(2.2, 800, 160, 0.3, 1.1, 0.02, 0.35, 0.3), roarg=1.0,
                      metal=dict(dur=2.4, g=0.5, lo=180, hi=2200, dmax=0.5, onset=0.5), fuel=dict(at=0.35, dur=2.4, c0=520, c1=140, g=0.6),
                      tex=("blast_big", 0.6, 110, None), tex_decay=0.38, rt=2.8, wet=0.32, close_len=5.0, far_len=6.0, far_rt=5.0, far_lp=330),
    "airstrike": dict(td=(8.0, 11.0), b=0.7, hf=0.35, sat=2.0, crack_lp=None, crack=1.8,
                      sub=((68, 76), 22, 0.25, 2.0, 0.3), subg=0.7, roar=(2.8, 700, 130, 0.4, 1.15, 0.025, 0.45, 0.3), roarg=1.0,
                      metal=None, ground=dict(lead=0.045, g=0.06), tex=("blast_big", 0.5, 90, None), tex_decay=0.7, rt=3.0, wet=0.34, close_len=5.6, far_len=6.5, far_rt=5.5, far_lp=320),
    "s8":        dict(td=(2.6, 3.2), b=0.8, hf=0.4, sat=1.8, crack_lp=None, crack=1.35,      # S-8 HE-frag: a rounder, darker boom
                      sub=((84, 94), 28, 0.09, 1.0, 0.22), subg=0.9, roar=(1.6, 1200, 210, 0.14, 1.05, 0.006, 0.3, 0.15), roarg=1.0,
                      metal=None, frag=dict(count=28, window=0.25, g=0.5), tex=("blast_big", 0.5, 160, None), tex_decay=0.5, rt=2.8, wet=0.34, close_len=3.6, far_len=4.2, far_rt=3.8, far_lp=380),
}
CLOSE_TAKES, FAR_TAKES = 4, 3


def blast_dry(rng, k, crack_gain, body_gain, round_at=1.5):
    """Layers 1-3 (and the kind's own): returns (dry, crack_only)."""
    L = k["close_len"]; dry = np.zeros(N(L)); crack = np.zeros(N(L))
    t0 = 0.0
    if "ground" in k:      # the ground shock comes through the earth first
        g = k["ground"]; gs = sub_sweep(48, 28, 0.05, 0.5, 0.09, att=0.006, h2=0.1) + 0.4 * lp(rng.standard_normal(N(0.5)), 160) * np.exp(-ts(N(0.5)) / 0.05)
        place(dry, by_power(gs), 0.0, g["g"] * body_gain); t0 = g["lead"]
    c = nwave(rng, rng.uniform(*k["td"]), b=k["b"], hf=k["hf"], sat=k["sat"], lpf=k["crack_lp"])
    place(crack, c, t0, k["crack"] * crack_gain)
    zn = N(0.03); big = k["td"][0] >= 6.0
    z = hp(rng.standard_normal(zn), 1800, 2) * np.exp(-ts(zn) / (0.006 if big else 0.004))     # the front's sizzle: a few ms, not a tail
    place(crack, z / np.max(np.abs(z)), t0 + 0.0003, 0.32 * k["crack"] * crack_gain)
    f0r, f1, tau, sd, dec = k["sub"]
    place(dry, by_power(sub_sweep(rng.uniform(*f0r), f1 * rng.uniform(0.92, 1.08), tau * rng.uniform(0.85, 1.15), sd, dec * rng.uniform(0.9, 1.1))), t0 + 0.0008, k["subg"] * body_gain)
    rd, c0, c1, tc, w, at, de, sw = k["roar"]
    place(dry, by_power(roar(rng, rd, c0 * rng.uniform(0.85, 1.15), c1 * rng.uniform(0.85, 1.15), tc, w, max(at, 0.007), de, swell=sw)), t0 + 0.0015, k["roarg"] * body_gain)
    if "fuel" in k:        # the car's fuel going up after the charge: a slower, darker whoomph
        f = k["fuel"]; fd = f.get("decay", 0.45)
        fr = roar(rng, f["dur"], f["c0"], f["c1"], 0.6, 1.2, 0.09, fd, jit=0.7, swell=0.6)
        fr = fr + 0.5 * sub_sweep(60, 30, 0.3, f["dur"], fd * 0.85, att=0.06)
        place(dry, by_power(fr), t0 + f["at"] + rng.uniform(-0.03, 0.04), f["g"] * body_gain)
    if k.get("spray"):     # earth thrown up by a charge on (or in) the ground: a short hiss of soil and grit
        sp = k["spray"]; n = N(sp["dur"]); t = ts(n)
        z = bp(rng.standard_normal(n), sp["lo"], sp["hi"]) * smooth01(t / 0.02) * np.exp(-t / sp["decay"])
        z *= 0.6 + 0.4 * np.abs(lp(rng.standard_normal(n), 40, 2)) / 0.05
        place(dry, by_power(tail_off(z)), t0 + 0.01, sp["g"] * body_gain)          # after the shock
    if k.get("vent"):      # a buried charge: the soil dome breaks and the gas vents - a second, darker hump
        vt = k["vent"]; vr = roar(rng, vt["dur"], vt["c0"], vt["c1"], 0.12, 1.0, 0.012, vt["dur"] * 0.3, jit=0.6, swell=0.3)
        place(dry, by_power(vr), t0 + vt["at"] + rng.uniform(-0.006, 0.008), vt["g"] * body_gain)
    if k.get("frag"):      # fragments striking the street round it in the first quarter second: sparse high ticks
        fr = k["frag"]
        for _ in range(fr["count"]):
            n = N(rng.uniform(0.002, 0.008)); tk = hp(rng.standard_normal(n), rng.uniform(2200, 5000), 2) * np.exp(-ts(n) / 0.0015)
            if rng.uniform() < 0.3: tk = tk + 0.5 * np.sin(2 * np.pi * rng.uniform(2500, 6000) * ts(n)) * np.exp(-ts(n) / 0.003)
            place(dry, tk / (np.max(np.abs(tk)) + 1e-9), t0 + 0.006 + rng.gamma(1.6, fr["window"] / 3), fr["g"] * rng.lognormal(0, 0.4) * body_gain)
    if k.get("metal"):
        m = k["metal"]; place(dry, metal_tear(rng, m["dur"], lo=m["lo"], hi=m["hi"], dmin=m.get("dmin", 0.12), dmax=m["dmax"], onset=m.get("onset", 0.06)) / 2.5, t0 + 0.004, m["g"] * body_gain)
    if k.get("tex"):
        name, g, hpf, lpf_ = k["tex"]; tx = tex(rng, name, L, hpf, lpf_)
        tx *= np.exp(-ts(len(tx)) / k.get("tex_decay", 0.35))     # the recording's body, not its own room
        if np.any(tx): place(dry, by_power(tail_off(tx)), t0 + 0.007, g * body_gain)
    # the body saturates a little, as air does under that pressure: its spikes rounded so the front stands clear
    pk = np.max(np.abs(dry)) + 1e-12; lvl = loud(dry); kk = 1.0 / (lvl * round_at)
    if pk > lvl * round_at: dry = np.tanh(kk * dry) / kk
    return dry + crack, crack


def master(x, ceiling=CEILING_DB, hp_hz=22.0, fout=0.15):
    x = signal.sosfilt(sos("high", hp_hz, 4), x)
    x = fade(x, 0.0, fout)
    tp = M.true_peak(x[:, None]); x = x * (10 ** (ceiling / 20) / (tp + 1e-12))
    return x


def crest_of(x):
    r = M.measure(x[:, None], SR); return r["crest"], r


def build_blast(name, k, seed):
    """Close takes: layers 1-4, the crack balanced against the body until the crest factor sits in 13-19 dB."""
    out = {}
    knobs = (1.0, 1.0, 1.0, 1.5, 1.0)      # carried from take to take: the takes are one family, not four separate tunings
    for v in range(CLOSE_TAKES):
        # each condition has its own knob, steered directly (no two rules pulling one knob against each other):
        #   the front  -> the crack's gain, set straight to 1.3x the body's peak (the crack's peak is linear in it)
        #   the crest  -> how round the body's peaks are (rounder peaks: the front needs less height over the body)
        #   the body   -> the bright layers (metal, texture) give way;  the tail -> how much the street answers
        cg, bright, wg, round_at, rg = knobs
        for it in range(30):
            rng = np.random.default_rng(seed * 100 + v)
            kk = dict(k, roarg=k["roarg"] * rg)
            if kk.get("tex"): kk["tex"] = (kk["tex"][0], kk["tex"][1] * bright) + tuple(kk["tex"][2:])
            dry, crack = blast_dry(rng, kk, cg, 1.0, round_at)
            ir = urban_ir(rng, rt60=k["rt"] * rng.uniform(0.92, 1.08))
            body = dry - crack                         # the street answers the body; the crack's own slapback in proportion
            wet = signal.fftconvolve(body + crack * 0.15, ir)[:len(dry)]
            x = master(dry + k["wet"] * wg * wet * (rms(body) / (rms(wet) + 1e-12)) * 0.55)
            cr, meas = crest_of(x)
            fa, fo = front(x[N(0.045):] if "ground" in k else x)
            if fa > 4.0 or fo < 1.28: cg *= float(np.clip(1.32 / max(fo, 0.05), 1.03, 3.0)); continue
            if cr > 19.5 and fo > 1.45: cg *= 0.94; continue    # the front has height to spare: it gives first
            if cr > 19.5 and round_at > 1.0: round_at *= 0.9; continue
            if cr > 19.5 and wg < 4.0: wg *= 1.2; continue      # a short charge: the street's answer carries its first second
            if cr < 13.0: cg *= 1.1; continue
            if meas["body"] < 16.0 and rg < 2.2: rg *= 1.15; continue           # the gas carries the body
            if meas["body"] < 16.0 and bright > 0.5: bright *= 0.85; continue
            if meas["rt60"] < 2.1 and wg < 2.5: wg *= 1.2; continue
            if meas["rt60"] > 4.3 and wg > 0.4: wg *= 0.85; continue
            break
        knobs = (cg, bright, wg, round_at, rg)
        out[f"blast_{name}_close_{v + 1:02d}"] = x
    for v in range(FAR_TAKES):
        rng = np.random.default_rng(seed * 100 + 50 + v)
        dry, crack = blast_dry(rng, k, 0.5, 1.0)
        L = k["far_len"]; base = np.zeros(N(L)); place(base, lp(dry - crack, k["far_lp"], 4) + lp(crack, 900, 2) * 0.12, 0, 1)
        roll = signal.fftconvolve(base, rolling_ir(rng, L, rt60=k["far_rt"], lpf=330))[:len(base)]
        x = 0.75 * base + 0.9 * roll * (rms(base) / (rms(roll) + 1e-12))
        if "blast_far" in TEX and k["close_len"] >= 3.4:
            place(x, tex(rng, "blast_far", L, None, 400), 0.0, 0.3 * np.max(np.abs(x)))
        out[f"blast_{name}_far_{v + 1:02d}"] = master(lp(x, 360, 4), fout=0.5)
    return out


# ---------------------------------------------------------------------------------------------------- guns
GUNS = {
    # crack td, boom (f0, f1, dur, decay, g), noise (lp, decay, g), mechanism (lo, hi, decay, g, n, second at), tail rt, wet
    "cannon_30mm":     dict(td=(0.85, 1.05), boom=(150, 52, 0.3, 0.07, 0.75), noise=(6000, 0.028, 0.5), mech=(380, 1900, 0.05, 0.22, 5, 0.085), rt=1.7, wet=0.36, length=1.6),
    "autocannon_23mm": dict(td=(0.55, 0.7), boom=(190, 75, 0.18, 0.045, 0.55), noise=(7500, 0.018, 0.45), mech=(900, 2800, 0.03, 0.16, 4, 0.03), rt=1.5, wet=0.34, length=1.3),
    "hmg_145":         dict(td=(0.7, 0.85), boom=(125, 44, 0.32, 0.08, 0.9), noise=(4500, 0.034, 0.55), mech=(250, 1250, 0.07, 0.25, 6, 0.06), ring=(600, 780, 0.22, 0.12), rt=1.8, wet=0.36, length=1.7),
}


def gun_dry(rng, g, length):
    d = np.zeros(N(length))
    place(d, nwave(rng, rng.uniform(*g["td"]), b=1.0, hf=0.5, sat=2.0), 0, 1.0)
    zn = N(0.05); z = hp(rng.standard_normal(zn), 2000, 2) * np.exp(-ts(zn) / g.get("sizzle", 0.007))    # the muzzle's flash crack
    place(d, z / np.max(np.abs(z)), 0.0002, 0.6)
    f0, f1, du, de, gg = g["boom"]; place(d, by_power(sub_sweep(f0 * rng.uniform(0.93, 1.07), f1, 0.02, du, de, att=0.0015, h2=0.35)), 0.0004, gg * 0.22)
    lpf_, nd, ng = g["noise"]; n = N(0.25); place(d, by_power(lp(rng.standard_normal(n), lpf_, 2) * np.exp(-ts(n) / nd)), 0.0003, ng * 0.75)
    lo, hi, md, mg, mn, sec = g["mech"]
    for at, a in ((rng.uniform(0.004, 0.008), 1.0), (sec + rng.uniform(-0.005, 0.005), 0.6)):
        n = N(md * 6); t = ts(n); m = bp(rng.standard_normal(n), lo, hi) * np.exp(-t / 0.003)
        for _ in range(mn): m += np.sin(2 * np.pi * rng.uniform(lo, hi) * t) * np.exp(-t / (md * rng.uniform(0.5, 1.4))) * rng.uniform(0.3, 1)
        place(d, m / (np.max(np.abs(m)) + 1e-9), at, mg * a)
    if "ring" in g:
        lo, hi, de, gg = g["ring"]; n = N(de * 5); t = ts(n)
        place(d, np.sin(2 * np.pi * rng.uniform(lo, hi) * t) * np.exp(-t / de) * (1 + 0.3 * np.sin(2 * np.pi * 9 * t)), 0.01, gg)
    return d


def build_guns(seed):
    out = {}
    for gi, (name, g) in enumerate(GUNS.items()):
        for v in range(4):
            rng = np.random.default_rng(seed + gi * 100 + v)
            d = tame(gun_dry(rng, g, g["length"]), 19)        # soft-limited at the source, as every recorded report is
            wet = signal.fftconvolve(d, urban_ir(rng, rt60=g["rt"], tail=0.12))[:len(d)]
            out[f"{name}_{v + 1:02d}"] = master(d + g["wet"] * wet * (rms(d) / (rms(wet) + 1e-12)) * 0.5)
        for v in range(2):
            rng = np.random.default_rng(seed + gi * 100 + 50 + v)
            d = gun_dry(rng, g, 2.4); base = lp(d, 650, 4)
            roll = signal.fftconvolve(base, rolling_ir(rng, 2.4, n_ref=16, rt60=2.6, lpf=500))[:len(base)]
            out[f"{name}_far_{v + 1:02d}"] = master(lp(0.7 * base + 0.9 * roll * (rms(base) / (rms(roll) + 1e-12)), 600, 2), fout=0.4)
    return out


# ---------------------------------------------------------------------------------------------------- rockets, bombs
def motor_noise(rng, dur, centre=2200, crackle=0.55):
    """A solid rocket motor: a roar with a crackle - sparse, skewed impulses in the plume."""
    n = N(dur); r = roar(rng, dur + 0.05, centre * 1.2, centre, 0.2, 1.3, 0.01, 99.0, jit=0.5, floor=0.12)[:n]
    imp = (rng.uniform(size=n) < 0.0025) * rng.lognormal(0, 0.6, n); imp = hp(imp, 900, 2)
    c = np.convolve(imp, np.exp(-ts(N(0.002)) / 0.0004), mode="same")
    return r / (rms(r) + 1e-9) * 0.25 + crackle * c / (rms(c) + 1e-9) * 0.25


def doppler_render(src, path_fn, dur):
    """Render a moving source for a listener at the origin: each output sample reads the source at its emission
    time (t - r/c) - real Doppler and real 1/r, no pitch trick."""
    n = N(dur); t = ts(n); pos = path_fn(t); r = np.linalg.norm(pos, axis=1)
    te = t - r / 343.0; te -= te.min()
    idx = te * SR; i0 = np.clip(idx.astype(int), 0, len(src) - 2); fr = idx - i0
    y = src[i0] * (1 - fr) + src[i0 + 1] * fr
    return y / np.maximum(r, 3.0), r


def build_flight(seed):
    out = {}
    # the RPG-7: booster THOOM (the charge in the tube), backblast, then ~0.1 s on the sustainer's POP and its roar going away
    for v in range(3):
        rng = np.random.default_rng(seed + v); L = 2.4; d = np.zeros(N(L))
        place(d, nwave(rng, rng.uniform(1.3, 1.7), b=0.9, hf=0.25, sat=1.6, lpf=6000), 0, 0.9)
        place(d, sub_sweep(rng.uniform(78, 90), 38, 0.03, 0.4, 0.09, att=0.002, h2=0.3), 0.0005, 0.8)
        bb = roar(rng, 0.5, 3200, 900, 0.08, 1.3, 0.002, 0.09, jit=0.6, floor=0.2); place(d, bb, 0.0, 0.55)
        ig = rng.uniform(0.09, 0.13)
        place(d, nwave(rng, 0.6, b=1.2, hf=0.5, sat=1.8), ig, 0.55)
        n = N(L - ig); t = ts(n); mot = motor_noise(rng, L - ig, centre=rng.uniform(1900, 2600))
        v_away = np.minimum(115 + 330 * t, 295); dist = 11 + np.cumsum(v_away) / SR
        warp = 343.0 / (343.0 + v_away)                 # going away: every frequency down by c/(c+v)
        src_t = np.cumsum(warp) / SR; mot = np.interp(src_t * SR, np.arange(len(mot)), mot)
        place(d, lp(mot, 7000) * (11.0 / dist) * smooth01(t / 0.01), ig, 0.9)
        wet = signal.fftconvolve(d, urban_ir(rng, rt60=1.8, tail=0.12))[:len(d)]
        out[f"rpg_launch_{v + 1:02d}"] = master(d + 0.3 * wet * (rms(d) / (rms(wet) + 1e-12)))
    # the motor in flight, as a seamless loop for Unity's own Doppler
    rng = np.random.default_rng(seed + 20); L = 1.6; m = motor_noise(rng, L + 0.2, centre=2100)
    a, b = m[:N(L)], m[N(L):N(L) + N(0.2)]; xf = N(0.2); w = np.linspace(0, 1, xf)
    loop = a.copy(); loop[:xf] = a[:xf] * w + b[:xf] * (1 - w)
    out["rocket_motor_loop"] = master(tame(loop, 15), fout=0.0)
    # a pass close by, baked with true Doppler: 150 m/s, 5-8 m to the side, the closest point at 0.9 s
    for v in range(2):
        rng = np.random.default_rng(seed + 30 + v); speed = rng.uniform(140, 190); off = rng.uniform(5, 8)
        src = motor_noise(rng, 3.5, centre=rng.uniform(1900, 2500)) + 0.5 * roar(rng, 3.5, 900, 700, 1, 1.4, 0.01, 99, floor=0.2)
        path = lambda t: np.stack([(t - 0.9) * speed, np.full_like(t, off), np.full_like(t, 1.5)], axis=1)
        y, r = doppler_render(src, path, 1.9)
        out[f"rocket_flyby_{v + 1:02d}"] = master(tame(fade(y, 0.15, 0.25), 17))
    # a bomb coming down: the fins' whistle falling in pitch, the air tearing louder as it nears; ends at the impact
    for v, dur in enumerate((0.8, 1.1, 1.4)):
        rng = np.random.default_rng(seed + 40 + v); n = N(dur); t = ts(n); u = t / dur
        f = 1650 * rng.uniform(0.9, 1.1) * (0.42 + 0.58 * np.exp(-u * 1.6)) * (1 + 0.006 * np.sin(2 * np.pi * 7.5 * t))
        ph = 2 * np.pi * np.cumsum(f) / SR
        whistle = np.sin(ph) + 0.25 * np.sin(2 * ph) + 0.6 * np.sin(ph) * lp(rng.standard_normal(n), 300) * 3
        near = 1.0 / np.maximum(1 - u * 0.97, 0.03)            # distance falling towards the end
        rush = roar(rng, dur, 1200, 500, dur * 0.6, 1.4, 0.05, 99, jit=0.6, floor=0.25)
        y = (0.55 * whistle * (0.35 + 0.65 * smooth01(u * 1.4)) + 0.55 * rush * np.clip(near / 12, 0, 1)) * np.clip(near / 20, 0.02, 1)
        y[-N(0.012):] *= np.linspace(1, 0, N(0.012))
        out[f"shell_incoming_{v + 1:02d}"] = master(fade(y, 0.25, 0.0), fout=0.0)
    return out


def build_layers(seed):
    out = {}
    mixes = [
        dict(gravel=(70, 0.35), stone=(26, 0.6), chunk=(6, 0.7), dirt=(120, 0.15)),                      # light: grenade, rpg, 30 mm
        dict(gravel=(80, 0.35), stone=(40, 0.6), chunk=(22, 0.9), glass=(26, 0.45), dirt=(90, 0.15)),   # a street: concrete and glass
        dict(dirt=(320, 0.22), gravel=(110, 0.4), stone=(30, 0.6), chunk=(10, 0.8)),                     # a mine: soil and stones
        dict(metal=(16, 0.6), glass=(40, 0.45), chunk=(16, 0.8), gravel=(60, 0.3), stone=(20, 0.5)),     # a car: metal and glass
    ]
    for v, mix in enumerate(mixes):
        rng = np.random.default_rng(seed + v)
        out[f"debris_rain_{v + 1:02d}"] = master(tame(debris(rng, 3.4, mix, start=0.1, peak=0.85 + 0.1 * v), 18), fout=0.3)
    for v in range(4):
        rng = np.random.default_rng(seed + 10 + v)
        out[f"shrapnel_zip_{v + 1:02d}"] = master(shrapnel(rng), fout=0.05)
    for v in range(3):
        rng = np.random.default_rng(seed + 20 + v); d = np.zeros(N(0.7))
        place(d, nwave(rng, 1.8, b=0.9, hf=0.2), 0, 0.6)
        place(d, roar(rng, 0.6, 1100, 300, 0.08, 1.0, 0.003, 0.1), 0, 0.8)
        place(d, sub_sweep(100, 50, 0.04, 0.3, 0.07), 0, 0.4)
        x = bp(d, 180, 3600, 2)
        x = signal.fftconvolve(x, reflection(rng))[:len(x)] + 0.25 * signal.fftconvolve(x, urban_ir(rng, rt60=0.9, early=(), scatter=6, tail=0.1))[:len(x)]
        out[f"slap_concrete_{v + 1:02d}"] = master(tame(x, 18), fout=0.2)
    rng = np.random.default_rng(seed + 40); n = N(4.2); t = ts(n)
    ring = np.sin(2 * np.pi * 3950 * t) + 0.55 * np.sin(2 * np.pi * 4310 * t + 1) + 0.2 * np.sin(2 * np.pi * 6120 * t) + 0.15 * bp(rng.standard_normal(n), 3500, 5000)
    out["tinnitus"] = master(ring * smooth01(t / 0.35) * np.exp(-t / 1.4), fout=0.5)
    return out


# ---------------------------------------------------------------------------------------------------- output, gates
def write_wav16(path, x, rng):
    d = rng.uniform(-0.5, 0.5, len(x)) + rng.uniform(-0.5, 0.5, len(x))       # TPDF dither, 1 LSB
    q = np.clip(np.round(x * 32767 + d), -32768, 32767).astype("<i2")
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + q.nbytes) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, SR, SR * 2, 2, 16)
                + b"data" + struct.pack("<I", q.nbytes) + q.tobytes())


def front(x):
    """The shock front: where the file's peak is (ms), and how far it stands over everything after 8 ms."""
    a = np.abs(x); i = int(np.argmax(a)); late = a[N(0.008):]
    return 1000 * i / SR, float(a[:N(0.004)].max() / (late.max() + 1e-12))


def gates(name, r, x=None):
    bad = []
    if x is not None and name.startswith("blast_") and "_close_" in name:
        at, over = front(x)
        lead = 45.0 if name.startswith("blast_airstrike") else 0.0       # the airstrike's ground shock comes 45 ms first
        if x is not None and name.startswith("blast_airstrike"): at, over = front(x[N(0.045):])
        if at > 4.0 or over < 1.25: bad.append(f"no clear shock front (peak at {at + lead:.1f} ms, {over:.2f}x over the rest; needs <4 ms and >=1.25x)")
    if r["tp"] > -0.5: bad.append(f"true peak {r['tp']} dBFS > -0.5")
    if name.startswith("blast_") and "_close_" in name:
        if not 12 <= r["crest"] <= 20: bad.append(f"crest {r['crest']} dB outside 12-20")
        if r["sub"] < 8: bad.append(f"sub {r['sub']} % < 8")
        if r["body"] < 15: bad.append(f"body {r['body']} % < 15")
        if r["crack"] < 1.5: bad.append(f"crack {r['crack']} % < 1.5")
        if not 2.0 <= r["rt60"] <= 4.5: bad.append(f"RT60 {r['rt60']} s outside 2.0-4.5")
        if r["attack"] > 15: bad.append(f"attack {r['attack']} ms > 15")
    if "_far_" in name and r["centroid"] > 450: bad.append(f"far, but centroid {r['centroid']} Hz > 450")
    if name.split("_")[0] in ("cannon", "autocannon", "hmg") and "_far_" not in name:
        if r["crack"] < 3: bad.append(f"a gun with {r['crack']} % crack < 3 (a thud, not a report)")
        if r["crest"] > 24: bad.append(f"crest {r['crest']} dB > 24")
    if name.startswith(("rocket_", "slap_", "debris_", "shrapnel_")) and r["crest"] > 21: bad.append(f"crest {r['crest']} dB > 21 (too quiet once mastered)")
    return bad


def distinct(sounds):
    """Zero trust on 'every kind sounds different' and 'no take repeats another':
    - each close take's spectral envelope (1/3-octave, first 1.5 s) must be nearest to a take of its own kind
    - two takes of one kind must not be the same sound (peak normalised cross-correlation < 0.5)."""
    names = sorted(n for n in sounds if "_close_" in n)
    edges = np.geomspace(25, 12000, 28)
    def fp(x):
        x = x[:N(1.5)]; f, p = signal.welch(x, SR, nperseg=4096)
        v = np.array([np.sum(p[(f >= a) & (f < b)]) for a, b in zip(edges[:-1], edges[1:])]) + 1e-12
        e = M.envelope(x, SR, 10.0)[::N(0.02)][:75]; e = np.pad(e, (0, 75 - len(e)))
        return np.concatenate([10 * np.log10(v / v.sum()), 6 * np.log10(e / (e.max() + 1e-12) + 1e-3)])
    F = {n: fp(sounds[n]) for n in names}; kind = lambda n: n.split("_")[1]
    ok, lines = 0, []
    for n in names:
        best = min((m for m in names if m != n), key=lambda m: np.linalg.norm(F[n] - F[m]))
        ok += kind(best) == kind(n)
        if kind(best) != kind(n): lines.append(f"  {n} is nearest to {best}")
    worst = 0.0; worst_pair = ""
    for k in sorted({kind(n) for n in names}):
        ks = [n for n in names if kind(n) == k]
        for i in range(len(ks)):
            for j in range(i + 1, len(ks)):
                a, b = sounds[ks[i]][:N(2)], sounds[ks[j]][:N(2)]
                c = signal.fftconvolve(a, b[::-1]); c = np.max(np.abs(c)) / (np.linalg.norm(a) * np.linalg.norm(b) + 1e-12)
                if c > worst: worst, worst_pair = c, f"{ks[i]} ~ {ks[j]}"
    return ok, len(names), lines, worst, worst_pair


def main():
    here = os.path.dirname(os.path.abspath(__file__)); project = os.path.abspath(os.path.join(here, "..", ".."))
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.join(project, "Assets", "Resources", "Audio", "Ordnance"))
    ap.add_argument("--textures", default="D:/Alkarama/audio_audit")
    ap.add_argument("--only", default=None)
    ap.add_argument("--report", default=None)
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    load_textures(a.textures, project)
    print(f"textures: {', '.join(TEX) or 'none'}")
    sounds = {}
    for i, (name, k) in enumerate(KINDS.items()):
        if a.only and not a.only.startswith("blast_" + name) and a.only != "blasts": continue
        sounds.update(build_blast(name, k, 1000 + i * 17)); print(f"  built {name}")
    if not a.only or a.only == "guns": sounds.update(build_guns(5000)); print("  built guns")
    if not a.only or a.only == "flight": sounds.update(build_flight(7000)); print("  built flight")
    if not a.only or a.only == "layers": sounds.update(build_layers(9000)); print("  built layers")
    rows, failed, wr = [], [], np.random.default_rng(1)
    for name, x in sorted(sounds.items()):
        path = os.path.join(a.out, name + ".wav"); write_wav16(path, x, wr)
        xx, _ = M.read_wav(path); r = M.measure(xx, SR, name); rows.append(r)     # measured from the file as written
        for b in gates(name, r, xx[:, 0]): failed.append(f"{name}: {b}")
    dist = ""
    if not a.only:
        ok, tot, lines, worst, pair = distinct(sounds)
        dist = (f"\n\nkinds told apart (leave-one-out, nearest spectral/temporal envelope): {ok}/{tot}" + ("\n" + "\n".join(lines) if lines else "")
                + f"\nmost alike pair of takes of one kind: {pair}, peak cross-correlation {worst:.2f} (< 0.5: not the same sound)")
        if ok < tot or worst >= 0.5: failed.append("distinctness")
    txt = M.table(rows) + dist + "\n\n" + (f"{len(failed)} gate failures:\n  " + "\n  ".join(failed) if failed else f"all {len(rows)} files pass the gates")
    print(txt)
    if a.report:
        open(a.report, "w", encoding="utf-8").write(txt + "\n"); json.dump(rows, open(a.report.rsplit(".", 1)[0] + ".json", "w"), indent=1)
    size = sum(os.path.getsize(os.path.join(a.out, f)) for f in os.listdir(a.out) if f.endswith(".wav"))
    print(f"{len(rows)} files, {size / 1e6:.1f} MB of WAV in {a.out}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
