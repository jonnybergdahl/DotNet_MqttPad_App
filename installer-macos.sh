#!/bin/bash

set -e

# ------------------------------
# Make the macOS installer: a disk image with MqttPad.app and a shortcut to Applications
# ------------------------------

# Configuration
RUNTIME="${1:-osx-arm64}"          # Apple Silicon by default; pass osx-x64 for Intel Macs
OUTPUT_DIR="./publish/macos"
APP_NAME="MqttPad"
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"

cd "$(dirname "$0")"

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)
DMG_FILE="$OUTPUT_DIR/$APP_NAME-$VERSION-$RUNTIME.dmg"
VOLUME_NAME="$APP_NAME $VERSION"

# Make MqttPad.app
./publish-macos.sh "$RUNTIME"

echo "💿 Making $DMG_FILE..."
WORK="$(mktemp -d)"
trap 'hdiutil detach "$WORK/mount" -quiet 2>/dev/null || true; rm -rf "$WORK"' EXIT

# What the disk image shows: the app and a shortcut to drag it to
mkdir "$WORK/contents"
cp -R "$OUTPUT_DIR/$APP_NAME.app" "$WORK/contents/"
ln -s /Applications "$WORK/contents/Applications"

# A writable image first, to give the volume the app icon, then a compressed read-only one
hdiutil create -quiet -volname "$VOLUME_NAME" -srcfolder "$WORK/contents" -fs HFS+ -format UDRW -ov "$WORK/rw.dmg"
mkdir "$WORK/mount"
hdiutil attach -quiet -nobrowse -noautoopen -mountpoint "$WORK/mount" "$WORK/rw.dmg"
cp assets/MqttPad.icns "$WORK/mount/.VolumeIcon.icns"
SetFile -c icnC "$WORK/mount/.VolumeIcon.icns"
SetFile -a C "$WORK/mount"
hdiutil detach -quiet "$WORK/mount"

rm -f "$DMG_FILE"
hdiutil convert -quiet "$WORK/rw.dmg" -format UDZO -imagekey zlib-level=9 -o "$DMG_FILE"

echo ""
echo "✅ Installer complete!"
echo "💿 Disk image: $DMG_FILE"
echo "▶️ To install: open it and drag $APP_NAME to Applications"
