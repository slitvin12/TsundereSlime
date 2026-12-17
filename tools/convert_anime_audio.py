"""Convert anime/quest MP3 clips, slice 8 JP talk voicelets, and synthesize
authentic Minecraft eating + burp SFX for Tsundere Slime v2.0.

Exclusive deliverables (27 WAV files in D:\\SR2ModDev\\TsundereSlime\\src\\Assets):
  - 15 converted MP3s (quest calls, anime reactions, songs)
  - 4 synthesized Minecraft eating + burp SFX (snd_mc_eat_1..3, snd_mc_burp)
  - 8 sliced Japanese anime vocal voicelets (snd_jp_talk_01..08)

Output spec:
  44100 Hz, 16-bit, mono PCM WAV (RIFF/WAVE, format=1)
  Silence-trimmed head/tail, >=15 ms soft cosine fade-in/out,
  RMS-leveled with soft-knee limiting (peak <= -1.5 dBFS / 0.841),
  zero DC offset, zero clipping.
"""

import math
import os
import struct
import subprocess
import sys
import wave
import numpy as np

FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
DOWNLOADS_DIR = r"C:\Users\litvi\Downloads"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
SR = 44100
PEAK_CEILING = 0.835  # -1.57 dBFS (strictly <= -1.5 dBFS = 0.8414 and <= 0.90)


def decode_mp3_f32(filename):
    """Decode an MP3 from DOWNLOADS_DIR into mono float32 numpy array at 44100 Hz."""
    src = os.path.join(DOWNLOADS_DIR, filename)
    if not os.path.isfile(src):
        raise FileNotFoundError(f"Source MP3 not found: {src}")
    cmd = [
        FFMPEG,
        "-v", "error",
        "-i", src,
        "-f", "f32le",
        "-acodec", "pcm_f32le",
        "-ac", "1",
        "-ar", str(SR),
        "-",
    ]
    raw = subprocess.check_output(cmd)
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def highpass_fft(sig, f_cut=35.0):
    """Zero-phase smooth cosine high-pass filter to remove subsonic rumble and DC drift."""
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


def bandpass_fft(sig, f_lo, f_hi):
    """Smooth cosine-rolled zero-phase bandpass filter."""
    n = len(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    spec = np.fft.rfft(sig)
    bw_lo = max(30.0, f_lo * 0.25)
    bw_hi = max(60.0, f_hi * 0.20)
    w_lo = np.clip((freqs - (f_lo - bw_lo)) / bw_lo, 0.0, 1.0)
    w_hi = np.clip(((f_hi + bw_hi) - freqs) / bw_hi, 0.0, 1.0)
    win = (0.5 - 0.5 * np.cos(w_lo * math.pi)) * (0.5 - 0.5 * np.cos(w_hi * math.pi))
    return np.fft.irfft(spec * win, n=n)


def trim_silence(sig, thresh_rel=0.025, thresh_abs=0.006, pad_head_ms=12.0, pad_tail_ms=22.0):
    """Trim leading and trailing silence using 10 ms RMS windows."""
    n = len(sig)
    win = int(0.010 * SR)
    if n < win * 3:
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


def soft_limit(sig, knee=0.66, ceiling=PEAK_CEILING):
    """C1-continuous tanh soft-knee peak limiter guaranteeing |y| <= ceiling."""
    a = np.abs(sig)
    over = a > knee
    if not np.any(over):
        return sig
    out = sig.copy()
    span = ceiling - knee
    out[over] = np.sign(sig[over]) * (knee + span * np.tanh((a[over] - knee) / span))
    return out


def apply_fades(sig, fade_in_ms=15.0, fade_out_ms=15.0):
    """Apply smooth raised-cosine fade-in and fade-out."""
    out = sig.copy()
    n = len(out)
    fi = min(int(fade_in_ms * SR / 1000.0), n // 3)
    fo = min(int(fade_out_ms * SR / 1000.0), n // 2)
    if fi > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi))
        out[:fi] *= ramp
    if fo > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fo))
        out[-fo:] *= ramp[::-1]
    return out


def active_rms(sig):
    """Compute RMS over active 20 ms frames so pauses do not distort loudness leveling."""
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


