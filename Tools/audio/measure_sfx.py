"""Measure sound effects the way a mastering engineer would, for the game's ordnance (and its old sounds).

    python -I Tools/audio/measure_sfx.py <file-or-folder> [...]  [--npy-rate N]  [--json out.json]

Per file:
  dur        length, s
  tp         true peak, dBFS (4x oversampled, BS.1775-style) - the gate is <= -0.5
  rms        RMS over the event's loudest second, dBFS
  crest      true peak minus that RMS, dB - a real blast has a sharp front over its body: 12-20 dB near,
             a flattened noise burst (saturated and normalised) sits at 6-9 dB
  lufs       integrated loudness (BS.1770 K-weighting, 400 ms blocks, -70 LUFS absolute gate), LUFS
  sub/body/mid/crack   share of energy in 25-80 Hz / 80-600 Hz / 600-2000 Hz / 2-10 kHz, %
  attack     time from 10 % to 90 % of the envelope's peak, ms
  rt60       decay time from the Schroeder backward integral (T20 x 3), s
  centroid   spectral centroid, Hz

Reads WAV (16/24/32-bit int, 32-bit float) with nothing but numpy/scipy, and .npy (with --npy-rate).
"""
import sys, os, json, struct
import numpy as np
from scipy import signal


def read_wav(path):
    with open(path, "rb") as f:
        b = f.read()
    if b[:4] != b"RIFF" or b[8:12] != b"WAVE":
        raise ValueError("not a WAV file")
    pos, fmt, data = 12, None, None
    while pos + 8 <= len(b):
        cid, size = b[pos:pos + 4], struct.unpack("<I", b[pos + 4:pos + 8])[0]
        body = b[pos + 8:pos + 8 + size]
        if cid == b"fmt ":
            fmt = struct.unpack("<HHIIHH", body[:16])
        elif cid == b"data":
            data = body
        pos += 8 + size + (size & 1)
    tag, ch, rate, _, _, bits = fmt
    if tag == 0xFFFE:   # extensible: the sub-format's first two bytes
        tag = 3 if bits == 32 and len(data) and False else (1 if bits != 32 else 3)
    if tag == 3:
        x = np.frombuffer(data, dtype="<f4" if bits == 32 else "<f8").astype(np.float64)
    elif bits == 16:
        x = np.frombuffer(data, dtype="<i2") / 32768.0
    elif bits == 24:
        a = np.frombuffer(data, dtype=np.uint8).reshape(-1, 3)
        v = (a[:, 0].astype(np.int32) | (a[:, 1].astype(np.int32) << 8) | (a[:, 2].astype(np.int32) << 16))
        v = np.where(v >= 1 << 23, v - (1 << 24), v)
        x = v / float(1 << 23)
    elif bits == 32:
        x = np.frombuffer(data, dtype="<i4") / 2147483648.0
    else:
        raise ValueError(f"{bits}-bit PCM")
    return x.reshape(-1, ch), rate


def db(v):
    return 20 * np.log10(max(float(v), 1e-12))


def true_peak(x):
    up = signal.resample_poly(x, 4, 1, axis=0)
    return max(np.max(np.abs(x)), np.max(np.abs(up)))


def k_weight(x, rate):
    # BS.1770 stage 1 (high shelf) and stage 2 (high pass), designed for this rate
    f0, g, q = 1681.974450955533, 3.999843853973347, 0.7071752369554196
    k = np.tan(np.pi * f0 / rate); vh = 10 ** (g / 20); vb = vh ** 0.4996667741545416
    a0 = 1 + k / q + k * k
    b1 = [(vh + vb * k / q + k * k) / a0, 2 * (k * k - vh) / a0, (vh - vb * k / q + k * k) / a0]
    a1 = [1, 2 * (k * k - 1) / a0, (1 - k / q + k * k) / a0]
    f0, q = 38.13547087602444, 0.5003270373238773
    k = np.tan(np.pi * f0 / rate)
    a2 = [1, 2 * (k * k - 1) / (1 + k / q + k * k), (1 - k / q + k * k) / (1 + k / q + k * k)]
    b2 = [1, -2, 1]
    return signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=0), axis=0)


