#!/bin/bash

set -e

# ------------------------------
# Publish MqttPad for macOS as MqttPad.app
# ------------------------------

# Configuration
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"
OUTPUT_DIR="./publish/macos"       # Output folder
RUNTIME="${1:-osx-arm64}"          # Apple Silicon by default; pass osx-x64 for Intel Macs
CONFIGURATION="Release"
APP_NAME="MqttPad"

cd "$(dirname "$0")"

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)
BUILD_DIR="$OUTPUT_DIR/build-$RUNTIME"
APP_DIR="$OUTPUT_DIR/$APP_NAME.app"
ZIP_FILE="$OUTPUT_DIR/$APP_NAME-$VERSION-$RUNTIME.zip"

echo "🚀 Publishing $APP_NAME $VERSION for macOS ($RUNTIME)..."

# Clean previous build
dotnet clean "$PROJECT_FILE" -c "$CONFIGURATION"
rm -rf "$BUILD_DIR" "$APP_DIR" "$ZIP_FILE"

# Publish, with the .NET runtime included so nothing else needs to be installed
dotnet publish "$PROJECT_FILE" \
    -c "$CONFIGURATION" \
    -r "$RUNTIME" \
    --self-contained true \
    -p:UseAppHost=true \
    -o "$BUILD_DIR"

# Put it in an app bundle
echo "📦 Making $APP_NAME.app..."
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources"
cp -R "$BUILD_DIR/" "$APP_DIR/Contents/MacOS/"
rm -f "$APP_DIR/Contents/MacOS/"*.pdb
cp assets/MqttPad.icns "$APP_DIR/Contents/Resources/"
sed "s/\$VERSION/$VERSION/g" assets/Info.plist > "$APP_DIR/Contents/Info.plist"
rm -rf "$BUILD_DIR"

# Sign it ad hoc, which Apple Silicon needs to run it. It isn't notarized, so on another Mac the first
# start needs System Settings > Privacy & Security > Open Anyway.
codesign --force --deep --sign - "$APP_DIR"

# A zip to copy to another Mac
ditto -c -k --keepParent "$APP_DIR" "$ZIP_FILE"

echo ""
echo "✅ Publish complete!"
echo "📂 App: $APP_DIR"
echo "🗜️ Zip: $ZIP_FILE"
echo "▶️ To run the app:"
echo "   open $APP_DIR"
echo "   or drag it to /Applications"
