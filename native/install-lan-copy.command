#!/bin/bash
set -euo pipefail
GAME_DIR="$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"
SOURCE="$GAME_DIR/RimWorld.app"
DEST="$GAME_DIR/RimWorld-LAN.app"
WRAPPER="$GAME_DIR/launch-rimworld-lan.sh"
if [ ! -d "$SOURCE" ]; then echo "RimWorld.app was not found at $SOURCE"; exit 1; fi
if [ -e "$DEST" ]; then echo "RimWorld-LAN.app already exists; no changes were made."; exit 1; fi
if [ -e "$WRAPPER" ]; then echo "LAN launcher already exists; no changes were made."; exit 1; fi
WORK="$(mktemp -d "${TMPDIR:-/tmp}/rimworld-lan.XXXXXXXX")"
trap 'rm -rf "$WORK"' EXIT
cp -cR "$SOURCE" "$WORK/RimWorld.app"
PLIST="$WORK/RimWorld.app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c 'Set :CFBundleIdentifier local.rimworld.lantest' "$PLIST"
/usr/libexec/PlistBuddy -c 'Set :CFBundleDisplayName RimWorld LAN' "$PLIST"
if /usr/libexec/PlistBuddy -c 'Print :NSLocalNetworkUsageDescription' "$PLIST" >/dev/null 2>&1; then
  /usr/libexec/PlistBuddy -c 'Set :NSLocalNetworkUsageDescription Multiplayer uses your local network to find and connect to nearby games.' "$PLIST"
else
  /usr/libexec/PlistBuddy -c 'Add :NSLocalNetworkUsageDescription string Multiplayer uses your local network to find and connect to nearby games.' "$PLIST"
fi
cp "$WORK/RimWorld.app/Contents/MacOS/RimWorld" "$WORK/apphost"
/usr/bin/python3 - "$WORK/apphost" <<'PY'
import struct, sys, uuid
from pathlib import Path
p = Path(sys.argv[1]); data = bytearray(p.read_bytes())
if int.from_bytes(data[:4], 'big') != 0xcafebabe:
    raise SystemExit('Unexpected game executable format; installation stopped.')
count = int.from_bytes(data[4:8], 'big'); changed = 0
for i in range(count):
    base = int.from_bytes(data[16 + 20*i:20 + 20*i], 'big')
    if int.from_bytes(data[base:base+4], 'little') != 0xfeedfacf:
        raise SystemExit('Unexpected Mach-O format; installation stopped.')
    command_count = int.from_bytes(data[base+16:base+20], 'little'); pos = base + 32
    for _ in range(command_count):
        cmd, size = struct.unpack_from('<II', data, pos)
        if size < 8 or pos + size > len(data): raise SystemExit('Invalid Mach-O command.')
        if cmd == 0x1b:
            data[pos+8:pos+24] = uuid.uuid4().bytes; changed += 1
        pos += size
if changed != count: raise SystemExit('Could not assign a unique UUID to each architecture.')
p.write_bytes(data)
PY
/usr/bin/codesign --force --sign - --identifier local.rimworld.lantest --timestamp=none "$WORK/apphost"
/usr/bin/codesign --verify "$WORK/apphost"
cp "$WORK/apphost" "$WORK/RimWorld.app/Contents/MacOS/RimWorld.new"
mv "$WORK/RimWorld.app/Contents/MacOS/RimWorld.new" "$WORK/RimWorld.app/Contents/MacOS/RimWorld"
cp -cR "$WORK/RimWorld.app" "$DEST"
cat > "$WRAPPER" <<'SH'
#!/bin/bash
set -e
GAME_DIR="$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"
if [ "$#" -gt 0 ]; then shift; fi
cd "$GAME_DIR"
exec /usr/bin/arch -arm64 "$GAME_DIR/RimWorld-LAN.app/Contents/MacOS/RimWorld" "$@"
SH
chmod +x "$WRAPPER"
echo "Installed the separate LAN app. In Steam RimWorld Properties > General > Launch Options, enter:"
echo '"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/launch-rimworld-lan.sh" %command%'
echo "Launch through Steam and allow Local Network access when asked."
