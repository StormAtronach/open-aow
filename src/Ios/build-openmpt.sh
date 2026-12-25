#!/usr/bin/env bash
# Builds libopenmpt for iOS devices and the arm64 simulator into artifacts/openmpt/openmpt.xcframework.
# The version is the one that vcpkg.json's baseline gives the desktop.
set -euo pipefail
version=libopenmpt-0.8.7
commit=11363ff11ba021b1cf1533da17d9fdf20c8d883c
minimum=17.0
root=$(cd "$(dirname "$0")/../.." && pwd)
output=$root/artifacts/openmpt
if [ -e "$output/openmpt.xcframework" ]; then
  echo "Delete $output/openmpt.xcframework first. This script replaces no result." >&2
  exit 1
fi
# The source stays in artifacts, so that a second run needs no download.
source=$output/source
if [ ! -d "$source" ]; then
  git clone --quiet --depth 1 --branch "$version" https://github.com/OpenMPT/openmpt "$source"
fi
# A clone that was stopped leaves a part of the source.
if [ "$(git -C "$source" rev-parse HEAD)" != "$commit" ] || ! git -C "$source" diff --quiet HEAD; then
  echo "The source is not complete or not $version. Delete $source and run this again." >&2
  exit 1
fi
cd "$source"

frameworks=()
for sdk in iphoneos iphonesimulator; do
  target=arm64-apple-ios$minimum
  if [ "$sdk" = iphonesimulator ]; then target=$target-simulator; fi
  flags="-target $target -isysroot $(xcrun --sdk "$sdk" --show-sdk-path)"
  options=(CONFIG=clang "CC=$(xcrun --sdk "$sdk" --find clang) $flags" "CXX=$(xcrun --sdk "$sdk" --find clang++) $flags"
    "LD=$(xcrun --sdk "$sdk" --find clang++) $flags" "AR=$(xcrun --sdk "$sdk" --find ar)"
    DYNLINK=0 SHARED_LIB=0 STATIC_LIB=1 EXAMPLES=0 OPENMPT123=0 TEST=0
    NO_ZLIB=1 NO_MPG123=1 NO_OGG=1 NO_VORBIS=1 NO_VORBISFILE=1 NO_PORTAUDIO=1 NO_PORTAUDIOCPP=1 NO_PULSEAUDIO=1 NO_SDL2=1 NO_FLAC=1 NO_SNDFILE=1)
  make "${options[@]}" clean > /dev/null
  make -j"$(getconf _NPROCESSORS_ONLN)" "${options[@]}" bin/libopenmpt.a

  framework=$output/$sdk/openmpt.framework
  mkdir -p "$framework"
  # An application bundle takes a dynamic library only inside a framework.
  xcrun --sdk "$sdk" clang++ -target "$target" -isysroot "$(xcrun --sdk "$sdk" --show-sdk-path)" -dynamiclib -Wl,-force_load,bin/libopenmpt.a \
    -install_name @rpath/openmpt.framework/openmpt -o "$framework/openmpt"
  cat > "$framework/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleExecutable</key>
	<string>openmpt</string>
	<key>CFBundleIdentifier</key>
	<string>org.openmpt.libopenmpt</string>
	<key>CFBundleInfoDictionaryVersion</key>
	<string>6.0</string>
	<key>CFBundleName</key>
	<string>openmpt</string>
	<key>CFBundlePackageType</key>
	<string>FMWK</string>
	<key>CFBundleShortVersionString</key>
	<string>${version#libopenmpt-}</string>
	<key>CFBundleVersion</key>
	<string>${version#libopenmpt-}</string>
	<key>MinimumOSVersion</key>
	<string>$minimum</string>
</dict>
</plist>
PLIST
  frameworks+=(-framework "$framework")
done

xcodebuild -create-xcframework "${frameworks[@]}" -output "$output/openmpt.xcframework"
cp LICENSE "$output/"
