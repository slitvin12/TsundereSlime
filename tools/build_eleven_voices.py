"""Download, split, master, and verify all 21 ElevenLabs eleven_v4 anime tsundere
voiceover clips (12 Russian + 9 Japanese) for Tsundere Slime v2.0.

Pipeline:
  1. Download the 7 grouped 3-line eleven_v4 sheets (cached in %TEMP%\\tsundere_eleven_raw).
  2. Decode via ffmpeg to 44100 Hz mono float64.
  3. Split each sheet cleanly into 3 lines at its 2 deepest inter-line silence valleys
     (valley >= 0.22s, min segment >= 1.1s, fallback lowest-energy trough in 28%..72%).
  4. Trim head/tail silence while preserving soft gasps, giggles, and whispered tails.
  5. Apply 35 Hz zero-phase high-pass, RMS normalization (~0.165, peak <= 0.85),
     and 15 ms raised-cosine fade-in / fade-out.
  6. Export 44100 Hz, 16-bit, mono PCM WAV into src\\Assets\\snd_el_*.wav and audit headers.
"""

import math
import os
import struct
import subprocess
import sys
import tempfile
import urllib.request
import wave
import numpy as np

FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
CACHE_DIR = os.path.join(tempfile.gettempdir(), "tsundere_eleven_raw")

SR = 44100
TARGET_RMS = 0.165
PEAK_CEILING = 0.835  # strictly <= 0.85 (-1.57 dBFS)
MIN_VALLEY_SEC = 0.22
MIN_SEGMENT_SEC = 1.10

SHEETS = [
    (
        "RU-1",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/P9QGZLjzL7rEOcH0RFVp/3wM6bncmR5Tob1PHr5wn/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=xY4nA6WLm-y8PLew1LL2PEdFOiY=",
        ["snd_el_ru_stare.wav", "snd_el_ru_blush.wav", "snd_el_ru_cuberry.wav"],
    ),
    (
        "RU-2",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/8rCmX6PfxlT539QYkfza/xliC9N53LWT7Qyekj7Q4/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=0aIObpgK0bVVRu4TKa669uQVd6c=",
        ["snd_el_ru_dere_gift.wav", "snd_el_ru_jealous.wav", "snd_el_ru_dere_care.wav"],
    ),
    (
        "RU-3",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/Kxhohfd63zzJg1KotFIK/Mwss88uYbFjGwp3Z4Nw3/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=XwQ_MfEeC3Q5lXC9yh2W06Axfto=",
        ["snd_el_ru_vac_capture.wav", "snd_el_ru_vac_select.wav", "snd_el_ru_vac_shake.wav"],
    ),
    (
        "RU-4",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/SXhTWWKYxWb80bKnaUoI/miZbEPiEZ1IWb8Sw9Yl0/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=6DR_TtY1E542z6ZJ8P15RD43X48=",
        ["snd_el_ru_jetpack.wav", "snd_el_ru_walkaway.wav", "snd_el_ru_quest_jealous.wav"],
    ),
    (
        "JP-1",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/TN6OTtY7PeJklRG7DehD/a2xhW5hbCB66Kn50TEPx/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=sYRr90HNZbUwXqF-si7GZ7U5TqA=",
        ["snd_el_jp_baka.wav", "snd_el_jp_stare.wav", "snd_el_jp_cuberry.wav"],
    ),
    (
        "JP-2",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/7eBziC8Sos3Zi4yagUR4/igCIH74KHgjENn5UWhZJ/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=HXYlcQzeXV9l45LIFOZA3zMObvM=",
        ["snd_el_jp_vac.wav", "snd_el_jp_dere.wav", "snd_el_jp_matte.wav"],
    ),
    (
        "JP-3",
        "https://elevenlabsusercontent.com/database/workspace/2e5543adc29f45428f4dabe7abad7f83/content_generation/lx31Ld3hSlnEurBQXTMm/HituGcnjGLcHUN0Y6wLY/content.mp3?Expires=1797530400&KeyName=assets-cdn-key-1&Signature=drLuRrgxkaGv5Id5knn__d5lqQY=",
        ["snd_el_jp_jealous.wav", "snd_el_jp_ohayo.wav", "snd_el_jp_giggle.wav"],
    ),
]


