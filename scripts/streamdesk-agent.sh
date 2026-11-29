#!/usr/bin/env bash
# StreamDESK: baut den Mac-Agenten (mit dem überarbeiteten Editor) aus diesem Fork und ersetzt den installierten.
#
#   scripts/streamdesk-agent.sh             # bauen, ersetzen, neu starten
#   scripts/streamdesk-agent.sh --restore   # zurück zum Original-Agenten 0.9.32 (Sicherung von der ersten Installation)
#
# Voraussetzungen: .NET 10 SDK (brew install dotnet@10), ein per setup.sh installierter Agent mit launchd-Autostart.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
app="$HOME/Library/Application Support/PhoneBox/app"
backup="$app.0.9.32-original"
plist="$HOME/Library/LaunchAgents/net.oxog.phonebox.agent.plist"
label="net.oxog.phonebox.agent"

stop() {
  launchctl bootout "gui/$(id -u)/$label" 2>/dev/null || true
  pkill -x PhoneBoxAgent 2>/dev/null || true
  # bootout returns before launchd has let go of the service; bootstrap fails until it has
  for _ in $(seq 20); do launchctl print "gui/$(id -u)/$label" >/dev/null 2>&1 || break; sleep 0.5; done
}
start() {
  for _ in 1 2 3; do launchctl bootstrap "gui/$(id -u)" "$plist" 2>/dev/null && return 0; sleep 1; done
  launchctl bootstrap "gui/$(id -u)" "$plist"
}

if [ "${1:-}" = "--restore" ]; then
  [ -d "$backup" ] || { echo "Keine Sicherung unter $backup." >&2; exit 1; }
  stop; rm -rf "$app"; cp -R "$backup" "$app"; start
  echo "Original-Agent wiederhergestellt."; exit 0
fi

dotnet_home="${DOTNET_ROOT:-$(brew --prefix dotnet@10)/libexec}"
export DOTNET_ROOT="$dotnet_home" PATH="$dotnet_home:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1

out="$(mktemp -d)"; trap 'rm -rf "$out"' EXIT
dotnet publish "$root/agent/PhoneBox.Agent" -c Release -f net10.0 -r osx-arm64 --self-contained true \
  -p:PublishSingleFile=true -o "$out" --nologo -v q

[ -d "$backup" ] || cp -R "$app" "$backup"   # einmalig: der Original-Agent
stop
cp -R "$out/." "$app/"
chmod +x "$app/PhoneBoxAgent"
codesign --force --sign - "$app/PhoneBoxAgent" >/dev/null 2>&1 || true
start
echo "StreamDESK-Agent installiert und gestartet: http://127.0.0.1:8765"
