import ctypes
from ctypes import wintypes
import json
import math
import os
import subprocess
import sys
import tempfile
import time
import wave
import numpy as np
from PIL import Image, ImageDraw

ctypes.windll.user32.SetProcessDPIAware()

FFMPEG = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffmpeg.EXE"
FFPROBE = r"C:\Users\litvi\VideoTools\ffmpeg\bin\ffprobe.exe"
ASSETS_DIR = r"D:\SR2ModDev\TsundereSlime\src\Assets"
USER_DIR = r"D:\SteamLibrary\steamapps\common\Slime Rancher 2\UserData\TsundereSlime"
TIMELINE_JSON = os.path.join(USER_DIR, "showcase_timeline.json")
OUT_DIR = r"D:\SR2ModDev\TsundereSlime\showcase"
OUT_MP4 = os.path.join(OUT_DIR, "tsundere_all_animations_showcase.mp4")
DEFAULT_SHEET = r"C:\Users\litvi\.gemini\antigravity\brain\730e4f2d-8a4f-4b09-8ecb-0490ea60f886\showcase_contact_sheet.png"

SAMPLE_RATE = 44100
FPS = 30


class BITMAPINFOHEADER(ctypes.Structure):
    _fields_ = [
        ("biSize", wintypes.DWORD),
        ("biWidth", wintypes.LONG),
        ("biHeight", wintypes.LONG),
        ("biPlanes", wintypes.WORD),
        ("biBitCount", wintypes.WORD),
        ("biCompression", wintypes.DWORD),
        ("biSizeImage", wintypes.DWORD),
        ("biXPelsPerMeter", wintypes.LONG),
        ("biYPelsPerMeter", wintypes.LONG),
        ("biClrUsed", wintypes.DWORD),
        ("biClrImportant", wintypes.DWORD),
    ]


