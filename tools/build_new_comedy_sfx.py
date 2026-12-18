"""Synthesize 8 brand-new studio-mastered multi-layer cartoon comedy SFX for Tsundere Slime v4.2.

Exclusive deliverables (8 WAV files in D:\\SR2ModDev\\TsundereSlime\\src\\Assets):
  1. snd_new_helicopter.wav     (~4.6s)
  2. snd_new_anvil_drop.wav     (~3.2s)
  3. snd_new_royal_fanfare.wav  (~3.8s)
  4. snd_new_magical_wings.wav  (~4.4s)
  5. snd_new_storm_violin.wav   (~5.0s)
  6. snd_new_police_siren.wav   (~4.3s)
  7. snd_new_dj_airhorn.wav     (~4.2s)
  8. snd_new_confetti_pop.wav   (~2.2s)

Output spec:
  44100 Hz, 16-bit, mono PCM WAV (RIFF/WAVE, PCM=1)
  Peak <= -1.5 dBFS (<= 0.835), RMS-leveled, >= 15 ms cosine fade-in/out,
  zero DC offset, zero clipping.
"""

import math
import os
import struct
import sys
import wave
import numpy as np

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
SR = 44100
PEAK_CEILING = 0.835  # -1.57 dBFS (strictly <= -1.5 dBFS = 0.8414 and <= 0.84)


# --------------------------------------------------------------------------- DSP Helpers

def phase_from_freq(f_arr):
    return 2.0 * math.pi * np.cumsum(f_arr) / SR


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


def bandpass_fft(sig, f_lo, f_hi):
    n = len(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    spec = np.fft.rfft(sig)
    bw_lo = max(25.0, f_lo * 0.25)
    bw_hi = max(60.0, f_hi * 0.20)
    w_lo = np.clip((freqs - (f_lo - bw_lo)) / bw_lo, 0.0, 1.0)
    w_hi = np.clip(((f_hi + bw_hi) - freqs) / bw_hi, 0.0, 1.0)
    win = (0.5 - 0.5 * np.cos(w_lo * math.pi)) * (0.5 - 0.5 * np.cos(w_hi * math.pi))
    return np.fft.irfft(spec * win, n=n)


def lowpass_fft(sig, f_hi):
    n = len(sig)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    spec = np.fft.rfft(sig)
    bw = max(80.0, f_hi * 0.22)
    w = np.clip(((f_hi + bw) - freqs) / bw, 0.0, 1.0)
    win = 0.5 - 0.5 * np.cos(w * math.pi)
    return np.fft.irfft(spec * win, n=n)


def norm_rms(sig):
    r = float(np.sqrt(np.mean(sig ** 2))) + 1e-9
    return sig / r


def add_simple_reverb(sig, wet=0.18, decays_ms=(37, 61, 89, 127), gains=(0.45, 0.36, 0.28, 0.20)):
    """Lightweight multi-tap feedback-free studio hall reflection tail."""
    out = sig.copy()
    n = len(sig)
    acc = np.zeros(n, dtype=np.float64)
    for d_ms, g in zip(decays_ms, gains):
        d = int(d_ms * SR / 1000.0)
        if 0 < d < n:
            acc[d:] += sig[:-d] * g
    acc = lowpass_fft(acc, 5200.0)
    return out + wet * acc


def soft_limit(sig, knee=0.64, ceiling=PEAK_CEILING):
    a = np.abs(sig)
    over = a > knee
    if not np.any(over):
        return sig
    out = sig.copy()
    span = ceiling - knee
    out[over] = np.sign(sig[over]) * (knee + span * np.tanh((a[over] - knee) / span))
    return out


def apply_fades(sig, fade_in_ms=15.0, fade_out_ms=25.0):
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
    win = int(0.025 * SR)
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


def master_and_save(out_name, sig, target_rms=0.175, fade_in_ms=15.0, fade_out_ms=35.0, hp_cut=35.0):
    x = np.asarray(sig, dtype=np.float64)
    if hp_cut > 0.0:
        x = highpass_fft(x, hp_cut)
    else:
        x = x - np.mean(x)

    cur = active_rms(x)
    if cur > 1e-9:
        x = x * (target_rms / cur)

    x = soft_limit(x, knee=0.64, ceiling=PEAK_CEILING)
    x = apply_fades(x, fade_in_ms=max(15.0, fade_in_ms), fade_out_ms=max(15.0, fade_out_ms))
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
        f"  {out_name:28s} dur={len(pcm)/SR:5.2f}s  "
        f"pk={final_pk:.3f} ({db_pk:5.1f} dBFS)  "
        f"rms={final_rms:.3f} ({db_rms:5.1f} dBFS)  dc={final_dc:.6f}"
    )


def midi_to_hz(note):
    return 440.0 * (2.0 ** ((note - 69.0) / 12.0))


def add_bell_chime(buf, t0, freq, dur_s, amp, shimmer=0.35):
    i0 = int(t0 * SR)
    glen = min(len(buf) - i0, int(dur_s * SR))
    if i0 < 0 or glen <= 8:
        return
    gt = np.arange(glen, dtype=np.float64) / SR
    att = 1.0 - np.exp(-gt / 0.0035)
    # Celesta/glockenspiel harmonic + crystalline overtones
    s = (
        1.00 * np.sin(2.0 * math.pi * freq * gt) * np.exp(-gt / (dur_s * 0.42))
        + 0.42 * np.sin(2.0 * math.pi * (freq * 2.001) * gt + 0.3) * np.exp(-gt / (dur_s * 0.28))
        + shimmer * 0.28 * np.sin(2.0 * math.pi * (freq * 3.004) * gt + 0.7) * np.exp(-gt / (dur_s * 0.16))
        + shimmer * 0.16 * np.sin(2.0 * math.pi * (freq * 4.01) * gt) * np.exp(-gt / (dur_s * 0.10))
    )
    buf[i0 : i0 + glen] += amp * att * s


