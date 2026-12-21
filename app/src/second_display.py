"""1-click wired (USB) + wireless (Wi-Fi/Hotspot) extended Second Screen server for Android."""

from __future__ import annotations

import argparse
import ctypes
from ctypes import wintypes
from fractions import Fraction
import ipaddress
from pathlib import Path
import re
import socket
import struct
import subprocess
import sys
import threading
import time

import av

import mirror_phone
import vdd_control

BASE_DIR = Path(__file__).resolve().parent


def _resolve_apk_path() -> Path:
    for candidate in (
        BASE_DIR / "SecondScreen_Android.apk",
        BASE_DIR / "second_display" / "SecondScreen_Android.apk",
        BASE_DIR / "second_display" / "SecondDisplay.apk",
    ):
        if candidate.is_file():
            return candidate
    return BASE_DIR / "SecondScreen_Android.apk"


ANDROID_PKG = "com.gitesh.secondscreen"
ANDROID_ACTIVITY = f"{ANDROID_PKG}/.MainActivity"
LAST_SIZE_FILE = BASE_DIR / "last_phone_size.txt"

STREAM_PORT = 28400
CTRL_PORT = 28401

DEFAULT_WIDTH = 2400
DEFAULT_HEIGHT = 1080
DEFAULT_FPS = 60
WIRED_BITRATE = 16_000_000
WIFI_BITRATE = 10_000_000

PKT_CONFIG = 0x01
PKT_CSD = 0x02
PKT_KEYFRAME = 0x03
PKT_PFRAME = 0x04
PKT_PING = 0x05

PKT_TOUCH = 0x10
PKT_DISCONNECT = 0x11

TOUCH_DOWN = 0
TOUCH_MOVE = 1
TOUCH_UP = 2
TOUCH_RIGHT_CLICK = 3
TOUCH_SCROLL = 4

SM_XVIRTUALSCREEN = 76
SM_YVIRTUALSCREEN = 77
SM_CXVIRTUALSCREEN = 78
SM_CYVIRTUALSCREEN = 79

INPUT_MOUSE = 0
MOUSEEVENTF_MOVE = 0x0001
MOUSEEVENTF_LEFTDOWN = 0x0002
MOUSEEVENTF_LEFTUP = 0x0004
MOUSEEVENTF_RIGHTDOWN = 0x0008
MOUSEEVENTF_RIGHTUP = 0x0010
MOUSEEVENTF_WHEEL = 0x0800
MOUSEEVENTF_ABSOLUTE = 0x8000
MOUSEEVENTF_VIRTUALDESK = 0x4000


