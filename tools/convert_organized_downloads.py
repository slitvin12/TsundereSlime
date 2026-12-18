"""Convert the exact 31 whitelisted meme/anime/SFX audio files from _Organized_Downloads.

Exclusive owner: audio-memes agent (Wave A).
STRICT PRIVACY WHITELIST: reads ONLY the 31 explicitly whitelisted files below;
NEVER lists, reads, or touches any other file in _Organized_Downloads.
Outputs ONLY D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_dl_*.wav.
"""

import json
import math
import os
import subprocess
import sys
import wave
import numpy as np

SRC_DIR = r"C:\Users\litvi\Downloads\_Organized_Downloads\1_СОХРАНИТЬ\05_Музыка_Аудио"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
SR = 44100

# Exact 31-file privacy whitelist: (source_filename, target_id, max_dur_s, fade_out_if_trimmed_s)
WHITELIST_SPECS = [
    ("jixaw-metal-pipe-falling-sound.mp3", "snd_dl_metal_pipe", 18.5, 0.30),
    ("za-warudo-stop-time-sound.mp3", "snd_dl_za_warudo", 18.5, 0.30),
    ("kingcrimson.mp3", "snd_dl_king_crimson", 18.5, 0.30),
    ("made-in-heaven-sfx.mp3", "snd_dl_made_in_heaven", 18.5, 0.30),
    ("yoshikage-kira-theme-ringtone.mp3", "snd_dl_kira_theme", 18.5, 0.30),
    ("stavliu-dushu-svoei-materi.mp3", "snd_dl_stavliu_dushu", 18.5, 0.30),
    ("attack-on-titan-rojo.mp3", "snd_dl_aot_theme", 18.5, 0.30),
    ("eren-titan-roar.mp3", "snd_dl_titan_roar", 18.5, 0.30),
    ("dragon-studio-colossal-footsteps-467495.mp3", "snd_dl_colossal_steps", 18.5, 0.30),
    ("prosto-daite-uzhe-pult-ot-iaderki.mp3", "snd_dl_pult_iaderki", 18.5, 0.25),
    ("pozharnaia-trevoga.mp3", "snd_dl_pozharnaia", 18.5, 0.30),
    ("jeremayjimenez-greece-eas-alarm-451404.mp3", "snd_dl_eas_alarm", 18.5, 0.30),
    ("yippee-tbh.mp3", "snd_dl_yippee", 18.5, 0.30),
    ("nya_2xyALFL.mp3", "snd_dl_ichi_ni_san_nya", 18.5, 0.30),
    ("aguliatsiia.mp3", "snd_dl_aguliatsiia", 18.5, 0.30),
    ("gugugaga01.mp3", "snd_dl_gugugaga_1", 18.5, 0.30),
    ("gugugagah.mp3", "snd_dl_gugugaga_2", 18.5, 0.30),
    ("22933-chiki-briki.mp3", "snd_dl_chiki_briki", 18.5, 0.30),
    ("1738-song.mp3", "snd_dl_1738_boombox", 17.2, 0.30),
    ("devochka-uensdei.mp3", "snd_dl_uensdei", 17.2, 0.30),
    ("sistema-poiska-pi-sa.mp3", "snd_dl_sistema_poiska", 18.5, 0.30),
    ("rezultaty-po-zaprosu-robloks.mp3", "snd_dl_robloks", 18.5, 0.30),
    ("skachai-maks.mp3", "snd_dl_skachai_maks", 18.5, 0.30),
    ("do-slobody-doedu.mp3", "snd_dl_do_slobody", 18.5, 0.30),
    ("bliaiaiat.mp3", "snd_dl_bliaiaiat", 18.5, 0.30),
    ("putin-vinovat.mp3", "snd_dl_vinovat", 18.5, 0.30),
    ("Ти шо, долбойоб.m4a", "snd_dl_ty_sho", 18.5, 0.30),
    ("orchastra-cut2.mp3", "snd_dl_orchestra_hit", 18.5, 0.30),
    ("Voicy_Balloon Boy Scary Laugh .mp3", "snd_dl_balloon_laugh", 18.5, 0.30),
    ("universfield-horror-impact-hit-567238.mp3", "snd_dl_horror_hit", 18.5, 0.30),
    ("freesound_community-sucked-into-classroom-103774.mp3", "snd_dl_sucked_vortex", 18.5, 0.30),
]


