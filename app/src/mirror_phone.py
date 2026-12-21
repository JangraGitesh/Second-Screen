"""Fast zero-window wired (USB) & wireless (Wi-Fi/Hotspot) Phone Link launcher."""

from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import ipaddress
import os
from pathlib import Path
import re
import socket
import subprocess
import sys
import time

BASE_DIR = Path(__file__).resolve().parent
ADB_EXE = BASE_DIR / "adb.exe"
SCRCPY_EXE = BASE_DIR / "scrcpy" / "scrcpy.exe"
LAST_IP_FILE = BASE_DIR / "last_phone_ip.txt"
KNOWN_PHONES_FILE = BASE_DIR / "known_phones.txt"

TARGET_SERIAL = "0012264CD001104"
ANDROID_PKG = "com.gitesh.secondscreen"
ADB_PORT = 5555


def build_env() -> dict[str, str]:
    """Return environment forcing scrcpy and adb to share platform-tools adb.exe."""
    env = os.environ.copy()
    env["ADB"] = str(ADB_EXE)
    return env


def run_adb(args: list[str], timeout: float = 5.0) -> subprocess.CompletedProcess[str]:
    """Execute an adb command cleanly without spawning extra console windows."""
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    return subprocess.run(
        [str(ADB_EXE), *args],
        env=build_env(),
        capture_output=True,
        text=True,
        timeout=timeout,
        creationflags=flags,
    )


def get_adb_devices() -> list[tuple[str, str]]:
    """Return list of (serial, state) pairs from `adb devices`."""
    res = run_adb(["devices"], timeout=6.0)
    devices: list[tuple[str, str]] = []
    for line in res.stdout.splitlines()[1:]:
        parts = line.strip().split()
        if len(parts) >= 2:
            devices.append((parts[0], parts[1]))
    return devices


def load_known_serials() -> set[str]:
    """Return all trusted hardware serials (default target + auto-remembered phones)."""
    serials = {TARGET_SERIAL}
    if KNOWN_PHONES_FILE.is_file():
        try:
            for line in KNOWN_PHONES_FILE.read_text(encoding="utf-8").splitlines():
                val = line.strip()
                if val:
                    serials.add(val)
        except OSError:
            pass
    return serials


def get_phone_serialno(serial: str) -> str | None:
    """Query a device's hardware ro.serialno via ADB."""
    if ":" not in serial and serial:
        return serial
    try:
        res = run_adb(["-s", serial, "shell", "getprop", "ro.serialno"], timeout=3.0)
        val = res.stdout.strip()
        if res.returncode == 0 and val:
            return val
    except (subprocess.TimeoutExpired, OSError):
        pass
    return None


def remember_phone_serial(serial: str) -> str | None:
    """Persist a trusted phone's hardware serial so wireless auto-scan recognizes it."""
    hw_serial = get_phone_serialno(serial)
    if not hw_serial:
        return None
    existing = load_known_serials()
    if hw_serial not in existing:
        try:
            current = (
                KNOWN_PHONES_FILE.read_text(encoding="utf-8").splitlines()
                if KNOWN_PHONES_FILE.is_file()
                else []
            )
            lines = [ln.strip() for ln in current if ln.strip()]
            if hw_serial not in lines:
                lines.append(hw_serial)
                KNOWN_PHONES_FILE.write_text("\n".join(lines) + "\n", encoding="utf-8")
        except OSError:
            pass
    return hw_serial


def is_target_phone(serial: str) -> bool:
    """Confirm an authorized ADB target is a known phone or runs Second Screen."""
    known = load_known_serials()
    if serial in known:
        return True
    hw_serial = get_phone_serialno(serial)
    if hw_serial and hw_serial in known:
        return True
    try:
        res = run_adb(["-s", serial, "shell", "pm", "path", ANDROID_PKG], timeout=3.0)
        if res.returncode == 0 and res.stdout.strip():
            remember_phone_serial(serial)
            return True
    except (subprocess.TimeoutExpired, OSError):
        pass
    return False


def arm_wireless_adb(usb_serial: str, timeout_s: float = 5.0) -> bool:
    """Remember a USB phone and enable ADB TCP/IP :5555 automatically if not active."""
    remember_phone_serial(usb_serial)
    try:
        prop = run_adb(["-s", usb_serial, "shell", "getprop", "service.adb.tcp.port"], timeout=3.0)
        if prop.returncode == 0 and prop.stdout.strip() == str(ADB_PORT):
            return True
        run_adb(["-s", usb_serial, "tcpip", str(ADB_PORT)], timeout=6.0)
    except (subprocess.TimeoutExpired, OSError):
        return False

    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        for ser, state in get_adb_devices():
            if ser == usb_serial and state == "device":
                return True
        time.sleep(0.25)
    return True