class MOUSEINPUT(ctypes.Structure):
    _fields_ = [
        ("dx", wintypes.LONG),
        ("dy", wintypes.LONG),
        ("mouseData", wintypes.DWORD),
        ("dwFlags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ctypes.c_size_t),
    ]


class _INPUT_UNION(ctypes.Union):
    _fields_ = [("mi", MOUSEINPUT)]


class INPUT(ctypes.Structure):
    _fields_ = [("type", wintypes.DWORD), ("u", _INPUT_UNION)]


_user32 = ctypes.WinDLL("user32", use_last_error=True)
_user32.GetSystemMetrics.argtypes = [ctypes.c_int]
_user32.GetSystemMetrics.restype = ctypes.c_int
_user32.SendInput.argtypes = [wintypes.UINT, ctypes.POINTER(INPUT), ctypes.c_int]
_user32.SendInput.restype = wintypes.UINT


def inject_touch_event(
    bounds: tuple[int, int, int, int],
    kind: int,
    nx: int,
    ny: int,
    extra: int,
) -> None:
    """Map normalized 0..65535 phone coordinates onto Display 2 virtual desktop bounds."""
    dx, dy, dw, dh = bounds
    px = dx + (nx / 65535.0) * max(1, dw - 1)
    py = dy + (ny / 65535.0) * max(1, dh - 1)

    vx0 = _user32.GetSystemMetrics(SM_XVIRTUALSCREEN)
    vy0 = _user32.GetSystemMetrics(SM_YVIRTUALSCREEN)
    vw = max(2, _user32.GetSystemMetrics(SM_CXVIRTUALSCREEN))
    vh = max(2, _user32.GetSystemMetrics(SM_CYVIRTUALSCREEN))

    abs_x = max(0, min(65535, int(((px - vx0) * 65535.0) / (vw - 1) + 0.5)))
    abs_y = max(0, min(65535, int(((py - vy0) * 65535.0) / (vh - 1) + 0.5)))

    base = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK
    events: list[tuple[int, int]] = []
    if kind == TOUCH_DOWN:
        events.append((base | MOUSEEVENTF_LEFTDOWN, 0))
    elif kind == TOUCH_MOVE:
        events.append((base, 0))
    elif kind == TOUCH_UP:
        events.append((base | MOUSEEVENTF_LEFTUP, 0))
    elif kind == TOUCH_RIGHT_CLICK:
        events.append((base | MOUSEEVENTF_RIGHTDOWN, 0))
        events.append((base | MOUSEEVENTF_RIGHTUP, 0))
    elif kind == TOUCH_SCROLL:
        events.append((base | MOUSEEVENTF_WHEEL, extra & 0xFFFFFFFF))
    else:
        return

    arr = (INPUT * len(events))()
    for i, (flags, data) in enumerate(events):
        arr[i].type = INPUT_MOUSE
        arr[i].u.mi = MOUSEINPUT(abs_x, abs_y, data, flags, 0, 0)
    _user32.SendInput(len(events), arr, ctypes.sizeof(INPUT))


def send_packet(sock: socket.socket, pkt_type: int, payload: bytes = b"") -> None:
    """Write a length-prefixed protocol packet."""
    sock.sendall(struct.pack(">BI", pkt_type, len(payload)) + payload)


def recv_exact(sock: socket.socket, n: int) -> bytes:
    """Read exactly n bytes from a TCP socket or raise EOFError."""
    buf = bytearray()
    while len(buf) < n:
        chunk = sock.recv(n - len(buf))
        if not chunk:
            raise EOFError("Socket closed by peer")
        buf.extend(chunk)
    return bytes(buf)


def extract_sps_pps_annexb(data: bytes) -> bytes:
    """Extract leading SPS (7) and PPS (8) Annex-B NAL units for MediaCodec csd-0."""
    starts: list[tuple[int, int]] = []
    i = 0
    limit = len(data)
    while i < limit - 3:
        if data[i : i + 4] == b"\x00\x00\x00\x01":
            starts.append((i, 4))
            i += 4
        elif data[i : i + 3] == b"\x00\x00\x01":
            starts.append((i, 3))
            i += 3
        else:
            i += 1

    sps_pps = bytearray()
    for idx, (pos, sc_len) in enumerate(starts):
        end = starts[idx + 1][0] if idx + 1 < len(starts) else limit
        if pos + sc_len < end:
            nal_type = data[pos + sc_len] & 0x1F
            if nal_type in (7, 8):
                sps_pps.extend(b"\x00\x00\x00\x01")
                sps_pps.extend(data[pos + sc_len : end])
    return bytes(sps_pps)


def find_ddagrab_output_idx(target_w: int, target_h: int) -> int:
    """Find which DXGI Desktop Duplication output_idx matches the Parsec virtual display."""
    for idx in (1, 2, 3, 0):
        try:
            c = av.open(f"ddagrab=output_idx={idx}:framerate=60", format="lavfi")
            try:
                stream = c.streams.video[0]
                if stream.width == target_w and stream.height == target_h:
                    return idx
            finally:
                c.close()
        except av.AVError:
            continue
    return 1


def create_h264_encoder(width: int, height: int, fps: int, bitrate: int) -> av.CodecContext:
    """Create the lowest-latency available H.264 encoder (NVENC -> QSV -> MF -> x264)."""
    candidates = [
        (
            "h264_nvenc",
            "nv12",
            {"preset": "p1", "tune": "ull", "zerolatency": "1", "rc": "cbr", "delay": "0"},
        ),
        ("h264_qsv", "nv12", {"preset": "veryfast", "look_ahead": "0"}),
        ("h264_mf", "nv12", {"rate_control": "cbr", "scenario": "low_latency"}),
        ("libx264", "yuv420p", {"preset": "ultrafast", "tune": "zerolatency"}),
    ]
    last_err: Exception | None = None
    for name, pix_fmt, opts in candidates:
        if name not in av.codecs_available:
            continue
        try:
            enc = av.CodecContext.create(name, "w")
            enc.width = width
            enc.height = height
            enc.pix_fmt = pix_fmt
            enc.time_base = Fraction(1, fps)
            enc.framerate = Fraction(fps, 1)
            enc.bit_rate = bitrate
            enc.gop_size = fps
            enc.max_b_frames = 0
            enc.options = opts
            enc.open()
            return enc
        except Exception as exc:
            last_err = exc
    raise RuntimeError(f"No working H.264 encoder found: {last_err}")


def _pick_usb_serial(usb_devices: list[str]) -> str:
    return mirror_phone.TARGET_SERIAL if mirror_phone.TARGET_SERIAL in usb_devices else usb_devices[0]


def cache_phone_network_info(target: str) -> None:
    """Persist phone's Wi-Fi/Hotspot IP for faster wireless reconnects."""
    for ip in resolve_phone_stream_ip(target):
        try:
            addr = ipaddress.IPv4Address(ip)
            if addr.is_private and not addr.is_link_local:
                mirror_phone.save_last_ip(ip)
                break
        except ValueError:
            pass


def find_direct_stream_ip() -> str | None:
    """Fallback: locate an already-open Second Screen app listening on :28400 without ADB."""
    tried: set[str] = set()
    if mirror_phone.LAST_IP_FILE.is_file():
        cached_ip = mirror_phone.LAST_IP_FILE.read_text(encoding="utf-8").strip()
        if cached_ip:
            tried.add(cached_ip)
            if mirror_phone.is_tcp_open(cached_ip, STREAM_PORT, timeout=0.25):
                return cached_ip

    gateways, subnets, own_ips = mirror_phone.parse_windows_networks()
    gw_candidates = [ip for ip in gateways if ip not in tried and ip not in own_ips]
    tried.update(gw_candidates)
    for ip in mirror_phone.scan_open_port(gw_candidates, STREAM_PORT):
        mirror_phone.save_last_ip(ip)
        return ip

    arp_candidates = [ip for ip in mirror_phone.get_arp_ips() if ip not in tried and ip not in own_ips]
    tried.update(arp_candidates)
    for ip in mirror_phone.scan_open_port(arp_candidates, STREAM_PORT):
        mirror_phone.save_last_ip(ip)
        return ip

    subnet_ips = mirror_phone.get_subnet_host_ips(subnets, tried | own_ips)
    for ip in mirror_phone.scan_open_port(subnet_ips, STREAM_PORT):
        mirror_phone.save_last_ip(ip)
        return ip

    return None


def find_phone_target(mode: str) -> tuple[str | None, bool, str | None]:
    """Locate an Android phone over USB, wireless ADB, or direct :28400 fallback."""
    mirror_phone.run_adb(["start-server"], timeout=6.0)
    devices = mirror_phone.get_adb_devices()

    usb_devices = [s for s, st in devices if st == "device" and ":" not in s]
    wifi_devices = [s for s, st in devices if st == "device" and ":" in s]

    if mode == "wired":
        if usb_devices:
            chosen = _pick_usb_serial(usb_devices)
            mirror_phone.arm_wireless_adb(chosen)
            cache_phone_network_info(chosen)
            return chosen, True, None
        raise RuntimeError("No USB-connected phone found with USB Debugging enabled.")

    if mode == "auto" and usb_devices:
        chosen = _pick_usb_serial(usb_devices)
        mirror_phone.arm_wireless_adb(chosen)
        cache_phone_network_info(chosen)
        return chosen, True, None

    # Wireless discovery (mode == 'wifi', or mode == 'auto' without USB cable)
    target = mirror_phone.find_target(prefer_wifi=True)
    if target:
        is_wired = ":" not in target
        if not is_wired:
            return target, False, None
        if mode != "wifi":
            return target, True, None

    # Generic fallback for any manually connected Android device over wireless ADB
    if wifi_devices:
        mirror_phone.remember_phone_serial(wifi_devices[0])
        mirror_phone.save_last_ip(wifi_devices[0])
        return wifi_devices[0], False, None

    # If --wifi was requested while USB is plugged (e.g. after a non-rooted reboot), auto-arm 5555 once
    if mode == "wifi" and usb_devices:
        chosen = _pick_usb_serial(usb_devices)
        mirror_phone.arm_wireless_adb(chosen)
        cache_phone_network_info(chosen)
        retry_target = mirror_phone.find_target(prefer_wifi=True)
        if retry_target and ":" in retry_target:
            return retry_target, False, None

    # Final ADB-less fallback: scan for an already-open Second Screen app on :28400
    direct_ip = find_direct_stream_ip()
    if direct_ip:
        return None, False, direct_ip

    if mode == "wifi" and usb_devices:
        raise RuntimeError(
            "Armed wireless ADB (:5555), but phone was not reachable over Wi-Fi/Hotspot.\n"
            "Ensure both laptop and phone are on the same Wi-Fi/Hotspot (or use Wired USB)."
        )

    raise RuntimeError(
        "Could not find Android phone over USB, Wi-Fi, or Hotspot.\n"
        "Plug USB once (with USB Debugging ON), or open Second Screen on your phone on the same Wi-Fi/Hotspot."
    )


def detect_phone_landscape_size(target: str | None) -> tuple[int, int]:
    """Query connected phone screen size (or fall back to cached size) in landscape."""
    if target:
        try:
            res = mirror_phone.run_adb(["-s", target, "shell", "wm", "size"], timeout=3.0)
            m = re.search(r"Physical size:\s*(\d+)x(\d+)", res.stdout)
            if m:
                a, b = int(m.group(1)), int(m.group(2))
                w, h = max(a, b), min(a, b)
                try:
                    LAST_SIZE_FILE.write_text(f"{w}x{h}", encoding="utf-8")
                except OSError:
                    pass
                return w, h
        except Exception:
            pass
    if LAST_SIZE_FILE.is_file():
        try:
            m = re.match(r"^(\d+)x(\d+)$", LAST_SIZE_FILE.read_text(encoding="utf-8").strip())
            if m:
                return int(m.group(1)), int(m.group(2))
        except OSError:
            pass
    return DEFAULT_WIDTH, DEFAULT_HEIGHT


def ensure_phone_app_running(target: str) -> None:
    """Ensure SecondScreen APK is installed, screen is awake, and MainActivity is open."""
    res = mirror_phone.run_adb(["-s", target, "shell", "pm", "path", ANDROID_PKG], timeout=5.0)
    if res.returncode != 0 or not res.stdout.strip():
        apk_path = _resolve_apk_path()
        if not apk_path.is_file():
            raise FileNotFoundError(f"Missing APK: {apk_path}")
        inst = mirror_phone.run_adb(["-s", target, "install", "-r", str(apk_path)], timeout=30.0)
        if inst.returncode != 0:
            raise RuntimeError(f"APK install failed: {inst.stdout} {inst.stderr}")

    pw = mirror_phone.run_adb(["-s", target, "shell", "dumpsys", "power"], timeout=4.0)
    if "mWakefulness=Asleep" in pw.stdout or "mWakefulness=Dozing" in pw.stdout:
        mirror_phone.run_adb(["-s", target, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], timeout=4.0)
        time.sleep(0.3)

    mirror_phone.run_adb(["-s", target, "shell", "am", "start", "-n", ANDROID_ACTIVITY], timeout=6.0)


def resolve_phone_stream_ip(target: str) -> list[str]:
    """Return candidate Wi-Fi/Hotspot IPs to reach phone TCP :28400."""
    preferred: list[str] = []
    other: list[str] = []
    if ":" in target:
        preferred.append(target.split(":")[0])
    else:
        res = mirror_phone.run_adb(["-s", target, "shell", "ip", "route"], timeout=4.0)
        for line in res.stdout.splitlines():
            m = re.search(r"\bsrc\s+(\d+\.\d+\.\d+\.\d+)", line)
            if not m:
                continue
            ip = m.group(1)
            try:
                addr = ipaddress.IPv4Address(ip)
                if not addr.is_private or addr.is_link_local:
                    continue
            except ValueError:
                continue
            if any(k in line for k in ("wlan", "ap", "swlan", "wifi")):
                if ip not in preferred:
                    preferred.append(ip)
            elif ip not in other:
                other.append(ip)
    return preferred + [ip for ip in other if ip not in preferred]


def connect_to_phone(
    target: str | None,
    prefer_wired: bool,
    direct_ip: str | None = None,
    timeout_s: float = 8.0,
) -> tuple[socket.socket, bool]:
    """Connect outbound to phone Second Screen TCP server (USB forward first when wired)."""
    if direct_ip and not target:
        time.sleep(0.15)
        sock = socket.create_connection((direct_ip, STREAM_PORT), timeout=2.0)
        sock.settimeout(2.0)
        sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        sock.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 512 * 1024)
        return sock, False

    assert target is not None
    if prefer_wired:
        mirror_phone.run_adb(["-s", target, "forward", f"tcp:{STREAM_PORT}", f"tcp:{STREAM_PORT}"], timeout=5.0)
        deadline = time.monotonic() + timeout_s
        while time.monotonic() < deadline:
            try:
                sock = socket.create_connection(("127.0.0.1", STREAM_PORT), timeout=1.0)
                sock.settimeout(2.0)
                sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                sock.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 512 * 1024)
                return sock, True
            except OSError:
                time.sleep(0.2)
        raise RuntimeError("Could not connect to Second Screen app over USB forward.")

    ips = resolve_phone_stream_ip(target)
    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        for ip in ips:
            try:
                sock = socket.create_connection((ip, STREAM_PORT), timeout=1.0)
                sock.settimeout(2.0)
                sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                sock.setsockopt(socket.SOL_SOCKET, socket.SO_SNDBUF, 512 * 1024)
                return sock, False
            except OSError:
                pass
        time.sleep(0.25)

    # Fallback: ADB TCP forwarding over wireless ADB if direct socket was isolated
    mirror_phone.run_adb(["-s", target, "forward", f"tcp:{STREAM_PORT}", f"tcp:{STREAM_PORT}"], timeout=5.0)
    sock = socket.create_connection(("127.0.0.1", STREAM_PORT), timeout=2.5)
    sock.settimeout(2.0)
    sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    return sock, True