def decode_audio(path):
    cmd = [
        FFMPEG, "-v", "error", "-i", path,
        "-ac", "1", "-ar", str(SR), "-f", "f32le", "pipe:1",
    ]
    raw = subprocess.check_output(cmd)
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def run_loudnorm_pipe(sig):
    in_bytes = sig.astype(np.float32).tobytes()
    cmd = [
        FFMPEG, "-v", "error",
        "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "pipe:0",
        "-af", "loudnorm=I=-15:TP=-2.0:LRA=11",
        "-ac", "1", "-ar", str(SR), "-f", "f32le", "pipe:1",
    ]
    proc = subprocess.run(cmd, input=in_bytes, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
    return np.frombuffer(proc.stdout, dtype=np.float32).astype(np.float64)


def trim_silence(sig, rel_thresh=0.018, abs_floor=0.0035, pad_head_s=0.020, pad_tail_s=0.065):
    if len(sig) == 0:
        return sig
    pk = float(np.max(np.abs(sig)))
    if pk < 1e-7:
        return sig
    thr = max(abs_floor, pk * rel_thresh)
    win = max(1, int(0.010 * SR))
    ab = np.abs(sig)
    n_blocks = (len(ab) + win - 1) // win
    padded = np.pad(ab, (0, n_blocks * win - len(ab)))
    bmax = padded.reshape(n_blocks, win).max(axis=1)
    active = np.where(bmax > thr)[0]
    if len(active) == 0:
        return sig
    start = max(0, int(active[0] * win) - int(pad_head_s * SR))
    end = min(len(sig), int((active[-1] + 1) * win) + int(pad_tail_s * SR))
    return sig[start:end]


def soft_limit(sig, knee=0.68, ceiling=0.84):
    ab = np.abs(sig)
    headroom = ceiling - knee
    excess = np.maximum(0.0, ab - knee)
    limited = knee + headroom * np.tanh(excess / headroom)
    return np.where(ab > knee, np.sign(sig) * limited, sig)


def apply_fade(sig, fade_in_s, fade_out_s):
    sig = sig.copy()
    n = len(sig)
    fi = min(int(fade_in_s * SR), n // 4)
    fo = min(int(fade_out_s * SR), n // 3)
    if fi > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi))
        sig[:fi] *= ramp
    if fo > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fo))
        sig[-fo:] *= ramp[::-1]
    return sig


def process_clip(src_path, max_dur, trimmed_fade_out_s):
    sig = decode_audio(src_path)
    sig = sig - np.mean(sig)

    pk0 = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk0 > 1e-7:
        sig = sig / pk0 * 0.90

    sig = trim_silence(sig, rel_thresh=0.018, abs_floor=0.0035, pad_head_s=0.020, pad_tail_s=0.065)

    was_trimmed_tail = False
    max_samples = int(round(max_dur * SR))
    if len(sig) > max_samples:
        sig = sig[:max_samples]
        was_trimmed_tail = True

    dur = len(sig) / SR
    if dur >= 2.2:
        try:
            ln = run_loudnorm_pipe(sig)
            if len(ln) > int(0.8 * len(sig)):
                sig = ln[:len(sig)] if len(ln) > len(sig) else ln
        except Exception as e:
            print(f"  [warn] loudnorm fallback for {os.path.basename(src_path)}: {e}")

    sig = sig - np.mean(sig)

    rms = float(np.sqrt(np.mean(sig ** 2))) if len(sig) else 0.0
    target_rms = 0.165
    if rms > 1e-6:
        gain = max(0.25, min(6.0, target_rms / rms))
        sig = sig * gain

    sig = soft_limit(sig, knee=0.68, ceiling=0.84)

    fade_in_s = 0.015
    fade_out_s = trimmed_fade_out_s if was_trimmed_tail else 0.025
    sig = apply_fade(sig, fade_in_s, fade_out_s)

    sig = sig - np.mean(sig)
    pk = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk > 0.841:
        sig = sig * (0.838 / pk)

    return sig


