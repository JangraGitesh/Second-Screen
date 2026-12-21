"""Parsec Virtual Display Driver (ParsecVDA) & Win32 display topology controller."""

from __future__ import annotations

import ctypes
from ctypes import wintypes
import struct
import threading
import time

VDD_ADAPTER_GUID_BYTES = (
    0x00B41627,
    0x04C4,
    0x429E,
    (0xA2, 0x6E, 0x02, 0x65, 0xCF, 0x50, 0xC8, 0xFA),
)

VDD_IOCTL_ADD = 0x0022E004
VDD_IOCTL_REMOVE = 0x0022A008
VDD_IOCTL_UPDATE = 0x0022A00C
VDD_IOCTL_VERSION = 0x0022E010

DIGCF_PRESENT = 0x00000002
DIGCF_DEVICEINTERFACE = 0x00000010

GENERIC_READ = 0x80000000
GENERIC_WRITE = 0x40000000
FILE_SHARE_READ = 0x00000001
FILE_SHARE_WRITE = 0x00000002
OPEN_EXISTING = 3
FILE_ATTRIBUTE_NORMAL = 0x00000080
FILE_FLAG_NO_BUFFERING = 0x20000000
FILE_FLAG_OVERLAPPED = 0x40000000
FILE_FLAG_WRITE_THROUGH = 0x80000000
ERROR_IO_PENDING = 997
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value

SDC_APPLY = 0x00000080
SDC_TOPOLOGY_EXTEND = 0x00000004
SDC_ALLOW_CHANGES = 0x00000400

DISPLAY_DEVICE_ACTIVE = 0x00000001
DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004
EDD_GET_DEVICE_INTERFACE_NAME = 0x00000001

ENUM_CURRENT_SETTINGS = 0xFFFFFFFF
DM_POSITION = 0x00000020
DM_PELSWIDTH = 0x00080000
DM_PELSHEIGHT = 0x00100000
DM_DISPLAYFREQUENCY = 0x00400000
CDS_UPDATEREGISTRY = 0x00000001
CDS_NORESET = 0x10000000

PARSEC_MONITOR_MARKER = "PSCCDD0"


class GUID(ctypes.Structure):
    _fields_ = [
        ("Data1", wintypes.DWORD),
        ("Data2", wintypes.WORD),
        ("Data3", wintypes.WORD),
        ("Data4", wintypes.BYTE * 8),
    ]


class SP_DEVICE_INTERFACE_DATA(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD),
        ("InterfaceClassGuid", GUID),
        ("Flags", wintypes.DWORD),
        ("Reserved", ctypes.c_size_t),
    ]


class OVERLAPPED(ctypes.Structure):
    _fields_ = [
        ("Internal", ctypes.c_size_t),
        ("InternalHigh", ctypes.c_size_t),
        ("Offset", wintypes.DWORD),
        ("OffsetHigh", wintypes.DWORD),
        ("hEvent", wintypes.HANDLE),
    ]


class DISPLAY_DEVICEW(ctypes.Structure):
    _fields_ = [
        ("cb", wintypes.DWORD),
        ("DeviceName", wintypes.WCHAR * 32),
        ("DeviceString", wintypes.WCHAR * 128),
        ("StateFlags", wintypes.DWORD),
        ("DeviceID", wintypes.WCHAR * 128),
        ("DeviceKey", wintypes.WCHAR * 128),
    ]


class POINTL(ctypes.Structure):
    _fields_ = [("x", wintypes.LONG), ("y", wintypes.LONG)]