def query_daemon() -> str | None:
    """Return PONG status line if daemon is alive on loopback control port, else None."""
    try:
        with socket.create_connection(("127.0.0.1", CTRL_PORT), timeout=0.35) as s:
            s.sendall(b"PING\n")
            resp = s.recv(128).decode("utf-8", errors="ignore").strip()
            if resp.startswith("PONG"):
                return resp
    except OSError:
        pass
    return None


def is_daemon_running() -> bool:
    """Return True if an active Second Screen daemon responds."""
    return query_daemon() is not None


def stop_running_daemon() -> bool:
    """Ask the running Second Screen daemon to shut down cleanly and wait briefly."""
    try:
        with socket.create_connection(("127.0.0.1", CTRL_PORT), timeout=0.5) as s:
            s.sendall(b"STOP\n")
            s.settimeout(4.0)
            s.recv(32)
    except OSError:
        return False

    deadline = time.monotonic() + 5.0
    while time.monotonic() < deadline:
        if not is_daemon_running():
            return True
        time.sleep(0.15)
    return True


def run_worker(args: argparse.Namespace) -> int:
    """Run the virtual display session, H.264 capture/encoder, and touch input loop."""
    ctrl_sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    ctrl_sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        ctrl_sock.bind(("127.0.0.1", CTRL_PORT))
        ctrl_sock.listen(4)
    except OSError as exc:
        print(f"ERROR: Could not bind control port {CTRL_PORT}: {exc}")
        return 1

    stop_event = threading.Event()
    ready_file = Path(args.ready_file) if args.ready_file else None
    state_info = {"pong": "PONG|starting"}

    def write_ready(msg: str) -> None:
        if ready_file:
            try:
                ready_file.write_text(msg, encoding="utf-8")
            except OSError:
                pass

    def ctrl_loop() -> None:
        ctrl_sock.settimeout(0.5)
        while not stop_event.is_set():
            try:
                conn, _ = ctrl_sock.accept()
            except socket.timeout:
                continue
            except OSError:
                break
            with conn:
                try:
                    cmd = conn.recv(64).decode("utf-8", errors="ignore").strip().upper()
                    if cmd == "PING":
                        conn.sendall((state_info["pong"] + "\n").encode("utf-8"))
                    elif cmd == "STOP":
                        conn.sendall(b"BYE\n")
                        stop_event.set()
                        break
                except OSError:
                    pass

    threading.Thread(target=ctrl_loop, daemon=True).start()

    target: str | None = None
    vdd = vdd_control.ParsecVddSession()
    cap_container = None
    enc = None
    phone_sock: socket.socket | None = None
    used_adb_forward = False

    try:
        target, is_wired, direct_ip = find_phone_target(args.mode)
        if target:
            ensure_phone_app_running(target)

        auto_w, auto_h = detect_phone_landscape_size(target)
        req_w = args.width if args.width > 0 else auto_w
        req_h = args.height if args.height > 0 else auto_h

        ver = vdd.open()
        vdd.add_display()
        disp = vdd_control.ensure_extended_parsec_display(req_w, req_h, args.fps)
        bounds = disp.get("bounds")
        if not bounds:
            raise RuntimeError("Virtual display bounds unavailable after Extend.")
        dx, dy, dw, dh = bounds

        bitrate = args.bitrate if args.bitrate > 0 else (WIRED_BITRATE if is_wired else WIFI_BITRATE)
        out_idx = find_ddagrab_output_idx(dw, dh)
        enc = create_h264_encoder(dw, dh, args.fps, bitrate)
        src_fmt = "nv12" if enc.pix_fmt == "nv12" else "yuv420p"
        cap_container = av.open(
            f"ddagrab=output_idx={out_idx}:framerate={args.fps}:dup_frames=1,hwdownload,format=bgra,format={src_fmt}",
            format="lavfi",
        )

        phone_sock, used_adb_forward = connect_to_phone(target, prefer_wired=is_wired, direct_ip=direct_ip)
        link_label = "wired-usb" if is_wired else ("wifi-fwd" if used_adb_forward else "wifi")
        dev_label = target or direct_ip or "wifi-direct"

        # Note: Windows Display bounds configured via ParsecVDD v{ver}
        _ = ver
        send_packet(phone_sock, PKT_CONFIG, struct.pack(">HHH", dw, dh, args.fps))

        def recv_touch_loop() -> None:
            assert phone_sock is not None
            while not stop_event.is_set():
                try:
                    hdr = recv_exact(phone_sock, 5)
                    pkt_type, length = struct.unpack(">BI", hdr)
                    payload = recv_exact(phone_sock, length) if length > 0 else b""
                    if pkt_type == PKT_TOUCH and length >= 7:
                        kind, nx, ny, extra = struct.unpack(">BHHh", payload[:7])
                        inject_touch_event(bounds, kind, nx, ny, extra)
                    elif pkt_type == PKT_DISCONNECT:
                        stop_event.set()
                        break
                except (socket.timeout, TimeoutError):
                    continue
                except (EOFError, OSError):
                    stop_event.set()
                    break

        threading.Thread(target=recv_touch_loop, daemon=True).start()

        state_info["pong"] = f"PONG|{dev_label}|{dw}x{dh}@{args.fps}|{link_label}"
        write_ready(f"OK|{dev_label}|{dw}x{dh}@{args.fps}|{link_label}")

        pts = 0
        sent_csd = False
        for frame in cap_container.decode(video=0):
            if stop_event.is_set():
                break
            frame.pts = pts
            pts += 1
            for pkt in enc.encode(frame):
                data = bytes(pkt)
                if not data:
                    continue
                if pkt.is_keyframe and not sent_csd:
                    csd = extract_sps_pps_annexb(data)
                    if csd:
                        send_packet(phone_sock, PKT_CSD, csd)
                        sent_csd = True
                pkt_kind = PKT_KEYFRAME if pkt.is_keyframe else PKT_PFRAME
                send_packet(phone_sock, pkt_kind, data)

        return 0
    except Exception as exc:
        write_ready(f"ERR|{exc}")
        return 1
    finally:
        stop_event.set()
        if phone_sock:
            try:
                phone_sock.close()
            except OSError:
                pass
        if cap_container:
            try:
                cap_container.close()
            except Exception:
                pass
        if enc:
            try:
                enc.close()
            except Exception:
                pass
        vdd.remove_all()
        if target:
            try:
                if used_adb_forward:
                    mirror_phone.run_adb(["-s", target, "forward", "--remove", f"tcp:{STREAM_PORT}"], timeout=2.0)
                mirror_phone.run_adb(["-s", target, "shell", "am", "force-stop", ANDROID_PKG], timeout=3.0)
            except Exception:
                pass
        try:
            ctrl_sock.close()
        except OSError:
            pass


