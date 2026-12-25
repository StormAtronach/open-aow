#!/usr/bin/env bash
# Builds libopenmpt for 64-bit ARM Android into artifacts/openmpt. The argument is the NDK folder.
# The version is the one that vcpkg.json's baseline gives the desktop.
set -euo pipefail
ndk=${1:?usage: build-openmpt.sh NDK_FOLDER}
version=libopenmpt-0.8.7
commit=11363ff11ba021b1cf1533da17d9fdf20c8d883c
root=$(cd "$(dirname "$0")/../.." && pwd)
# The source stays in artifacts, so that a second run needs no download.
source=$root/artifacts/openmpt/source
if [ ! -d "$source" ]; then
  git clone --quiet --depth 1 --branch "$version" https://github.com/OpenMPT/openmpt "$source"
fi
cd "$source"
test "$(git rev-parse HEAD)" = "$commit"
cp build/android_ndk/Android.mk build/android_ndk/Application.mk .
# The C++ runtime goes into the library, so that the APK needs no second one.
"$ndk/ndk-build" -j"$(getconf _NPROCESSORS_ONLN)" NDK_PROJECT_PATH=. APP_BUILD_SCRIPT=./Android.mk NDK_APPLICATION_MK=./Application.mk \
  APP_ABI=arm64-v8a APP_PLATFORM=android-26 APP_STL=c++_static NDK_DEBUG=0

mkdir -p "$root/artifacts/openmpt/arm64-v8a"
cp libs/arm64-v8a/libopenmpt.so "$root/artifacts/openmpt/arm64-v8a/"
cp LICENSE "$root/artifacts/openmpt/"
