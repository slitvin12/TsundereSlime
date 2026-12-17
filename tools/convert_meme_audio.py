"""Convert all 48 Tsundere Slime v2.0 meme MP3s into 44.1kHz 16-bit mono PCM WAVs.

Exclusive owner: audio-memes agent.
Outputs ONLY D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_meme_*.wav.
"""

import datetime
import json
import math
import os
import subprocess
import sys
import wave
import numpy as np

DOWNLOADS_DIR = r"C:\Users\litvi\Downloads"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
SR = 44100

# 15 MP3s owned exclusively by audio-anime (NEVER touch)
ANIME_EXCLUDED = {
    "eshchio-raz-pozvonish-ubiu-nafek.mp3",
    "shturval-udovolstviia.mp3",
    "nom-nom-nom_gPJiWn4.mp3",
    "im-not-a-dere-tsun-tsundere.mp3",
    "pora-vstavat-khoziain-anime-devochka.mp3",
    "yui-hirasawa-yahooo.mp3",
    "tuturu_1.mp3",
    "okhaeshechki-dattebaeshechki.mp3",
    "nyaa-3_rhsqpi3v2.mp3",
    "anime-girl-voice.mp3",
    "anime-ahh-extended-version.mp3",
    "anime-ston.mp3",
    "akh-poglubzhe-sempai.mp3",
    "jojos-bizarre-adventure-ay-ay-ay-ay-_-sound-effect.mp3",
    "romanceeeeeeeeeeeeee.mp3",
}

# Explicit clean mapping: source_mp3 -> (sound_id, optional_start_s, max_dur_s)
# Tracks > 9.5s are trimmed to their punchiest 8.2s-9.3s hook with a 0.30s fade-out.
MEME_MAP = {
    "9convert_9f6OCue.mp3": ("snd_meme_9convert", None, 8.5),
    "aaaaaaa-zhenshchina.mp3": ("snd_meme_zhenshchina", None, 8.5),
    "announcer_kill_monster_01_1.mp3": ("snd_meme_monster_kill", None, 9.5),
    "bobuliatsiia.mp3": ("snd_meme_bobuliatsiia", None, 8.8),
    "cat-laugh-meme-1.mp3": ("snd_meme_cat_laugh", None, 9.5),
    "da-zavali-ty-svoe.mp3": ("snd_meme_da_zavali", None, 9.5),
    "dimoooon.mp3": ("snd_meme_dimon", None, 8.7),
    "dlia-zdorovia-alkasha-chekushka.mp3": ("snd_meme_chekushka", None, 9.3),
    "est-probitie-chistoe.mp3": ("snd_meme_est_probitie", None, 9.5),
    "fart-funk_CjJMdYZ.mp3": ("snd_meme_fart_funk", 2.5, 9.0),
    "gimn-ukrainy.mp3": ("snd_meme_gimn_ukrainy", None, 9.0),
    "goida_hRZ6vDr.mp3": ("snd_meme_goida", None, 9.5),
    "hub-intro-sound.mp3": ("snd_meme_hub_intro", None, 9.5),
    "ia-nasral-v-turbinu-samoleta.mp3": ("snd_meme_turbina", None, 8.8),
    "khui-govno-pizda.mp3": ("snd_meme_triada", None, 9.5),
    "klass-priam-kak-vo-vtorom-team-fortress.mp3": ("snd_meme_tf2_klass", None, 9.5),
    "letit-na-samokate.mp3": ("snd_meme_samokat", None, 8.8),
    "lobotomy-sound-effect.mp3": ("snd_meme_lobotomy", None, 6.2),
    "long-brain-fart.mp3": ("snd_meme_brain_fart", None, 9.0),
    "m-e-o-w.mp3": ("snd_meme_meow_long", None, 9.5),
    "mama-ia-pokakal.mp3": ("snd_meme_mama_pokakal", None, 9.2),
    "meow-3.mp3": ("snd_meme_meow_short", None, 9.5),
    "mogged.mp3": ("snd_meme_mogged", None, 9.5),
    "nuagghhhh-scream_H3TDo14.mp3": ("snd_meme_nuaggh_scream", None, 9.5),
    "on-pokazyval-pisiun.mp3": ("snd_meme_pokazyval", None, 8.8),
    "perduliatsiia.mp3": ("snd_meme_perduliatsiia", None, 8.8),
    "popue.mp3": ("snd_meme_popue", None, 9.5),
    "punch-gaming-sound-effect-hd_RzlG1GE.mp3": ("snd_meme_punch", None, 9.5),
    "putin-bomba-vzryv.mp3": ("snd_meme_bomba_vzryv", None, 9.5),
    "rington-na-budilnik.mp3": ("snd_meme_budilnik", None, 8.8),
    "sad-meow-song.mp3": ("snd_meme_sad_meow", None, 9.0),
    "saliut-eblany-batia-doma-billy-butcher-i-the-boys.mp3": ("snd_meme_batia_doma", None, 9.5),
    "sania-khui-sosi-mp3.mp3": ("snd_meme_sania", None, 8.5),
    "shocked-sound-effect.mp3": ("snd_meme_shocked", None, 9.5),
    "sosat-amerika_UroO5KT.mp3": ("snd_meme_sosat_amerika", None, 9.0),
    "soundpad.mp3": ("snd_meme_soundpad", None, 8.5),
    "ston-rashidy.mp3": ("snd_meme_ston_rashidy", None, 9.5),
    "tu-tu-tu-du-max-verstappen.mp3": ("snd_meme_max_verstappen", None, 9.5),
    "uzbeki-spiat.mp3": ("snd_meme_uzbeki_spiat", None, 9.5),
    "v-mene-v-mozgakh-shchibonka.mp3": ("snd_meme_shchibonka", None, 9.5),
    "vania-3.mp3": ("snd_meme_vania", None, 8.8),
    "vinks-fonk.mp3": ("snd_meme_vinks_fonk", 2.0, 9.0),
    "vot-takaia-vot-kh-nia-sobachka.mp3": ("snd_meme_sobachka", None, 9.0),
    "weird-route-jingle.mp3": ("snd_meme_weird_route", None, 9.5),
    "wrong-answer-sound-effect.mp3": ("snd_meme_wrong_buzzer", None, 9.5),
    "zaika-davai.mp3": ("snd_meme_zaika_davai", None, 8.5),
    "zdravstvuite-nichtozhnye-nishchie-smertnye.mp3": ("snd_meme_elmo_god", None, 9.2),
    "zvuk-orla.mp3": ("snd_meme_zvuk_orla", None, 9.5),
}