class DEVMODEW(ctypes.Structure):
    _fields_ = [
        ("dmDeviceName", wintypes.WCHAR * 32),
        ("dmSpecVersion", wintypes.WORD),
        ("dmDriverVersion", wintypes.WORD),
        ("dmSize", wintypes.WORD),
        ("dmDriverExtra", wintypes.WORD),
        ("dmFields", wintypes.DWORD),
        ("dmPosition", POINTL),
        ("dmDisplayOrientation", wintypes.DWORD),
        ("dmDisplayFixedOutput", wintypes.DWORD),
        ("dmColor", ctypes.c_short),
        ("dmDuplex", ctypes.c_short),
        ("dmYResolution", ctypes.c_short),
        ("dmTTOption", ctypes.c_short),
        ("dmCollate", ctypes.c_short),
        ("dmFormName", wintypes.WCHAR * 32),
        ("dmLogPixels", wintypes.WORD),
        ("dmBitsPerPel", wintypes.DWORD),
        ("dmPelsWidth", wintypes.DWORD),
        ("dmPelsHeight", wintypes.DWORD),
        ("dmDisplayFlags", wintypes.DWORD),
        ("dmDisplayFrequency", wintypes.DWORD),
        ("dmICMMethod", wintypes.DWORD),
        ("dmICMIntent", wintypes.DWORD),
        ("dmMediaType", wintypes.DWORD),
        ("dmDitherType", wintypes.DWORD),
        ("dmReserved1", wintypes.DWORD),
        ("dmReserved2", wintypes.DWORD),
        ("dmPanningWidth", wintypes.DWORD),
        ("dmPanningHeight", wintypes.DWORD),
    ]


_setupapi = ctypes.WinDLL("setupapi", use_last_error=True)
_kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
_user32 = ctypes.WinDLL("user32", use_last_error=True)

_setupapi.SetupDiGetClassDevsW.argtypes = [ctypes.POINTER(GUID), wintypes.LPCWSTR, wintypes.HWND, wintypes.DWORD]
_setupapi.SetupDiGetClassDevsW.restype = ctypes.c_void_p
_setupapi.SetupDiEnumDeviceInterfaces.argtypes = [
    ctypes.c_void_p,
    ctypes.c_void_p,
    ctypes.POINTER(GUID),
    wintypes.DWORD,
    ctypes.POINTER(SP_DEVICE_INTERFACE_DATA),
]
_setupapi.SetupDiEnumDeviceInterfaces.restype = wintypes.BOOL
_setupapi.SetupDiGetDeviceInterfaceDetailW.argtypes = [
    ctypes.c_void_p,
    ctypes.POINTER(SP_DEVICE_INTERFACE_DATA),
    ctypes.c_void_p,
    wintypes.DWORD,
    ctypes.POINTER(wintypes.DWORD),
    ctypes.c_void_p,
]
_setupapi.SetupDiGetDeviceInterfaceDetailW.restype = wintypes.BOOL
_setupapi.SetupDiDestroyDeviceInfoList.argtypes = [ctypes.c_void_p]
_setupapi.SetupDiDestroyDeviceInfoList.restype = wintypes.BOOL

_kernel32.CreateFileW.argtypes = [
    wintypes.LPCWSTR,
    wintypes.DWORD,
    wintypes.DWORD,
    ctypes.c_void_p,
    wintypes.DWORD,
    wintypes.DWORD,
    wintypes.HANDLE,
]
_kernel32.CreateFileW.restype = ctypes.c_void_p
_kernel32.CloseHandle.argtypes = [ctypes.c_void_p]
_kernel32.CloseHandle.restype = wintypes.BOOL
_kernel32.CreateEventW.argtypes = [ctypes.c_void_p, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR]
_kernel32.CreateEventW.restype = ctypes.c_void_p
_kernel32.DeviceIoControl.argtypes = [
    ctypes.c_void_p,
    wintypes.DWORD,
    ctypes.c_void_p,
    wintypes.DWORD,
    ctypes.c_void_p,
    wintypes.DWORD,
    ctypes.POINTER(wintypes.DWORD),
    ctypes.POINTER(OVERLAPPED),
]
_kernel32.DeviceIoControl.restype = wintypes.BOOL
_kernel32.GetOverlappedResultEx.argtypes = [
    ctypes.c_void_p,
    ctypes.POINTER(OVERLAPPED),
    ctypes.POINTER(wintypes.DWORD),
    wintypes.DWORD,
    wintypes.BOOL,
]
_kernel32.GetOverlappedResultEx.restype = wintypes.BOOL
_kernel32.GetOverlappedResult.argtypes = [
    ctypes.c_void_p,
    ctypes.POINTER(OVERLAPPED),
    ctypes.POINTER(wintypes.DWORD),
    wintypes.BOOL,
]
_kernel32.GetOverlappedResult.restype = wintypes.BOOL
_kernel32.CancelIoEx.argtypes = [ctypes.c_void_p, ctypes.POINTER(OVERLAPPED)]
_kernel32.CancelIoEx.restype = wintypes.BOOL

