# OpenAoW

A source port of Age of Wonders (1999, version 1.36) to C# on .NET, built from the recovered
Delphi 3 source of the game. Desktop first, including Linux, with mobile platforms planned after
the desktop release.

The port ships none of the game's files. It needs a copy of the original game (the GOG release
is the reference) and reads its images, sounds, dictionaries, maps and saves in place.

State: the translated game plays on Windows and Linux, and the idiomatic rewrite is under way.
`docs/design.md` holds the decisions, `docs/specs/` the specifications, `docs/milestones.md` the
order of work and `docs/process.md` how the work is done. The .NET solution is under `src/`.

The plan has two stages. The first translates the recovered source mechanically and proves the
result against the rebuilt original, turn for turn on seeded games and pixel for pixel on rendered
frames. The second rewrites the translated tree into idiomatic C# piece by piece, with the same
oracle after every step.

License: GNU General Public License version 3 (`LICENSE`). The license covers the port's own code
and documents, not the original game's files, which the port never contains.

## .NET SDK

The build needs the .NET SDK 11.0.100 or a later 11.0 release. `global.json` pins 11.0.100
with `rollForward` set to `latestFeature`, so a later 11.0 patch or feature band also satisfies
it. Preview and release-candidate SDKs do not satisfy it, and neither does an SDK from another
major. `dotnet` then stops with "A compatible .NET SDK was not found".

Install the SDK for Windows, Linux and macOS from Microsoft's download page:
<https://dotnet.microsoft.com/download/dotnet/11.0>

On Linux, Microsoft documents the distribution packages and the package feeds at
<https://learn.microsoft.com/en-us/dotnet/core/install/linux>. The feeds are published at
<https://packages.microsoft.com/>.

On Linux and macOS, the install script is `dotnet-install.sh`
(<https://dot.net/v1/dotnet-install.sh>). Microsoft documents the script, including how to put
`dotnet` on `PATH`, at
<https://learn.microsoft.com/en-us/dotnet/core/install/linux-scripted-manual>.
The script defaults to the long-term support SDK. 11.0 is a Standard Term Support release, so
pass `--channel 11.0`:

```sh
./dotnet-install.sh --channel 11.0
```

List the installed SDKs:

```sh
dotnet --list-sdks
```

The build accepts an entry for 11.0.100 or a later 11.0 release. A preview or release-candidate
line does not count.

## Native libraries

The music player, libopenmpt, comes from vcpkg and is built from source on first use, never
checked in. `vcpkg.json` pins it. From the repository root, once:

```sh
vcpkg install
```

This writes `vcpkg_installed/`, which the build copies next to the game. Visual Studio ships
vcpkg (`VC\vcpkg\vcpkg.exe` under its install directory), and on Linux the vcpkg checkout
works the same way with the `x64-linux-dynamic` triplet. Without the libraries the game builds and
runs silent.

On macOS, specify the triplet explicitly:

```sh
vcpkg install --triplet arm64-osx-dynamic    # Apple Silicon
vcpkg install --triplet x64-osx-dynamic      # Intel Mac
```

## Build output

Build and publish output stays in `artifacts/` at the repository root. A build writes nothing under `src/`.

| Output | Path |
| --- | --- |
| Assemblies | `artifacts/bin/<Project>/<configuration>/` |
| Intermediate files | `artifacts/obj/<Project>/<configuration>/` |
| Publish | `artifacts/publish/<Project>/<configuration>/` |
| Package | `artifacts/package/<configuration>/` |

`<Project>` is the project file name without `.csproj`. `<configuration>` is `debug` or `release`. The package folder has no project name. Every project of one configuration writes its package into that one folder.

Publish the game, then run that build:

```sh
dotnet publish src/Aow -c Release
dotnet artifacts/publish/Aow/release/Aow.dll --game-root <install directory>
```

## Running

```sh
dotnet run -c Release --project src/Aow -- --game-root <install directory> [--scale 2] [--fullscreen] [--mute]
```

`play.cmd` on Windows and `./play.sh` on Linux and macOS run that command from the repository
root, whatever the current directory, and pass every argument through.

```sh
play.cmd --game-root <install directory> [--scale 2] [--fullscreen] [--mute]
./play.sh --game-root <install directory> [--scale 2] [--fullscreen] [--mute]
```

`dotnet run` builds the Debug configuration by default, with optimizations off. Debug is for
development.

On Windows, `--game-root` is the directory of the installed game. A GOG install and any other
install both work.

Saves and settings go to a separate user directory, never into the install:
`%LOCALAPPDATA%\OpenAoW` on Windows, `$XDG_DATA_HOME/openaow` (by default
`~/.local/share/openaow`) on Linux, and `~/Library/Application Support/OpenAoW` on macOS.
`--user-data <directory>` picks another one.

## Linux

The game ships as a Windows installer. On GOG, the game page has "Download offline backup game
installers", which gives `setup_age_of_wonders_1.36.0053_(22161).exe` (version 1.36.0053,
185 MB).