def decode_mp3(path):
    cmd = [
        FFMPEG, "-v", "error", "-i", path,
        "-ac", "1", "-ar", str(SR), "-f", "f32le", "pipe:1",
    ]
    raw = subprocess.check_output(cmd)
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def run_loudnorm_pipe(sig):
    """Apply FFmpeg EBU R128 loudnorm (I=-15, TP=-2, LRA=11) on float64 mono audio."""
    in_bytes = sig.astype(np.float32).tobytes()
    cmd = [
        FFMPEG, "-v", "error",
        "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "pipe:0",
        "-af", "loudnorm=I=-15:TP=-2.0:LRA=11",
        "-ac", "1", "-ar", str(SR), "-f", "f32le", "pipe:1",
    ]
    proc = subprocess.run(cmd, input=in_bytes, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
    return np.frombuffer(proc.stdout, dtype=np.float32).astype(np.float64)


def trim_silence(sig, rel_thresh=0.022, abs_floor=0.004, pad_head_s=0.020, pad_tail_s=0.050):
    if len(sig) == 0:
        return sig
    pk = float(np.max(np.abs(sig)))
    if pk < 1e-7:
        return sig
    thr = max(abs_floor, pk * rel_thresh)
    # Use a 10ms sliding max envelope to avoid trimming quiet vocal breaths inside edges
    win = max(1, int(0.010 * SR))
    ab = np.abs(sig)
    # Fast block max
    n_blocks = (len(ab) + win - 1) // win
    padded = np.pad(ab, (0, n_blocks * win - len(ab)))
    bmax = padded.reshape(n_blocks, win).max(axis=1)
    active = np.where(bmax > thr)[0]
    if len(active) == 0:
        return sig
    start = max(0, int(active[0] * win) - int(pad_head_s * SR))
    end = min(len(sig), int((active[-1] + 1) * win) + int(pad_tail_s * SR))
    return sig[start:end]


def soft_limit(sig, knee=0.72, ceiling=0.84):
    """Transparent soft-knee limiter guaranteeing |y| <= ceiling with zero hard clipping."""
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


def process_clip(mp3_path, start_override, max_dur):
    sig = decode_mp3(mp3_path)
    sig = sig - np.mean(sig)

    # Pre-normalize ultra-quiet or wildly hot MP3s before silence detection
    pk0 = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk0 > 1e-7:
        sig = sig / pk0 * 0.90

    was_trimmed_tail = False
    if start_override is not None:
        s_idx = min(int(start_override * SR), max(0, len(sig) - SR))
        sig = sig[s_idx:]
        # Still trim any residual trailing silence
        sig = trim_silence(sig, rel_thresh=0.020, abs_floor=0.004, pad_head_s=0.005, pad_tail_s=0.050)
    else:
        sig = trim_silence(sig, rel_thresh=0.022, abs_floor=0.004, pad_head_s=0.018, pad_tail_s=0.055)

    max_samples = int(max_dur * SR)
    if len(sig) > max_samples:
        sig = sig[:max_samples]
        was_trimmed_tail = True

    dur = len(sig) / SR

    # Apply FFmpeg EBU R128 loudnorm for clips >= 2.2s; RMS-balance shorter clips cleanly
    if dur >= 2.2:
        try:
            ln = run_loudnorm_pipe(sig)
            if len(ln) > int(0.8 * len(sig)):
                sig = ln[:len(sig)] if len(ln) > len(sig) else ln
        except Exception as e:
            print(f"  [warn] loudnorm fallback for {os.path.basename(mp3_path)}: {e}")

    sig = sig - np.mean(sig)

    # RMS-balance pass: tame earrape tracks & boost whisper tracks (e.g. uzbeki-spiat)
    rms = float(np.sqrt(np.mean(sig ** 2))) if len(sig) else 0.0
    target_rms = 0.165
    if rms > 1e-6:
        # Gently pull toward target_rms without over-amplifying sparse spikes
        gain = target_rms / rms
        gain = min(gain, 6.0)
        gain = max(gain, 0.25)
        sig = sig * gain

    # Soft-knee limit so peak <= 0.84 (-1.5 dBFS) with zero hard clipping
    sig = soft_limit(sig, knee=0.68, ceiling=0.84)

    fade_in_s = 0.030 if start_override is not None else 0.015
    fade_out_s = 0.300 if was_trimmed_tail else 0.025
    sig = apply_fade(sig, fade_in_s, fade_out_s)

    # Final DC removal + strict ceiling check
    sig = sig - np.mean(sig)
    pk = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk > 0.85:
        sig = sig * (0.84 / pk)

    return sig


def save_and_verify_wav(out_path, sig):
    pcm = np.clip(np.round(sig * 32767.0), -32766, 32766).astype("<i2")
    with wave.open(out_path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())

    # Independent RIFF/header & signal audit
    with open(out_path, "rb") as f:
        hdr = f.read(44)
    assert hdr[0:4] == b"RIFF" and hdr[8:12] == b"WAVE", f"Bad RIFF header: {out_path}"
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
    assert pk <= 0.88, f"Peak too hot: {out_path} pk={pk}"
    assert clipped == 0, f"Clipped samples ({clipped}): {out_path}"
    return {
        "dur": round(nf / SR, 2),
        "bytes": os.path.getsize(out_path),
        "rms": round(rms, 3),
        "peak": round(pk, 3),
        "dc": round(dc, 6),
    }


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    today = datetime.date(2026, 12, 17)
    found = sorted(
        f for f in os.listdir(DOWNLOADS_DIR)
        if f.lower().endswith(".mp3")
        and datetime.datetime.fromtimestamp(os.path.getmtime(os.path.join(DOWNLOADS_DIR, f))).date() == today
        and f not in ANIME_EXCLUDED
    )

    missing_in_map = [f for f in found if f not in MEME_MAP]
    extra_in_map = [f for f in MEME_MAP if f not in found]
    if missing_in_map or extra_in_map:
        print(f"ERROR: mismatch! missing_in_map={missing_in_map}, extra_in_map={extra_in_map}")
        sys.exit(1)

    results = {}
    total_bytes = 0
    total_dur = 0.0
    print(f"Converting {len(found)} meme MP3s -> {ASSETS_DIR}\\snd_meme_*.wav ...")
    for idx, fn in enumerate(found, 1):
        sound_id, start_ov, max_dur = MEME_MAP[fn]
        src_path = os.path.join(DOWNLOADS_DIR, fn)
        out_path = os.path.join(ASSETS_DIR, f"{sound_id}.wav")
        sig = process_clip(src_path, start_ov, max_dur)
        stats = save_and_verify_wav(out_path, sig)
        results[sound_id] = stats
        total_bytes += stats["bytes"]
        total_dur += stats["dur"]
        print(
            f"{idx:2d}. {sound_id:<26s} dur={stats['dur']:5.2f}s "
            f"size={stats['bytes']/1024:6.1f}KB rms={stats['rms']:.3f} pk={stats['peak']:.3f} dc={stats['dc']:.5f}"
        )

    mb = total_bytes / (1024 * 1024)
    print(f"\nAUDIT PASSED: {len(results)} WAVs | total_dur={total_dur:.2f}s | total_size={mb:.2f} MB | 44100 Hz 16-bit mono | 0 clipping")

    # Save duration manifest in temp for catalog authoring
    manifest_path = os.path.join(os.environ.get("TEMP", "."), "tsundere_meme_manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as mf:
        json.dump(results, mf, indent=2, sort_keys=True)
    print(f"Manifest written: {manifest_path}")


if __name__ == "__main__":
    main()
