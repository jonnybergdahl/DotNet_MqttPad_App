#!/bin/bash
set -e

# ------------------------------
# Make the app icons from app-icon.svg
# ------------------------------
# Needs rsvg-convert (librsvg) and ImageMagick; iconutil comes with macOS.
# Run it again after changing app-icon.svg, and commit the files it writes.

cd "$(dirname "$0")"

SOURCE="app-icon.svg"
APP_ASSETS="../src/Bergdahl.MqttPad.App/Assets"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

echo "🎨 Making icons from $SOURCE..."

# Windows: the exe and window icon, in the sizes Windows asks for.
for size in 16 20 24 32 40 48 64 128 256; do
    rsvg-convert -w $size -h $size "$SOURCE" -o "$WORK/win-$size.png"
done
magick "$WORK"/win-{16,20,24,32,40,48,64,128,256}.png "$APP_ASSETS/app-icon.ico"

# README and docs.
rsvg-convert -w 256 -h 256 "$SOURCE" -o "app-icon.png"

# macOS: the artwork is 824 of 1024 pixels with a transparent margin, like other Mac app icons.
ICONSET="$WORK/MqttPad.iconset"
mkdir "$ICONSET"
for size in 16 32 128 256 512; do
    for scale in 1 2; do
        pixels=$((size * scale))
        art=$((pixels * 824 / 1024))
        name="icon_${size}x${size}"
        [ $scale -eq 2 ] && name="${name}@2x"
        rsvg-convert -w $art -h $art "$SOURCE" -o "$WORK/art.png"
        magick "$WORK/art.png" -background none -gravity center -extent ${pixels}x${pixels} "$ICONSET/$name.png"
    done
done
iconutil -c icns "$ICONSET" -o "MqttPad.icns"

# Linux: the hicolor theme sizes, for the desktop file, the packages and the AppImage. installer-linux.sh adds
# app-icon.svg as the scalable one.
LINUX_ICONS="linux/icons"
rm -rf "$LINUX_ICONS"
mkdir -p "$LINUX_ICONS"
for size in 16 24 32 48 64 128 256 512; do
    rsvg-convert -w $size -h $size "$SOURCE" -o "$LINUX_ICONS/$size.png"
done

# Windows installer (WiX): the banner at the top of most pages, and the side picture on the first and last page.
INSTALLER="../installer/windows"
grep -v '<rect' "$SOURCE" > "$WORK/art.svg"
rsvg-convert -w 44 -h 44 "$SOURCE" -o "$WORK/banner-icon.png"
magick -size 493x58 xc:white "$WORK/banner-icon.png" -geometry +440+7 -composite \
    -alpha off -type TrueColor "BMP3:$INSTALLER/banner.bmp"
rsvg-convert -w 104 -h 104 "$WORK/art.svg" -o "$WORK/dialog-art.png"
magick -size 493x312 xc:white -fill "#0093dd" -draw "rectangle 0,0 163,311" \
    "$WORK/dialog-art.png" -geometry +30+40 -composite \
    -alpha off -type TrueColor "BMP3:$INSTALLER/dialog.bmp"

echo "✅ Wrote $APP_ASSETS/app-icon.ico, app-icon.png, MqttPad.icns, the Linux icons and the installer's banner.bmp and dialog.bmp"
