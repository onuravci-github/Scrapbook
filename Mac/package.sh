#!/bin/bash
# Builds Scrapbook.app for Apple Silicon and Intel and packs it (run on a Mac):  Mac/package.sh [output folder]
# Result: Scrapbook-<version>-Mac-<arm64|x64>.dmg (for people) and .zip + .sha256 (for the in-app update).
#
# SIGN_ID         name of a code-signing certificate. Without one the app is signed "ad hoc": every version is then a new app to macOS, and
#                 it asks again for the microphone and the Keychain after each update. Always use the same certificate.
# NOTARY_PROFILE  with an Apple "Developer ID Application" certificate: the name saved by "xcrun notarytool store-credentials".
#                 Turns on what Apple asks for and has the app checked by Apple, so it opens without a warning.
#
# Google Drive backup needs the OAuth client at build time (CREAPS_GOOGLE_OAUTH or ../_Brand, see GoogleClient.targets).
set -euo pipefail
cd "$(dirname "$0")"
out="${1:-../Dist/Mac}"; mkdir -p "$out"; out="$(cd "$out" && pwd)"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ../Scrapbook.csproj | head -1)
[ -n "$version" ] || { echo "no version found in Scrapbook.csproj" >&2; exit 1; }
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT

# icon in all sizes from the 512 px picture
mkdir "$work/Scrapbook.iconset"
for s in 16 32 128 256; do
  sips -z $s $s ../Assets/Scrapbook-512.png --out "$work/Scrapbook.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) ../Assets/Scrapbook-512.png --out "$work/Scrapbook.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
cp ../Assets/Scrapbook-512.png "$work/Scrapbook.iconset/icon_512x512.png"
iconutil -c icns "$work/Scrapbook.iconset" -o "$work/Scrapbook.icns"

# only for notarization: Apple's hardened runtime, and what .NET (compiling while running) and voice notes need under it
cat > "$work/entitlements.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>com.apple.security.cs.allow-jit</key><true/>
  <key>com.apple.security.device.audio-input</key><true/>
</dict></plist>
PLIST

if [ -n "${NOTARY_PROFILE:-}" ] && [ -z "${SIGN_ID:-}" ]; then echo "NOTARY_PROFILE needs SIGN_ID" >&2; exit 1; fi
sign() {  # sign <file or app> [more options, used for notarization only]
  local what="$1"; shift
  if [ -n "${NOTARY_PROFILE:-}" ]; then codesign --force --options runtime --timestamp -s "$SIGN_ID" "$@" "$what"
  else codesign --force -s "${SIGN_ID:--}" "$what"; fi
}

for arch in arm64 x64; do
  dotnet publish Scrapbook.Mac.csproj -c Release -r osx-$arch --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o "$work/$arch" -nologo -v quiet
  app="$work/pack-$arch/Scrapbook.app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/en.lproj" "$app/Contents/Resources/tr.lproj"
  cp -R "$work/$arch/" "$app/Contents/MacOS/"
  cp "$work/Scrapbook.icns" "$app/Contents/Resources/"; sed "s/@VERSION@/$version/g" Info.plist > "$app/Contents/Info.plist"
  # Turkish permission texts (English ones are in Info.plist; an empty en.lproj file makes macOS see both languages)
  echo '/* English texts: Info.plist */' > "$app/Contents/Resources/en.lproj/InfoPlist.strings"
  cat > "$app/Contents/Resources/tr.lproj/InfoPlist.strings" <<'TR'
NSMicrophoneUsageDescription = "Scrapbook, Kaydet'e bastığında mikrofonla sesli not kaydeder.";
NSDocumentsFolderUsageDescription = "Defterin Belgeler/Scrapbook klasöründe durur.";
NSDesktopFolderUsageDescription = "Scrapbook, masaüstünden bir sayfaya koyduğun dosyaları açar.";
NSDownloadsFolderUsageDescription = "Scrapbook, İndirilenler klasöründen bir sayfaya koyduğun dosyaları açar.";
TR
  plutil -lint "$app/Contents/Info.plist" "$app/Contents/Resources/tr.lproj/InfoPlist.strings"
  chmod +x "$app/Contents/MacOS/Scrapbook"
  # libraries first, then the app around them (Apple Silicon needs at least an ad-hoc signature)
  while IFS= read -r -d '' f; do
    if [ "$f" != "$app/Contents/MacOS/Scrapbook" ] && file -b "$f" | grep -q 'Mach-O'; then sign "$f"; fi
  done < <(find "$app/Contents/MacOS" -type f -print0)
  sign "$app" --entitlements "$work/entitlements.plist"
  codesign --verify --strict --deep "$app"
  if [ -n "${NOTARY_PROFILE:-}" ]; then
    ditto -c -k --keepParent "$app" "$work/notary-$arch.zip"
    xcrun notarytool submit "$work/notary-$arch.zip" --keychain-profile "$NOTARY_PROFILE" --wait
    xcrun stapler staple "$app"   # fails if Apple refused the app, and with it this script
  fi
  name="Scrapbook-$version-Mac-$arch"
  ditto -c -k --keepParent "$app" "$out/$name.zip"
  (cd "$out" && shasum -a 256 "$name.zip" > "$name.zip.sha256")
  ln -s /Applications "$work/pack-$arch/Applications"
  # hdiutil sometimes answers "Resource busy" on build machines while the system looks into the new image: try again
  for try in 1 2 3 4 5 6 7 8; do
    if hdiutil create -ov -volname "Scrapbook $version" -size "$(( $(du -sm "$work/pack-$arch" | cut -f1) * 5 / 4 + 60 ))m" -srcfolder "$work/pack-$arch" -format UDZO "$out/$name.dmg"; then break; fi
    if [ "$try" = 8 ]; then echo "The disk image could not be made" >&2; exit 1; fi
    sleep $((try * 3))
  done
done
ls -lh "$out"
