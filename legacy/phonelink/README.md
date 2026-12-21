# Legacy Phone Link (v1.0)

Recovered from `PhoneLink_Setup.exe` in `Desktop\Second Screen`.

- `src/PhoneLink.cs` — Reconstructed from `PhoneLink.exe` (`PhoneLinkApp.Program`).
- `src/PhoneLink_Setup.cs` — Reconstructed from `PhoneLink_Setup.exe` (`PhoneLinkSetup`).
- `data/PhoneLink.ico`, `data/PhoneLink.icon.png` — Extracted original icon assets.
- Shared script: `mirror_phone.py` inside `PhoneLink.payload.zip` is byte-for-byte identical to [`../../app/src/mirror_phone.py`](../../app/src/mirror_phone.py) (`sha256: e99229fb681f24db1f23357eb9f0cbfd2df83aa02e377c1d7e162751c5488470`), so it is not duplicated here.
- Excluded third-party binaries bundled inside `PhoneLink.payload.zip`: `adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`, and `scrcpy/*` (`scrcpy.exe`, `scrcpy-server`, `SDL3.dll`, FFmpeg DLLs, `libusb-1.0.dll`, etc.).