def add_brass_note(buf, t0, dur_s, freq, amp, vib_depth=0.004, vib_hz=5.6):
    """Crisp cartoon brass trumpet note with warm harmonic bloom & natural attack bite."""
    i0 = int(t0 * SR)
    tail_s = 0.16
    glen = min(len(buf) - i0, int((dur_s + tail_s) * SR))
    if i0 < 0 or glen <= 16:
        return
    gt = np.arange(glen, dtype=np.float64) / SR

    # Slight brass lip-scoop up into pitch over first 25 ms + gentle vibrato after 180 ms
    vib_env = np.clip((gt - 0.14) / 0.25, 0.0, 1.0)
    f_inst = freq * (1.0 - 0.022 * np.exp(-gt / 0.018) + vib_depth * vib_env * np.sin(2.0 * math.pi * vib_hz * gt))
    ph = phase_from_freq(f_inst)

    # Envelope: crisp tongued attack -> brassy sustain -> clean release
    att = 1.0 - np.exp(-gt / 0.012)
    rel = np.where(gt <= dur_s, 1.0, np.exp(-(gt - dur_s) / 0.048))
    env = att * rel

    # Brass harmonic bloom (bright upper harmonics punch on attack!)
    bright = 0.68 + 0.32 * np.exp(-gt / 0.14)
    harm_weights = [1.0, 0.82, 0.68, 0.54, 0.40, 0.28, 0.19, 0.12, 0.07]
    sig = np.zeros(glen, dtype=np.float64)
    for k, w in enumerate(harm_weights, start=1):
        b_mul = 1.0 if k <= 2 else bright
        sig += (w * b_mul) * np.sin(k * ph + 0.15 * k)

    # Tiny brassy tonguing puff transient
    sig = np.tanh(sig * 0.65)
    buf[i0 : i0 + glen] += amp * env * sig


# --------------------------------------------------------------------------- 8 SFX Builders

def build_helicopter():
    """1. snd_new_helicopter.wav (~4.6s): rising turbine whine + twin-blade whup-whup-whup + Doppler spin-down."""
    dur = 4.60
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4201)

    # Smooth rotor speed curve: ramp up (0..1.35s) -> cruise hover (1.35..3.25s) -> spin-down (3.25..4.60s)
    up = np.clip(t / 1.35, 0.0, 1.0)
    up_s = up * up * (3.0 - 2.0 * up)
    dn = np.clip((t - 3.25) / 1.35, 0.0, 1.0)
    dn_s = dn * dn * (3.0 - 2.0 * dn)
    rpm = 0.28 + 0.72 * up_s * (1.0 - 0.74 * dn_s)

    # Subtle Doppler hover pass swell peaking around t=2.25s
    doppler_factor = 1.0 + 0.055 * np.sin(math.pi * np.clip((t - 0.6) / 3.2, 0.0, 1.0)) * np.cos(1.4 * (t - 2.25))
    blade_hz = (3.8 + 10.6 * rpm) * doppler_factor
    blade_ph = phase_from_freq(blade_hz)

    # Sharp rhythmic twin-blade WHUP-WHUP-WHUP pulses (raised cosine^4)
    whup_pulse = (0.5 + 0.5 * np.cos(blade_ph)) ** 4.0
    # Secondary tail-rotor flutter pulse
    tail_pulse = (0.5 + 0.5 * np.cos(blade_ph * 2.15 + 0.9)) ** 3.0

    # Aerodynamic layers driven by blade pass pulses
    noise_a = rng.standard_normal(n)
    noise_b = rng.standard_normal(n)
    sub_thump_noise = bandpass_fft(noise_a, 52.0, 165.0)
    mid_whup_noise = bandpass_fft(noise_a, 175.0, 880.0)
    tip_swish_noise = bandpass_fft(noise_b, 950.0, 2900.0)

    # Low aerodynamic pressure thump oscillator synchronized to each blade pass
    thump_f = (72.0 + 38.0 * rpm) * (1.0 + 0.25 * whup_pulse)
    thump_osc = np.sin(phase_from_freq(thump_f)) * whup_pulse

    # Rising/falling jet turbine whine (clean cartoon helicopter engine pitch)
    turb_f = (290.0 + 1160.0 * (rpm ** 1.12)) * doppler_factor
    turb_ph = phase_from_freq(turb_f)
    turbine = (
        0.70 * np.sin(turb_ph)
        + 0.34 * np.sin(2.0 * turb_ph + 0.4)
        + 0.14 * np.sin(3.0 * turb_ph + 0.9)
    ) * (0.28 + 0.72 * rpm)
    intake_hiss = bandpass_fft(rng.standard_normal(n), 1800.0, 5200.0) * (0.15 + 0.85 * rpm)

    macro_env = (1.0 - np.exp(-t / 0.18)) * (1.0 - 0.65 * dn_s) * np.exp(-np.maximum(0.0, t - 4.15) / 0.28)
    presence = 0.68 + 0.32 * np.exp(-0.5 * ((t - 2.30) / 1.15) ** 2)

    mix = (
        0.95 * norm_rms(mid_whup_noise * (0.18 + 0.82 * whup_pulse))
        + 0.82 * norm_rms(sub_thump_noise * (0.20 + 0.80 * whup_pulse))
        + 0.48 * norm_rms(thump_osc)
        + 0.42 * norm_rms(tip_swish_noise * (0.25 + 0.55 * whup_pulse + 0.20 * tail_pulse))
        + 0.52 * norm_rms(turbine)
        + 0.22 * norm_rms(intake_hiss)
    ) * macro_env * presence

    master_and_save("snd_new_helicopter.wav", mix, target_rms=0.170, fade_in_ms=25.0, fade_out_ms=90.0, hp_cut=38.0)