class DwmWindowCapturer:
    """Captures pure 1920x1080 client frames of SlimeRancher2 via DWM PrintWindow(PW_RENDERFULLCONTENT=2)
    so overlapping desktop windows never leak into screenshots or MP4 recordings."""

    def __init__(self, hwnd):
        self.hwnd = hwnd
        if ctypes.windll.user32.IsIconic(hwnd):
            ctypes.windll.user32.ShowWindow(hwnd, 9)  # SW_RESTORE
            time.sleep(0.4)

        rc = wintypes.RECT()
        ctypes.windll.user32.GetWindowRect(hwnd, ctypes.byref(rc))
        self.win_w = rc.right - rc.left
        self.win_h = rc.bottom - rc.top

        crc = wintypes.RECT()
        ctypes.windll.user32.GetClientRect(hwnd, ctypes.byref(crc))
        pt = wintypes.POINT(0, 0)
        ctypes.windll.user32.ClientToScreen(hwnd, ctypes.byref(pt))
        self.cx = max(0, pt.x - rc.left)
        self.cy = max(0, pt.y - rc.top)
        self.cw = (crc.right // 2) * 2
        self.ch = (crc.bottom // 2) * 2

        self.hwnd_dc = ctypes.windll.user32.GetWindowDC(hwnd)
        self.mfc_dc = ctypes.windll.gdi32.CreateCompatibleDC(self.hwnd_dc)
        self.bmp = ctypes.windll.gdi32.CreateCompatibleBitmap(self.hwnd_dc, self.win_w, self.win_h)
        ctypes.windll.gdi32.SelectObject(self.mfc_dc, self.bmp)

        self.bmi = BITMAPINFOHEADER()
        self.bmi.biSize = ctypes.sizeof(BITMAPINFOHEADER)
        self.bmi.biWidth = self.win_w
        self.bmi.biHeight = -self.win_h
        self.bmi.biPlanes = 1
        self.bmi.biBitCount = 32
        self.bmi.biCompression = 0
        self.buf = ctypes.create_string_buffer(self.win_w * self.win_h * 4)

    def grab_client_bgra(self):
        ctypes.windll.user32.PrintWindow(self.hwnd, self.mfc_dc, 2)
        ctypes.windll.gdi32.GetDIBits(
            self.mfc_dc, self.bmp, 0, self.win_h, self.buf, ctypes.byref(self.bmi), 0
        )
        arr = np.frombuffer(self.buf, dtype=np.uint8).reshape(self.win_h, self.win_w, 4)
        return np.ascontiguousarray(arr[self.cy : self.cy + self.ch, self.cx : self.cx + self.cw, :])

    def close(self):
        if self.bmp:
            ctypes.windll.gdi32.DeleteObject(self.bmp)
            self.bmp = None
        if self.mfc_dc:
            ctypes.windll.gdi32.DeleteDC(self.mfc_dc)
            self.mfc_dc = None
        if self.hwnd_dc:
            ctypes.windll.user32.ReleaseDC(self.hwnd, self.hwnd_dc)
            self.hwnd_dc = None


def find_sr2_hwnd():
    hwnds = []
    WNDENUMPROC = ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)

    def cb(h, _):
        if ctypes.windll.user32.IsWindowVisible(h):
            buf = ctypes.create_unicode_buffer(256)
            ctypes.windll.user32.GetWindowTextW(h, buf, 256)
            if buf.value == "SlimeRancher2":
                hwnds.append(h)
        return True

    ctypes.windll.user32.EnumWindows(WNDENUMPROC(cb), 0)
    return hwnds[0] if hwnds else 0


def try_focus_window(hwnd):
    try:
        fg = ctypes.windll.user32.GetForegroundWindow()
        cur_tid = ctypes.windll.kernel32.GetCurrentThreadId()
        fg_tid = ctypes.windll.user32.GetWindowThreadProcessId(fg, None) if fg else 0
        if fg_tid and fg_tid != cur_tid:
            ctypes.windll.user32.AttachThreadInput(cur_tid, fg_tid, True)
        ctypes.windll.user32.BringWindowToTop(hwnd)
        ctypes.windll.user32.SetForegroundWindow(hwnd)
        if fg_tid and fg_tid != cur_tid:
            ctypes.windll.user32.AttachThreadInput(cur_tid, fg_tid, False)
    except Exception:
        pass


def send_cmd(lines_str):
    os.makedirs(USER_DIR, exist_ok=True)
    out_p = os.path.join(USER_DIR, "out.txt")
    if os.path.exists(out_p):
        try:
            os.remove(out_p)
        except OSError:
            pass
    tmp_p = os.path.join(USER_DIR, "cmd.rec.tmp")
    cmd_p = os.path.join(USER_DIR, "cmd.txt")
    with open(tmp_p, "w", encoding="utf8", newline="\n") as f:
        f.write(lines_str.strip() + "\n")
    os.replace(tmp_p, cmd_p)


def is_banner_visible_bgra(bgra):
    """Detect ShowcaseCinemaBanner at top-center (y=18..28, center width 80px)."""
    h, w, _ = bgra.shape
    x0 = max(0, w // 2 - 40)
    strip = bgra[18:28, x0 : x0 + 80, :]  # BGRA
    b_ch = strip[:, :, 0].astype(np.float32)
    g_ch = strip[:, :, 1].astype(np.float32)
    r_ch = strip[:, :, 2].astype(np.float32)
    pink_px = int(np.sum((r_ch > 185) & (b_ch > 110) & ((r_ch - g_ch) > 55)))
    dark_berry_px = int(np.sum((r_ch < 65) & (g_ch < 35) & (b_ch < 55)))
    return pink_px >= 40 and dark_berry_px >= 100


def load_wav_mono_44k(sound_id):
    name = sound_id if sound_id.lower().endswith(".wav") else sound_id + ".wav"
    p = os.path.join(ASSETS_DIR, name)
    if not os.path.exists(p):
        print(f"[warn] WAV missing: {p}", flush=True)
        return None
    with wave.open(p, "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        n = wf.getnframes()
        raw = wf.readframes(n)
    if sw != 2:
        raise RuntimeError(f"Unsupported sample width {sw} in {p}")
    pcm = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    if ch > 1:
        pcm = pcm.reshape(-1, ch).mean(axis=1)
    if sr != SAMPLE_RATE:
        dur = len(pcm) / float(sr)
        new_len = max(1, int(round(dur * SAMPLE_RATE)))
        xs_old = np.linspace(0.0, 1.0, len(pcm), endpoint=False)
        xs_new = np.linspace(0.0, 1.0, new_len, endpoint=False)
        pcm = np.interp(xs_new, xs_old, pcm)
    return pcm


def synthesize_stereo_mix(timeline, total_video_sec, lead_in_sec, out_wav_path):
    events = timeline.get("events") or timeline.get("audioEvents") or []
    total_samples = max(SAMPLE_RATE, int(round(total_video_sec * SAMPLE_RATE)))
    mix = np.zeros((total_samples, 2), dtype=np.float64)

    placed = 0
    for idx, ev in enumerate(events):
        sid = ev.get("soundId", "")
        if not sid:
            continue
        clip = load_wav_mono_44k(sid)
        if clip is None or len(clip) == 0:
            continue

        offset_sec = float(ev.get("timeOffsetSec", 0.0)) + lead_in_sec
        vol = float(ev.get("volume", 0.85))
        max_dur = float(ev.get("maxDurationSec", 30.0))

        max_samples = max(1, int(round(max_dur * SAMPLE_RATE)))
        truncated = len(clip) > max_samples
        seg = clip[:max_samples].copy()

        fi = min(int(0.008 * SAMPLE_RATE), len(seg) // 3)
        if fi > 1:
            ramp_in = 0.5 - 0.5 * np.cos(np.linspace(0.0, math.pi, fi))
            seg[:fi] *= ramp_in

        fo_sec = 0.045 if truncated else 0.014
        fo = min(int(fo_sec * SAMPLE_RATE), len(seg) // 2)
        if fo > 1:
            ramp_out = 0.5 + 0.5 * np.cos(np.linspace(0.0, math.pi, fo))
            seg[-fo:] *= ramp_out

        seg *= vol

        start_i = max(0, int(round(offset_sec * SAMPLE_RATE)))
        if start_i >= total_samples:
            continue
        end_i = min(total_samples, start_i + len(seg))
        n_copy = end_i - start_i
        if n_copy <= 0:
            continue

        pan = 0.03 * math.sin(idx * 1.7)
        gain_l = 1.0 - max(0.0, pan)
        gain_r = 1.0 + min(0.0, pan)
        mix[start_i:end_i, 0] += seg[:n_copy] * gain_l
        mix[start_i:end_i, 1] += seg[:n_copy] * gain_r
        placed += 1

    raw_peak = float(np.max(np.abs(mix))) if len(mix) else 0.0
    rms = float(np.sqrt(np.mean(mix * mix))) if len(mix) else 0.0
    if rms > 1e-5:
        target_rms = 0.135
        gain = min(1.35, max(0.70, target_rms / rms))
        mix *= gain

    threshold = 0.72
    ceiling = 0.88
    abs_m = np.abs(mix)
    over = abs_m > threshold
    if np.any(over):
        span = ceiling - threshold
        mix[over] = np.sign(mix[over]) * (threshold + span * np.tanh((abs_m[over] - threshold) / span))

    final_peak = float(np.max(np.abs(mix))) if len(mix) else 0.0
    final_rms = float(np.sqrt(np.mean(mix * mix))) if len(mix) else 0.0
    pcm16 = np.clip(np.round(mix * 32767.0), -32767, 32767).astype(np.int16)
    clipped = int(np.sum(np.abs(pcm16) >= 32767))

    with wave.open(out_wav_path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm16.tobytes())

    print(
        f"[audio] Mixed {placed}/{len(events)} events -> {out_wav_path} "
        f"(dur={total_samples / SAMPLE_RATE:.2f}s, raw_peak={raw_peak:.3f}, "
        f"final_peak={final_peak:.3f}, rms={final_rms:.3f}, clipped={clipped})",
        flush=True,
    )


def probe_duration(path):
    r = subprocess.run(
        [
            FFPROBE,
            "-v",
            "error",
            "-show_entries",
            "format=duration",
            "-of",
            "default=noprint_wrappers=1:nokey=1",
            path,
        ],
        capture_output=True,
        text=True,
    )
    return float(r.stdout.strip())


def build_contact_sheet(mp4_path, timeline, lead_in_sec, sheet_out_path):
    chapters = timeline.get("chapters") or []
    vid_dur = probe_duration(mp4_path)
    cols = 7
    rows = 4
    thumb_w = 384
    thumb_h = 216
    sheet = Image.new("RGB", (cols * thumb_w, rows * thumb_h), (18, 10, 18))
    draw = ImageDraw.Draw(sheet)

    with tempfile.TemporaryDirectory() as td:
        for i in range(min(28, len(chapters))):
            ch = chapters[i]
            t_mid = lead_in_sec + float(ch.get("startOffsetSec", i * 3.1)) + 0.52 * float(ch.get("durationSec", 3.1))
            t_mid = max(0.05, min(vid_dur - 0.10, t_mid))
            frame_png = os.path.join(td, f"ch_{i + 1:02d}.png")
            subprocess.run(
                [
                    FFMPEG,
                    "-hide_banner",
                    "-loglevel",
                    "error",
                    "-ss",
                    f"{t_mid:.3f}",
                    "-i",
                    mp4_path,
                    "-frames:v",
                    "1",
                    "-vf",
                    f"scale={thumb_w}:{thumb_h}",
                    "-y",
                    frame_png,
                ],
                check=True,
            )
            im = Image.open(frame_png).convert("RGB")
            c = i % cols
            r_idx = i // cols
            x0 = c * thumb_w
            y0 = r_idx * thumb_h
            sheet.paste(im, (x0, y0))
            draw.rectangle([x0, y0 + thumb_h - 22, x0 + 84, y0 + thumb_h], fill=(24, 8, 20))
            draw.text((x0 + 6, y0 + thumb_h - 18), f"#{i + 1:02d}/28", fill=(255, 170, 210))

    os.makedirs(os.path.dirname(sheet_out_path), exist_ok=True)
    sheet.save(sheet_out_path)
    print(f"[sheet] Saved 7x4 (28-chapter) contact sheet -> {sheet_out_path} ({sheet.size})", flush=True)


def main():
    sheet_path = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_SHEET
    os.makedirs(OUT_DIR, exist_ok=True)

    hwnd = find_sr2_hwnd()
    if not hwnd:
        raise RuntimeError("SlimeRancher2 window is not open")

    try_focus_window(hwnd)
    send_cmd("clear\ntime 12\nvoice jp\ninv add 1")
    time.sleep(0.85)

    cap = DwmWindowCapturer(hwnd)
    try:
        first_bgra = cap.grab_client_bgra()
        mean_luma = float(first_bgra[:, :, :3].mean())
        std_luma = float(first_bgra[:, :, :3].std())
        print(
            f"[preflight] DWM PrintWindow {cap.cw}x{cap.ch}: mean={mean_luma:.1f}, std={std_luma:.1f}",
            flush=True,
        )
        if mean_luma < 4.0 or std_luma < 3.0:
            raise RuntimeError(f"Captured SR2 client frame is black/blank (mean={mean_luma:.1f}, std={std_luma:.1f})")

        if os.path.exists(TIMELINE_JSON):
            try:
                os.remove(TIMELINE_JSON)
            except OSError:
                pass

        raw_mp4 = os.path.join(tempfile.gettempdir(), "tsundere_showcase_raw_video.mp4")
        mix_wav = os.path.join(tempfile.gettempdir(), "tsundere_showcase_mix.wav")
        for p in (raw_mp4, mix_wav):
            if os.path.exists(p):
                try:
                    os.remove(p)
                except OSError:
                    pass

        ff_cmd = [
            FFMPEG,
            "-hide_banner",
            "-loglevel",
            "warning",
            "-f",
            "rawvideo",
            "-pix_fmt",
            "bgra",
            "-video_size",
            f"{cap.cw}x{cap.ch}",
            "-framerate",
            str(FPS),
            "-i",
            "-",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-crf",
            "15",
            "-pix_fmt",
            "yuv420p",
            "-y",
            raw_mp4,
        ]

        print(f"[record] Starting DWM PrintWindow -> FFmpeg {cap.cw}x{cap.ch} @ {FPS}fps...", flush=True)
        proc = subprocess.Popen(ff_cmd, stdin=subprocess.PIPE, stderr=subprocess.PIPE)

        frame_dt = 1.0 / float(FPS)
        t_start = time.perf_counter()
        frame_idx = 0
        banner_first_frame = None
        cmd_sent = False
        done_at_frame = None
        timeline = None
        last_ch = -1
        next_json_poll = 0.0

        while True:
            now = time.perf_counter()
            elapsed = now - t_start
            if elapsed > 140.0:
                proc.stdin.close()
                proc.wait(timeout=10)
                raise RuntimeError("Timed out waiting for showcase completion (>140s)")

            if not cmd_sent and frame_idx >= 8:
                print("[record] Triggering `showcase start` via cmd.txt...", flush=True)
                send_cmd("showcase start")
                cmd_sent = True

            bgra = cap.grab_client_bgra()
            if banner_first_frame is None and cmd_sent and is_banner_visible_bgra(bgra):
                banner_first_frame = frame_idx
                print(
                    f"[sync] ShowcaseCinemaBanner detected on frame {frame_idx} (t={frame_idx / float(FPS):.3f}s)",
                    flush=True,
                )

            proc.stdin.write(bgra.tobytes())
            frame_idx += 1

            if cmd_sent and now >= next_json_poll:
                next_json_poll = now + 0.30
                if os.path.exists(TIMELINE_JSON):
                    try:
                        data = json.loads(open(TIMELINE_JSON, encoding="utf8").read())
                        chs = data.get("chapters") or []
                        if len(chs) != last_ch:
                            last_ch = len(chs)
                            cur_title = chs[-1].get("title", "") if chs else ""
                            print(f"[record] Chapter {last_ch:02d}/28: {cur_title}", flush=True)
                        if data.get("state") == "done" and done_at_frame is None:
                            timeline = data
                            done_at_frame = frame_idx
                            print(
                                f"[record] Showcase completed at frame {frame_idx}! durationSec={data.get('durationSec')}",
                                flush=True,
                            )
                    except Exception:
                        pass

            if done_at_frame is not None and (frame_idx - done_at_frame) >= int(0.45 * FPS):
                break

            target_next = t_start + frame_idx * frame_dt
            sleep_s = target_next - time.perf_counter()
            if sleep_s > 0.001:
                time.sleep(sleep_s)

        proc.stdin.close()
        proc.wait(timeout=15)
    finally:
        cap.close()

    raw_dur = probe_duration(raw_mp4)
    showcase_dur = float(timeline.get("durationSec", 88.2))
    t_banner = (banner_first_frame / float(FPS)) if banner_first_frame is not None else (10.0 / float(FPS))
    print(f"[record] Raw video: {raw_dur:.2f}s, t_banner={t_banner:.3f}s, showcase_dur={showcase_dur:.2f}s", flush=True)

    lead_in_sec = min(0.15, t_banner)
    trim_start = max(0.0, t_banner - lead_in_sec)
    final_dur = min(raw_dur - trim_start, lead_in_sec + showcase_dur + 0.35)

    synthesize_stereo_mix(timeline, final_dur, lead_in_sec, mix_wav)

    print(f"[mux] Encoding final 1080p MP4 ({final_dur:.2f}s) -> {OUT_MP4}...", flush=True)
    mux_cmd = [
        FFMPEG,
        "-hide_banner",
        "-loglevel",
        "warning",
        "-ss",
        f"{trim_start:.3f}",
        "-t",
        f"{final_dur:.3f}",
        "-i",
        raw_mp4,
        "-i",
        mix_wav,
        "-map",
        "0:v:0",
        "-map",
        "1:a:0",
        "-c:v",
        "libx264",
        "-preset",
        "medium",
        "-crf",
        "20",
        "-pix_fmt",
        "yuv420p",
        "-movflags",
        "+faststart",
        "-c:a",
        "aac",
        "-b:a",
        "192k",
        "-shortest",
        "-y",
        OUT_MP4,
    ]
    subprocess.run(mux_cmd, check=True)

    pr = subprocess.run(
        [
            FFPROBE,
            "-v",
            "error",
            "-show_entries",
            "stream=codec_name,codec_type,width,height,r_frame_rate,sample_rate,channels:format=duration,size",
            "-of",
            "json",
            OUT_MP4,
        ],
        capture_output=True,
        text=True,
        check=True,
    )
    print("[ffprobe]", pr.stdout.strip(), flush=True)

    vd = subprocess.run(
        [FFMPEG, "-hide_banner", "-i", OUT_MP4, "-af", "volumedetect", "-f", "null", "NUL"],
        capture_output=True,
        text=True,
    )
    for line in (vd.stderr or "").splitlines():
        if "volumedetect" in line:
            print("[volumedetect]", line.strip(), flush=True)

    build_contact_sheet(OUT_MP4, timeline, lead_in_sec, sheet_path)
    print("[done] Showcase MP4 & 28-chapter contact sheet ready!", flush=True)


if __name__ == "__main__":
    main()
