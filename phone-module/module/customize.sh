#!/system/bin/sh
SKIPUNZIP=0

ARCH=$(getprop ro.product.cpu.abi)
case "$ARCH" in
    arm64-v8a|arm64|aarch64) ;;
    *)
        ui_print "! Unsupported architecture: $ARCH"
        ui_print "! This build requires a 64-bit ARM Android phone."
        abort "! Install the arm64-v8a package."
        ;;
esac

ui_print "- Link3 Audio Bridge 1.0.0"
ui_print "- Bundled musl ARM64 receiver + ALSA runtime; no Droidspaces required"
set_perm_recursive "$MODPATH/bin" 0 0 0755 0755
set_perm_recursive "$MODPATH/lib" 0 0 0755 0755
set_perm_recursive "$MODPATH/share" 0 0 0755 0644
set_perm "$MODPATH/service.sh" 0 0 0755
set_perm "$MODPATH/uninstall.sh" 0 0 0755
