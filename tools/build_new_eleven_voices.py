"""Download, split, master, and verify the 8 Wave-A ElevenLabs eleven_v4 skit voiceovers
(4 Japanese + 4 Russian) for Tsundere Slime.

Pipeline (reuses the mastering chain of build_eleven_voices.py):
  1. Download the 2 grouped 4-line eleven_v4 sheets (cached in %TEMP%\\tsundere_eleven_raw).
  2. Decode via ffmpeg to 44100 Hz mono float64.
  3. Split each sheet into 4 lines at its 3 deepest inter-line silence valleys
     (valley >= 0.22s, every trimmed segment >= 1.1s, balanced around k/4 of the sheet).
  4. Trim head/tail silence, 35 Hz high-pass, RMS leveling (~0.165), soft-knee limiter
     (peak <= 0.835 = -1.57 dBFS), 15 ms raised-cosine fades.
  5. Export 44100 Hz, 16-bit, mono PCM WAV into src\\Assets\\snd_el_*_new_*.wav and audit.
"""

import itertools
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_eleven_voices as bev  # noqa: E402

SR = bev.SR

SHEETS = [
    (
        "JPN",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/l3XPsKrT1I3bRndrFgss/HQD8bBKqXcq9FU4j44Nx/content.mp3?Expires=1797555600&KeyName=assets-cdn-key-1&Signature=dAx_xvJJb13EWiNSFX5SZOOVnYU=",
        [
            "snd_el_jp_new_ojou.wav",
            "snd_el_jp_new_copter.wav",
            "snd_el_jp_new_mahou.wav",
            "snd_el_jp_new_timestop.wav",
        ],
    ),
    (
        "RUN",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/3EBY1mJnoLxPI2LJHpER/TOuKxaY2EzLvTMrwpJRT/content.mp3?Expires=1797559200&KeyName=assets-cdn-key-1&Signature=R2hDksE57BOFq4u-N7K93QUkh9M=",
        [
            "snd_el_ru_new_nuke.wav",
            "snd_el_ru_new_police.wav",
            "snd_el_ru_new_rain.wav",
            "snd_el_ru_new_dj.wav",
        ],
    ),
]