def build_anvil_drop():
    """2. snd_new_anvil_drop.wav (~3.2s): descending slide-whistle -> resonant blacksmith CLANG -> 3 dizzy bird bells."""
    dur = 3.20
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4202)
    out = np.zeros(n, dtype=np.float64)

    # Part A (0.00..1.18s): Cartoon descending slide-whistle *wheeeeee-ooo*
    t_hit = 1.18
    w_mask = t < t_hit
    tw = t[w_mask]
    u = tw / t_hit
    # Tiny upward playful flick -> accelerating gravity drop (2280 Hz -> 270 Hz)
    flick = 160.0 * np.exp(-((tw - 0.065) / 0.045) ** 2)
    f_whistle = 2120.0 * ((1.0 - 0.875 * (u ** 1.38))) + flick + 22.0 * np.sin(2.0 * math.pi * 11.0 * tw) * (1.0 - 0.5 * u)
    w_ph = phase_from_freq(f_whistle)
    w_env = (1.0 - np.exp(-tw / 0.025)) * np.clip((t_hit - tw) / 0.025, 0.0, 1.0)
    whistle_breath = bandpass_fft(rng.standard_normal(len(tw)), 1800.0, 5600.0) * 0.06
    whistle = (np.sin(w_ph) + 0.16 * np.sin(2.0 * w_ph) + 0.05 * np.sin(3.0 * w_ph) + whistle_breath) * w_env
    out[w_mask] += 0.56 * norm_rms(whistle)

    # Part B (1.18..2.85s): Thunderous blacksmith iron CLANG!!
    i_hit = int(t_hit * SR)
    c_len = n - i_hit
    ct = np.arange(c_len, dtype=np.float64) / SR

    # Heavy ground/iron impact sub-thump (125 Hz -> 42 Hz)
    thump_f = 42.0 + 88.0 * np.exp(-ct / 0.026)
    thump = np.sin(phase_from_freq(thump_f)) * (1.0 - np.exp(-ct / 0.002)) * np.exp(-ct / 0.115)

    # Crisp metallic strike burst (first 22 ms)
    crack = bandpass_fft(rng.standard_normal(c_len), 900.0, 8200.0) * np.exp(-ct / 0.014)

    # 9 authentic inharmonic forged-iron anvil modal partials (with realistic beating)
    modes = [
        (482.0, 1.00, 0.88),
        (486.5, 0.52, 0.82),  # beating pair!
        (918.0, 0.78, 0.72),
        (1346.0, 0.68, 0.58),
        (1892.0, 0.54, 0.44),
        (2418.0, 0.44, 0.34),
        (3165.0, 0.34, 0.24),
        (4080.0, 0.24, 0.16),
        (5290.0, 0.16, 0.10),
    ]
    anvil_ring = np.zeros(c_len, dtype=np.float64)
    for idx, (mf, amp, dec) in enumerate(modes):
        # Tiny downward stress-bend right at impact
        f_m = mf * (1.0 + 0.018 * np.exp(-ct / 0.012))
        anvil_ring += amp * np.sin(phase_from_freq(f_m) + idx * 0.7) * np.exp(-ct / dec)

    # Subtle secondary iron bounce settle at +0.26s
    dt2 = ct - 0.26
    m2 = dt2 >= 0.0
    bounce = (
        np.sin(2.0 * math.pi * 1346.0 * np.maximum(0.0, dt2)) * np.exp(-np.maximum(0.0, dt2) / 0.14) * 0.22
        + np.sin(2.0 * math.pi * 92.0 * np.maximum(0.0, dt2)) * np.exp(-np.maximum(0.0, dt2) / 0.04) * 0.35
    ) * m2

    clang_mix = 1.15 * norm_rms(anvil_ring) + 0.72 * norm_rms(thump) + 0.52 * norm_rms(crack) + 0.32 * bounce
    out[i_hit:] += 0.92 * norm_rms(clang_mix) * np.clip(ct / 0.002, 0.0, 1.0)

    # Part C (1.88..3.12s): 3 cheeky dizzy cartoon bird-chirp bells!
    chirps = [(1.92, 1960.0, 2940.0, 0.34), (2.28, 2240.0, 3320.0, 0.34), (2.64, 2520.0, 3820.0, 0.42)]
    bird_buf = np.zeros(n, dtype=np.float64)
    for t_c, f0, f1, d_c in chirps:
        i0 = int(t_c * SR)
        blen = min(n - i0, int(d_c * SR))
        bt = np.arange(blen, dtype=np.float64) / SR
        # Quick cheerful upward tweet chirp + bell twinkle
        fc = f0 + (f1 - f0) * (1.0 - np.exp(-bt / 0.032))
        bph = phase_from_freq(fc)
        benv = (1.0 - np.exp(-bt / 0.004)) * np.exp(-bt / 0.085)
        bird_buf[i0 : i0 + blen] += (np.sin(bph) + 0.35 * np.sin(2.0 * bph)) * benv
        add_bell_chime(bird_buf, t_c + 0.015, f1, 0.38, 0.55, shimmer=0.45)

    out += 0.52 * norm_rms(bird_buf)
    out = add_simple_reverb(out, wet=0.14)
    master_and_save("snd_new_anvil_drop.wav", out, target_rms=0.170, fade_in_ms=15.0, fade_out_ms=45.0, hp_cut=32.0)


