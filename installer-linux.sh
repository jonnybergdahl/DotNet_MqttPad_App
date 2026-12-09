#!/bin/bash
set -e

# ------------------------------
# Make the Linux installers: an AppImage, a .deb (Debian, Ubuntu, Raspberry Pi OS) and an .rpm (Fedora)
# ------------------------------
# Runs on Linux, x64 or arm64, for either runtime. It downloads the tools it needs (nfpm, appimagetool and
# the AppImage runtime) into publish/linux/tools, at fixed versions, and checks them against their checksums.

# Configuration
RUNTIME="${1:-linux-x64}"          # 64-bit PCs; pass linux-arm64 for ARM (e.g. Raspberry Pi with a 64-bit OS)
OUTPUT_DIR="publish/linux"
APP_NAME="MqttPad"
APP_ID="it.bergdahl.mqttpad"
PACKAGE_NAME="mqttpad"
PROJECT_FILE="src/Bergdahl.MqttPad.App/Bergdahl.MqttPad.App.csproj"

NFPM_VERSION="2.49.0"
APPIMAGETOOL_VERSION="1.9.1"
APPIMAGE_RUNTIME_VERSION="20251108"

cd "$(dirname "$0")"
ROOT="$(pwd)"

if [ "$(uname -s)" != "Linux" ]; then
    echo "❌ installer-linux.sh runs on Linux. On a Mac, publish-linux.sh makes the app folder and a tarball."
    exit 1
fi

# appimagetool needs file; the rest comes with most distros.
for tool in curl file sha256sum; do
    if ! command -v $tool > /dev/null; then
        echo "❌ installer-linux.sh needs $tool: on Debian or Ubuntu, sudo apt install $tool"
        exit 1
    fi
done

case "$RUNTIME" in
    linux-x64)   ARCH="x86_64";  NFPM_ARCH="amd64" ;;
    linux-arm64) ARCH="aarch64"; NFPM_ARCH="arm64" ;;
    *) echo "❌ Unknown runtime $RUNTIME: use linux-x64 or linux-arm64"; exit 1 ;;
esac
case "$(uname -m)" in
    x86_64)        HOST_ARCH="x86_64";  NFPM_HOST="x86_64" ;;
    aarch64|arm64) HOST_ARCH="aarch64"; NFPM_HOST="arm64" ;;
    *) echo "❌ Can't build on $(uname -m)"; exit 1 ;;
esac

VERSION=$(dotnet msbuild "$PROJECT_FILE" -getProperty:Version)
# The release date in the AppStream metadata: the date of the commit, or today outside a git checkout.
DATE=$(git log -1 --format=%cs 2>/dev/null || date +%F)
BASE_NAME="$APP_NAME-$VERSION-$RUNTIME"

# ------------------------------
# Tools
# ------------------------------
TOOLS="$ROOT/$OUTPUT_DIR/tools"
mkdir -p "$TOOLS"

# download <url> <file> <sha256>
download() {
    if [ ! -f "$2" ] || ! echo "$3  $2" | sha256sum --check --status; then
        echo "⬇️ Downloading $(basename "$2")..."
        curl -fsSL -o "$2.part" "$1"
        echo "$3  $2.part" | sha256sum --check --status || { echo "❌ Checksum mismatch for $1"; rm -f "$2.part"; exit 1; }
        mv "$2.part" "$2"
    fi
}

declare -A NFPM_SHA=(
    [x86_64]="2afaa5ffb5e3493402e31e7c67a5a1fb42133e3f66fc315ca0051934125561c7"
    [arm64]="d4eee71839e92c68cbd3b101640bad32d2856fc551acae0635be9118e48c9d9c"
)
declare -A APPIMAGETOOL_SHA=(
    [x86_64]="ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0"
    [aarch64]="f0837e7448a0c1e4e650a93bb3e85802546e60654ef287576f46c71c126a9158"
)
declare -A RUNTIME_SHA=(
    [x86_64]="2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d"
    [aarch64]="00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444"
)

NFPM_TAR="$TOOLS/nfpm_${NFPM_VERSION}_Linux_$NFPM_HOST.tar.gz"
download "https://github.com/goreleaser/nfpm/releases/download/v$NFPM_VERSION/$(basename "$NFPM_TAR")" \
    "$NFPM_TAR" "${NFPM_SHA[$NFPM_HOST]}"
tar -xzf "$NFPM_TAR" -C "$TOOLS" nfpm
NFPM="$TOOLS/nfpm"

APPIMAGETOOL="$TOOLS/appimagetool-$APPIMAGETOOL_VERSION-$HOST_ARCH.AppImage"
download "https://github.com/AppImage/appimagetool/releases/download/$APPIMAGETOOL_VERSION/appimagetool-$HOST_ARCH.AppImage" \
    "$APPIMAGETOOL" "${APPIMAGETOOL_SHA[$HOST_ARCH]}"
chmod +x "$APPIMAGETOOL"

