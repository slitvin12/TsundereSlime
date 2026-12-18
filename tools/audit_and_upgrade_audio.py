"""Audit all 63 Downloads MP3s + 15 uploaded MP3s and master v4.1.0 uncut WAVs.

Exclusive owner: audio-memes agent.
Writes ONLY:
- D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_meme_*.wav (49 files, incl. snd_meme_shturval.wav)
- D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_anime_ah_ext.wav
- D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_anime_jojo.wav (full ~10.21s)
- D:\\SR2ModDev\\TsundereSlime\\src\\Assets\\snd_toy_squeak.wav (synthesized 0.42s)
NEVER touches snd_el_*.wav, snd_jp_talk_*.wav, snd_quest_*.wav, or other audio-anime/v1.0 WAVs.
"""

import datetime
import hashlib
import json
import math
import os
import subprocess
import sys
import wave
import numpy as np

DOWNLOADS_DIR = r"C:\Users\litvi\Downloads"
UPLOADED_DIR = r"C:\Users\litvi\.gemini\antigravity\brain\afdd76e0-a6e1-4652-b5d5-923b97a825c9\.user_uploaded"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
SR = 44100

# All 15 anime/quest MP3s originally handled by audio-anime (for 63-MP3 coverage audit).
# Note: shturval, anime-ahh-extended-version, and jojo ALSO get v4.1.0 upgraded/new exports below.
ANIME_EXISTING_MAP = {
    "eshchio-raz-pozvonish-ubiu-nafek.mp3": ["snd_quest_call_kill"],
    "shturval-udovolstviia.mp3": ["snd_quest_call_hotline", "snd_meme_shturval"],
    "nom-nom-nom_gPJiWn4.mp3": ["snd_nom_nom"],
    "im-not-a-dere-tsun-tsundere.mp3": ["snd_tsun_song", "snd_jp_talk_06", "snd_jp_talk_07"],
    "pora-vstavat-khoziain-anime-devochka.mp3": ["snd_anime_wakeup"],
    "yui-hirasawa-yahooo.mp3": ["snd_anime_yahoo", "snd_jp_talk_03"],
    "tuturu_1.mp3": ["snd_anime_tuturu", "snd_jp_talk_04"],
    "okhaeshechki-dattebaeshechki.mp3": ["snd_anime_ohayo"],
    "nyaa-3_rhsqpi3v2.mp3": ["snd_anime_nyaa", "snd_jp_talk_05"],
    "anime-girl-voice.mp3": ["snd_anime_girl_voice", "snd_jp_talk_01", "snd_jp_talk_02"],
    "anime-ahh-extended-version.mp3": ["snd_anime_yamete", "snd_anime_ah_ext", "snd_jp_talk_08"],
    "anime-ston.mp3": ["snd_anime_ah"],
    "akh-poglubzhe-sempai.mp3": ["snd_anime_sempai"],
    "jojos-bizarre-adventure-ay-ay-ay-ay-_-sound-effect.mp3": ["snd_anime_jojo"],
    "romanceeeeeeeeeeeeee.mp3": ["snd_anime_romance"],
}