def build_royal_fanfare():
    """3. snd_new_royal_fanfare.wav (~3.8s): crisp 3-voice brass trumpet royal arpeggio + sparkling harp crown shimmer."""
    dur = 3.80
    n = int(round(dur * SR))
    brass = np.zeros(n, dtype=np.float64)
    harp = np.zeros(n, dtype=np.float64)

    # Royal C-major 3-voice trumpet fanfare:
    # Ta-da-da-DAAA! (G4 -> C5 -> E5 -> G5 -> triumphant C6 chord!)
    melody = [
        # (t0, dur, midi, amp)
        (0.04, 0.16, 67, 0.72),  # G4
        (0.22, 0.16, 72, 0.80),  # C5
        (0.40, 0.16, 76, 0.85),  # E5
        (0.58, 0.24, 79, 0.92),  # G5
        (0.86, 0.14, 76, 0.78),  # E5 pickup
        (1.02, 0.14, 79, 0.86),  # G5 pickup
        (1.20, 1.55, 84, 1.00),  # C6 heroic royal hold!
    ]
    harmony_mid = [
        (0.04, 0.16, 64, 0.45),  # E4
        (0.22, 0.16, 67, 0.50),  # G4
        (0.40, 0.16, 72, 0.55),  # C5
        (0.58, 0.24, 76, 0.60),  # E5
        (0.86, 0.14, 72, 0.50),  # C5
        (1.02, 0.14, 76, 0.56),  # E5
        (1.20, 1.55, 79, 0.72),  # G5
    ]
    harmony_low = [
        (0.04, 0.16, 60, 0.40),  # C4
        (0.22, 0.16, 64, 0.45),  # E4
        (0.40, 0.16, 67, 0.48),  # G4
        (0.58, 0.24, 72, 0.55),  # C5
        (1.20, 1.55, 76, 0.62),  # E5
        (1.20, 1.55, 60, 0.50),  # C4 royal bass anchor
    ]

    for voice in (melody, harmony_mid, harmony_low):
        for t0, d, m, a in voice:
            add_brass_note(brass, t0, d, midi_to_hz(m), a)

    # Crisp snare-like royal timpani hit right at the triumphant chord (t=1.20s)
    t_arr = np.linspace(0.0, dur, n, endpoint=False)
    dt_t = t_arr - 1.20
    mt = dt_t >= 0.0
    timp_f = 130.8 * (1.0 + 0.22 * np.exp(-np.maximum(0.0, dt_t) / 0.03))
    timpani = np.sin(phase_from_freq(timp_f * mt)) * np.exp(-np.maximum(0.0, dt_t) / 0.28) * mt

    # Sparkling harp & celesta crown shimmer glissando sweeping upward (1.65..3.55s)
    gliss_notes = [72, 74, 76, 79, 83, 84, 86, 88, 91, 95, 96, 98, 100, 103]
    for idx, m in enumerate(gliss_notes):
        t_g = 1.68 + idx * 0.088
        add_bell_chime(harp, t_g, midi_to_hz(m), 0.95, 0.55 + 0.03 * idx, shimmer=0.65)
    # Final bright crown sparkle triad
    for m, off in [(96, 2.88), (100, 2.94), (103, 3.00), (108, 3.08)]:
        add_bell_chime(harp, off, midi_to_hz(m), 0.72, 0.62, shimmer=0.80)

    mix = 1.05 * norm_rms(brass) + 0.42 * norm_rms(timpani) + 0.58 * norm_rms(harp)
    mix = add_simple_reverb(mix, wet=0.22, decays_ms=(35, 64, 98, 145), gains=(0.48, 0.36, 0.26, 0.18))
    master_and_save("snd_new_royal_fanfare.wav", mix, target_rms=0.175, fade_in_ms=15.0, fade_out_ms=90.0, hp_cut=40.0)