def save_and_verify_wav(out_path, sig, max_peak=0.8414):
    pcm = np.clip(np.round(sig * 32767.0), -32766, 32766).astype("<i2")
    with wave.open(out_path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())

    with open(out_path, "rb") as f:
        hdr = f.read(44)
    assert hdr[0:4] == b"RIFF" and hdr[8:12] == b"WAVE", f"Bad RIFF: {out_path}"
    with wave.open(out_path, "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        fr = wf.getframerate()
        nf = wf.getnframes()
        raw = wf.readframes(nf)
    assert ch == 1 and sw == 2 and fr == SR and nf > 0, f"Bad WAV params: {out_path}"
    arr = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32767.0
    pk = float(np.max(np.abs(arr)))
    rms = float(np.sqrt(np.mean(arr ** 2)))
    dc = abs(float(np.mean(arr)))
    clipped = int(np.sum(np.abs(np.frombuffer(raw, dtype="<i2")) >= 32767))
    assert rms > 0.01, f"Near-silent WAV: {out_path} rms={rms}"
    assert pk <= max_peak, f"Peak exceeded {max_peak}: {out_path} pk={pk}"
    assert clipped == 0, f"Clipped samples ({clipped}): {out_path}"
    return {
        "dur": round(nf / SR, 2),
        "bytes": os.path.getsize(out_path),
        "rms": round(rms, 3),
        "peak": round(pk, 3),
        "peak_dbfs": round(20.0 * math.log10(max(pk, 1e-9)), 2),
        "dc": round(dc, 6),
    }


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    assert len(WHITELIST_SPECS) == 31, f"Expected 31 whitelist specs, got {len(WHITELIST_SPECS)}"

    results = {}
    total_bytes = 0
    total_dur = 0.0
    print(f"Converting {len(WHITELIST_SPECS)} strictly whitelisted files -> {ASSETS_DIR}\\snd_dl_*.wav ...")
    for idx, (src_fn, sound_id, max_dur, trimmed_fade) in enumerate(WHITELIST_SPECS, 1):
        src_path = os.path.join(SRC_DIR, src_fn)
        if not os.path.isfile(src_path):
            print(f"ERROR: Missing whitelisted file: {src_path}")
            sys.exit(1)
        out_path = os.path.join(ASSETS_DIR, f"{sound_id}.wav")
        sig = process_clip(src_path, max_dur, trimmed_fade)
        stats = save_and_verify_wav(out_path, sig)
        results[sound_id] = stats
        total_bytes += stats["bytes"]
        total_dur += stats["dur"]
        print(
            f"{idx:2d}. {sound_id:<26s} dur={stats['dur']:5.2f}s "
            f"size={stats['bytes']/1024:6.1f}KB rms={stats['rms']:.3f} "
            f"pk={stats['peak']:.3f} ({stats['peak_dbfs']:5.2f} dBFS) dc={stats['dc']:.5f}"
        )

    mb = total_bytes / (1024 * 1024)
    print(
        f"\nAUDIT PASSED: {len(results)}/31 snd_dl_*.wav files ({mb:.2f} MB, {total_dur:.2f}s) | "
        f"44100 Hz 16-bit mono PCM | peak <= -1.5 dBFS | 0 clipping | 0 DC offset!"
    )

    manifest_path = os.path.join(os.environ.get("TEMP", "."), "tsundere_dl31_manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as mf:
        json.dump(results, mf, indent=2, sort_keys=True)
    print(f"Manifest written: {manifest_path}")


if __name__ == "__main__":
    main()