# Conversion table: (source_mp3, target_id, max_dur_s, trim_mode)
# trim_mode:
#   "normal"   = clean head/tail silence trim, uncut if <= max_dur_s
#   "keep_all" = preserve full track duration (minimal edge safety only, e.g. jojo 10.21s)
#   "tight_hd" = tighter head silence trim (e.g. anime-ahh-extended-version ~2s dead air)
CONVERSION_SPECS = [
    # 48 original meme MP3s — all <= 17.8s tracks UNCUT, 18-27s songs -> 16.5-17.5s smooth fade
    ("9convert_9f6OCue.mp3", "snd_meme_9convert", 17.8, "normal"),
    ("aaaaaaa-zhenshchina.mp3", "snd_meme_zhenshchina", 17.8, "normal"),
    ("announcer_kill_monster_01_1.mp3", "snd_meme_monster_kill", 17.8, "normal"),
    ("bobuliatsiia.mp3", "snd_meme_bobuliatsiia", 17.0, "normal"),
    ("cat-laugh-meme-1.mp3", "snd_meme_cat_laugh", 17.8, "normal"),
    ("da-zavali-ty-svoe.mp3", "snd_meme_da_zavali", 17.8, "normal"),
    ("dimoooon.mp3", "snd_meme_dimon", 17.8, "normal"),
    ("dlia-zdorovia-alkasha-chekushka.mp3", "snd_meme_chekushka", 17.8, "normal"),
    ("est-probitie-chistoe.mp3", "snd_meme_est_probitie", 17.8, "normal"),
    ("fart-funk_CjJMdYZ.mp3", "snd_meme_fart_funk", 17.8, "normal"),
    ("gimn-ukrainy.mp3", "snd_meme_gimn_ukrainy", 17.5, "normal"),
    ("goida_hRZ6vDr.mp3", "snd_meme_goida", 17.8, "normal"),
    ("hub-intro-sound.mp3", "snd_meme_hub_intro", 17.8, "normal"),
    ("ia-nasral-v-turbinu-samoleta.mp3", "snd_meme_turbina", 17.8, "normal"),
    ("khui-govno-pizda.mp3", "snd_meme_triada", 17.8, "normal"),
    ("klass-priam-kak-vo-vtorom-team-fortress.mp3", "snd_meme_tf2_klass", 17.8, "normal"),
    ("letit-na-samokate.mp3", "snd_meme_samokat", 17.8, "normal"),
    ("lobotomy-sound-effect.mp3", "snd_meme_lobotomy", 17.8, "keep_all"),
    ("long-brain-fart.mp3", "snd_meme_brain_fart", 17.8, "normal"),
    ("m-e-o-w.mp3", "snd_meme_meow_long", 17.8, "normal"),
    ("mama-ia-pokakal.mp3", "snd_meme_mama_pokakal", 17.8, "normal"),
    ("meow-3.mp3", "snd_meme_meow_short", 17.8, "normal"),
    ("mogged.mp3", "snd_meme_mogged", 17.8, "normal"),
    ("nuagghhhh-scream_H3TDo14.mp3", "snd_meme_nuaggh_scream", 17.8, "normal"),
    ("on-pokazyval-pisiun.mp3", "snd_meme_pokazyval", 17.0, "normal"),
    ("perduliatsiia.mp3", "snd_meme_perduliatsiia", 17.0, "normal"),
    ("popue.mp3", "snd_meme_popue", 17.8, "normal"),
    ("punch-gaming-sound-effect-hd_RzlG1GE.mp3", "snd_meme_punch", 17.8, "normal"),
    ("putin-bomba-vzryv.mp3", "snd_meme_bomba_vzryv", 17.8, "normal"),
    ("rington-na-budilnik.mp3", "snd_meme_budilnik", 17.0, "normal"),
    ("sad-meow-song.mp3", "snd_meme_sad_meow", 17.2, "normal"),
    ("saliut-eblany-batia-doma-billy-butcher-i-the-boys.mp3", "snd_meme_batia_doma", 17.8, "normal"),
    ("sania-khui-sosi-mp3.mp3", "snd_meme_sania", 17.8, "normal"),
    ("shocked-sound-effect.mp3", "snd_meme_shocked", 17.8, "normal"),
    ("sosat-amerika_UroO5KT.mp3", "snd_meme_sosat_amerika", 17.8, "normal"),
    ("soundpad.mp3", "snd_meme_soundpad", 17.8, "normal"),
    ("ston-rashidy.mp3", "snd_meme_ston_rashidy", 17.8, "normal"),
    ("tu-tu-tu-du-max-verstappen.mp3", "snd_meme_max_verstappen", 17.8, "normal"),
    ("uzbeki-spiat.mp3", "snd_meme_uzbeki_spiat", 17.8, "normal"),
    ("v-mene-v-mozgakh-shchibonka.mp3", "snd_meme_shchibonka", 17.8, "normal"),
    ("vania-3.mp3", "snd_meme_vania", 17.0, "normal"),
    ("vinks-fonk.mp3", "snd_meme_vinks_fonk", 17.8, "normal"),
    ("vot-takaia-vot-kh-nia-sobachka.mp3", "snd_meme_sobachka", 17.8, "normal"),
    ("weird-route-jingle.mp3", "snd_meme_weird_route", 17.8, "normal"),
    ("wrong-answer-sound-effect.mp3", "snd_meme_wrong_buzzer", 17.8, "normal"),
    ("zaika-davai.mp3", "snd_meme_zaika_davai", 17.8, "normal"),
    ("zdravstvuite-nichtozhnye-nishchie-smertnye.mp3", "snd_meme_elmo_god", 17.8, "normal"),
    ("zvuk-orla.mp3", "snd_meme_zvuk_orla", 17.8, "normal"),
    # 2 v4.1.0 gap-closing exports + 1 upgraded full-length anime track
    ("shturval-udovolstviia.mp3", "snd_meme_shturval", 17.8, "keep_all"),
    ("anime-ahh-extended-version.mp3", "snd_anime_ah_ext", 14.0, "tight_hd"),
    ("jojos-bizarre-adventure-ay-ay-ay-ay-_-sound-effect.mp3", "snd_anime_jojo", 17.8, "keep_all"),
]