def master_and_save(
    out_name,
    sig,
    target_rms=0.175,
    do_trim=True,
    fade_in_ms=15.0,
    fade_out_ms=15.0,
    hp_cut=35.0,
    max_gain=4.5,
    min_gain=0.05,
):
    """Master mono signal and write 44100 Hz 16-bit mono PCM WAV to ASSETS_DIR."""
    x = np.asarray(sig, dtype=np.float64)
    if hp_cut > 0.0:
        x = highpass_fft(x, hp_cut)
    else:
        x = x - np.mean(x)

    if do_trim:
        x = trim_silence(x)

    # RMS-level active energy so loud screams sit cleanly beside gentle voice clips
    cur_rms = active_rms(x)
    if cur_rms > 1e-6:
        gain = float(np.clip(target_rms / cur_rms, min_gain, max_gain))
        x = x * gain

    # Soft-knee limit peaks cleanly below -1.5 dBFS
    x = soft_limit(x, knee=0.64, ceiling=PEAK_CEILING)

    # Soft raised-cosine fades (>= 15 ms)
    x = apply_fades(x, fade_in_ms=max(15.0, fade_in_ms), fade_out_ms=max(15.0, fade_out_ms))

    # Final DC removal and strict headroom guard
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

    final_f = pcm.astype(np.float64) / 32767.0
    final_pk = float(np.max(np.abs(final_f)))
    final_rms = float(np.sqrt(np.mean(final_f ** 2)))
    final_dc = abs(float(np.mean(final_f)))
    db_pk = 20.0 * math.log10(max(final_pk, 1e-9))
    db_rms = 20.0 * math.log10(max(final_rms, 1e-9))
    print(
        f"  {out_name:28s} dur={len(pcm)/SR:6.2f}s  "
        f"pk={final_pk:.3f} ({db_pk:5.1f} dBFS)  "
        f"rms={final_rms:.3f} ({db_rms:5.1f} dBFS)  dc={final_dc:.6f}"
    )
    return out_path


def slice_sec(sig, t0=None, t1=None):
    i0 = 0 if t0 is None else max(0, int(round(t0 * SR)))
    i1 = len(sig) if t1 is None else min(len(sig), int(round(t1 * SR)))
    return sig[i0:i1]


