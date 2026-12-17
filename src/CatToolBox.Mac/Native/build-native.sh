#!/bin/bash
# Builds a universal (arm64 + x86_64) libCatNotify.dylib for macOS 13+.
# Usage: build-native.sh <output-directory>
set -euo pipefail

die() {
  echo "build-native.sh: $*" >&2
  exit 1
}

if [[ $# -ne 1 || -z "${1}" ]]; then
  die "usage: build-native.sh <output-directory>"
fi

OUT="$1"
SRC="$(cd "$(dirname "$0")" && pwd)/CatNotify.swift"
[[ -f "$SRC" ]] || die "missing source: $SRC"

mkdir -p "$OUT" || die "cannot create output directory: $OUT"
OUT="$(cd "$OUT" && pwd)"

WORK="$(mktemp -d "${TMPDIR:-/tmp}/catnotify.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT

compile_slice() {
  local arch="$1"
  local dest="$2"
  xcrun swiftc \
    -parse-as-library \
    -emit-library \
    -warnings-as-errors \
    -O \
    -target "${arch}-apple-macos13.0" \
    -module-name CatNotify \
    -Xlinker -install_name -Xlinker @rpath/libCatNotify.dylib \
    -o "$dest" \
    "$SRC" \
    || die "swiftc failed for ${arch}"
}

compile_slice arm64 "$WORK/libCatNotify-arm64.dylib"
compile_slice x86_64 "$WORK/libCatNotify-x86_64.dylib"

lipo -create \
  "$WORK/libCatNotify-arm64.dylib" \
  "$WORK/libCatNotify-x86_64.dylib" \
  -output "$OUT/libCatNotify.dylib" \
  || die "lipo failed"

lipo -info "$OUT/libCatNotify.dylib"
