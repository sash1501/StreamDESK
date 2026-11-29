#!/usr/bin/env bash
# StreamDESK: baut die Android-App aus diesem Fork und installiert sie per USB auf dem Fold.
#
#   scripts/streamdesk-install.sh            # bauen + installieren (Daten der App bleiben)
#   scripts/streamdesk-install.sh --fresh    # vorher deinstallieren (nötig, wenn die Release-App von PhoneBox drauf ist)
#
# Voraussetzungen: JDK 17 (Temurin), Android SDK unter ~/Library/Android/sdk, adb, USB-Debugging am Fold.
set -euo pipefail

cd "$(dirname "$0")/../android"
export JAVA_HOME="${JAVA_HOME:-$(/usr/libexec/java_home -v 17)}"
export ANDROID_HOME="${ANDROID_HOME:-$HOME/Library/Android/sdk}"

./gradlew --no-daemon assembleRelease -q
apk="app/build/outputs/apk/release/app-release.apk"

serial="$(adb devices | awk 'NR > 1 && $2 == "device" && $1 !~ /^emulator-|:/ { print $1; exit }')"
[ -n "$serial" ] || { echo "Kein Handy per USB gefunden (adb devices)." >&2; exit 1; }

if [ "${1:-}" = "--fresh" ]; then adb -s "$serial" uninstall net.oxog.phonebox.deskpanel || true; fi
adb -s "$serial" install -r "$apk"
adb -s "$serial" shell am start -n net.oxog.phonebox.deskpanel/.MainActivity >/dev/null
echo "StreamDESK-App installiert auf $serial."
