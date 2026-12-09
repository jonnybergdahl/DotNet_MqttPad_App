#!/bin/bash
set -e

# ------------------------------
# Publish MqttPad for Linux as a folder with everything it needs
# ------------------------------
# Runs on Linux or a Mac. installer-linux.sh turns the folder into an AppImage, a .deb and an .rpm.

# Configuration
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"
OUTPUT_DIR="./publish/linux"       # Output folder
RUNTIME="${1:-linux-x64}"          # 64-bit PCs; pass linux-arm64 for ARM (e.g. Raspberry Pi with a 64-bit OS)
CONFIGURATION="Release"
APP_NAME="MqttPad"

cd "$(dirname "$0")"

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)
TARGET_DIR="$OUTPUT_DIR/$RUNTIME"
TAR_FILE="$OUTPUT_DIR/$APP_NAME-$VERSION-$RUNTIME.tar.gz"

echo "🚀 Publishing $APP_NAME $VERSION for Linux ($RUNTIME)..."

# Clean previous build
dotnet clean "$PROJECT_FILE" -c "$CONFIGURATION"
rm -rf "$TARGET_DIR" "$TAR_FILE"

# Publish, with the .NET runtime included so nothing else needs to be installed
dotnet publish "$PROJECT_FILE" \
    -c "$CONFIGURATION" \
    -r "$RUNTIME" \
    --self-contained true \
    -p:UseAppHost=true \
    -p:DebugType=none \
    -o "$TARGET_DIR"

# Debug symbols that come with SkiaSharp and HarfBuzz
rm -f "$TARGET_DIR/"*.pdb
chmod +x "$TARGET_DIR/$APP_NAME"

# A tarball to copy to another computer, with the files in an MqttPad folder
tar -czf "$TAR_FILE" -C "$OUTPUT_DIR" --transform "s|^$RUNTIME|$APP_NAME|" "$RUNTIME" 2>/dev/null \
    || tar -czf "$TAR_FILE" -C "$OUTPUT_DIR" -s "|^$RUNTIME|$APP_NAME|" "$RUNTIME"

echo ""
echo "✅ Publish complete!"
echo "📂 Output folder: $TARGET_DIR"
echo "🗜️ Tarball: $TAR_FILE"
echo "▶️ To run on Linux:"
echo "   $TARGET_DIR/$APP_NAME"
