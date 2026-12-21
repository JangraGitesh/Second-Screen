#!/system/bin/sh
MODDIR=${0%/*}

while [ "$(getprop sys.boot_completed)" != "1" ]; do
  sleep 2
done
sleep 3

if command -v resetprop >/dev/null 2>&1; then
  resetprop persist.adb.tcp.port 5555
  resetprop service.adb.tcp.port 5555
else
  setprop persist.adb.tcp.port 5555
  setprop service.adb.tcp.port 5555
fi

# Hex 15B3 == decimal 5555. Restart adbd only if port 5555 is not listening yet.
if [ "$(settings get global adb_enabled)" = "1" ]; then
  if ! grep -qi ':15B3 ' /proc/net/tcp /proc/net/tcp6 2>/dev/null; then
    stop adbd 2>/dev/null || true
    sleep 1
    start adbd 2>/dev/null || true
  fi
fi