def convert_all_mp3s():
    print("=== 1. Converting 15 Anime & Quest MP3s ===")
    cache = {}

    def load(mp3_name):
        if mp3_name not in cache:
            cache[mp3_name] = decode_mp3_f32(mp3_name)
        return cache[mp3_name]

    # 1. Quest call kill (full punchy rant, tame scream dynamics)
    master_and_save(
        "snd_quest_call_kill.wav",
        load("eshchio-raz-pozvonish-ubiu-nafek.mp3"),
        target_rms=0.165,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=60.0,
    )

    # 2. Quest call hotline (first 11s with smooth fade-out)
    hotline = trim_silence(load("shturval-udovolstviia.mp3"))
    hotline = slice_sec(hotline, 0.0, 11.0)
    master_and_save(
        "snd_quest_call_hotline.wav",
        hotline,
        target_rms=0.170,
        do_trim=False,
        fade_in_ms=15.0,
        fade_out_ms=350.0,
    )

    # 3. Nom nom nom
    master_and_save(
        "snd_nom_nom.wav",
        load("nom-nom-nom_gPJiWn4.mp3"),
        target_rms=0.180,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=30.0,
    )

    # 4. I'm not a dere, tsun-tsundere! (full ~17.8s anthem with smooth fade)
    master_and_save(
        "snd_tsun_song.wav",
        load("im-not-a-dere-tsun-tsundere.mp3"),
        target_rms=0.170,
        do_trim=True,
        fade_in_ms=25.0,
        fade_out_ms=320.0,
    )

    # 5. Anime wakeup
    master_and_save(
        "snd_anime_wakeup.wav",
        load("pora-vstavat-khoziain-anime-devochka.mp3"),
        target_rms=0.175,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=80.0,
    )

    # 6. Yui Hirasawa Yahooo!
    master_and_save(
        "snd_anime_yahoo.wav",
        load("yui-hirasawa-yahooo.mp3"),
        target_rms=0.180,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=35.0,
    )

    # 7. Tuturu!
    master_and_save(
        "snd_anime_tuturu.wav",
        load("tuturu_1.mp3"),
        target_rms=0.180,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=35.0,
    )

    # 8. Ohayo dattebayo (very loud source -> tamed cleanly)
    master_and_save(
        "snd_anime_ohayo.wav",
        load("okhaeshechki-dattebaeshechki.mp3"),
        target_rms=0.165,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=45.0,
    )

    # 9. Nyaa!
    master_and_save(
        "snd_anime_nyaa.wav",
        load("nyaa-3_rhsqpi3v2.mp3"),
        target_rms=0.175,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=25.0,
    )

    # 10. Anime girl voice
    master_and_save(
        "snd_anime_girl_voice.wav",
        load("anime-girl-voice.mp3"),
        target_rms=0.180,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=35.0,
    )

    # 11. Yamete kudasai! (CRITICAL: trim ~2.5s leading silence, keep ~4.6s iconic section)
    yamete_raw = load("anime-ahh-extended-version.mp3")
    yamete_clip = slice_sec(yamete_raw, 2.58, 7.26)
    master_and_save(
        "snd_anime_yamete.wav",
        yamete_clip,
        target_rms=0.175,
        do_trim=True,
        fade_in_ms=18.0,
        fade_out_ms=120.0,
    )

    # 12. Anime ah! (very loud short spike -> tamed cleanly)
    master_and_save(
        "snd_anime_ah.wav",
        load("anime-ston.mp3"),
        target_rms=0.165,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=30.0,
    )

    # 13. Sempai
    master_and_save(
        "snd_anime_sempai.wav",
        load("akh-poglubzhe-sempai.mp3"),
        target_rms=0.175,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=45.0,
    )

    # 14. JoJo Pillar Men drop (~8.5s after removing ~1s leading silence)
    jojo_raw = load("jojos-bizarre-adventure-ay-ay-ay-ay-_-sound-effect.mp3")
    jojo_clip = slice_sec(trim_silence(jojo_raw), 0.0, 8.50)
    master_and_save(
        "snd_anime_jojo.wav",
        jojo_clip,
        target_rms=0.170,
        do_trim=False,
        fade_in_ms=15.0,
        fade_out_ms=350.0,
    )

    # 15. Romance sax hook (source is 5.81s full punchy sax hook)
    master_and_save(
        "snd_anime_romance.wav",
        load("romanceeeeeeeeeeeeee.mp3"),
        target_rms=0.175,
        do_trim=True,
        fade_in_ms=15.0,
        fade_out_ms=220.0,
    )

    return cache