_user32.EnumDisplayDevicesW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, ctypes.POINTER(DISPLAY_DEVICEW), wintypes.DWORD]
_user32.EnumDisplayDevicesW.restype = wintypes.BOOL
_user32.EnumDisplaySettingsW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, ctypes.POINTER(DEVMODEW)]
_user32.EnumDisplaySettingsW.restype = wintypes.BOOL
_user32.ChangeDisplaySettingsExW.argtypes = [
    wintypes.LPCWSTR,
    ctypes.POINTER(DEVMODEW),
    wintypes.HWND,
    wintypes.DWORD,
    ctypes.c_void_p,
]
_user32.ChangeDisplaySettingsExW.restype = wintypes.LONG
_user32.SetDisplayConfig.argtypes = [wintypes.UINT, ctypes.c_void_p, wintypes.UINT, ctypes.c_void_p, wintypes.UINT]
_user32.SetDisplayConfig.restype = wintypes.LONG


def _make_vdd_guid() -> GUID:
    d1, d2, d3, d4 = VDD_ADAPTER_GUID_BYTES
    return GUID(d1, d2, d3, (wintypes.BYTE * 8)(*d4))


class ParsecVddSession:
    """Manages a virtual monitor via ParsecVDA IOCTLs and a keep-alive background thread."""

    def __init__(self) -> None:
        self.handle: int | None = None
        self.display_indices: list[int] = []
        self._stop_event = threading.Event()
        self._keepalive_thread: threading.Thread | None = None
        self._io_lock = threading.Lock()

    def open(self) -> int:
        """Open the ParsecVDA device handle and return the driver minor version."""
        guid = _make_vdd_guid()
        dev_info = _setupapi.SetupDiGetClassDevsW(
            ctypes.byref(guid), None, None, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE
        )
        if not dev_info or dev_info == INVALID_HANDLE_VALUE:
            raise RuntimeError("SetupDiGetClassDevsW failed for ParsecVDA.")

        try:
            iface = SP_DEVICE_INTERFACE_DATA()
            iface.cbSize = ctypes.sizeof(SP_DEVICE_INTERFACE_DATA)
            idx = 0
            while _setupapi.SetupDiEnumDeviceInterfaces(dev_info, None, ctypes.byref(guid), idx, ctypes.byref(iface)):
                req_size = wintypes.DWORD(0)
                _setupapi.SetupDiGetDeviceInterfaceDetailW(
                    dev_info, ctypes.byref(iface), None, 0, ctypes.byref(req_size), None
                )
                if req_size.value >= 8:
                    buf = ctypes.create_string_buffer(req_size.value)
                    cb_detail = 8 if ctypes.sizeof(ctypes.c_void_p) == 8 else 6
                    struct.pack_into("<I", buf, 0, cb_detail)
                    if _setupapi.SetupDiGetDeviceInterfaceDetailW(
                        dev_info, ctypes.byref(iface), buf, req_size.value, ctypes.byref(req_size), None
                    ):
                        dev_path = ctypes.wstring_at(ctypes.addressof(buf) + 4)
                        flags = (
                            FILE_ATTRIBUTE_NORMAL
                            | FILE_FLAG_NO_BUFFERING
                            | FILE_FLAG_OVERLAPPED
                            | FILE_FLAG_WRITE_THROUGH
                        )
                        h = _kernel32.CreateFileW(
                            dev_path,
                            GENERIC_READ | GENERIC_WRITE,
                            FILE_SHARE_READ | FILE_SHARE_WRITE,
                            None,
                            OPEN_EXISTING,
                            flags,
                            None,
                        )
                        if h and h != INVALID_HANDLE_VALUE:
                            self.handle = h
                            break
                idx += 1
        finally:
            _setupapi.SetupDiDestroyDeviceInfoList(dev_info)

        if not self.handle:
            raise RuntimeError("Parsec Virtual Display Adapter device not found or could not be opened.")

        version = self._ioctl(VDD_IOCTL_VERSION, timeout_ms=1500)
        self._ioctl(VDD_IOCTL_UPDATE, timeout_ms=1500)
        self._stop_event.clear()
        self._keepalive_thread = threading.Thread(target=self._keepalive_loop, daemon=True)
        self._keepalive_thread.start()
        return version

    def _ioctl(self, code: int, payload: bytes = b"", timeout_ms: int = 4500) -> int:
        if not self.handle:
            raise RuntimeError("ParsecVDA handle is closed.")

        in_buf = (ctypes.c_ubyte * 32)()
        for i, b in enumerate(payload[:32]):
            in_buf[i] = b
        out_val = wintypes.DWORD(0)
        transferred = wintypes.DWORD(0)
        ev = _kernel32.CreateEventW(None, True, False, None)
        if not ev:
            raise OSError("CreateEventW failed.")

        ov = OVERLAPPED()
        ov.hEvent = ev
        try:
            with self._io_lock:
                ok = _kernel32.DeviceIoControl(
                    self.handle,
                    code,
                    ctypes.byref(in_buf),
                    32,
                    ctypes.byref(out_val),
                    4,
                    None,
                    ctypes.byref(ov),
                )
                if not ok:
                    err = ctypes.get_last_error()
                    if err != ERROR_IO_PENDING:
                        raise OSError(f"DeviceIoControl({hex(code)}) failed with Win32 error {err}")
                if not _kernel32.GetOverlappedResultEx(
                    self.handle, ctypes.byref(ov), ctypes.byref(transferred), timeout_ms, False
                ):
                    err = ctypes.get_last_error()
                    _kernel32.CancelIoEx(self.handle, ctypes.byref(ov))
                    _kernel32.GetOverlappedResult(self.handle, ctypes.byref(ov), ctypes.byref(transferred), True)
                    raise TimeoutError(f"IOCTL {hex(code)} timed out/failed (err={err})")
                return int(out_val.value)
        finally:
            _kernel32.CloseHandle(ev)

    def _keepalive_loop(self) -> None:
        while not self._stop_event.wait(0.15):
            if not self.handle:
                break
            try:
                self._ioctl(VDD_IOCTL_UPDATE, timeout_ms=1000)
            except OSError:
                break

    def add_display(self) -> int:
        """Plug a virtual monitor and return its 0-based Parsec driver index."""
        idx = self._ioctl(VDD_IOCTL_ADD, timeout_ms=5000)
        self._ioctl(VDD_IOCTL_UPDATE, timeout_ms=1500)
        self.display_indices.append(idx)
        return idx

    def remove_all(self) -> None:
        """Unplug all monitors added by this session and stop keep-alive."""
        self._stop_event.set()
        if self._keepalive_thread and self._keepalive_thread.is_alive():
            self._keepalive_thread.join(timeout=1.0)
        if self.handle:
            for idx in list(self.display_indices):
                try:
                    payload = struct.pack("<BH", 0, idx)
                    self._ioctl(VDD_IOCTL_REMOVE, payload=payload, timeout_ms=4500)
                except (OSError, TimeoutError):
                    pass
            self.display_indices.clear()
            _kernel32.CloseHandle(self.handle)
            self.handle = None


