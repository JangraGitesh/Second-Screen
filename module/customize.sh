#!/system/bin/sh
ui_print "- Installing Wireless ADB (Port 5555)..."
set_perm "$MODPATH/service.sh" 0 0 0755
set_perm "$MODPATH/action.sh" 0 0 0755
ui_print "- Installed! Reboot once to keep ADB port 5555 active on every boot."
