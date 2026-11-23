#!/usr/bin/env bash
# UML Diagram Draw Tool - felhasználói telepítő Linuxra (rendszergazdai jog nélkül).
#
# Használat a kicsomagolt mappából:
#   ./install.sh               telepítés (~/.local/share/UmlTool), parancsikon az alkalmazásmenübe, `umltool` parancs
#   ./install.sh --uninstall   eltávolítás (a felhasználói adatok - beállítások, helyreállítási mentés - megmaradnak)
#   ./install.sh --purge       eltávolítás a felhasználói adatokkal együtt
#
# A telepítő a saját mappájából másol, ezért a ZIP kibontása után közvetlenül futtatható.
set -euo pipefail

APP_NAME="UML Diagram Draw Tool"
APP_ID="umltool"

DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
CONFIG_HOME="${XDG_CONFIG_HOME:-$HOME/.config}"
INSTALL_DIR="$DATA_HOME/UmlTool"
BIN_DIR="$HOME/.local/bin"
DESKTOP_FILE="$DATA_HOME/applications/$APP_ID.desktop"
ICON_FILE="$DATA_HOME/icons/hicolor/256x256/apps/$APP_ID.png"
MIME_FILE="$DATA_HOME/mime/packages/$APP_ID.xml"
LAUNCHER="$BIN_DIR/$APP_ID"

SOURCE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

refresh_caches() {
    command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$DATA_HOME/applications" >/dev/null 2>&1 || true
    command -v update-mime-database >/dev/null 2>&1 && update-mime-database "$DATA_HOME/mime" >/dev/null 2>&1 || true
    command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$DATA_HOME/icons/hicolor" >/dev/null 2>&1 || true
}

uninstall() {
    rm -rf "$INSTALL_DIR"
    rm -f "$DESKTOP_FILE" "$ICON_FILE" "$MIME_FILE" "$LAUNCHER"
    refresh_caches
    echo "$APP_NAME eltávolítva."
}

install() {
    if [ ! -f "$SOURCE_DIR/UmlTool" ] || [ ! -d "$SOURCE_DIR/Assets" ]; then
        echo "Hiba: az UmlTool és az Assets mappa nem található a telepítő mellett ($SOURCE_DIR)." >&2
        echo "Futtasd a telepítőt a kicsomagolt csomag mappájából." >&2
        exit 1
    fi

    # Frissítés esetén a régi fájlokat töröljük, hogy ne maradjanak ott elavultak.
    rm -rf "$INSTALL_DIR"
    mkdir -p "$INSTALL_DIR" "$BIN_DIR" "$(dirname "$DESKTOP_FILE")" "$(dirname "$ICON_FILE")" "$(dirname "$MIME_FILE")"
    # A telepítő saját mappája másolódik, a telepítőszkripttel együtt (az eltávolításhoz).
    cp -a "$SOURCE_DIR"/. "$INSTALL_DIR"/
    chmod +x "$INSTALL_DIR/UmlTool" "$INSTALL_DIR/install.sh"

    cp "$INSTALL_DIR/Assets/Icon/umltool-256.png" "$ICON_FILE"

    # Indító a PATH-ra. Nem szimbolikus link: a wrapper biztosan a telepített mappából indítja az alkalmazást.
    cat > "$LAUNCHER" <<LAUNCH
#!/bin/sh
exec "$INSTALL_DIR/UmlTool" "\$@"
LAUNCH
    chmod +x "$LAUNCHER"

    # .umlproj fájltípus
    cat > "$MIME_FILE" <<'MIME'
<?xml version="1.0" encoding="UTF-8"?>
<mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
  <mime-type type="application/x-umlproj">
    <comment>UML Diagram Draw Tool project</comment>
    <comment xml:lang="hu">UML Diagram Draw Tool projekt</comment>
    <glob pattern="*.umlproj"/>
    <icon name="umltool"/>
  </mime-type>
</mime-info>
MIME

    cat > "$DESKTOP_FILE" <<DESKTOP
[Desktop Entry]
Type=Application
Name=$APP_NAME
GenericName=UML diagram editor
GenericName[hu]=UML-diagramszerkesztő
Comment=Class, state machine, activity, sequence and use case diagrams
Comment[hu]=Osztály-, állapotgép-, aktivitás-, szekvencia- és használati eset diagramok
Exec="$INSTALL_DIR/UmlTool" %f
Icon=$APP_ID
Terminal=false
Categories=Development;
MimeType=application/x-umlproj;
StartupWMClass=UmlTool
DESKTOP

    refresh_caches

    echo "$APP_NAME telepítve: $INSTALL_DIR"
    echo "Indítás: alkalmazásmenü ($APP_NAME) vagy az 'umltool' parancs."
    case ":$PATH:" in
        *":$BIN_DIR:"*) ;;
        *) echo "Megjegyzés: a $BIN_DIR nincs a PATH-on, az 'umltool' parancshoz vedd fel." ;;
    esac
    echo "Eltávolítás: $INSTALL_DIR/install.sh --uninstall"
}

case "${1:-}" in
    "")           install ;;
    --uninstall)  uninstall ;;
    --purge)      uninstall; rm -rf "${UMLTOOL_DATA:-$CONFIG_HOME/UmlTool}"; echo "Felhasználói adatok törölve." ;;
    -h|--help)    sed -n '2,9p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//' ;;
    *)            echo "Ismeretlen kapcsoló: $1 (használat: ./install.sh [--uninstall|--purge])" >&2; exit 2 ;;
esac
