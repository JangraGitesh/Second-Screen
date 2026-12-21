Second Screen (Wired USB + Wireless)
====================================

Inside this folder:
  1. SecondScreen_Setup.exe         -> Minimal dark Windows installer (Design 1).
  2. SecondScreen_Windows_Setup.exe -> Classic standard Windows setup wizard (.exe).
  3. SecondScreen_Android.apk       -> Android app ("Second Screen") to install on your phone.
  4. ksu_wireless_adb_5555.zip      -> Optional KernelSU/Magisk module (keeps ADB :5555 active across reboots on rooted phones).

Future Install Instructions (New PC or New Phone):
  - Windows: Run either SecondScreen_Setup.exe or SecondScreen_Windows_Setup.exe.
             (Creates Desktop & Start Menu shortcuts automatically and installs the Virtual Display Driver only if missing.)
  - Phone (Android 10+):
      1. Enable Developer options (Settings -> About phone -> tap Build number 7 times)
         and turn ON "USB debugging".
      2. Install SecondScreen_Android.apk manually (or just plug USB once and launch
         Second Screen on Windows — it auto-installs the APK if missing).
      3. Plug USB cable once while unlocked -> check "Always allow from this computer" -> Allow.

New Connection Guide (Zero Terminal Commands — Non-Rooted & Rooted):
  - Wired USB (works immediately on any Android 10+ phone):
      Plug USB cable -> click Second Screen on PC. Auto-installs APK if missing,
      streams at 16 Mbps via `adb forward tcp:28400`, and silently saves your phone
      serial (`known_phones.txt`) + IP (`last_phone_ip.txt`) while auto-enabling
      wireless ADB port 5555 (`adb tcpip 5555`) in the background.
  - Wireless (Wi-Fi / Phone Hotspot) on ANY phone (no CMD needed!):
      1. First time on a new phone (or after a non-rooted phone reboot): plug USB once
         and click Second Screen (or switch mode). Windows automatically arms wireless
         ADB port 5555 and remembers your phone.
      2. Unplug USB -> keep both devices on the same Wi-Fi or Phone Hotspot -> click
         Second Screen. Windows auto-discovers your phone, wakes & launches the app
         even when locked, and streams at 10 Mbps!
      3. After a non-rooted phone reboot: Android resets port 5555 on reboot. Just plug
         USB once to re-arm automatically — OR open the Second Screen app manually on
         your phone and click Second Screen on PC (Windows auto-falls back to :28400).
      4. Rooted phones (KernelSU/Magisk): flash `ksu_wireless_adb_5555.zip` once so port
         5555 survives reboots permanently.

How the Phone App Works (and Why It Launches Even When Locked):
  - Receiver server: Opening MainActivity binds a TCP ServerSocket on port 28400 and shows
    "Connecting..." until Windows connects, configures the MediaCodec H.264 decoder, and
    streams frames onto a fullscreen SurfaceView (hiding the pill on the first frame).
  - Lock-screen launch: Windows checks `dumpsys power`, wakes the screen via
    `input keyevent KEYCODE_WAKEUP` if asleep/dozing, and runs `am start` on the exported
    MainActivity. MainActivity calls `setShowWhenLocked(true)` and `setTurnScreenOn(true)`
    with `FLAG_KEEP_SCREEN_ON`, letting the stream render above Keyguard while the phone
    stays securely locked behind your PIN/biometrics underneath.

How to Use (Zero Terminal Window):
  - Click the "Second Screen" icon on your Desktop or Start Menu once to turn ON Display 2.
  - Click "Second Screen" again (or double-click its system tray icon, or 3-finger tap -> Disconnect on phone) to turn OFF.

Auto Mode (Default):
  - USB cable plugged in (USB Debugging ON): automatically streams in ultra-low-latency Wired USB mode (16 Mbps).
  - Unplugged / wireless: automatically connects over same Wi-Fi or Phone/Windows Hotspot (10 Mbps).
  - Right-click the Second Screen tray icon anytime to manually switch between Auto, Wired USB, and Wireless Wi-Fi.

Phone Touch Gestures:
  - 1-finger tap / drag      -> Left click & drag
  - 2-finger tap             -> Right click
  - 2-finger vertical drag   -> Scroll
  - 3-finger tap             -> Show / hide Disconnect button