def lufs(x, rate):
    y = k_weight(x, rate)
    blk, hop = int(0.4 * rate), int(0.1 * rate)
    if len(y) < blk:
        y = np.pad(y, ((0, blk - len(y)), (0, 0)))
    ms = np.array([np.sum(np.mean(y[i:i + blk] ** 2, axis=0)) for i in range(0, len(y) - blk + 1, hop)])
    l = -0.691 + 10 * np.log10(np.maximum(ms, 1e-12))
    ms = ms[l > -70]
    if len(ms) == 0:
        return -99.0
    rel = -0.691 + 10 * np.log10(np.mean(ms)) - 10
    ms2 = ms[(-0.691 + 10 * np.log10(ms)) > rel]
    return float(-0.691 + 10 * np.log10(np.mean(ms2 if len(ms2) else ms)))


def bands(m, rate):
    f, p = signal.welch(m, rate, nperseg=min(8192, len(m)))
    tot = np.sum(p[(f >= 20) & (f <= 16000)]) + 1e-20
    def sh(a, b): return 100 * np.sum(p[(f >= a) & (f < b)]) / tot
    cen = float(np.sum(f * p) / (np.sum(p) + 1e-20))
    return sh(25, 80), sh(80, 600), sh(600, 2000), sh(2000, 10000), cen


def envelope(m, rate, ms=2.0):
    n = max(1, int(rate * ms / 1000))
    return np.sqrt(np.convolve(m * m, np.ones(n) / n, mode="same"))


def attack_ms(m, rate):
    e = envelope(m, rate, 1.0); pk = np.argmax(e); top = e[pk]
    i10 = np.argmax(e[:pk + 1] >= 0.1 * top); i90 = np.argmax(e[:pk + 1] >= 0.9 * top)
    return 1000 * (i90 - i10) / rate


def rt60(m, rate):
    pk = np.argmax(envelope(m, rate, 5.0))
    e = m[pk:] ** 2
    if len(e) < rate * 0.05:
        return 0.0
    sch = np.cumsum(e[::-1])[::-1]; sch = 10 * np.log10(sch / sch[0] + 1e-20)
    i5 = np.argmax(sch <= -5); i25 = np.argmax(sch <= -25)
    if i25 <= i5:
        i25 = np.argmax(sch <= -15)
        if i25 <= i5:
            return len(e) / rate
        return 6 * (i25 - i5) / rate
    return 3 * (i25 - i5) / rate


def measure(x, rate, name=""):
    if x.ndim == 1:
        x = x[:, None]
    m = np.mean(x, axis=1)
    tp = true_peak(x)
    e = envelope(m, rate, 5.0); pk = int(np.argmax(e))
    a, b = max(0, pk - int(0.05 * rate)), min(len(m), pk + int(0.95 * rate))
    rms = np.sqrt(np.mean(m[a:b] ** 2))
    sub, body, mid, crack, cen = bands(m, rate)
    return dict(name=name, rate=rate, ch=x.shape[1], dur=round(len(m) / rate, 2), tp=round(db(tp), 2), rms=round(db(rms), 1),
                crest=round(db(tp) - db(rms), 1), lufs=round(lufs(x, rate), 1), sub=round(sub, 1), body=round(body, 1), mid=round(mid, 1),
                crack=round(crack, 1), attack=round(attack_ms(m, rate), 1), rt60=round(rt60(m, rate), 2), centroid=int(cen))


COLS = ["name", "rate", "dur", "tp", "rms", "crest", "lufs", "sub", "body", "mid", "crack", "attack", "rt60", "centroid"]


def table(rows):
    w = {c: max(len(c), *(len(str(r[c])) for r in rows)) for c in COLS}
    out = ["  ".join(c.ljust(w[c]) for c in COLS)]
    for r in rows:
        out.append("  ".join(str(r[c]).ljust(w[c]) for c in COLS))
    return "\n".join(out)


def main(argv):
    rate_npy, jout, paths = None, None, []
    it = iter(argv)
    for a in it:
        if a == "--npy-rate": rate_npy = int(next(it))
        elif a == "--json": jout = next(it)
        else: paths.append(a)
    files = []
    for p in paths:
        if os.path.isdir(p):
            files += sorted(os.path.join(p, f) for f in os.listdir(p) if f.lower().endswith((".wav", ".npy")))
        else:
            files.append(p)
    rows = []
    for f in files:
        if f.endswith(".npy"):
            r = rate_npy
            rf = f[:-4] + ".rate"
            if os.path.exists(rf): r = int(float(open(rf).read()))
            x = np.load(f).astype(np.float64)
        else:
            x, r = read_wav(f)
        rows.append(measure(x, r, os.path.splitext(os.path.basename(f))[0]))
    print(table(rows))
    if jout:
        json.dump(rows, open(jout, "w"), indent=1)
    return rows


if __name__ == "__main__":
    main(sys.argv[1:])
