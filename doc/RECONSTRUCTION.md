# Source Provenance & Reconstruction Report

This repository contains the complete source code recovered from the **Second Screen**
project folder (`Desktop\Second Screen`) and installed runtime files
(`%LOCALAPPDATA%\Programs\Second Screen`). All previous contents of
`Desktop\Second Screen Source` were deleted and rebuilt from scratch from the
project package.

## 1. Original Files Recovered Intact

- [`README.md`](../README.md) — Original readme from `Desktop\Second Screen`
- [`doc/README.txt`](README.txt) — Original architecture & usage notes from `Desktop\Second Screen`
- [`app/data/SecondScreen.ico`](../app/data/SecondScreen.ico) — Original multi-resolution icon
- [`app/src/second_display.py`](../app/src/second_display.py) — Original Python virtual display host & H.264 streamer
- [`app/src/vdd_control.py`](../app/src/vdd_control.py) — Original Parsec VDD control module
- [`app/src/mirror_phone.py`](../app/src/mirror_phone.py) — Original ADB/Wi-Fi discovery helper (also shared byte-for-byte inside `PhoneLink_Setup.exe`)
- [`module/`](../module) — Complete original KernelSU/Magisk module extracted verbatim from `ksu_wireless_adb_5555.zip` (`module.prop`, `service.sh`, `action.sh`, `customize.sh`, `system.prop`, `skip_mount`, `META-INF/com/google/android/update-binary`, `updater-script`)

## 2. Extracted Binary Assets (Verbatim)

- [`installer/data/SecondScreen.icon.png`](../installer/data/SecondScreen.icon.png) — Extracted from `SecondScreen_Setup.exe` / `SecondScreen_Windows_Setup.exe` (`16,998` bytes)
- [`android/res/mipmap-*/ic_launcher*.png`](../android/res) — All 12 PNG launcher icons extracted verbatim from `SecondScreen_Android.apk` (density folders normalized from `mipmap-*-v4` to `mipmap-*`)
- [`legacy/phonelink/data/PhoneLink.ico`](../legacy/phonelink/data/PhoneLink.ico) & [`PhoneLink.icon.png`](../legacy/phonelink/data/PhoneLink.icon.png) — Extracted from `PhoneLink_Setup.exe`

## 3. Reverse-Engineered / Reconstructed Source Code

- [`app/src/SecondScreen.cs`](../app/src/SecondScreen.cs) — Reconstructed from `SecondScreen.exe` (.NET v4.0 CIL disassembly)
- [`installer/src/SecondScreen_Setup.cs`](../installer/src/SecondScreen_Setup.cs) — Reconstructed from `SecondScreen_Setup.exe` (.NET v4.0 CIL disassembly)
- [`installer/src/SecondScreen_Windows_Setup.cs`](../installer/src/SecondScreen_Windows_Setup.cs) — Reconstructed from `SecondScreen_Windows_Setup.exe` (.NET v4.0 CIL disassembly)
- [`android/src/com/gitesh/secondscreen/MainActivity.java`](../android/src/com/gitesh/secondscreen/MainActivity.java) — Reconstructed from `classes.dex` in `SecondScreen_Android.apk` (`dexdump.exe` disassembly)
- [`android/AndroidManifest.xml`](../android/AndroidManifest.xml), [`android/res/values/strings.xml`](../android/res/values/strings.xml), [`android/res/mipmap-anydpi-v26/ic_launcher.xml`](../android/res/mipmap-anydpi-v26/ic_launcher.xml), [`ic_launcher_round.xml`](../android/res/mipmap-anydpi-v26/ic_launcher_round.xml) — Reconstructed from binary XML & `resources.arsc` via `aapt2`
- [`legacy/phonelink/src/PhoneLink.cs`](../legacy/phonelink/src/PhoneLink.cs) — Reconstructed from `PhoneLink.exe` inside `PhoneLink_Setup.exe`
- [`legacy/phonelink/src/PhoneLink_Setup.cs`](../legacy/phonelink/src/PhoneLink_Setup.cs) — Reconstructed from `PhoneLink_Setup.exe`
- [`app/requirements.txt`](../app/requirements.txt), [`build.ps1`](../build.ps1), [`android/build_apk.ps1`](../android/build_apk.ps1), [`.gitignore`](../.gitignore) — Reconstructed build/project configuration

## 4. What Cannot Be Recovered Verbatim

- Original comments, whitespace/formatting, exact original source filenames, local variable names, and compiler-generated lambda names inside compiled `.NET` and DEX binaries.
- Original APK signing keystore (`META-INF/SECONDDI.RSA` / `.keystore` — debug keystore is generated when rebuilding).
- Original build scripts (`build.ps1` and `android/build_apk.ps1` are reconstructed equivalents).

## 5. Excluded Third-Party Binaries

Third-party tools bundled inside the installer payloads are not reverse-engineered or committed to source control:

- Google Android Platform Tools: `adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`
- Parsec Virtual Display Driver installer: `driver/parsec-vdd-0.45.0.0.exe`
- `scrcpy` & runtime libraries inside `PhoneLink_Setup.exe`: `scrcpy.exe`, `scrcpy-server`, `SDL3.dll`, FFmpeg DLLs, `libusb-1.0.dll`, etc.