def is_tcp_open(ip: str, port: int = ADB_PORT, timeout: float = 0.2) -> bool:
    """Quickly probe whether TCP port is accepting connections."""
    try:
        with socket.create_connection((ip, port), timeout=timeout):
            return True
    except OSError:
        return False


def _cache_usb_ip(usb_serial: str) -> None:
    """Best-effort save of a USB-connected phone's Wi-Fi/Hotspot IP for fast wireless switches."""
    try:
        res = run_adb(["-s", usb_serial, "shell", "ip", "route"], timeout=2.5)
        best_ip = ""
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
                best_ip = ip
                break
            if not best_ip:
                best_ip = ip
        if best_ip:
            save_last_ip(best_ip)
    except (subprocess.TimeoutExpired, OSError):
        pass


def try_connect_endpoint(endpoint: str, wait_auth_s: float = 6.0) -> str | None:
    """Attempt `adb connect <ip:port>`, wait briefly for RSA/user auth, and verify target phone."""
    try:
        res = run_adb(["connect", endpoint], timeout=4.0)
        out = (res.stdout + res.stderr).lower()
        if not any(k in out for k in ("connected to", "already connected to", "failed to authenticate")):
            return None

        deadline = time.monotonic() + wait_auth_s
        while True:
            for serial, state in get_adb_devices():
                if serial == endpoint:
                    if state == "device":
                        if is_target_phone(endpoint):
                            return endpoint
                        run_adb(["disconnect", endpoint], timeout=2.0)
                        return None
                    if state == "offline":
                        return None
            if time.monotonic() >= deadline:
                break
            time.sleep(0.15)
    except (subprocess.TimeoutExpired, OSError):
        pass
    return None


def parse_windows_networks() -> tuple[list[str], list[ipaddress.IPv4Network], set[str]]:
    """Parse ipconfig for default gateways (phone hotspot) and active /24 private subnets."""
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    res = subprocess.run(
        ["ipconfig"],
        capture_output=True,
        text=True,
        timeout=5.0,
        creationflags=flags,
    )
    gateways: list[str] = []
    subnets: list[ipaddress.IPv4Network] = []
    own_ips: set[str] = set()

    cur_ip: str | None = None
    in_gateway_block = False

    for raw in res.stdout.splitlines():
        line = raw.strip()
        if not line:
            in_gateway_block = False
            continue
        if not raw.startswith(" ") and line.endswith(":"):
            cur_ip = None
            in_gateway_block = False
            continue

        m_ip = re.search(r"IPv4 Address[^:]*:\s*(\d+\.\d+\.\d+\.\d+)", line)
        if m_ip:
            in_gateway_block = False
            cur_ip = m_ip.group(1)
            own_ips.add(cur_ip)
            continue

        m_mask = re.search(r"Subnet Mask[^:]*:\s*(\d+\.\d+\.\d+\.\d+)", line)
        if m_mask and cur_ip:
            in_gateway_block = False
            cur_mask = m_mask.group(1)
            try:
                addr = ipaddress.IPv4Address(cur_ip)
                if addr.is_private and not addr.is_link_local:
                    net = ipaddress.IPv4Network(f"{cur_ip}/{cur_mask}", strict=False)
                    if net.prefixlen >= 24:
                        subnets.append(net)
                    else:
                        subnets.append(ipaddress.IPv4Network(f"{cur_ip}/24", strict=False))
            except ValueError:
                pass
            continue

        if "Default Gateway" in line:
            in_gateway_block = True
            m_gw = re.search(r":\s*(\d+\.\d+\.\d+\.\d+)", line)
            if m_gw and m_gw.group(1) not in gateways:
                gateways.append(m_gw.group(1))
            continue

        if in_gateway_block and ":" not in line:
            m_cont = re.match(r"^(\d+\.\d+\.\d+\.\d+)$", line)
            if m_cont and m_cont.group(1) not in gateways:
                gateways.append(m_cont.group(1))
                continue
        in_gateway_block = False

    return gateways, subnets, own_ips


def get_arp_ips() -> list[str]:
    """Return dynamic IPv4 neighbor addresses from Windows ARP cache."""
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    res = subprocess.run(
        ["arp", "-a"],
        capture_output=True,
        text=True,
        timeout=4.0,
        creationflags=flags,
    )
    ips: list[str] = []
    for line in res.stdout.splitlines():
        m = re.match(r"^\s*(\d+\.\d+\.\d+\.\d+)\s+[0-9a-f-]{17}\s+dynamic", line, re.I)
        if m:
            ip = m.group(1)
            try:
                addr = ipaddress.IPv4Address(ip)
                if addr.is_private and not addr.is_link_local and ip not in ips:
                    ips.append(ip)
            except ValueError:
                pass
    return ips


