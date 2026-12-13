"""Decode the project's CC0 blast recordings (MP3/WAV) to .npy textures for build_war_sfx.py.

Python here has no MP3 decoder; Blender's bundled `aud` module has one. Run:
  "C:/Program Files/Blender Foundation/Blender 4.x/blender.exe" -b --python-exit-code 1 --python Tools/audio/decode_with_blender.py -- [src_dir] [out_dir]
Defaults: src Assets/Resources/Audio, out D:/Alkarama/audio_audit. Writes <name>.npy (float32, frames x channels) and <name>.rate.
"""
import os, sys
import aud
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
here = os.path.dirname(os.path.abspath(__file__))
src = argv[0] if len(argv) > 0 else os.path.normpath(os.path.join(here, "..", "..", "Assets", "Resources", "Audio"))
out = argv[1] if len(argv) > 1 else "D:/Alkarama/audio_audit"
os.makedirs(out, exist_ok=True)
for f in ("blast_big.mp3", "blast_far.mp3", "blast_mine.wav"):
    s = aud.Sound(os.path.join(src, f)); d = s.data(); base = os.path.splitext(f)[0]
    np.save(os.path.join(out, base + ".npy"), d.astype(np.float32))
    with open(os.path.join(out, base + ".rate"), "w") as fh: fh.write(str(int(s.specs[0])))
    print(f, d.shape, s.specs)