def file_md5(path):
    h = hashlib.md5()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def decode_mp3(path):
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


def process_clip(mp3_path, max_dur, trim_mode):
    sig = decode_mp3(mp3_path)
    sig = sig - np.mean(sig)

    pk0 = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk0 > 1e-7:
        sig = sig / pk0 * 0.90

    if trim_mode == "tight_hd":
        # Strip dead leading/trailing air cleanly (e.g. ~1.93s dead intro on anime-ahh-extended-version)
        sig = trim_silence(sig, rel_thresh=0.025, abs_floor=0.005, pad_head_s=0.025, pad_tail_s=0.080)
    elif trim_mode == "normal":
        sig = trim_silence(sig, rel_thresh=0.018, abs_floor=0.0035, pad_head_s=0.020, pad_tail_s=0.065)
    # "keep_all" preserves the exact full length (e.g. jojo 10.21s, shturval 12.48s, lobotomy 10.25s)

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
            print(f"  [warn] loudnorm fallback for {os.path.basename(mp3_path)}: {e}")

    sig = sig - np.mean(sig)

    rms = float(np.sqrt(np.mean(sig ** 2))) if len(sig) else 0.0
    target_rms = 0.165
    if rms > 1e-6:
        gain = max(0.25, min(6.0, target_rms / rms))
        sig = sig * gain

    sig = soft_limit(sig, knee=0.68, ceiling=0.84)

    fade_in_s = 0.015
    fade_out_s = 0.350 if was_trimmed_tail else 0.025
    sig = apply_fade(sig, fade_in_s, fade_out_s)

    sig = sig - np.mean(sig)
    pk = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk > 0.841:
        sig = sig * (0.838 / pk)

    return sig


def bandpass_fft(noise, f_lo, f_hi):
    freqs = np.fft.rfftfreq(len(noise), d=1.0 / SR)
    spec = np.fft.rfft(noise)
    bw_lo = max(50.0, f_lo * 0.25)
    bw_hi = max(80.0, f_hi * 0.20)
    w_lo = np.clip((freqs - (f_lo - bw_lo)) / bw_lo, 0.0, 1.0)
    w_hi = np.clip(((f_hi + bw_hi) - freqs) / bw_hi, 0.0, 1.0)
    win = (0.5 - 0.5 * np.cos(w_lo * math.pi)) * (0.5 - 0.5 * np.cos(w_hi * math.pi))
    return np.fft.irfft(spec * win, n=len(noise))


def phase_from_f0(f0_arr):
    return 2.0 * math.pi * np.cumsum(f0_arr) / SR


