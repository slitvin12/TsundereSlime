import math
import os
import wave
import numpy as np

ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
SR = 44100


def save_wav(filename, signal, peak_target=0.84):
    """Remove DC offset, apply clean 4ms edge fades, normalize strictly <= 0.88, write 44.1kHz 16-bit mono PCM WAV."""
    sig = np.asarray(signal, dtype=np.float64)
    sig = sig - np.mean(sig)

    fade_n = min(int(0.004 * SR), len(sig) // 4)
    if fade_n > 1:
        ramp = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fade_n))
        sig[:fade_n] *= ramp
        sig[-fade_n:] *= ramp[::-1]

    sig = sig - np.mean(sig)
    pk = float(np.max(np.abs(sig))) if len(sig) else 0.0
    if pk > 1e-8:
        sig = sig * (min(0.88, peak_target) / pk)

    # Re-center DC one final time and verify headroom
    sig = sig - np.mean(sig)
    final_pk = float(np.max(np.abs(sig)))
    assert final_pk <= 0.8801, f"Peak exceeded 0.88: {final_pk}"

    pcm = np.clip(np.round(sig * 32767.0), -32767, 32767).astype("<i2")
    out_path = os.path.join(ASSETS_DIR, filename)
    with wave.open(out_path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    print(f"Saved {filename}: {len(sig)/SR:.3f}s, peak={final_pk:.3f}, dc={abs(float(np.mean(pcm))/32767.0):.6f}")


def bandpass_fft(noise, f_lo, f_hi):
    freqs = np.fft.rfftfreq(len(noise), d=1.0 / SR)
    spec = np.fft.rfft(noise)
    # Smooth cosine roll-off around [f_lo, f_hi]
    bw_lo = max(40.0, f_lo * 0.25)
    bw_hi = max(80.0, f_hi * 0.20)
    w_lo = np.clip((freqs - (f_lo - bw_lo)) / bw_lo, 0.0, 1.0)
    w_hi = np.clip(((f_hi + bw_hi) - freqs) / bw_hi, 0.0, 1.0)
    win = (0.5 - 0.5 * np.cos(w_lo * math.pi)) * (0.5 - 0.5 * np.cos(w_hi * math.pi))
    return np.fft.irfft(spec * win, n=len(noise))


def phase_from_f0(f0_arr):
    return 2.0 * math.pi * np.cumsum(f0_arr) / SR


def build_hmph():
    """Sassy cute anime-slime 'Hmph!' nasal pout + jelly bounce (0.35s)."""
    dur = 0.35
    n = int(dur * SR)
    t = np.linspace(0.0, dur, n, endpoint=False)

    # Expressive pitch contour: quick upward scoff flick -> sassy downward pout drop
    f0 = 490.0 + 175.0 * np.exp(-(((t - 0.055) / 0.045) ** 2)) - 155.0 * np.clip((t - 0.08) / 0.26, 0.0, 1.0) ** 1.2
    f0 += 12.0 * np.sin(2.0 * math.pi * 16.0 * t)  # jelly wobble vibrato
    ph = phase_from_f0(f0)

    # Soft nasal formant harmonics ('hm-mph!')
    voice = (
        1.00 * np.sin(ph)
        + 0.62 * np.sin(2.0 * ph + 0.3)
        + 0.38 * np.sin(3.0 * ph + 0.7)
        + 0.22 * np.sin(4.0 * ph)
        + 0.10 * np.sin(5.0 * ph)
    )
    # Two-part 'hm-ph!' envelope (tiny closed-lip 'hm' + accented 'mph!' puff)
    env_v = (
        0.55 * np.exp(-(((t - 0.032) / 0.024) ** 2))
        + 1.00 * (1.0 - np.exp(-np.maximum(0.0, t - 0.045) / 0.012)) * np.exp(-np.maximum(0.0, t - 0.055) / 0.115)
    )

    # Cute breathy nose-scoff puff at t=0.05s
    rng = np.random.default_rng(101)
    puff_noise = bandpass_fft(rng.standard_normal(n), 900.0, 4200.0)
    puff_env = np.exp(-(((t - 0.052) / 0.026) ** 2)) * 0.36

    # Jelly body boing sub-layer
    jelly_f = 220.0 + 80.0 * np.sin(2.0 * math.pi * 14.0 * t) * np.exp(-t * 7.0)
    jelly = np.sin(phase_from_f0(jelly_f)) * np.exp(-t / 0.16) * 0.32

    save_wav("tsundere_hmph.wav", voice * env_v + puff_noise * puff_env + jelly, peak_target=0.84)


def build_baka_pop():
    """Punchy comic 'Ba-ka!' double vocal squeak + tactile bubble-boop pop (0.38s)."""
    dur = 0.38
    n = int(dur * SR)
    t = np.linspace(0.0, dur, n, endpoint=False)

    # Crisp comic bubble-pop transient at t=0..0.065s
    pop_f = 1550.0 * np.exp(-t / 0.018) + 240.0
    pop_env = (1.0 - np.exp(-t / 0.002)) * np.exp(-t / 0.032)
    pop = np.sin(phase_from_f0(pop_f)) * pop_env * 0.85

    # Double syllable cute squeak ('Ba - ka!')
    syl1_env = np.exp(-(((t - 0.055) / 0.036) ** 2))
    syl2_env = (1.0 - np.exp(-np.maximum(0.0, t - 0.135) / 0.010)) * np.exp(-np.maximum(0.0, t - 0.145) / 0.095) * (t >= 0.135)

    f1 = 680.0 + 130.0 * np.clip((t - 0.02) / 0.07, 0.0, 1.0)
    f2 = 840.0 - 280.0 * np.clip((t - 0.135) / 0.20, 0.0, 1.0) ** 0.9
    f_vox = np.where(t < 0.125, f1, f2)
    ph = phase_from_f0(f_vox)
    vox = (
        1.0 * np.sin(ph)
        + 0.58 * np.sin(2.0 * ph + 0.2)
        + 0.34 * np.sin(3.0 * ph + 0.5)
        + 0.16 * np.sin(4.0 * ph)
    ) * (0.78 * syl1_env + 1.0 * syl2_env)

    # Elastic comic spring boing tail
    spring_f = 340.0 + 95.0 * np.sin(2.0 * math.pi * 24.0 * t)
    spring = np.sin(phase_from_f0(spring_f)) * np.exp(-np.maximum(0.0, t - 0.12) / 0.13) * (t >= 0.12) * 0.28

    save_wav("tsundere_baka_pop.wav", pop + vox + spring, peak_target=0.86)


def build_blush_steam():
    """Adorable anime overheating blush steam hiss + rising shimmering kettle-whistle chirp (0.66s)."""
    dur = 0.66
    n = int(dur * SR)
    t = np.linspace(0.0, dur, n, endpoint=False)

    # Soft pressurized steam puff (bandpassed 2.0..7.2 kHz with fluttering pressure pulses)
    rng = np.random.default_rng(202)
    steam = bandpass_fft(rng.standard_normal(n), 2000.0, 7200.0)
    flutter = 0.80 + 0.20 * np.sin(2.0 * math.pi * 19.0 * t)
    steam_env = (1.0 - np.exp(-t / 0.035)) * np.exp(-np.maximum(0.0, t - 0.18) / 0.22) * flutter

    # Cute rising anime blush whistle ('fweeee~!')
    u = np.clip(t / dur, 0.0, 1.0)
    whistle_f = 920.0 + 780.0 * (u ** 0.72) + 28.0 * np.sin(2.0 * math.pi * 26.0 * t)
    w_ph = phase_from_f0(whistle_f)
    whistle_env = (1.0 - np.exp(-t / 0.045)) * np.exp(-np.maximum(0.0, t - 0.24) / 0.19)
    whistle = (np.sin(w_ph) + 0.24 * np.sin(2.0 * w_ph)) * whistle_env * 0.62

    # Tiny sparkling blush bell twinkles
    twinkle = (
        np.sin(2.0 * math.pi * 2080.0 * t) * np.exp(-np.maximum(0.0, t - 0.10) / 0.08) * (t >= 0.10) * 0.18
        + np.sin(2.0 * math.pi * 2620.0 * t) * np.exp(-np.maximum(0.0, t - 0.22) / 0.09) * (t >= 0.22) * 0.16
    )

    save_wav("tsundere_blush_steam.wav", steam * steam_env * 0.72 + whistle + twinkle, peak_target=0.82)


def build_dere_purr():
    """Warm affectionate jelly-cat purr trill + sweet heart-chime shimmer (0.64s)."""
    dur = 0.64
    n = int(dur * SR)
    t = np.linspace(0.0, dur, n, endpoint=False)

    # Gentle 25 Hz cat-jelly purr modulation over warm rising coo pitch
    purr_mod = 0.58 + 0.42 * np.sin(2.0 * math.pi * 25.0 * t - 0.5 * math.pi)
    f_coo = 315.0 + 75.0 * np.sin(math.pi * np.clip(t / dur, 0.0, 1.0) ** 0.85)
    ph = phase_from_f0(f_coo)
    coo_env = np.sin(math.pi * np.clip(t / dur, 0.0, 1.0)) ** 0.65
    coo = (
        1.00 * np.sin(ph)
        + 0.48 * np.sin(2.0 * ph + 0.4)
        + 0.20 * np.sin(3.0 * ph + 0.8)
    ) * coo_env * purr_mod * 0.75

    # Sweet two-note warm bell-heart interval (major third / fifth sparkle: F6 -> A6)
    ch1 = np.sin(2.0 * math.pi * 1396.9 * t) * (1.0 - np.exp(-np.maximum(0.0, t - 0.05) / 0.008)) * np.exp(-np.maximum(0.0, t - 0.05) / 0.16) * (t >= 0.05)
    ch2 = np.sin(2.0 * math.pi * 1760.0 * t) * (1.0 - np.exp(-np.maximum(0.0, t - 0.18) / 0.008)) * np.exp(-np.maximum(0.0, t - 0.18) / 0.20) * (t >= 0.18)

    save_wav("tsundere_dere_purr.wav", coo + (ch1 + ch2) * 0.24, peak_target=0.80)


def build_speech_pip():
    """Crisp, pleasant, non-fatiguing anime dialogue bubble pop/pip (0.092s)."""
    dur = 0.092
    n = int(dur * SR)
    t = np.linspace(0.0, dur, n, endpoint=False)

    # Rounded marimba-jelly vowel chirp (690 Hz -> 940 Hz)
    f0 = 690.0 + 250.0 * (1.0 - np.exp(-t / 0.028))
    ph = phase_from_f0(f0)
    env = (1.0 - np.exp(-t / 0.0045)) * np.exp(-t / 0.032)
    pip = (1.0 * np.sin(ph) + 0.32 * np.sin(2.0 * ph + 0.3) + 0.08 * np.sin(3.0 * ph)) * env

    save_wav("tsundere_speech_pip.wav", pip, peak_target=0.78)


def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    build_hmph()
    build_baka_pop()
    build_blush_steam()
    build_dere_purr()
    build_speech_pip()


if __name__ == "__main__":
    main()