APPIMAGE_RUNTIME="$TOOLS/runtime-$APPIMAGE_RUNTIME_VERSION-$ARCH"
download "https://github.com/AppImage/type2-runtime/releases/download/$APPIMAGE_RUNTIME_VERSION/runtime-$ARCH" \
    "$APPIMAGE_RUNTIME" "${RUNTIME_SHA[$ARCH]}"

# ------------------------------
# The app, and the files to install
# ------------------------------
./publish-linux.sh "$RUNTIME"

STAGE="$ROOT/$OUTPUT_DIR/stage-$RUNTIME"
rm -rf "$STAGE"
echo "📦 Putting the files together in $STAGE..."

mkdir -p "$STAGE/opt"
cp -a "$OUTPUT_DIR/$RUNTIME" "$STAGE/opt/$PACKAGE_NAME"
# .NET's runtime pack has files with mode 0744. Give everything the usual modes: only the programs are executable.
find "$STAGE/opt/$PACKAGE_NAME" -type d -exec chmod 755 {} +
find "$STAGE/opt/$PACKAGE_NAME" -type f -exec chmod 644 {} +
chmod 755 "$STAGE/opt/$PACKAGE_NAME/$APP_NAME" "$STAGE/opt/$PACKAGE_NAME/createdump"

SHARE="$STAGE/usr/share"
install -Dm644 "assets/linux/$APP_ID.desktop" "$SHARE/applications/$APP_ID.desktop"
mkdir -p "$SHARE/metainfo"
sed -e "s/\$VERSION/$VERSION/g" -e "s/\$DATE/$DATE/g" "assets/linux/$APP_ID.metainfo.xml" \
    > "$SHARE/metainfo/$APP_ID.metainfo.xml"
for icon in assets/linux/icons/*.png; do
    size=$(basename "$icon" .png)
    install -Dm644 "$icon" "$SHARE/icons/hicolor/${size}x${size}/apps/$APP_ID.png"
done
install -Dm644 assets/app-icon.svg "$SHARE/icons/hicolor/scalable/apps/$APP_ID.svg"
install -Dm644 LICENSE "$SHARE/doc/$PACKAGE_NAME/copyright"

# ------------------------------
# .deb and .rpm
# ------------------------------
for packager in deb rpm; do
    echo "📦 Making $BASE_NAME.$packager..."
    rm -f "$OUTPUT_DIR/$BASE_NAME.$packager"
    (cd "$STAGE" && VERSION="$VERSION" NFPM_ARCH="$NFPM_ARCH" \
        "$NFPM" package --config "$ROOT/assets/linux/nfpm.yaml" --packager $packager --target "$ROOT/$OUTPUT_DIR/$BASE_NAME.$packager")
done

# ------------------------------
# AppImage
# ------------------------------
echo "📦 Making $BASE_NAME.AppImage..."
APPDIR="$ROOT/$OUTPUT_DIR/AppDir-$RUNTIME"
rm -rf "$APPDIR"
mkdir -p "$APPDIR/usr/lib"
cp -a "$STAGE/opt/$PACKAGE_NAME" "$APPDIR/usr/lib/$PACKAGE_NAME"
cp -a "$STAGE/usr/share" "$APPDIR/usr/share"
cp "assets/linux/$APP_ID.desktop" "$APPDIR/$APP_ID.desktop"
cp assets/linux/icons/256.png "$APPDIR/$APP_ID.png"
ln -s "$APP_ID.png" "$APPDIR/.DirIcon"
cat > "$APPDIR/AppRun" <<EOF
#!/bin/sh
HERE="\$(dirname "\$(readlink -f "\$0")")"
exec "\$HERE/usr/lib/$PACKAGE_NAME/$APP_NAME" "\$@"
EOF
chmod +x "$APPDIR/AppRun"

# appimagetool is an AppImage itself; extracting it instead of mounting it works without FUSE, such as in Docker.
rm -f "$OUTPUT_DIR/$BASE_NAME.AppImage"
APPIMAGE_EXTRACT_AND_RUN=1 ARCH="$ARCH" "$APPIMAGETOOL" --no-appstream --runtime-file "$APPIMAGE_RUNTIME" \
    "$APPDIR" "$OUTPUT_DIR/$BASE_NAME.AppImage"

rm -rf "$APPDIR"

echo ""
echo "✅ Installers complete!"
echo "📦 AppImage: $OUTPUT_DIR/$BASE_NAME.AppImage"
echo "📦 Debian, Ubuntu, Raspberry Pi OS: $OUTPUT_DIR/$BASE_NAME.deb"
echo "📦 Fedora: $OUTPUT_DIR/$BASE_NAME.rpm"
echo "▶️ To install:"
echo "   chmod +x $BASE_NAME.AppImage and run it, or"
echo "   sudo apt install ./$BASE_NAME.deb, or"
echo "   sudo dnf install ./$BASE_NAME.rpm"