def spawn_detached_worker(args: argparse.Namespace) -> int:
    """Launch background pythonw.exe worker and wait until stream reports ready or error."""
    ready_file = BASE_DIR / "worker_status.txt"
    if ready_file.exists():
        ready_file.unlink()

    py_exe = Path(sys.executable)
    pyw_exe = py_exe.with_name("pythonw.exe")
    runner = pyw_exe if pyw_exe.is_file() else py_exe

    cmd = [
        str(runner),
        str(Path(__file__).resolve()),
        "--worker",
        "--mode", args.mode,
        "--width", str(args.width),
        "--height", str(args.height),
        "--fps", str(args.fps),
        "--bitrate", str(args.bitrate),
        "--ready-file", str(ready_file),
    ]

    det_flags = (
        getattr(subprocess, "DETACHED_PROCESS", 0)
        | getattr(subprocess, "CREATE_NEW_PROCESS_GROUP", 0)
        | getattr(subprocess, "CREATE_NO_WINDOW", 0)
    )
    proc = subprocess.Popen(
        cmd,
        cwd=str(BASE_DIR),
        env=mirror_phone.build_env(),
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        creationflags=det_flags,
    )

    deadline = time.monotonic() + 25.0
    while time.monotonic() < deadline:
        if ready_file.is_file():
            status = ready_file.read_text(encoding="utf-8").strip()
            if status.startswith("OK|"):
                _, dev, mode, link = status.split("|", 3)
                print(f"Second Screen active on {dev} ({mode}, {link}).")
                return 0
            if status.startswith("ERR|"):
                print(f"ERROR: {status[4:]}")
                return 1
        if proc.poll() is not None:
            print(f"ERROR: Worker exited unexpectedly with code {proc.returncode}")
            return 1
        time.sleep(0.15)

    print("ERROR: Timed out waiting for Second Screen to connect.")
    return 1