Install the `innoextract` package (Debian, Ubuntu, Fedora and Arch). Unpack the installer with
the file name quoted. The parentheses are shell syntax.

```sh
innoextract -d ~/Games/AgeOfWonders "setup_age_of_wonders_1.36.0053_(22161).exe"
```

The output folder is the game root. `AoW.exe` sits at its top level. innoextract also writes
installer extras beside the game (`app/`, `commonappdata/`, `tmp/` and `__redist/`). The port
ignores them. `--exclude-temp` leaves out the temporary files in `tmp/`. The other extras remain.
`--gog` changes nothing for this installer.

SDL3 comes with the `ppy.SDL3-CS` package. For music, install the distribution's libopenmpt
(`libopenmpt0` on Debian and Ubuntu) or build it with vcpkg as above. The game loads
`libopenmpt.so.0`.

`./play.sh` runs that command from the repository root and passes every argument through.

```sh
dotnet run -c Release --project src/Aow -- --game-root ~/Games/AgeOfWonders [--scale 2] [--fullscreen] [--mute]
./play.sh --game-root ~/Games/AgeOfWonders [--scale 2] [--fullscreen] [--mute]
```

Under WSL with WSLg and systemd, `/run/user/1000` has no `wayland-0` socket and `/tmp/.X11-unix`
is empty, so SDL finds no display. X11 works after linking WSLg's socket:

```sh
sudo mkdir -p /tmp/.X11-unix && sudo ln -sf /mnt/wslg/.X11-unix/X0 /tmp/.X11-unix/X0
DISPLAY=:0 SDL_VIDEO_DRIVER=x11 dotnet run -c Release --project src/Aow -- --game-root "/mnt/c/GOG Games/Age of Wonders"
```

Over WSLg's Wayland socket (`XDG_RUNTIME_DIR=/mnt/wslg/runtime-dir`) the game runs but its window
does not appear yet (#54).

## macOS

The game ships as the same Windows installer. On GOG, the game page has "Download offline backup
game installers", which gives `setup_age_of_wonders_1.36.0053_(22161).exe` (version 1.36.0053,
185 MB).

Install innoextract, then unpack the installer with the file name quoted. The parentheses are
shell syntax.

```sh
brew install innoextract
innoextract -d ~/Games/AgeOfWonders "setup_age_of_wonders_1.36.0053_(22161).exe"
```

The output folder is the game root, with `AoW.exe` at the top level. `--exclude-temp` leaves out
the temporary files in `tmp/`. The port ignores the installer extras (`app/`, `commonappdata/`,
`tmp/` and `__redist/`). `--gog` changes nothing for this installer.

SDL3 comes with the `ppy.SDL3-CS` package. For music, build libopenmpt with the triplet under
Native libraries.

`./play.sh` runs that command from the repository root and passes every argument through.

```sh
dotnet run -c Release --project src/Aow -- --game-root ~/Games/AgeOfWonders [--scale 2] [--fullscreen] [--mute]
./play.sh --game-root ~/Games/AgeOfWonders [--scale 2] [--fullscreen] [--mute]
```