def build_magical_wings():
    """4. snd_new_magical_wings.wav (~4.4s): crystalline magical-girl celesta glissando + shimmering fairy chord + chimes."""
    dur = 4.40
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4204)

    gliss = np.zeros(n, dtype=np.float64)
    # Ascending dreamy Lydian magical-girl harp/celesta glissando (0.04..1.55s)
    lydian = [72, 74, 76, 78, 79, 81, 83, 84, 86, 88, 90, 91, 93, 95, 96, 98, 100, 103]
    for idx, m in enumerate(lydian):
        t0 = 0.04 + idx * 0.078
        add_bell_chime(gliss, t0, midi_to_hz(m), 0.85, 0.52 + 0.025 * idx, shimmer=0.72)

    # Silky magical transformation air-swish sweeping up during glissando
    raw_air = rng.standard_normal(n)
    air_lo = bandpass_fft(raw_air, 600.0, 2200.0)
    air_hi = bandpass_fft(raw_air, 2200.0, 6800.0)
    swish_u = np.clip(t / 1.55, 0.0, 1.0)
    swish_env = np.sin(math.pi * swish_u) ** 1.3 * (t <= 1.65)
    swish = ((1.0 - swish_u) * air_lo + swish_u * air_hi) * swish_env

    # Lush shimmering fairy chord bloom (1.25..3.95s): Fmaj9#11 / Cmaj9 detuned crystal voices
    chord_buf = np.zeros(n, dtype=np.float64)
    chord_env = (
        (1.0 - np.exp(-np.maximum(0.0, t - 1.20) / 0.24))
        * np.exp(-np.maximum(0.0, t - 2.35) / 0.85)
        * (t >= 1.20)
    )
    # Fluttery fairy wing-shimmer tremolo (8.5 Hz)
    wing_shimmer = 0.80 + 0.20 * np.sin(2.0 * math.pi * 8.5 * t)
    chord_midis = [65, 72, 76, 79, 83, 88, 91]  # F4, C5, E5, G5, B5, E6, G6
    for idx, m in enumerate(chord_midis):
        f0 = midi_to_hz(m)
        # Chorus pair for dreamy stereo-like shimmer in mono
        vib = 0.004 * np.sin(2.0 * math.pi * (5.2 + 0.3 * idx) * t + idx)
        p1 = phase_from_freq(f0 * (1.0 + vib))
        p2 = phase_from_freq(f0 * 1.0035 * (1.0 - vib))
        w = 1.0 / (1.0 + 0.15 * idx)
        chord_buf += w * (0.65 * np.sin(p1) + 0.35 * np.sin(p2) + 0.18 * np.sin(2.0 * p1))
    chord_buf *= chord_env * wing_shimmer

    # Cascading fairy sparkle chimes (1.85..4.20s)
    chimes = np.zeros(n, dtype=np.float64)
    sparkle_notes = [96, 103, 100, 107, 98, 105, 103, 108, 100, 107, 103, 108]
    for idx, m in enumerate(sparkle_notes):
        ts = 1.82 + idx * 0.17 + rng.uniform(-0.025, 0.025)
        add_bell_chime(chimes, ts, midi_to_hz(m), 0.72, rng.uniform(0.38, 0.62), shimmer=0.85)

    mix = (
        0.92 * norm_rms(gliss)
        + 0.34 * norm_rms(swish)
        + 0.78 * norm_rms(chord_buf)
        + 0.62 * norm_rms(chimes)
    )
    mix = add_simple_reverb(mix, wet=0.28, decays_ms=(41, 73, 113, 169), gains=(0.50, 0.38, 0.28, 0.20))
    master_and_save("snd_new_magical_wings.wav", mix, target_rms=0.168, fade_in_ms=18.0, fade_out_ms=110.0, hp_cut=45.0)


def build_storm_violin():
    """5. snd_new_storm_violin.wav (~5.0s): deep rolling thunder + soft rain bed + comical sad mini-violin wah-wah-waaaah."""
    dur = 5.00
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4205)

    # Layer 1: Deep rolling thunder crack (0.04..1.85s)
    crack_env = np.exp(-np.maximum(0.0, t - 0.05) / 0.045) * (t >= 0.05)
    thunder_crack = bandpass_fft(rng.standard_normal(n), 750.0, 4200.0) * crack_env

    # Multi-peak rolling sub-bass thunder cloud echoes
    roll_env = (
        1.00 * np.exp(-0.5 * ((t - 0.18) / 0.14) ** 2)
        + 0.85 * np.exp(-0.5 * ((t - 0.52) / 0.20) ** 2)
        + 0.62 * np.exp(-0.5 * ((t - 0.96) / 0.26) ** 2)
        + 0.38 * np.exp(-0.5 * ((t - 1.48) / 0.34) ** 2)
    ) * (1.0 - np.exp(-t / 0.04))
    thunder_rumble = bandpass_fft(rng.standard_normal(n), 36.0, 195.0) * roll_env

    # Layer 2: Soft steady rain shower bed + tiny pattering raindrops
    rain_bed = bandpass_fft(rng.standard_normal(n), 1300.0, 6800.0)
    rain_env = (1.0 - np.exp(-t / 0.30)) * np.exp(-np.maximum(0.0, t - 4.35) / 0.45)
    rain = rain_bed * rain_env

    # Layer 3: Comical mournful sliding mini-violin ("wah - wah - wah - waaaaaah~")
    violin = np.zeros(n, dtype=np.float64)
    # 4 tragic-comic descending chromatic notes starting at 1.42s
    notes = [
        # (t0, dur, f_start, f_end, vib_hz, vib_amt)
        (1.42, 0.54, midi_to_hz(74), midi_to_hz(73.7), 5.6, 0.011),  # D5
        (2.00, 0.54, midi_to_hz(73), midi_to_hz(72.7), 5.6, 0.012),  # C#5
        (2.58, 0.54, midi_to_hz(72), midi_to_hz(71.6), 5.8, 0.013),  # C5
        (3.16, 1.58, midi_to_hz(71), midi_to_hz(68.2), 6.2, 0.022),  # B4 -> dramatic mournful cartoon slide down!
    ]
    for idx, (t0, d_n, fs, fe, vh, va) in enumerate(notes):
        i0 = int(t0 * SR)
        glen = min(n - i0, int((d_n + 0.14) * SR))
        gt = np.arange(glen, dtype=np.float64) / SR
        u = np.clip(gt / d_n, 0.0, 1.0)
        # Expressive scoop-in on attack + downward portamento on final note
        scoop = -0.032 * np.exp(-gt / 0.045)
        slide_curve = (u ** 1.75) if idx == 3 else u
        f_base = fs + (fe - fs) * slide_curve
        vib_ramp = np.clip((gt - 0.08) / 0.18, 0.0, 1.0)
        f_inst = f_base * (1.0 + scoop + va * vib_ramp * np.sin(2.0 * math.pi * vh * gt))
        ph = phase_from_freq(f_inst)

        # Bowed string sawtooth harmonic series + subtle rosin bow texture
        raw_bow = np.zeros(glen, dtype=np.float64)
        for k in range(1, 13):
            raw_bow += (1.0 / (k ** 0.92)) * np.sin(k * ph + 0.25 * k)
        rosin = bandpass_fft(rng.standard_normal(glen), 2200.0, 5600.0) * 0.045
        raw_bow += rosin

        # Violin wooden body resonant formants (air 310 Hz, wood 560 Hz, nasal bridge hill 2450 Hz)
        body = (
            0.55 * bandpass_fft(raw_bow, 260.0, 720.0)
            + 0.85 * bandpass_fft(raw_bow, 720.0, 1950.0)
            + 0.72 * bandpass_fft(raw_bow, 1950.0, 3600.0)
        )
        env = (1.0 - np.exp(-gt / 0.055)) * np.where(gt <= d_n, 1.0, np.exp(-(gt - d_n) / 0.055))
        # Slight swelling "wah" bow pressure arc
        wah_arc = 0.72 + 0.28 * np.sin(math.pi * np.clip(u, 0.0, 1.0))
        violin[i0 : i0 + glen] += norm_rms(body) * env * wah_arc

    mix = (
        0.78 * norm_rms(thunder_rumble)
        + 0.44 * norm_rms(thunder_crack)
        + 0.26 * norm_rms(rain)
        + 1.05 * norm_rms(violin)
    )
    mix = add_simple_reverb(mix, wet=0.20, decays_ms=(43, 79, 121, 173), gains=(0.46, 0.35, 0.25, 0.18))
    master_and_save("snd_new_storm_violin.wav", mix, target_rms=0.168, fade_in_ms=20.0, fade_out_ms=110.0, hp_cut=32.0)


