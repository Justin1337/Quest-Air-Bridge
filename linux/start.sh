#!/bin/sh
# Works from an unpacked ZIP, including paths with spaces.
set -eu
VERSION=0.6.0
case "${1-}" in
    -V|--version) printf 'Quest Air Bridge %s\n' "$VERSION"; exit 0 ;;
    -h|--help)
        printf '%s\n' 'Quest Air Bridge' 'sh start.sh [--minimized]' \
            '  --minimized    Minimiert starten / Start minimized' \
            '  -V, --version  Version anzeigen / Show version' \
            '  -h, --help     Hilfe anzeigen / Show help'
        exit 0 ;;
esac
CDPATH= cd -P -- "$(dirname -- "$0")" || exit 1

fail() {
    printf '%s\n' "$1" >&2
    if [ -n "${DISPLAY-}${WAYLAND_DISPLAY-}" ] && [ -x /usr/bin/zenity ]; then
        /usr/bin/zenity --error --title="Quest Air Bridge" --no-markup --text="$1" 2>/dev/null || :
    fi
    exit 1
}

[ -f ./app.py ] || fail 'Bitte den ganzen Ordner entpacken.
Extract the entire folder first.'

if ! /usr/bin/python3 -B -c '
import sys
if sys.version_info < (3, 10):
    raise SystemExit(1)
import gi
gi.require_version("Gtk", "3.0")
gi.require_version("GdkPixbuf", "2.0")
from gi.repository import GdkPixbuf
if not any("image/svg+xml" in fmt.get_mime_types() for fmt in GdkPixbuf.Pixbuf.get_formats()):
    raise SystemExit(1)
' 2>/dev/null; then
    fail 'Python 3.10 oder höher, GTK 3 und GdkPixbuf mit SVG-Unterstützung werden benötigt.
Installiere unter Ubuntu diese Pakete und starte die App erneut.

Python 3.10 or later, GTK 3 and GdkPixbuf with SVG support are required.
On Ubuntu, install these packages and try again.

python3 python3-gi gir1.2-gtk-3.0 gir1.2-gdkpixbuf-2.0 librsvg2-common'
fi

exec /usr/bin/python3 -B "$PWD/app.py" "$@"