def main() -> int:
    parser = argparse.ArgumentParser(description="1-click wired/wireless Second Screen for Android.")
    parser.add_argument("--worker", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--ready-file", default="", help=argparse.SUPPRESS)
    parser.add_argument("--stop", action="store_true", help="Disconnect active Second Screen session.")
    parser.add_argument("--foreground", action="store_true", help="Run streamer in foreground instead of detaching.")
    parser.add_argument("--mode", choices=["auto", "wired", "wifi"], default="auto", help="Connection transport.")
    parser.add_argument("--wifi", action="store_true", help="Shortcut for --mode wifi.")
    parser.add_argument("--wired", action="store_true", help="Shortcut for --mode wired.")
    parser.add_argument("--width", type=int, default=0, help="Override virtual width (0 = auto phone size).")
    parser.add_argument("--height", type=int, default=0, help="Override virtual height (0 = auto phone size).")
    parser.add_argument("--fps", type=int, default=DEFAULT_FPS)
    parser.add_argument("--bitrate", type=int, default=0, help="Override bitrate bps (0 = 16M USB / 10M Wi-Fi).")
    args = parser.parse_args()

    if args.wifi:
        args.mode = "wifi"
    elif args.wired:
        args.mode = "wired"

    if args.worker:
        return run_worker(args)

    if args.stop:
        if stop_running_daemon():
            print("Second Screen disconnected.")
        else:
            print("Second Screen is not running.")
        return 0

    if not args.foreground and is_daemon_running():
        stop_running_daemon()
        print("Second Screen disconnected.")
        return 0

    if args.foreground:
        return run_worker(args)

    return spawn_detached_worker(args)


if __name__ == "__main__":
    sys.exit(main())