def _biquad_bandpass(x, f0, q):
    """Direct-form II transposed resonant bandpass filter (constant skirt gain -> peak-normalized)."""
    w0 = 2.0 * math.pi * f0 / SR
    alpha = math.sin(w0) / (2.0 * q)
    b0 = alpha
    b1 = 0.0
    b2 = -alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * math.cos(w0)
    a2 = 1.0 - alpha
    b0 /= a0; b1 /= a0; b2 /= a0
    a1 /= a0; a2 /= a0

    y = np.empty_like(x)
    z1 = 0.0
    z2 = 0.0
    for i in range(len(x)):
        xi = x[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        y[i] = yi
    return y


def _crisp_crunch_grain_train(n, rng, cluster_centers_s, cluster_spread_s, n_grains, decay_range_ms):
    """Generate a dense, snappy dry-food micro-fracture impulse train (cracker/apple fibers snapping)."""
    sig = np.zeros(n, dtype=np.float64)
    for c_s, sp_s, cnt in zip(cluster_centers_s, cluster_spread_s, n_grains):
        times = rng.normal(loc=c_s, scale=sp_s, size=cnt)
        times = np.clip(times, 0.004, (n / SR) - 0.012)
        for t0 in times:
            i0 = int(t0 * SR)
            dec_s = rng.uniform(decay_range_ms[0], decay_range_ms[1]) / 1000.0
            glen = min(n - i0, int(dec_s * 5.0 * SR) + 8)
            if glen < 4:
                continue
            gt = np.arange(glen, dtype=np.float64) / SR
            # Sharp dry fracture transient: bipolar crackle with rapid damped ring
            amp = rng.uniform(0.35, 1.0) * rng.choice([-1.0, 1.0])
            freq = rng.uniform(1100.0, 5200.0)
            grain = amp * np.exp(-gt / dec_s) * (
                0.65 * np.cos(2.0 * math.pi * freq * gt + rng.uniform(0, 6.28))
                + 0.35 * rng.standard_normal(glen)
            )
            sig[i0 : i0 + glen] += grain
    return sig


def synthesize_minecraft_eat(filename, seed, jaw_hz, f_mid, f_hi, clusters, spreads, counts):
    """Synthesize an authentic Minecraft-style 0.22s dry cracker/apple crunch chomp."""
    dur = 0.22
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(seed)

    # 1. Discrete dry-cracker/apple fiber fracture micro-impulses
    grains = _crisp_crunch_grain_train(
        n, rng, clusters, spreads, counts, decay_range_ms=(1.2, 3.8)
    )

    # 2. Continuous dry chewing crumble noise sculpted by bite envelope
    bite_env = np.zeros(n, dtype=np.float64)
    for idx, (c_s, sp_s) in enumerate(zip(clusters, spreads)):
        w = 1.0 if idx == 0 else (0.85 if idx == 1 else 0.60)
        bite_env += w * np.exp(-0.5 * ((t - c_s) / (sp_s * 1.35)) ** 2)
    bite_env = np.clip(bite_env, 0.0, 1.2)
    # Fast jaw clamp attack & dry decay
    macro_env = (1.0 - np.exp(-t / 0.008)) * np.exp(-np.maximum(0.0, t - 0.14) / 0.042)
    bite_env *= macro_env

    raw_noise = rng.standard_normal(n)
    # Mix discrete fracture snaps + granular dry noise
    source = 0.72 * grains + 0.55 * raw_noise * bite_env

    # 3. Mouth-cavity & crispy food resonant formant layers
    # Low tactile jaw/bite body thump (260..540 Hz)
    low_body = bandpass_fft(source, jaw_hz * 0.72, jaw_hz * 1.55)
    # Add short muted mouth-cavity thud on primary bite impacts
    jaw_thump = np.zeros(n, dtype=np.float64)
    for c_s, w in zip(clusters[:2], [1.0, 0.65]):
        dt = t - (c_s - 0.006)
        m = dt >= 0.0
        f_inst = jaw_hz * (1.0 + 0.45 * np.exp(-np.maximum(0.0, dt) / 0.012))
        ph = 2.0 * math.pi * np.cumsum(f_inst * m) / SR
        jaw_thump += w * np.sin(ph) * np.exp(-np.maximum(0.0, dt) / 0.018) * m

    # Core dry cracker/apple mid-crunch (950..2200 Hz)
    mid_crunch = bandpass_fft(source, f_mid * 0.68, f_mid * 1.48)
    # Sharp crisp apple-skin / crust crackle (2500..6000 Hz)
    hi_crisp = bandpass_fft(source, f_hi * 0.72, min(9500.0, f_hi * 1.55))
    # Subtle dry high sparkle (6200..9800 Hz)
    air_snap = bandpass_fft(grains, 6200.0, 9800.0)

    # Normalize layers before balanced dry-crunch mix
    def norm(a):
        r = float(np.sqrt(np.mean(a ** 2))) + 1e-9
        return a / r

    mix = (
        0.52 * norm(low_body)
        + 0.34 * norm(jaw_thump)
        + 1.05 * norm(mid_crunch)
        + 0.92 * norm(hi_crisp)
        + 0.28 * norm(air_snap)
    )
    # Apply final crisp bite envelope so head/tail are super clean
    mix *= (1.0 - np.exp(-t / 0.007)) * np.exp(-np.maximum(0.0, t - 0.165) / 0.028)
    mix /= float(np.sqrt(np.mean(mix ** 2))) + 1e-9

    master_and_save(
        filename,
        mix * 0.20,
        target_rms=0.175,
        do_trim=False,
        fade_in_ms=15.0,
        fade_out_ms=22.0,
        hp_cut=85.0,
    )


def synthesize_minecraft_burp():
    """Synthesize classic comical low-pitched resonant Minecraft burp (0.34s)."""
    dur = 0.34
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(777)

    # Smooth low-frequency organic pitch wobble: 74 Hz -> 90 Hz -> 54 Hz with subtle jitter
    u = t / dur
    jitter_raw = bandpass_fft(rng.standard_normal(n), 4.0, 26.0)
    jitter_raw /= float(np.max(np.abs(jitter_raw))) + 1e-9

    f0 = (
        74.0
        + 18.0 * np.sin(math.pi * np.clip(u / 0.55, 0.0, 1.0))
        - 24.0 * np.clip((u - 0.35) / 0.65, 0.0, 1.0) ** 1.3
        + 4.5 * jitter_raw
    )
    ph = 2.0 * math.pi * np.cumsum(f0) / SR

    # Sharp glottal/esophageal pulse train + subharmonic growl (f0/2) for comedic throat rattle
    # Sawtooth-like harmonic richness shaped by soft pulse power
    pulse = np.zeros(n, dtype=np.float64)
    for k in range(1, 14):
        pulse += (1.0 / (k ** 0.72)) * np.sin(k * ph + 0.35 * k)
    sub_rattle = 0.42 * np.sin(0.5 * ph + 0.2) + 0.25 * np.sin(1.5 * ph + 0.8)
    raw_throat = pulse + sub_rattle

    # Organic gargle / esophageal flutter modulation (irregular 19-25 Hz bubble ripple)
    flutter = 0.72 + 0.28 * np.sin(2.0 * math.pi * 22.0 * t + 1.8 * jitter_raw)

    # Time-varying vowel/throat formants via crossfaded resonant biquad bands ("B-uu-aa-rp")
    # F1 moves 360 -> 540 -> 320 Hz, F2 moves 880 -> 1180 -> 780 Hz
    f1_low = _biquad_bandpass(raw_throat, 340.0, 3.6)
    f1_mid = _biquad_bandpass(raw_throat, 530.0, 3.8)
    f2_low = _biquad_bandpass(raw_throat, 840.0, 4.2)
    f2_mid = _biquad_bandpass(raw_throat, 1180.0, 4.5)
    f3_wet = _biquad_bandpass(raw_throat, 2150.0, 5.0)

    open_curve = np.sin(math.pi * np.clip((u - 0.05) / 0.78, 0.0, 1.0)) ** 1.1
    f1 = (1.0 - open_curve) * f1_low + open_curve * f1_mid
    f2 = (1.0 - open_curve) * f2_low + open_curve * f2_mid

    # Breathy wet air rush synchronized with glottal peaks
    air = bandpass_fft(rng.standard_normal(n), 750.0, 2900.0)
    air_mod = air * (0.35 + 0.65 * np.clip(np.sin(ph), 0.0, 1.0))

    # Tiny comical opening lip-pop transient at t=0.015..0.04s
    pop_t = np.maximum(0.0, t - 0.012)
    pop_m = t >= 0.012
    pop = np.sin(2.0 * math.pi * (190.0 * pop_t - 600.0 * pop_t ** 2)) * np.exp(-pop_t / 0.016) * pop_m

    # Overall envelope: quick comedic onset -> full hollow middle -> lazy trailing drop
    env = (
        (1.0 - np.exp(-t / 0.022))
        * (0.85 + 0.15 * open_curve)
        * np.exp(-np.maximum(0.0, t - 0.21) / 0.068)
        * flutter
    )

    def norm(a):
        return a / (float(np.sqrt(np.mean(a ** 2))) + 1e-9)

    burp = (
        1.15 * norm(f1)
        + 0.72 * norm(f2)
        + 0.22 * norm(f3_wet)
        + 0.28 * norm(air_mod)
    ) * env + 0.28 * norm(pop) * np.exp(-t / 0.045)
    burp /= float(np.sqrt(np.mean(burp ** 2))) + 1e-9

    master_and_save(
        "snd_mc_burp.wav",
        burp * 0.20,
        target_rms=0.180,
        do_trim=False,
        fade_in_ms=15.0,
        fade_out_ms=35.0,
        hp_cut=42.0,
    )


def build_minecraft_sfx():
    print("=== 2. Synthesizing Authentic Minecraft Eating & Burp SFX ===")
    # Eat 1: Crisp bright apple/cracker double-chomp
    synthesize_minecraft_eat(
        "snd_mc_eat_1.wav",
        seed=1042,
        jaw_hz=335.0,
        f_mid=1450.0,
        f_hi=3800.0,
        clusters=[0.052, 0.132],
        spreads=[0.020, 0.024],
        counts=[58, 48],
    )
    # Eat 2: Deeper denser biscuit/bread triple-crunch
    synthesize_minecraft_eat(
        "snd_mc_eat_2.wav",
        seed=2084,
        jaw_hz=275.0,
        f_mid=1120.0,
        f_hi=3100.0,
        clusters=[0.044, 0.106, 0.158],
        spreads=[0.018, 0.019, 0.018],
        counts=[46, 44, 34],
    )
    # Eat 3: Snappier high-crisp finishing crunch
    synthesize_minecraft_eat(
        "snd_mc_eat_3.wav",
        seed=3196,
        jaw_hz=390.0,
        f_mid=1720.0,
        f_hi=4450.0,
        clusters=[0.048, 0.124],
        spreads=[0.019, 0.022],
        counts=[64, 52],
    )
    # Classic low-pitched resonant Minecraft burp
    synthesize_minecraft_burp()


def build_jp_talk_voicelets(cache):
    print("=== 3. Slicing 8 Japanese Anime Speech Voicelets (0.45s..1.35s) ===")
    # 8 distinct energetic Japanese vocal snippets across the 6 specified MP3 sources
    slices = [
        # 01: anime-girl-voice.mp3 opening phrase (~0.74s)
        ("snd_jp_talk_01.wav", "anime-girl-voice.mp3", 0.24, 0.98, False, 18.0, 28.0),
        # 02: anime-girl-voice.mp3 lively closing exclamation (~1.06s)
        ("snd_jp_talk_02.wav", "anime-girl-voice.mp3", 0.98, 2.06, False, 18.0, 35.0),
        # 03: yui-hirasawa-yahooo.mp3 snappy "Yahooo!" (~1.04s)
        ("snd_jp_talk_03.wav", "yui-hirasawa-yahooo.mp3", 0.05, 1.09, False, 15.0, 35.0),
        # 04: tuturu_1.mp3 bright "Tuturu~!" (~1.08s)
        ("snd_jp_talk_04.wav", "tuturu_1.mp3", 0.04, 1.12, False, 15.0, 35.0),
        # 05: nyaa-3_rhsqpi3v2.mp3 cute "Nyaa!" (full 0.48s preserved >= 0.45s)
        ("snd_jp_talk_05.wav", "nyaa-3_rhsqpi3v2.mp3", 0.00, 0.482, False, 15.0, 25.0),
        # 06: im-not-a-dere-tsun-tsundere.mp3 chorus vocal burst A (~1.25s)
        ("snd_jp_talk_06.wav", "im-not-a-dere-tsun-tsundere.mp3", 6.00, 7.25, False, 35.0, 65.0),
        # 07: im-not-a-dere-tsun-tsundere.mp3 chorus vocal burst B (~1.20s)
        ("snd_jp_talk_07.wav", "im-not-a-dere-tsun-tsundere.mp3", 9.00, 10.20, False, 35.0, 65.0),
        # 08: anime-ahh-extended-version.mp3 distinct late vocal exclamation (~1.20s, separate from yamete)
        ("snd_jp_talk_08.wav", "anime-ahh-extended-version.mp3", 9.45, 10.65, False, 25.0, 55.0),
    ]

    for out_name, src_mp3, t0, t1, do_trim, fi, fo in slices:
        seg = slice_sec(cache[src_mp3], t0, t1)
        master_and_save(
            out_name,
            seg,
            target_rms=0.180,
            do_trim=do_trim,
            fade_in_ms=fi,
            fade_out_ms=fo,
        )


EXPECTED_FILES = [
    "snd_quest_call_kill.wav",
    "snd_quest_call_hotline.wav",
    "snd_nom_nom.wav",
    "snd_tsun_song.wav",
    "snd_anime_wakeup.wav",
    "snd_anime_yahoo.wav",
    "snd_anime_tuturu.wav",
    "snd_anime_ohayo.wav",
    "snd_anime_nyaa.wav",
    "snd_anime_girl_voice.wav",
    "snd_anime_yamete.wav",
    "snd_anime_ah.wav",
    "snd_anime_sempai.wav",
    "snd_anime_jojo.wav",
    "snd_anime_romance.wav",
    "snd_mc_eat_1.wav",
    "snd_mc_eat_2.wav",
    "snd_mc_eat_3.wav",
    "snd_mc_burp.wav",
    "snd_jp_talk_01.wav",
    "snd_jp_talk_02.wav",
    "snd_jp_talk_03.wav",
    "snd_jp_talk_04.wav",
    "snd_jp_talk_05.wav",
    "snd_jp_talk_06.wav",
    "snd_jp_talk_07.wav",
    "snd_jp_talk_08.wav",
]


def audit_wavs():
    print("\n=== 4. Auditing All 27 Deliverable WAV Files ===")
    total_bytes = 0
    errors = []

    for fname in EXPECTED_FILES:
        path = os.path.join(ASSETS_DIR, fname)
        if not os.path.isfile(path):
            errors.append(f"MISSING: {fname}")
            continue

        size = os.path.getsize(path)
        total_bytes += size

        with open(path, "rb") as f:
            hdr = f.read(44)
        riff, _, wave_id = struct.unpack("<4sI4s", hdr[:12])
        fmt_id, fmt_size, audio_fmt, ch, rate, _, _, bits = struct.unpack("<4sIHHIIHH", hdr[12:36])

        with wave.open(path, "rb") as wf:
            n_frames = wf.getnframes()
            pcm = np.frombuffer(wf.readframes(n_frames), dtype="<i2")

        dur = n_frames / float(rate)
        flt = pcm.astype(np.float64) / 32767.0
        rms = float(np.sqrt(np.mean(flt ** 2)))
        pk = float(np.max(np.abs(flt)))
        dc = abs(float(np.mean(flt)))
        clipped = int(np.sum(np.abs(pcm) >= 32767))

        ok = True
        if riff != b"RIFF" or wave_id != b"WAVE":
            errors.append(f"{fname}: invalid RIFF/WAVE header")
            ok = False
        if audio_fmt != 1 or ch != 1 or rate != 44100 or bits != 16:
            errors.append(f"{fname}: bad fmt ({audio_fmt}, ch={ch}, rate={rate}, bits={bits})")
            ok = False
        if rms <= 0.01:
            errors.append(f"{fname}: RMS too low ({rms:.5f})")
            ok = False
        if pk > 0.842:  # -1.5 dBFS = 0.8414 (and <= 0.90)
            errors.append(f"{fname}: peak exceeded -1.5 dBFS ({pk:.4f})")
            ok = False
        if clipped > 0:
            errors.append(f"{fname}: {clipped} clipped samples")
            ok = False
        if dc > 0.002:
            errors.append(f"{fname}: DC offset too high ({dc:.6f})")
            ok = False
        if fname.startswith("snd_jp_talk_") and not (0.45 <= dur <= 1.35):
            errors.append(f"{fname}: JP talk duration {dur:.3f}s out of [0.45, 1.35]s")
            ok = False

        status = "PASS" if ok else "FAIL"
        print(
            f"  [{status}] {fname:28s} {size/1024:7.1f} KB  dur={dur:6.2f}s  "
            f"rms={rms:.3f}  pk={pk:.3f}  dc={dc:.6f}  clip={clipped}"
        )

    total_mb = total_bytes / (1024.0 * 1024.0)
    print(f"\nAUDIT SUMMARY: {len(EXPECTED_FILES)} files, {total_bytes:,} bytes ({total_mb:.2f} MB), errors={len(errors)}")
    if errors:
        for e in errors:
            print("  ERROR:", e)
        sys.exit(1)
    print("ALL 27 WAV FILES PASSED AUDIT!")


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    cache = convert_all_mp3s()
    build_minecraft_sfx()
    build_jp_talk_voicelets(cache)
    audit_wavs()


if __name__ == "__main__":
    main()