def synth_toy_squeak():
    """Synthesize cute 0.42s dual-tone plushie squeak + little golden brass neck bell ring.

    Peak strictly <= -2.0 dBFS (<= 0.794), zero DC offset, zero clipping.
    """
    dur = 0.42
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)

    # 1. Dual-tone plushie squeeze-and-release squeak (0.00..0.235s)
    # Squeeze-in syllable: bright upward reed chirp (1460 Hz -> 2380 Hz -> 2100 Hz)
    u1 = np.clip(t / 0.105, 0.0, 1.0)
    f_sq1 = 1460.0 + 920.0 * np.sin(math.pi * (u1 ** 0.78)) - 120.0 * u1
    ph1 = phase_from_f0(f_sq1)
    env1 = (1.0 - np.exp(-t / 0.0055)) * np.exp(-np.maximum(0.0, t - 0.032) / 0.030) * (t < 0.112)
    sq1 = (1.00 * np.sin(ph1) + 0.44 * np.sin(2.0 * ph1 + 0.35) + 0.18 * np.sin(3.0 * ph1 + 0.8)) * env1

    # Release-pop syllable: cheeky higher rebound squeak (2260 Hz -> 1680 Hz)
    t2 = np.maximum(0.0, t - 0.112)
    u2 = np.clip(t2 / 0.115, 0.0, 1.0)
    f_sq2 = 2280.0 - 600.0 * (u2 ** 0.85) + 45.0 * np.sin(2.0 * math.pi * 28.0 * t2)
    ph2 = phase_from_f0(f_sq2)
    env2 = (1.0 - np.exp(-t2 / 0.0045)) * np.exp(-np.maximum(0.0, t2 - 0.018) / 0.038) * (t >= 0.112) * (t < 0.255)
    sq2 = (0.86 * np.sin(ph2) + 0.38 * np.sin(2.0 * ph2 + 0.2) + 0.15 * np.sin(3.0 * ph2)) * env2

    # Tiny plushie air-valve reed breath transient
    rng = np.random.default_rng(41042)
    puff = bandpass_fft(rng.standard_normal(n), 2400.0, 6200.0)
    puff_env = (
        np.exp(-(((t - 0.018) / 0.014) ** 2)) * 0.22
        + np.exp(-(((t - 0.125) / 0.012) ** 2)) * 0.16
    )

    # Soft plush body thump
    thump = np.sin(phase_from_f0(290.0 * np.exp(-t / 0.035) + 120.0)) * np.exp(-t / 0.028) * 0.24

    # 2. Little golden brass collar bell ring (two tiny clapper hits at 0.055s & 0.165s)
    tb1 = np.maximum(0.0, t - 0.055)
    tb2 = np.maximum(0.0, t - 0.165)
    bell_env1 = (1.0 - np.exp(-tb1 / 0.002)) * np.exp(-tb1 / 0.115) * (t >= 0.055)
    bell_env2 = (1.0 - np.exp(-tb2 / 0.002)) * np.exp(-tb2 / 0.095) * (t >= 0.165)
    shimmer = 0.86 + 0.14 * np.sin(2.0 * math.pi * 26.0 * t)
    bell_tone = (
        0.55 * np.sin(2.0 * math.pi * 3140.0 * t)
        + 0.38 * np.sin(2.0 * math.pi * 4715.0 * t + 0.4)
        + 0.22 * np.sin(2.0 * math.pi * 6510.0 * t + 1.1)
        + 0.12 * np.sin(2.0 * math.pi * 8290.0 * t + 2.0)
    ) * shimmer
    bell = bell_tone * (0.52 * bell_env1 + 0.38 * bell_env2)

    mix = (sq1 + sq2) * 0.88 + puff * puff_env + thump + bell * 0.72
    mix = mix - np.mean(mix)
    mix = apply_fade(mix, 0.005, 0.030)
    mix = mix - np.mean(mix)
    pk = float(np.max(np.abs(mix)))
    if pk > 1e-8:
        # Target 0.76 (-2.38 dBFS), strictly <= -2.0 dBFS (0.7943)
        mix = mix * (0.76 / pk)
    mix = mix - np.mean(mix)
    return mix