def build_police_siren():
    """6. snd_new_police_siren.wav (~4.3s): short comic megaphone chirp + alternating WEE-WOO-WEE-WOO cruiser siren."""
    dur = 4.30
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4206)
    out = np.zeros(n, dtype=np.float64)

    # Part A (0.04..0.56s): Double comic cruiser megaphone chirp (*WEEP-WEEP!*)
    for t_c in (0.04, 0.28):
        i0 = int(t_c * SR)
        clen = int(0.18 * SR)
        ct = np.arange(clen, dtype=np.float64) / SR
        u = ct / 0.18
        fc = 680.0 + 920.0 * (u ** 0.78)
        cph = phase_from_freq(fc)
        c_sig = np.tanh(1.5 * (np.sin(cph) + 0.55 * np.sin(2.0 * cph) + 0.32 * np.sin(3.0 * cph) + 0.16 * np.sin(4.0 * cph)))
        c_env = (1.0 - np.exp(-ct / 0.008)) * np.exp(-np.maximum(0.0, ct - 0.11) / 0.025)
        out[i0 : i0 + clen] += 1.48 * norm_rms(c_sig) * c_env

    # Part B (0.64..4.15s): Classic alternating high-low WEE-WOO-WEE-WOO patrol siren (6 sweeps)
    s_start = 0.64
    s_end = 4.12
    s_mask = (t >= s_start) & (t <= s_end)
    ts = t[s_mask] - s_start
    # Alternating hi-lo rounded square-sine curve (frequency ~ 1.65 Hz cycles -> ~6 clear WEE-WOO alternations!)
    cycle = np.sin(2.0 * math.pi * 1.55 * ts)
    # Soft-squared hi-lo curve so it dwells expressively on WEE (1380 Hz) and WOO (740 Hz) with smooth glides
    hi_lo = np.tanh(2.4 * cycle) / math.tanh(2.4)
    f_siren = 1060.0 + 320.0 * hi_lo + 14.0 * np.sin(2.0 * math.pi * 11.0 * ts)
    sph = phase_from_freq(f_siren)

    # Bright brassy horn harmonic spectrum pushed through megaphone speaker resonance
    raw_siren = (
        1.00 * np.sin(sph)
        + 0.58 * np.sin(2.0 * sph + 0.2)
        + 0.36 * np.sin(3.0 * sph + 0.5)
        + 0.20 * np.sin(4.0 * sph)
        + 0.10 * np.sin(5.0 * sph)
    )
    raw_siren = np.tanh(raw_siren * 1.15)
    # Slight horn speaker buzz + megaphone bandpass projection (620..3900 Hz)
    siren_proj = bandpass_fft(raw_siren, 600.0, 3950.0)
    s_env = (1.0 - np.exp(-ts / 0.045)) * np.clip(((s_end - s_start) - ts) / 0.18, 0.0, 1.0)
    # Subtle cruiser pass swell
    swell = 0.82 + 0.18 * np.sin(math.pi * ts / (s_end - s_start))
    out[s_mask] += 1.00 * norm_rms(siren_proj) * s_env * swell

    # Tiny comic megaphone click-off pop at 4.12s
    i_pop = int(4.12 * SR)
    plen = min(n - i_pop, int(0.05 * SR))
    pt = np.arange(plen, dtype=np.float64) / SR
    click = bandpass_fft(rng.standard_normal(plen), 1000.0, 3600.0) * np.exp(-pt / 0.008)
    out[i_pop : i_pop + plen] += 0.25 * norm_rms(click)

    out = add_simple_reverb(out, wet=0.14, decays_ms=(29, 53, 83), gains=(0.40, 0.28, 0.18))
    master_and_save("snd_new_police_siren.wav", out, target_rms=0.165, fade_in_ms=15.0, fade_out_ms=65.0, hp_cut=80.0)


