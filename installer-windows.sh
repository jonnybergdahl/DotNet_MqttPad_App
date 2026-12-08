#!/bin/bash
set -e

# ------------------------------
# Make the Windows installer: MqttPad-<version>-<runtime>.msi
# ------------------------------
# Runs on Windows in Git Bash: WiX, which builds the MSI, only runs on Windows.
# The WiX tools come from NuGet when the installer project is built; nothing else needs to be installed.

# Configuration
RUNTIME="${1:-win-x64}"            # Windows 64-bit; pass win-arm64 for ARM devices (e.g. Surface)
OUTPUT_DIR="./publish/windows"
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"
INSTALLER_PROJECT="installer/windows/MqttPad.Installer.wixproj"

cd "$(dirname "$0")"

case "$RUNTIME" in
    win-x64) PLATFORM="x64" ;;
    win-arm64) PLATFORM="arm64" ;;
    *) echo "❌ Unknown runtime $RUNTIME: use win-x64 or win-arm64"; exit 1 ;;
esac

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)

# Make MqttPad.exe
./publish-windows.sh "$RUNTIME"

echo "📦 Making the MSI for $RUNTIME..."
BUILD_DIR="$OUTPUT_DIR/msi-$RUNTIME"
rm -rf "$BUILD_DIR"
dotnet build "$INSTALLER_PROJECT" \
    -c Release \
    -p:MqttPadVersion="$VERSION" \
    -p:MqttPadRuntime="$RUNTIME" \
    -p:InstallerPlatform="$PLATFORM" \
    -o "$BUILD_DIR"

# WiX may put the MSI in a folder per language; keep only the MSI
MSI_FILE="$OUTPUT_DIR/MqttPad-$VERSION-$RUNTIME.msi"
find "$BUILD_DIR" -name "*.msi" -exec mv {} "$MSI_FILE" \;
rm -rf "$BUILD_DIR"

echo ""
echo "✅ Installer complete!"
echo "📦 MSI: $MSI_FILE"
echo "▶️ To install: double-click it, or run msiexec /i $(basename "$MSI_FILE")"
