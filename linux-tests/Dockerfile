# Linux image for the test command in the repository README.
# The base is the published .NET SDK 11.0.100 image, pinned by the digest of
# its multi-arch manifest list. global.json asks for this SDK.
# The image OS is Ubuntu 26.04.1.
FROM mcr.microsoft.com/dotnet/sdk:11.0.100@sha256:df45bb838cf806ad4436aac1bf2246187824dd6b87c7c6d08b35238a33a57112

# SDL3 is the library shipped in the ppy.SDL3-CS package. That build links
# only libm and libc, so this image does not install a second SDL.
# libopenmpt and the codecs it links come from Ubuntu at the versions below.
# Those pins name the five packages. Dependencies of those packages come from
# the Ubuntu archive at image build time and have no version pin.
# The repository vcpkg manifest remains how a developer builds libopenmpt
# on the host. This image uses the distribution packages so the build does
# not compile native code.
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        libmpg123-0t64=1.33.3-2 \
        libogg0=1.3.6-2 \
        libvorbis0a=1.3.7-3build2 \
        libvorbisfile3=1.3.7-3build2 \
        libopenmpt0t64=0.8.4-1 \
    && rm -rf /var/lib/apt/lists/*