def build_dj_airhorn():
    """7. snd_new_dj_airhorn.wav (~4.2s): double vinyl scratch wicka-wicka + triple stadium DJ airhorn + sub-bass bounce."""
    dur = 4.20
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4207)
    out = np.zeros(n, dtype=np.float64)

    # Layer 1 (0.04..0.72s): Double vinyl record scratch *wicka-wicka!*
    scratch_buf = np.zeros(n, dtype=np.float64)
    scratches = [
        # (t0, dur, f_lo, f_hi)
        (0.04, 0.14, 340.0, 1650.0),   # wic- (forward)
        (0.19, 0.12, 1520.0, 390.0),   # -ka (backward)
        (0.35, 0.15, 360.0, 1820.0),   # wic- (forward)
        (0.51, 0.14, 1680.0, 420.0),   # -ka! (backward)
    ]
    for t0, ds, f_a, f_b in scratches:
        i0 = int(t0 * SR)
        slen = int(ds * SR)
        st = np.arange(slen, dtype=np.float64) / SR
        u = st / ds
        # S-curve hand-scratch velocity sweep
        vel = np.sin(math.pi * u)
        f_sc = f_a + (f_b - f_a) * (u ** 0.85)
        ph_sc = phase_from_freq(f_sc)
        # Complex vocal-like harmonic groove being scrubbed back & forth
        groove = (
            0.85 * np.sin(ph_sc)
            + 0.65 * np.sin(2.0 * ph_sc + 0.5)
            + 0.45 * np.sin(3.0 * ph_sc + 1.1)
            + 0.30 * np.sin(4.5 * ph_sc)
        )
        crackle = bandpass_fft(rng.standard_normal(slen), 1800.0, 6200.0) * 0.25
        scratch_buf[i0 : i0 + slen] += bandpass_fft(groove + crackle, 450.0, 4600.0) * (vel ** 0.7)
    out += 0.76 * norm_rms(scratch_buf)

    # Layer 2 (0.78..3.45s): Iconic triple stadium MLG DJ airhorn *BWAH - BWAH - BWAAAAAAH!*
    horn_buf = np.zeros(n, dtype=np.float64)
    blasts = [
        (0.78, 0.25, 1.00),  # BWAH!
        (1.10, 0.25, 1.02),  # BWAH!
        (1.42, 1.88, 1.05),  # BWAAAAAAAAH!
    ]
    for b_idx, (t0, db, amp) in enumerate(blasts):
        i0 = int(t0 * SR)
        tail = 0.22 if b_idx < 2 else 0.48
        blen = min(n - i0, int((db + tail) * SR))
        bt = np.arange(blen, dtype=np.float64) / SR
        # Signature stadium airhorn cluster: detuned brass reeds around F#4 (370 Hz) + minor/major horn beat
        scoop = 1.0 - 0.065 * np.exp(-bt / 0.022)
        sag = 1.0 - (0.030 * np.clip((bt - 1.15) / 0.90, 0.0, 1.0) if b_idx == 2 else 0.0)
        reeds = [370.0, 374.2, 466.2, 554.4]  # F#4 detuned pair + A#4 + C#5 power stadium horn!
        reed_weights = [1.00, 0.95, 0.52, 0.48]
        h_raw = np.zeros(blen, dtype=np.float64)
        for rf, rw in zip(reeds, reed_weights):
            rph = phase_from_freq(rf * scoop * sag * np.ones(blen))
            # Sawtooth-like aggressive airhorn brass overtones
            for k in range(1, 9):
                h_raw += (rw / (k ** 0.78)) * np.sin(k * rph + 0.3 * k)
        # Warm brass overdrive saturation + resonant horn flare bandpass
        h_sat = np.tanh(h_raw * 0.92)
        h_filt = bandpass_fft(h_sat, 340.0, 4400.0)
        att = 1.0 - np.exp(-bt / 0.009)
        rel = np.where(bt <= db, 1.0, np.exp(-(bt - db) / (0.055 if b_idx < 2 else 0.16)))
        horn_buf[i0 : i0 + blen] += amp * att * rel * h_filt

    out += 1.08 * norm_rms(horn_buf)

    # Layer 3 (0.78..4.05s): Punchy 128 BPM club sub-bass 808 bounce + crisp hi-hat ticks
    beat_sec = 60.0 / 128.0
    bass_buf = np.zeros(n, dtype=np.float64)
    hat_buf = np.zeros(n, dtype=np.float64)
    for k in range(7):
        tb = 0.78 + k * beat_sec
        ib = int(tb * SR)
        klen = min(n - ib, int(0.30 * SR))
        if klen > 16:
            kt = np.arange(klen, dtype=np.float64) / SR
            kf = 46.0 + 98.0 * np.exp(-kt / 0.024)
            k_sig = np.sin(phase_from_freq(kf)) * (1.0 - np.exp(-kt / 0.002)) * np.exp(-kt / 0.145)
            bass_buf[ib : ib + klen] += k_sig
        # Off-beat crisp closed hi-hat
        th = tb + beat_sec * 0.5
        ih = int(th * SR)
        hlen = min(n - ih, int(0.055 * SR))
        if hlen > 16:
            ht = np.arange(hlen, dtype=np.float64) / SR
            hat = bandpass_fft(rng.standard_normal(hlen), 6200.0, 12000.0) * np.exp(-ht / 0.015)
            hat_buf[ih : ih + hlen] += hat

    out += 0.62 * norm_rms(bass_buf) + 0.18 * norm_rms(hat_buf)
    out = add_simple_reverb(out, wet=0.18, decays_ms=(47, 83, 131, 191), gains=(0.45, 0.34, 0.24, 0.16))
    master_and_save("snd_new_dj_airhorn.wav", out, target_rms=0.172, fade_in_ms=15.0, fade_out_ms=95.0, hp_cut=35.0)


