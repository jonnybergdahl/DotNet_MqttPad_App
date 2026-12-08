#!/bin/bash
set -e

# ------------------------------
# Publish MqttPad for Windows as one MqttPad.exe
# ------------------------------
# Runs on a Mac (or Linux). On Windows, installer-windows.ps1 makes the same exe, and the MSI.

# Configuration
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"
OUTPUT_DIR="./publish/windows"     # Output folder
RUNTIME="${1:-win-x64}"            # Windows 64-bit; pass win-arm64 for ARM devices (e.g. Surface)
CONFIGURATION="Release"
APP_NAME="MqttPad"

cd "$(dirname "$0")"

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)
TARGET_DIR="$OUTPUT_DIR/$RUNTIME"

echo "🚀 Publishing $APP_NAME $VERSION for Windows ($RUNTIME)..."

# Clean previous build
dotnet clean "$PROJECT_FILE" -c "$CONFIGURATION"
rm -rf "$TARGET_DIR"

# Publish one exe, with the .NET runtime included so nothing else needs to be installed
dotnet publish "$PROJECT_FILE" \
    -c "$CONFIGURATION" \
    -r "$RUNTIME" \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:EnableCompressionInSingleFile=true \
    -p:DebugType=none \
    -o "$TARGET_DIR"

# Debug symbols that come with SkiaSharp and HarfBuzz
rm -f "$TARGET_DIR/"*.pdb

echo ""
echo "✅ Publish complete!"
echo "📂 Output folder: $TARGET_DIR"
echo "▶️ To run on Windows:"
echo "   $APP_NAME.exe"