def enumerate_displays() -> list[dict]:
    """Return active and attached Windows display outputs along with bounds."""
    results: list[dict] = []
    i = 0
    while True:
        adapter = DISPLAY_DEVICEW()
        adapter.cb = ctypes.sizeof(DISPLAY_DEVICEW)
        if not _user32.EnumDisplayDevicesW(None, i, ctypes.byref(adapter), 0):
            break

        j = 0
        has_parsec_monitor = False
        monitor_id = ""
        monitor_name = ""
        while True:
            mon = DISPLAY_DEVICEW()
            mon.cb = ctypes.sizeof(DISPLAY_DEVICEW)
            if not _user32.EnumDisplayDevicesW(adapter.DeviceName, j, ctypes.byref(mon), EDD_GET_DEVICE_INTERFACE_NAME):
                break
            if j == 0:
                monitor_id = mon.DeviceID
                monitor_name = mon.DeviceString
            if PARSEC_MONITOR_MARKER in mon.DeviceID or PARSEC_MONITOR_MARKER in mon.DeviceString:
                has_parsec_monitor = True
            j += 1

        is_parsec_adapter = "Parsec Virtual Display" in adapter.DeviceString
        active = bool(adapter.StateFlags & DISPLAY_DEVICE_ACTIVE)
        primary = bool(adapter.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE)
        bounds = None
        hz = 0
        if active:
            dm = DEVMODEW()
            dm.dmSize = ctypes.sizeof(DEVMODEW)
            if _user32.EnumDisplaySettingsW(adapter.DeviceName, ENUM_CURRENT_SETTINGS, ctypes.byref(dm)):
                bounds = (dm.dmPosition.x, dm.dmPosition.y, dm.dmPelsWidth, dm.dmPelsHeight)
                hz = dm.dmDisplayFrequency

        if active or is_parsec_adapter:
            results.append(
                {
                    "device_name": adapter.DeviceName,
                    "adapter_string": adapter.DeviceString,
                    "monitor_id": monitor_id,
                    "monitor_name": monitor_name,
                    "active": active,
                    "primary": primary,
                    "is_parsec": is_parsec_adapter,
                    "has_parsec_monitor": has_parsec_monitor,
                    "bounds": bounds,
                    "hz": hz,
                }
            )
        i += 1
    return results


