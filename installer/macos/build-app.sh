#!/bin/bash
# Builds CatToolBox.app (and optionally a DMG) from src/CatToolBox.Mac.
#
#   installer/macos/build-app.sh [--version 1.2.3] [--rid osx-arm64|osx-x64] [--sign "Developer ID Application: …"] [--dmg]
#
# Steps: dotnet publish (self-contained) → bundle layout → Info.plist (version filled in) → AppIcon.icns from
# src/CatToolBox.App/Assets/app.svg → code signing → (optional) DMG. Output: publish/macos/.
#
# Signing:
#   no --sign  ad-hoc ("Sign to run locally"): fine for this Mac; Gatekeeper rejects it elsewhere, and the
#              notification / Keychain permissions may be asked again after every rebuild (the signature changes).
#   --sign ID  Developer ID with the hardened runtime and Entitlements.plist (allow-jit). Every dylib is signed with
#              the same identity (library validation). Notarize the DMG afterwards (xcrun notarytool), not done here.
#
# Run the app from publish/macos (or /Applications), not from /tmp: macOS refuses notifications to apps it cannot
# validate there.
set -euo pipefail

die() { echo "build-app.sh: $*" >&2; exit 1; }

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
VERSION="$(sed -n 's:.*<VersionPrefix>\(.*\)</VersionPrefix>.*:\1:p' "$ROOT/Directory.Build.props")"
RID="osx-$(uname -m | sed 's/x86_64/x64/')"
IDENTITY=""
DMG=false

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --rid) RID="$2"; shift 2 ;;
    --sign) IDENTITY="$2"; shift 2 ;;
    --dmg) DMG=true; shift ;;
    *) die "unknown option: $1" ;;
  esac
done
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "version must look like 1.2.3 (got '$VERSION')"
[[ "$(uname -s)" == "Darwin" ]] || die "needs macOS (swiftc, sips, iconutil, codesign)"

OUT="$ROOT/publish/macos"
APP="$OUT/CatToolBox.app"
WORK="$(mktemp -d "${TMPDIR:-/tmp}/cattoolbox-app.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT

echo "==> publish $VERSION for $RID"
dotnet publish "$ROOT/src/CatToolBox.Mac" -c Release -r "$RID" --self-contained \
  -p:Version="$VERSION" -p:TreatWarningsAsErrors=true -o "$WORK/publish" >"$WORK/publish.log" \
  || { tail -30 "$WORK/publish.log"; die "dotnet publish failed"; }
[[ -f "$WORK/publish/libCatNotify.dylib" ]] || die "libCatNotify.dylib missing from the publish output"

echo "==> bundle"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$WORK/publish/." "$APP/Contents/MacOS/"
sed "s/@VERSION@/$VERSION/g" "$ROOT/installer/macos/Info.plist" >"$APP/Contents/Info.plist"
plutil -lint "$APP/Contents/Info.plist" >/dev/null || die "Info.plist is not valid"

echo "==> icon"
ICONSET="$WORK/AppIcon.iconset"
mkdir -p "$ICONSET"
qlmanage -t -s 1024 -o "$WORK" "$ROOT/src/CatToolBox.App/Assets/app.svg" >/dev/null 2>&1 || true
[[ -f "$WORK/app.svg.png" ]] || die "could not render app.svg (qlmanage)"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$WORK/app.svg.png" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) "$WORK/app.svg.png" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

echo "==> sign"
if [[ -z "$IDENTITY" ]]; then
  codesign --force --deep --sign - "$APP"
else
  # Inside out: every Mach-O file (the executable and each dylib, Microsoft's and NuGet's included) with the same
  # identity, so library validation accepts them; then the bundle, which seals the managed .dll files as resources.
  while IFS= read -r -d '' file; do
    if file -b "$file" | grep -q '^Mach-O'; then
      codesign --force --timestamp --options runtime --entitlements "$ROOT/installer/macos/Entitlements.plist" --sign "$IDENTITY" "$file"
    fi
  done < <(find "$APP/Contents/MacOS" -type f -print0)
  codesign --force --timestamp --options runtime --entitlements "$ROOT/installer/macos/Entitlements.plist" --sign "$IDENTITY" "$APP"
fi
codesign --verify --deep --strict "$APP" || die "signature does not verify"

if $DMG; then
  echo "==> dmg"
  DMG_PATH="$OUT/CatToolBox-$VERSION-$RID.dmg"
  rm -f "$DMG_PATH"
  hdiutil create -volname "CatToolBox" -srcfolder "$APP" -ov -format UDZO "$DMG_PATH" >/dev/null
  [[ -z "$IDENTITY" ]] || codesign --force --timestamp --sign "$IDENTITY" "$DMG_PATH"
  echo "$DMG_PATH"
fi

echo "$APP"
