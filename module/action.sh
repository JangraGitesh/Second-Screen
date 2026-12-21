#!/system/bin/sh
echo "Wireless ADB (Port 5555) Status"
echo "  persist.adb.tcp.port = $(getprop persist.adb.tcp.port)"
echo "  service.adb.tcp.port = $(getprop service.adb.tcp.port)"
echo "  adb_enabled = $(settings get global adb_enabled)"
if grep -qi ':15B3 ' /proc/net/tcp /proc/net/tcp6 2>/dev/null; then
  echo "  Port 5555: LISTENING"
else
  echo "  Port 5555: NOT listening (re-enable USB debugging or reboot)"
fi
ip addr show wlan0 2>/dev/null | grep 'inet ' || echo "  wlan0: not connected"
ip addr show ap0 2>/dev/null | grep 'inet ' || true