def build_confetti_pop():
    """8. snd_new_confetti_pop.wav (~2.2s): crisp party-popper POP! + fluttering paper shimmer + cheerful major chime."""
    dur = 2.20
    n = int(round(dur * SR))
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(4208)
    out = np.zeros(n, dtype=np.float64)

    # Layer 1 (0.02..0.16s): Crisp champagne/party-popper *POP!*
    t_pop = 0.022
    dt = t - t_pop
    mp = dt >= 0.0
    dtp = np.maximum(0.0, dt)
    # Hollow cork/tube pressure pop (290 Hz -> 68 Hz)
    cork_f = 68.0 + 235.0 * np.exp(-dtp / 0.016)
    cork = np.sin(phase_from_freq(cork_f * mp)) * (1.0 - np.exp(-dtp / 0.0018)) * np.exp(-dtp / 0.028) * mp
    # Explosive paper-cap snap
    snap = bandpass_fft(rng.standard_normal(n), 900.0, 7400.0) * np.exp(-dtp / 0.011) * mp

    # Layer 2 (0.06..1.65s): Fluttering falling paper confetti micro-shimmer grains
    flutter = np.zeros(n, dtype=np.float64)
    for _ in range(95):
        tg = rng.uniform(0.06, 1.45)
        ig = int(tg * SR)
        g_dec = rng.uniform(0.008, 0.028)
        glen = min(n - ig, int(g_dec * 4.5 * SR))
        if glen < 12:
            continue
        gt = np.arange(glen, dtype=np.float64) / SR
        # Light paper crinkle burst
        grain = rng.standard_normal(glen) * np.exp(-gt / g_dec) * (1.0 - np.exp(-gt / 0.0015))
        # Decay overall cloud amplitude as confetti settles
        cloud_w = math.exp(-max(0.0, tg - 0.15) / 0.58)
        flutter[ig : ig + glen] += grain * cloud_w * rng.uniform(0.4, 1.0)
    flutter = bandpass_fft(flutter, 2100.0, 9200.0)

    # Layer 3 (0.10..2.15s): Cheerful sparkling C-major celebration chime burst!
    chime = np.zeros(n, dtype=np.float64)
    party_notes = [
        (0.10, 84, 0.85, 1.05),  # C6
        (0.18, 88, 0.90, 1.15),  # E6
        (0.26, 91, 0.95, 1.25),  # G6
        (0.35, 96, 1.08, 1.65),  # C7!
        (0.50, 100, 0.72, 1.45), # E7 twinkle
        (0.66, 103, 0.66, 1.35), # G7 twinkle
        (0.84, 108, 0.48, 1.20), # C8 sparkle finish
    ]
    for tc, m, amp, dc in party_notes:
        add_bell_chime(chime, tc, midi_to_hz(m), dc, amp, shimmer=0.78)

    out = (
        0.95 * norm_rms(cork)
        + 0.78 * norm_rms(snap)
        + 0.54 * norm_rms(flutter)
        + 0.92 * norm_rms(chime)
    )
    out = add_simple_reverb(out, wet=0.18, decays_ms=(31, 59, 97), gains=(0.42, 0.30, 0.20))
    master_and_save("snd_new_confetti_pop.wav", out, target_rms=0.175, fade_in_ms=15.0, fade_out_ms=65.0, hp_cut=35.0)


EXPECTED_FILES = [
    "snd_new_helicopter.wav",
    "snd_new_anvil_drop.wav",
    "snd_new_royal_fanfare.wav",
    "snd_new_magical_wings.wav",
    "snd_new_storm_violin.wav",
    "snd_new_police_siren.wav",
    "snd_new_dj_airhorn.wav",
    "snd_new_confetti_pop.wav",
]


def audit_wavs():
    print("\n=== Auditing All 8 New Comedy SFX WAV Files ===")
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
        _, _, audio_fmt, ch, rate, _, _, bits = struct.unpack("<4sIHHIIHH", hdr[12:36])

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
        if pk > 0.840:
            errors.append(f"{fname}: peak exceeded 0.84 ({pk:.4f})")
            ok = False
        if clipped > 0:
            errors.append(f"{fname}: {clipped} clipped samples")
            ok = False
        if dc > 0.001:
            errors.append(f"{fname}: DC offset too high ({dc:.6f})")
            ok = False

        status = "PASS" if ok else "FAIL"
        print(
            f"  [{status}] {fname:28s} {size/1024:6.1f} KB  dur={dur:5.2f}s  "
            f"rms={rms:.3f}  pk={pk:.3f}  dc={dc:.6f}  clip={clipped}"
        )

    total_mb = total_bytes / (1024.0 * 1024.0)
    print(f"\nAUDIT SUMMARY: {len(EXPECTED_FILES)} files, {total_bytes:,} bytes ({total_mb:.2f} MB), errors={len(errors)}")
    if errors:
        for e in errors:
            print("  ERROR:", e)
        sys.exit(1)
    print("ALL 8 NEW COMEDY SFX WAV FILES PASSED AUDIT!")


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    print("=== Synthesizing 8 Brand-New Cartoon Comedy SFX ===")
    build_helicopter()
    build_anvil_drop()
    build_royal_fanfare()
    build_magical_wings()
    build_storm_violin()
    build_police_siren()
    build_dj_airhorn()
    build_confetti_pop()
    audit_wavs()


if __name__ == "__main__":
    main()
