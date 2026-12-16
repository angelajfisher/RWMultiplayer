#!/bin/bash
# Rebuilds "RimWorld Multiplayer.app" from the current Steam "RimWorld.app".
#
# Run this after EVERY Steam update to RimWorld. The Multiplayer app is a
# separate, ad-hoc re-signed copy, so Steam never updates it. A stale copy
# runs an old game binary that can look for Data/ and Mods/ in a different
# place than the new build ships them (1.7.5041 moved the data root from
# beside the .app to inside it), which black-screens at startup with
# "Could not find parent node named BuildingBase" errors in Player.log.
#
# The old copy is moved to a backup folder, not deleted.
set -euo pipefail

GAME_DIR="$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"
SOURCE="$GAME_DIR/RimWorld.app"
DEST="$GAME_DIR/RimWorld Multiplayer.app"
BACKUP_ROOT="${BACKUP_ROOT:-$HOME/Library/Application Support/RimWorld-Multiplayer-app-backups}"

if [ ! -d "$SOURCE" ]; then echo "RimWorld.app was not found at $SOURCE"; exit 1; fi
if pgrep -f "RimWorld( Multiplayer)?\.app/Contents/MacOS/RimWorld" >/dev/null 2>&1; then
  echo "RimWorld is running. Quit it first, then run this again."; exit 1
fi

WORK="$(mktemp -d "${TMPDIR:-/tmp}/rimworld-mp.XXXXXXXX")"
trap 'rm -rf "$WORK"' EXIT
cp -cR "$SOURCE" "$WORK/RimWorld.app"

PB=/usr/libexec/PlistBuddy
PLIST="$WORK/RimWorld.app/Contents/Info.plist"
$PB -c 'Set :CFBundleIdentifier local.rimworld.multiplayer' "$PLIST"
$PB -c 'Set :CFBundleDisplayName RimWorld Multiplayer' "$PLIST"
$PB -c 'Set :CFBundleName RimWorld Multiplayer' "$PLIST"
NET='Multiplayer uses your local network to find and connect to nearby games.'
if $PB -c 'Print :NSLocalNetworkUsageDescription' "$PLIST" >/dev/null 2>&1; then
  $PB -c "Set :NSLocalNetworkUsageDescription $NET" "$PLIST"
else
  $PB -c "Add :NSLocalNetworkUsageDescription string $NET" "$PLIST"
fi
if $PB -c 'Print :NSAppSleepDisabled' "$PLIST" >/dev/null 2>&1; then
  $PB -c 'Set :NSAppSleepDisabled true' "$PLIST"
else
  $PB -c 'Add :NSAppSleepDisabled bool true' "$PLIST"
fi

# Fresh Mach-O UUID per architecture, then ad-hoc re-sign.
cp "$WORK/RimWorld.app/Contents/MacOS/RimWorld" "$WORK/apphost"
/usr/bin/python3 - "$WORK/apphost" <<'PY'
import struct, sys, uuid
from pathlib import Path
p = Path(sys.argv[1]); data = bytearray(p.read_bytes())
if int.from_bytes(data[:4], 'big') != 0xcafebabe:
    raise SystemExit('Unexpected game executable format; stopped.')
count = int.from_bytes(data[4:8], 'big'); changed = 0
for i in range(count):
    base = int.from_bytes(data[16 + 20*i:20 + 20*i], 'big')
    if int.from_bytes(data[base:base+4], 'little') != 0xfeedfacf:
        raise SystemExit('Unexpected Mach-O format; stopped.')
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
/usr/bin/codesign --force --sign - --identifier local.rimworld.multiplayer --timestamp=none "$WORK/apphost"
/usr/bin/codesign --verify "$WORK/apphost"
cp "$WORK/apphost" "$WORK/RimWorld.app/Contents/MacOS/RimWorld.new"
mv "$WORK/RimWorld.app/Contents/MacOS/RimWorld.new" "$WORK/RimWorld.app/Contents/MacOS/RimWorld"

# The game looks for Mods/ next to Data/, i.e. inside the app on 1.7.5041+.
# Point it at the real Mods folder so one set of mods serves both apps.
mkdir -p "$GAME_DIR/Mods"
rm -rf "$WORK/RimWorld.app/Mods"
ln -s "../Mods" "$WORK/RimWorld.app/Mods"

if [ -e "$DEST" ]; then
  mkdir -p "$BACKUP_ROOT"
  STAMP="$(date +%Y%m%d-%H%M%S)"
  mv "$DEST" "$BACKUP_ROOT/RimWorld Multiplayer.app.$STAMP"
  echo "Old copy moved to: $BACKUP_ROOT/RimWorld Multiplayer.app.$STAMP"
fi
mv "$WORK/RimWorld.app" "$DEST"
echo "Rebuilt $DEST from $(cat "$SOURCE/Version.txt" 2>/dev/null)."
echo "Launch RimWorld through Steam as usual."