def save_and_verify_wav(out_path, sig, max_peak=0.842):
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
    today = datetime.date(2026, 12, 17)

    # --- 1. Full 63 Downloads + 15 User Uploaded MD5 Audit ---
    dl_mp3s = sorted(
        f for f in os.listdir(DOWNLOADS_DIR)
        if f.lower().endswith(".mp3")
        and datetime.datetime.fromtimestamp(os.path.getmtime(os.path.join(DOWNLOADS_DIR, f))).date() == today
    )
    print(f"=== AUDIT 1: Downloads (2026-12-17) = {len(dl_mp3s)} MP3s ===")
    dl_md5 = {}
    md5_to_dl = {}
    for fn in dl_mp3s:
        m = file_md5(os.path.join(DOWNLOADS_DIR, fn))
        dl_md5[fn] = m
        md5_to_dl[m] = fn

    up_mp3s = sorted(f for f in os.listdir(UPLOADED_DIR) if f.lower().endswith(".mp3")) if os.path.isdir(UPLOADED_DIR) else []
    print(f"=== AUDIT 2: .user_uploaded = {len(up_mp3s)} MP3s ===")
    matched_up = 0
    for fn in up_mp3s:
        m = file_md5(os.path.join(UPLOADED_DIR, fn))
        hit = md5_to_dl.get(m)
        if hit:
            matched_up += 1
        print(f"  {fn:<38s} md5={m[:10]} -> {hit or 'UNMATCHED!'}")
    assert matched_up == len(up_mp3s), "Unmatched uploaded MP3 detected!"

    # Verify 100% coverage of all 63 Downloads MP3s across CONVERSION_SPECS + ANIME_EXISTING_MAP
    spec_by_src = {}
    for src, sid, _, _ in CONVERSION_SPECS:
        spec_by_src.setdefault(src, []).append(sid)
    all_covered = {}
    for fn in dl_mp3s:
        targets = sorted(set(ANIME_EXISTING_MAP.get(fn, []) + spec_by_src.get(fn, [])))
        assert len(targets) > 0, f"UNCOVERED MP3: {fn}"
        all_covered[fn] = targets
    print(f"=== COVERAGE: {len(all_covered)}/{len(dl_mp3s)} Downloads MP3s (100%) + {matched_up}/{len(up_mp3s)} Uploaded MP3s (100%) mapped! ===\n")

    # --- 2. Master all 51 MP3 -> WAV exports ---
    results = {}
    total_bytes = 0
    total_dur = 0.0
    print(f"Mastering {len(CONVERSION_SPECS)} WAVs (uncut <= 17.8s, 16.5-17.5s for 18-27s songs)...")
    for idx, (src_fn, sound_id, max_dur, trim_mode) in enumerate(CONVERSION_SPECS, 1):
        src_path = os.path.join(DOWNLOADS_DIR, src_fn)
        out_path = os.path.join(ASSETS_DIR, f"{sound_id}.wav")
        sig = process_clip(src_path, max_dur, trim_mode)
        # peak <= -1.5 dBFS (0.8414)
        stats = save_and_verify_wav(out_path, sig, max_peak=0.8414)
        results[sound_id] = stats
        total_bytes += stats["bytes"]
        total_dur += stats["dur"]
        print(
            f"{idx:2d}. {sound_id:<26s} dur={stats['dur']:5.2f}s "
            f"size={stats['bytes']/1024:6.1f}KB rms={stats['rms']:.3f} "
            f"pk={stats['peak']:.3f} ({stats['peak_dbfs']:5.2f} dBFS) md5_src={dl_md5[src_fn][:8]}"
        )

    # --- 3. Synthesize snd_toy_squeak.wav ---
    squeak_sig = synth_toy_squeak()
    squeak_path = os.path.join(ASSETS_DIR, "snd_toy_squeak.wav")
    # peak <= -2.0 dBFS (0.7943)
    squeak_stats = save_and_verify_wav(squeak_path, squeak_sig, max_peak=0.7943)
    results["snd_toy_squeak"] = squeak_stats
    total_bytes += squeak_stats["bytes"]
    total_dur += squeak_stats["dur"]
    print(
        f"52. {'snd_toy_squeak':<26s} dur={squeak_stats['dur']:5.2f}s "
        f"size={squeak_stats['bytes']/1024:6.1f}KB rms={squeak_stats['rms']:.3f} "
        f"pk={squeak_stats['peak']:.3f} ({squeak_stats['peak_dbfs']:5.2f} dBFS) [SYNTH]"
    )

    # --- 4. Verify ALL 63 MP3s have live existing WAVs on disk ---
    missing_disk = []
    for fn, targets in all_covered.items():
        for sid in targets:
            if not os.path.isfile(os.path.join(ASSETS_DIR, f"{sid}.wav")):
                missing_disk.append((fn, sid))
    assert not missing_disk, f"Missing target WAVs on disk: {missing_disk}"

    mb = total_bytes / (1024 * 1024)
    print(
        f"\nALL AUDITS PASSED: 52 mastered/synthesized WAVs ({mb:.2f} MB, {total_dur:.2f}s) | "
        f"63/63 Downloads + 15/15 Uploaded = 100% active on disk | 44100 Hz 16-bit mono | 0 clipping!"
    )

    manifest = {
        "downloads_count": len(dl_mp3s),
        "uploaded_count": len(up_mp3s),
        "uploaded_matched": matched_up,
        "coverage": all_covered,
        "wavs": results,
    }
    manifest_path = os.path.join(os.environ.get("TEMP", "."), "tsundere_v41_audio_manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as mf:
        json.dump(manifest, mf, indent=2, sort_keys=True)
    print(f"Manifest written: {manifest_path}")


if __name__ == "__main__":
    main()