def get_mdns_endpoints() -> list[str]:
    """Discover any advertised ADB mDNS endpoints on the local network."""
    endpoints: list[str] = []
    try:
        res = run_adb(["mdns", "services"], timeout=3.0)
        for line in res.stdout.splitlines():
            m = re.search(r"(\d+\.\d+\.\d+\.\d+:\d+)", line)
            if m and m.group(1) not in endpoints:
                endpoints.append(m.group(1))
    except (subprocess.TimeoutExpired, OSError):
        pass
    return endpoints


def scan_open_port(ips: list[str], port: int = ADB_PORT, timeout: float = 0.18) -> list[str]:
    """Scan candidate IPv4 addresses concurrently for open TCP port."""
    if not ips:
        return []
    open_ips: list[str] = []
    with ThreadPoolExecutor(max_workers=min(64, len(ips))) as pool:
        future_map = {pool.submit(is_tcp_open, ip, port, timeout): ip for ip in ips}
        for fut in as_completed(future_map):
            ip = future_map[fut]
            try:
                if fut.result():
                    open_ips.append(ip)
            except OSError:
                pass
    return open_ips


def save_last_ip(endpoint: str) -> None:
    """Persist the most recently working wireless IP for instant reconnects."""
    ip = endpoint.split(":")[0]
    try:
        LAST_IP_FILE.write_text(ip, encoding="utf-8")
    except OSError:
        pass


def get_subnet_host_ips(subnets: list[ipaddress.IPv4Network], exclude: set[str]) -> list[str]:
    """Enumerate private /24 host IPv4 addresses across active interfaces."""
    ips: list[str] = []
    seen_subnets: set[str] = set()
    for net in subnets:
        key = str(net)
        if key in seen_subnets:
            continue
        seen_subnets.add(key)
        for host in net.hosts():
            ip = str(host)
            if ip not in exclude:
                ips.append(ip)
    return ips


def _pick_usb_serial(usb_devices: list[str]) -> str:
    return TARGET_SERIAL if TARGET_SERIAL in usb_devices else usb_devices[0]


def _is_endpoint_alive(endpoint: str) -> bool:
    if ":" not in endpoint:
        return True
    host, _, port_s = endpoint.rpartition(":")
    try:
        return is_tcp_open(host, int(port_s), timeout=0.18)
    except ValueError:
        return False


def find_target(prefer_wifi: bool) -> str | None:
    """Locate a known phone (USB first unless prefer_wifi=True, then wireless Wi-Fi/Hotspot)."""
    run_adb(["start-server"], timeout=5.0)
    devices = get_adb_devices()
    usb_devices = [s for s, st in devices if st == "device" and ":" not in s]

    # 1. Auto mode: prefer wired USB immediately for fastest launch and highest stability
    if not prefer_wifi and usb_devices:
        chosen = _pick_usb_serial(usb_devices)
        arm_wireless_adb(chosen)
        _cache_usb_ip(chosen)
        return chosen

    # 2. Already connected & live wireless ADB target
    for serial, state in devices:
        if state == "device" and ":" in serial and _is_endpoint_alive(serial) and is_target_phone(serial):
            save_last_ip(serial)
            return serial

    # 3. Cached IP + Phone Hotspot gateway probed concurrently
    tried_ips: set[str] = set()
    fast_candidates: list[str] = []
    if LAST_IP_FILE.is_file():
        cached_ip = LAST_IP_FILE.read_text(encoding="utf-8").strip()
        if cached_ip:
            tried_ips.add(cached_ip)
            fast_candidates.append(cached_ip)

    gateways, subnets, own_ips = parse_windows_networks()
    for ip in gateways:
        if ip not in tried_ips and ip not in own_ips:
            tried_ips.add(ip)
            fast_candidates.append(ip)

    for ip in scan_open_port(fast_candidates, ADB_PORT, timeout=0.18):
        ep = try_connect_endpoint(f"{ip}:{ADB_PORT}")
        if ep:
            save_last_ip(ep)
            return ep

    # 4. Run ARP neighbor discovery and mDNS in parallel
    with ThreadPoolExecutor(max_workers=2) as pool:
        arp_fut = pool.submit(get_arp_ips)
        mdns_fut = pool.submit(get_mdns_endpoints)
        arp_ips = arp_fut.result()
        mdns_eps = mdns_fut.result()

    arp_candidates = [ip for ip in arp_ips if ip not in tried_ips and ip not in own_ips]
    tried_ips.update(arp_candidates)
    for ip in scan_open_port(arp_candidates, ADB_PORT, timeout=0.18):
        ep = try_connect_endpoint(f"{ip}:{ADB_PORT}")
        if ep:
            save_last_ip(ep)
            return ep

    for ep in mdns_eps:
        connected = try_connect_endpoint(ep)
        if connected:
            save_last_ip(connected)
            return connected

    # 5. Local Wi-Fi / Windows Mobile Hotspot /24 subnet scan
    subnet_ips = get_subnet_host_ips(subnets, tried_ips | own_ips)
    for ip in scan_open_port(subnet_ips, ADB_PORT, timeout=0.18):
        ep = try_connect_endpoint(f"{ip}:{ADB_PORT}")
        if ep:
            save_last_ip(ep)
            return ep

    # 6. Last resort: fall back to USB if --wifi failed and USB is attached
    if prefer_wifi and usb_devices:
        chosen = _pick_usb_serial(usb_devices)
        arm_wireless_adb(chosen)
        _cache_usb_ip(chosen)
        return chosen

    return None