def download_sheet(sheet_id, url, force=False):
    os.makedirs(CACHE_DIR, exist_ok=True)
    dst = os.path.join(CACHE_DIR, f"{sheet_id}.mp3")
    if not force and os.path.isfile(dst) and os.path.getsize(dst) > 10240:
        return dst

    req = urllib.request.Request(url, headers={"User-Agent": "TsundereSlimeVoiceBuilder/2.0"})
    with urllib.request.urlopen(req, timeout=45) as resp:
        data = resp.read()
    if len(data) < 10240:
        raise RuntimeError(f"Downloaded {sheet_id} is unexpectedly small ({len(data)} bytes)")
    with open(dst, "wb") as f:
        f.write(data)
    return dst


def decode_audio_f64(path):
    if not os.path.isfile(FFMPEG):
        raise FileNotFoundError(f"ffmpeg not found at {FFMPEG}")
    cmd = [
        FFMPEG,
        "-v", "error",
        "-i", path,
        "-f", "f32le",
        "-acodec", "pcm_f32le",
        "-ac", "1",
        "-ar", str(SR),
        "-",
    ]
    raw = subprocess.check_output(cmd)
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def highpass_fft(sig, f_cut=35.0):
    n = len(sig)
    if n < 64:
        return sig - np.mean(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    spec = np.fft.rfft(sig)
    lo = f_cut * 0.5
    hi = f_cut * 1.5
    w = np.clip((freqs - lo) / max(1.0, hi - lo), 0.0, 1.0)
    win = 0.5 - 0.5 * np.cos(w * math.pi)
    win[0] = 0.0
    return np.fft.irfft(spec * win, n=n)


def trim_silence(sig, thresh_rel=0.008, thresh_abs=0.0018, pad_head_ms=22.0, pad_tail_ms=38.0):
    """Trim dead head/tail silence while preserving soft gasps, giggles, and whispered endings."""
    n = len(sig)
    win = int(0.010 * SR)
    if n < win * 4:
        return sig
    n_win = n // win
    rms_w = np.sqrt(np.mean(sig[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    pk_rms = float(np.max(rms_w)) if n_win else 0.0
    if pk_rms < 1e-6:
        return sig
    thresh = max(thresh_abs, pk_rms * thresh_rel)
    active = np.where(rms_w >= thresh)[0]
    if len(active) == 0:
        return sig
    i0 = max(0, int(active[0] * win - pad_head_ms * SR / 1000.0))
    i1 = min(n, int((active[-1] + 1) * win + pad_tail_ms * SR / 1000.0))
    return sig[i0:i1]


def find_two_split_points(sig, sheet_id):
    """Split a 3-line sheet at its 2 deepest inter-line silence valleys.

    Constraints:
      - Primary candidate valleys: contiguous low-energy runs >= 0.22s.
      - Every resulting trimmed segment must be >= 1.10s.
      - Fallback: lowest-energy smoothed troughs in 28%..72% enforcing min segment >= 1.10s.
    """
    hop_s = 0.010
    win = int(hop_s * SR)
    n_win = len(sig) // win
    if n_win < 300:
        raise ValueError(f"{sheet_id}: audio too short ({len(sig)/SR:.2f}s)")

    rms = np.sqrt(np.mean(sig[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    pk = float(np.max(rms))
    valley_thr = max(0.0035, pk * 0.032)
    act_idx = np.where(rms >= valley_thr)[0]
    if len(act_idx) < 20:
        raise ValueError(f"{sheet_id}: insufficient active speech frames")

    a0 = int(act_idx[0])
    a1 = int(act_idx[-1])
    t_start = a0 * hop_s
    t_end = (a1 + 1) * hop_s
    span = max(0.1, t_end - t_start)

    # Smooth 50 ms RMS envelope to locate true quietest trough inside each valley
    kernel = np.ones(5, dtype=np.float64) / 5.0
    smooth_rms = np.convolve(rms, kernel, mode="same")

    silent = rms < valley_thr
    valleys = []
    i = a0
    min_frames = int(round(MIN_VALLEY_SEC / hop_s))
    while i <= a1:
        if silent[i]:
            j = i
            while j <= a1 and silent[j]:
                j += 1
            if (j - i) >= min_frames:
                dur = (j - i) * hop_s
                sub_smooth = smooth_rms[i:j]
                best_local = int(np.argmin(sub_smooth))
                cut_idx = i + best_local
                cut_t = (cut_idx + 0.5) * hop_s
                floor_rms = float(np.min(sub_smooth))
                mean_rms = float(np.mean(rms[i:j]))
                rel = (cut_t - t_start) / span
                # Depth combines silence duration and digital-zero silence floor
                depth = dur / (floor_rms + 0.00012)
                valleys.append({
                    "s0": i * hop_s,
                    "s1": j * hop_s,
                    "dur": dur,
                    "cut_t": cut_t,
                    "cut_sample": int(round(cut_t * SR)),
                    "floor_rms": floor_rms,
                    "mean_rms": mean_rms,
                    "rel": rel,
                    "depth": depth,
                })
            i = j
        else:
            i += 1

    def trimmed_len_sec(s_idx0, s_idx1):
        seg = trim_silence(sig[s_idx0:s_idx1])
        return len(seg) / float(SR)

    best_pair = None
    best_score = -1.0

    for idx1 in range(len(valleys)):
        v1 = valleys[idx1]
        if not (0.16 <= v1["rel"] <= 0.52):
            continue
        d1 = trimmed_len_sec(0, v1["cut_sample"])
        if d1 < MIN_SEGMENT_SEC:
            continue

        for idx2 in range(idx1 + 1, len(valleys)):
            v2 = valleys[idx2]
            if not (0.48 <= v2["rel"] <= 0.86):
                continue
            if (v2["rel"] - v1["rel"]) < 0.18:
                continue

            d2 = trimmed_len_sec(v1["cut_sample"], v2["cut_sample"])
            d3 = trimmed_len_sec(v2["cut_sample"], len(sig))
            if d2 < MIN_SEGMENT_SEC or d3 < MIN_SEGMENT_SEC:
                continue

            # Gentle balance weight centered on (1/3, 2/3) so true inter-line [long pause]
            # valleys always beat mid-sentence dramatic pauses
            bal = math.exp(-4.5 * ((v1["rel"] - (1.0 / 3.0)) ** 2 + (v2["rel"] - (2.0 / 3.0)) ** 2))
            score = (math.sqrt(v1["depth"]) + math.sqrt(v2["depth"])) * bal
            if score > best_score:
                best_score = score
                best_pair = (v1, v2)

    if best_pair is not None:
        v1, v2 = best_pair
        print(
            f"  [{sheet_id}] Valleys: cut1={v1['cut_t']:.2f}s "
            f"([{v1['s0']:.2f}..{v1['s1']:.2f}] dur={v1['dur']:.2f}s floor={v1['floor_rms']:.5f}), "
            f"cut2={v2['cut_t']:.2f}s "
            f"([{v2['s0']:.2f}..{v2['s1']:.2f}] dur={v2['dur']:.2f}s floor={v2['floor_rms']:.5f})"
        )
        return v1["cut_sample"], v2["cut_sample"]

    # Fallback: lowest-energy 220 ms trough in 28%..72% (split into 28%..48% and 52%..72%)
    print(f"  [{sheet_id}] Using fallback lowest-energy trough search in 28%..72%")
    trough_win = max(1, int(round(0.22 / hop_s)))
    trough_env = np.convolve(rms, np.ones(trough_win) / trough_win, mode="same")

    def pick_trough(r_lo, r_hi, min_after_sample, max_before_sample):
        lo_i = max(a0, int(round((t_start + r_lo * span) / hop_s)))
        hi_i = min(a1, int(round((t_start + r_hi * span) / hop_s)))
        candidates = []
        for k in range(lo_i, hi_i + 1):
            samp = int(round((k + 0.5) * hop_s * SR))
            if (samp - min_after_sample) >= int(MIN_SEGMENT_SEC * SR) and (max_before_sample - samp) >= int(MIN_SEGMENT_SEC * SR):
                candidates.append((trough_env[k], samp))
        if not candidates:
            samp = int(round((t_start + 0.5 * (r_lo + r_hi) * span) * SR))
            return samp
        candidates.sort(key=lambda x: x[0])
        return candidates[0][1]

    c1 = pick_trough(0.28, 0.48, 0, len(sig) - int(MIN_SEGMENT_SEC * SR))
    c2 = pick_trough(0.52, 0.72, c1, len(sig))
    return c1, c2


def active_rms(sig):
    """RMS over active 20 ms speech frames so expressive dramatic pauses aren't over-boosted."""
    win = int(0.020 * SR)
    n = len(sig)
    if n < win * 2:
        return float(np.sqrt(np.mean(sig ** 2))) if n else 0.0
    n_win = n // win
    rms_w = np.sqrt(np.mean(sig[: n_win * win].reshape(n_win, win) ** 2, axis=1))
    overall = float(np.sqrt(np.mean(sig ** 2)))
    mask = rms_w >= max(0.008, overall * 0.35)
    if np.any(mask):
        return float(np.sqrt(np.mean(rms_w[mask] ** 2)))
    return overall


def soft_limit(sig, knee=0.63, ceiling=PEAK_CEILING):
    """Smooth tanh soft-knee limiter keeping peak strictly <= ceiling."""
    a = np.abs(sig)
    over = a > knee
    if not np.any(over):
        return sig
    out = sig.copy()
    span = ceiling - knee
    out[over] = np.sign(sig[over]) * (knee + span * np.tanh((a[over] - knee) / span))
    return out


def apply_cosine_fades(sig, fade_ms=15.0):
    """Apply 15 ms raised-cosine fade-in and fade-out."""
    out = sig.copy()
    n = len(out)
    f_len = min(int(round(fade_ms * SR / 1000.0)), n // 4)
    if f_len > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, f_len))
        out[:f_len] *= ramp
        out[-f_len:] *= ramp[::-1]
    return out


def master_and_export_wav(out_name, raw_seg):
    x = np.asarray(raw_seg, dtype=np.float64)
    x = highpass_fft(x, 35.0)
    x = trim_silence(x)

    # Level active speech RMS toward ~0.165 (with soft-knee peak protection <= 0.835)
    cur_act = active_rms(x)
    if cur_act > 1e-6:
        gain = float(np.clip(TARGET_RMS / cur_act, 0.10, 4.50))
        x = x * gain

    x = soft_limit(x, knee=0.63, ceiling=PEAK_CEILING)

    # Second gentle overall RMS pass so overall clip RMS stays closely centered near ~0.165
    cur_all = float(np.sqrt(np.mean(x ** 2))) if len(x) else 0.0
    if 1e-6 < cur_all < TARGET_RMS * 0.90:
        boost = min(1.30, (TARGET_RMS * 0.96) / cur_all)
        x = soft_limit(x * boost, knee=0.63, ceiling=PEAK_CEILING)

    x = apply_cosine_fades(x, fade_ms=15.0)

    # Final DC removal and strict peak ceiling guard
    x = x - np.mean(x)
    pk = float(np.max(np.abs(x))) if len(x) else 0.0
    if pk > PEAK_CEILING:
        x = x * (PEAK_CEILING / pk)
        x = x - np.mean(x)

    pcm = np.clip(np.round(x * 32767.0), -32766, 32766).astype("<i2")
    out_path = os.path.join(ASSETS_DIR, out_name)
    with wave.open(out_path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())

    dur = len(pcm) / float(SR)
    final_f = pcm.astype(np.float64) / 32767.0
    rms_val = float(np.sqrt(np.mean(final_f ** 2)))
    act_val = active_rms(final_f)
    pk_val = float(np.max(np.abs(final_f)))
    print(
        f"    -> {out_name:28s} dur={dur:5.2f}s  rms={rms_val:.3f} (act={act_val:.3f})  pk={pk_val:.3f}"
    )
    return out_path, dur


def verify_all_wavs(expected_names):
    print("\n=== Auditing All 21 ElevenLabs Deliverable WAVs ===")
    total_bytes = 0
    errors = []
    results = []

    for fname in expected_names:
        path = os.path.join(ASSETS_DIR, fname)
        if not os.path.isfile(path):
            errors.append(f"MISSING: {fname}")
            continue

        size = os.path.getsize(path)
        total_bytes += size

        with open(path, "rb") as f:
            hdr = f.read(44)
        if len(hdr) < 44:
            errors.append(f"{fname}: truncated header ({len(hdr)} bytes)")
            continue

        riff, _, wave_id = struct.unpack("<4sI4s", hdr[:12])
        fmt_id, fmt_size, audio_fmt, ch, rate, _, _, bits = struct.unpack("<4sIHHIIHH", hdr[12:36])

        with wave.open(path, "rb") as wf:
            n_frames = wf.getnframes()
            pcm = np.frombuffer(wf.readframes(n_frames), dtype="<i2")

        dur = n_frames / float(rate)
        flt = pcm.astype(np.float64) / 32767.0
        rms = float(np.sqrt(np.mean(flt ** 2)))
        act = active_rms(flt)
        pk = float(np.max(np.abs(flt)))
        dc = abs(float(np.mean(flt)))
        clipped = int(np.sum(np.abs(pcm) >= 32767))

        ok = True
        if riff != b"RIFF" or wave_id != b"WAVE" or fmt_id != b"fmt ":
            errors.append(f"{fname}: invalid RIFF/WAVE/fmt header")
            ok = False
        if fmt_size != 16 or audio_fmt != 1 or ch != 1 or rate != 44100 or bits != 16:
            errors.append(f"{fname}: bad PCM format (fmt={audio_fmt}, ch={ch}, rate={rate}, bits={bits})")
            ok = False
        if dur < MIN_SEGMENT_SEC or dur > 12.0:
            errors.append(f"{fname}: unexpected duration {dur:.2f}s")
            ok = False
        if rms < 0.08 or rms > 0.25:
            errors.append(f"{fname}: RMS out of target range ({rms:.4f})")
            ok = False
        if pk > 0.85:
            errors.append(f"{fname}: peak {pk:.4f} exceeds 0.85")
            ok = False
        if clipped > 0:
            errors.append(f"{fname}: {clipped} clipped samples")
            ok = False
        if dc > 0.002:
            errors.append(f"{fname}: DC offset {dc:.6f} too high")
            ok = False

        status = "PASS" if ok else "FAIL"
        print(
            f"  [{status}] {fname:28s} {size/1024:7.1f} KB  dur={dur:5.2f}s  "
            f"rms={rms:.3f} (act={act:.3f})  pk={pk:.3f}  dc={dc:.6f}"
        )
        results.append((fname, dur, size))

    total_mb = total_bytes / (1024.0 * 1024.0)
    print(f"\nSUMMARY: {len(results)}/21 WAVs verified, {total_bytes:,} bytes ({total_mb:.2f} MB), errors={len(errors)}")
    if errors:
        for err in errors:
            print("  ERROR:", err)
        sys.exit(1)
    print("ALL 21 ELEVENLABS WAVS PASSED VERIFICATION!")
    return results, total_mb


def main():
    force_dl = "--redownload" in sys.argv
    os.makedirs(ASSETS_DIR, exist_ok=True)
    os.makedirs(CACHE_DIR, exist_ok=True)

    # Seed cache from scratch folder if already fetched in current session
    scratch_raw = r"C:\Users\litvi\.gemini\antigravity\brain\fa7143ed-c558-4aa5-9c45-7b64a2175b5c\scratch\eleven_raw"
    if os.path.isdir(scratch_raw) and not force_dl:
        for sheet_id, _, _ in SHEETS:
            src_mp3 = os.path.join(scratch_raw, f"{sheet_id}.mp3")
            dst_mp3 = os.path.join(CACHE_DIR, f"{sheet_id}.mp3")
            if os.path.isfile(src_mp3) and not os.path.isfile(dst_mp3):
                with open(src_mp3, "rb") as sf, open(dst_mp3, "wb") as df:
                    df.write(sf.read())

    expected = []
    print("=== Building 21 ElevenLabs eleven_v4 Voiceover Clips ===")
    for sheet_id, url, out_names in SHEETS:
        mp3_path = download_sheet(sheet_id, url, force=force_dl)
        sig = decode_audio_f64(mp3_path)
        c1, c2 = find_two_split_points(sig, sheet_id)
        raw_segments = [sig[:c1], sig[c1:c2], sig[c2:]]
        for out_name, seg in zip(out_names, raw_segments):
            master_and_export_wav(out_name, seg)
            expected.append(out_name)

    verify_all_wavs(expected)


if __name__ == "__main__":
    main()