def find_valleys(sig):
    hop_s = 0.010
    win = int(hop_s * SR)
    n_win = len(sig) // win
    rms = np.sqrt(np.mean(sig[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    pk = float(np.max(rms))
    thr = max(0.0035, pk * 0.032)
    act = np.where(rms >= thr)[0]
    if len(act) < 20:
        raise ValueError("insufficient active speech frames")
    a0, a1 = int(act[0]), int(act[-1])
    t_start, t_end = a0 * hop_s, (a1 + 1) * hop_s
    span = max(0.1, t_end - t_start)

    smooth = np.convolve(rms, np.ones(5) / 5.0, mode="same")
    silent = rms < thr
    min_frames = int(round(bev.MIN_VALLEY_SEC / hop_s))
    valleys = []
    i = a0
    while i <= a1:
        if silent[i]:
            j = i
            while j <= a1 and silent[j]:
                j += 1
            if (j - i) >= min_frames:
                sub = smooth[i:j]
                cut_idx = i + int(np.argmin(sub))
                cut_t = (cut_idx + 0.5) * hop_s
                floor_rms = float(np.min(sub))
                dur = (j - i) * hop_s
                valleys.append({
                    "s0": i * hop_s,
                    "s1": j * hop_s,
                    "dur": dur,
                    "cut_t": cut_t,
                    "cut_sample": int(round(cut_t * SR)),
                    "floor": floor_rms,
                    "rel": (cut_t - t_start) / span,
                    "depth": dur / (floor_rms + 0.00012),
                })
            i = j
        else:
            i += 1
    return valleys


def find_split_points(sig, sheet_id, n_lines):
    valleys = find_valleys(sig)
    n_cuts = n_lines - 1
    if len(valleys) < n_cuts:
        raise ValueError(f"{sheet_id}: only {len(valleys)} valleys for {n_cuts} cuts")

    def seg_len(s0, s1):
        return len(bev.trim_silence(sig[s0:s1])) / float(SR)

    best, best_score = None, -1.0
    for combo in itertools.combinations(valleys, n_cuts):
        rels = [v["rel"] for v in combo]
        if any((rels[k + 1] - rels[k]) < 0.12 for k in range(n_cuts - 1)):
            continue
        bal = math.exp(-4.5 * sum((rels[k] - (k + 1) / float(n_lines)) ** 2 for k in range(n_cuts)))
        score = sum(math.sqrt(v["depth"]) for v in combo) * bal
        if score <= best_score:
            continue
        bounds = [0] + [v["cut_sample"] for v in combo] + [len(sig)]
        if any(seg_len(bounds[k], bounds[k + 1]) < bev.MIN_SEGMENT_SEC for k in range(n_lines)):
            continue
        best, best_score = combo, score

    if best is None:
        raise ValueError(f"{sheet_id}: no valid {n_cuts}-cut combination found")

    desc = ", ".join(
        f"cut={v['cut_t']:.2f}s ([{v['s0']:.2f}..{v['s1']:.2f}] dur={v['dur']:.2f}s)" for v in best
    )
    print(f"  [{sheet_id}] {desc}")
    return [v["cut_sample"] for v in best]


def main():
    force_dl = "--redownload" in sys.argv
    os.makedirs(bev.ASSETS_DIR, exist_ok=True)

    expected = []
    print("=== Building 8 Wave-A ElevenLabs eleven_v4 Skit Voiceovers ===")
    for sheet_id, url, out_names in SHEETS:
        if not url:
            raise SystemExit(f"{sheet_id}: full_res_url not set")
        mp3_path = bev.download_sheet(sheet_id, url, force=force_dl)
        sig = bev.decode_audio_f64(mp3_path)
        cuts = find_split_points(sig, sheet_id, len(out_names))
        bounds = [0] + cuts + [len(sig)]
        for k, out_name in enumerate(out_names):
            bev.master_and_export_wav(out_name, sig[bounds[k]:bounds[k + 1]])
            expected.append(out_name)

    verify(expected)


def verify(expected):
    import struct
    import wave

    print("\n=== Auditing 8 Wave-A WAVs ===")
    total, errors = 0, []
    for fname in expected:
        path = os.path.join(bev.ASSETS_DIR, fname)
        if not os.path.isfile(path):
            errors.append(f"MISSING: {fname}")
            continue
        size = os.path.getsize(path)
        total += size
        with open(path, "rb") as f:
            hdr = f.read(44)
        riff, _, wave_id = struct.unpack("<4sI4s", hdr[:12])
        fmt_id, fmt_size, audio_fmt, ch, rate, _, _, bits = struct.unpack("<4sIHHIIHH", hdr[12:36])
        with wave.open(path, "rb") as wf:
            n = wf.getnframes()
            pcm = np.frombuffer(wf.readframes(n), dtype="<i2")
        flt = pcm.astype(np.float64) / 32767.0
        dur = n / float(rate)
        rms = float(np.sqrt(np.mean(flt ** 2)))
        pk = float(np.max(np.abs(flt)))
        dc = abs(float(np.mean(flt)))
        clipped = int(np.sum(np.abs(pcm) >= 32767))
        ok = (
            riff == b"RIFF" and wave_id == b"WAVE" and fmt_id == b"fmt " and fmt_size == 16
            and audio_fmt == 1 and ch == 1 and rate == 44100 and bits == 16
            and bev.MIN_SEGMENT_SEC <= dur <= 12.0 and 0.08 <= rms <= 0.25
            and pk <= 0.8414 and clipped == 0 and dc <= 0.002
        )
        if not ok:
            errors.append(f"{fname}: dur={dur:.2f} rms={rms:.3f} pk={pk:.3f} dc={dc:.5f} clip={clipped}")
        print(
            f"  [{'PASS' if ok else 'FAIL'}] {fname:28s} {size/1024:7.1f} KB  dur={dur:5.2f}s  "
            f"rms={rms:.3f}  pk={pk:.3f} ({20*math.log10(max(pk,1e-9)):.2f} dBFS)  dc={dc:.6f}  clip={clipped}"
        )
    print(f"\nSUMMARY: {len(expected)} WAVs, {total:,} bytes ({total/1048576:.2f} MB), errors={len(errors)}")
    if errors:
        for e in errors:
            print("  ERROR:", e)
        sys.exit(1)
    print("ALL 8 WAVE-A WAVS PASSED VERIFICATION!")


if __name__ == "__main__":
    main()