def launch_scrcpy(target: str, screen_off: bool) -> int:
    """Launch scrcpy cleanly with zero console window."""
    if not SCRCPY_EXE.is_file():
        print(f"ERROR: Missing {SCRCPY_EXE}")
        return 1

    is_wired = ":" not in target
    bitrate = "16M" if is_wired else "8M"
    cmd = [
        str(SCRCPY_EXE),
        "-s", target,
        "--window-title=Phone Link",
        "--max-fps=60",
        f"--video-bit-rate={bitrate}",
        "--video-codec=h264",
    ]
    if screen_off:
        cmd.append("--turn-screen-off")

    # Never combine DETACHED_PROCESS with CREATE_NO_WINDOW: on Windows that causes
    # child adb.exe calls inside scrcpy.exe to spawn a visible console/Terminal window.
    create_flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    startupinfo = None
    if hasattr(subprocess, "STARTUPINFO"):
        startupinfo = subprocess.STARTUPINFO()
        startupinfo.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        startupinfo.wShowWindow = subprocess.SW_HIDE

    proc = subprocess.Popen(
        cmd,
        cwd=str(SCRCPY_EXE.parent),
        env=build_env(),
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        startupinfo=startupinfo,
        creationflags=create_flags,
    )
    time.sleep(0.35)
    rc = proc.poll()
    if rc is not None and rc != 0:
        print(f"scrcpy exited early with code {rc}")
        return rc
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Fast wired/wireless Phone Link via scrcpy.")
    parser.add_argument("--auto", action="store_true", help="Prefer wired USB when plugged, else Wi-Fi/Hotspot (default).")
    parser.add_argument("--wired", action="store_true", help="Require wired USB connection.")
    parser.add_argument("--wifi", action="store_true", help="Prefer wireless ADB even when USB is plugged in.")
    parser.add_argument("--screen-off", action="store_true", help="Turn phone screen off while mirroring.")
    parser.add_argument("--check", action="store_true", help="Find and connect ADB target without opening scrcpy.")
    parser.add_argument("--status-file", default="", help=argparse.SUPPRESS)
    args = parser.parse_args()

    status_path = Path(args.status_file) if args.status_file else None

    def write_status(msg: str) -> None:
        if status_path:
            try:
                status_path.write_text(msg, encoding="utf-8")
            except OSError:
                pass

    if not ADB_EXE.is_file():
        err = f"Missing {ADB_EXE}"
        print(f"ERROR: {err}")
        write_status(f"ERR|{err}")
        return 1

    print("Searching for phone (Wired USB / Wi-Fi / Hotspot)...")
    if args.wired:
        run_adb(["start-server"], timeout=5.0)
        usb_devices = [s for s, st in get_adb_devices() if st == "device" and ":" not in s]
        if not usb_devices:
            err = "No USB-connected phone found with USB Debugging enabled."
            print(err)
            write_status(f"ERR|{err}")
            return 1
        target = _pick_usb_serial(usb_devices)
        arm_wireless_adb(target)
        _cache_usb_ip(target)
    else:
        target = find_target(prefer_wifi=args.wifi)

    if not target:
        err = (
            "Could not find phone on USB, Wi-Fi, or Hotspot.\n"
            "Connect USB once (USB Debugging ON) or connect both devices to the same Wi-Fi/Hotspot."
        )
        print(err)
        write_status(f"ERR|{err}")
        return 1

    print(f"Connected to {target}")
    if args.check:
        write_status(f"OK|{target}")
        return 0
    rc = launch_scrcpy(target, screen_off=args.screen_off)
    if rc != 0:
        write_status(f"ERR|scrcpy exited early with code {rc}")
        return rc
    write_status(f"OK|{target}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