def ensure_extended_parsec_display(width: int = 2400, height: int = 1080, hz: int = 60, timeout_s: float = 10.0) -> dict:
    """Ensure Windows Extend topology and configure the Parsec virtual display cleanly."""
    deadline = time.monotonic() + timeout_s
    parsec_disp = None
    last_extend = 0.0
    while time.monotonic() < deadline:
        disps = enumerate_displays()
        active_parsec = [d for d in disps if d["is_parsec"] and d["active"] and d["bounds"] and not d["primary"]]
        if active_parsec:
            parsec_disp = active_parsec[-1]
            break
        now = time.monotonic()
        if now - last_extend >= 0.8:
            _user32.SetDisplayConfig(0, None, 0, None, SDC_APPLY | SDC_TOPOLOGY_EXTEND)
            last_extend = now
        time.sleep(0.25)

    if not parsec_disp:
        raise RuntimeError("Virtual display did not become active in Windows.")

    primary = next((d for d in enumerate_displays() if d["primary"] and d["bounds"]), None)
    target_x = primary["bounds"][0] + primary["bounds"][2] if primary else 1920
    target_y = primary["bounds"][1] if primary else 0

    best_mode: DEVMODEW | None = None
    fallback_1080: DEVMODEW | None = None
    mode_idx = 0
    while True:
        dm = DEVMODEW()
        dm.dmSize = ctypes.sizeof(DEVMODEW)
        if not _user32.EnumDisplaySettingsW(parsec_disp["device_name"], mode_idx, ctypes.byref(dm)):
            break
        if dm.dmPelsWidth == width and dm.dmPelsHeight == height:
            if dm.dmDisplayFrequency == hz:
                best_mode = dm
                break
            if best_mode is None:
                best_mode = dm
        elif dm.dmPelsWidth == 1920 and dm.dmPelsHeight == 1080 and dm.dmDisplayFrequency == hz:
            fallback_1080 = dm
        mode_idx += 1

    chosen = best_mode or fallback_1080
    if chosen is not None:
        chosen.dmFields = DM_POSITION | DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY
        chosen.dmPosition = POINTL(target_x, target_y)
        _user32.ChangeDisplaySettingsExW(
            parsec_disp["device_name"], ctypes.byref(chosen), None, CDS_UPDATEREGISTRY | CDS_NORESET, None
        )
        _user32.ChangeDisplaySettingsExW(None, None, None, 0, None)
        time.sleep(0.4)

    updated = [d for d in enumerate_displays() if d["device_name"] == parsec_disp["device_name"]]
    return updated[0] if updated else parsec_disp
