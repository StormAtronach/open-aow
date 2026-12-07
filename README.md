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

The supported choice is the stable SDK 11.0.100 or a later 11.0 release. `global.json` pins
11.0.100 with `rollForward` set to `latestFeature`, so a later 11.0 patch or feature band also
satisfies it. An older SDK fails that pin, and so does a preview of 11.0.100. `dotnet` then
stops with "A compatible .NET SDK was not found".

Install the SDK for Windows, Linux and macOS from Microsoft's download page:
<https://dotnet.microsoft.com/download/dotnet/11.0>

On Linux, Microsoft documents the distribution packages and the package feeds at
<https://learn.microsoft.com/en-us/dotnet/core/install/linux>. The feeds are published at
<https://packages.microsoft.com/>.

On Linux and macOS, fetch the install script, mark it executable, and run it. The script
defaults to the long-term support SDK. 11.0 is a Standard Term Support release, so the channel
is `11.0`. The last two lines put `$HOME/.dotnet` on `PATH` for the current shell. To keep that
setting for later shells, follow Microsoft's page:
<https://learn.microsoft.com/en-us/dotnet/core/install/linux-scripted-manual#set-environment-variables-system-wide>

```sh
curl -L https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
chmod +x ./dotnet-install.sh
./dotnet-install.sh --channel 11.0
export DOTNET_ROOT=$HOME/.dotnet
export PATH=$PATH:$DOTNET_ROOT:$DOTNET_ROOT/tools
```

List the installed SDKs:

```sh
dotnet --list-sdks
```

The supported entry is the stable 11.0.100 line or a later 11.0 release.

## Native libraries

The music player, libopenmpt, comes from vcpkg and is built from source on first use, never
checked in. `vcpkg.json` pins it. Each install command writes `vcpkg_installed/`, which the
build copies next to the game. Music is optional. Without the libraries the game builds and
runs silent. Every vcpkg command runs from the repository root, where `vcpkg.json` lives.

Prerequisites. Git, and the C++ toolchain vcpkg uses to build libopenmpt. On Windows, install
Visual Studio 2022 Build Tools, or Visual Studio, with the "Desktop development with C++"
workload, from <https://visualstudio.microsoft.com/downloads/>. On Linux, install the
distribution's C++ build tools. On Debian and Ubuntu the example set is `build-essential`,
`pkg-config`, `curl`, `zip`, `unzip` and `tar`. Check vcpkg's documentation for the exact
list: <https://learn.microsoft.com/en-us/vcpkg/concepts/supported-hosts>. On macOS, install
the command line tools before the clone:

```sh
xcode-select --install
```

On Windows, after the prerequisites above, clone vcpkg and bootstrap it, then install from
the repository root. Readers who already have the Visual Studio copy can run `& "<Visual Studio install directory>\VC\vcpkg\vcpkg.exe" install` instead.

```powershell
git clone https://github.com/microsoft/vcpkg
.\vcpkg\bootstrap-vcpkg.bat
.\vcpkg\vcpkg.exe install
```

On Linux, after the prerequisites above, clone vcpkg, run `bootstrap-vcpkg.sh`, and call
`vcpkg` by its path. The build copies `vcpkg_installed/x64-linux-dynamic`:

```sh
git clone https://github.com/microsoft/vcpkg
./vcpkg/bootstrap-vcpkg.sh
./vcpkg/vcpkg install --triplet x64-linux-dynamic
```

On macOS, after the prerequisites above, clone and bootstrap the same way, then name the
triplet for the machine:

```sh
git clone https://github.com/microsoft/vcpkg
./vcpkg/bootstrap-vcpkg.sh
./vcpkg/vcpkg install --triplet arm64-osx-dynamic    # Apple Silicon
./vcpkg/vcpkg install --triplet x64-osx-dynamic      # Intel Mac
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
dotnet run -c Release --project src/Aow -- --game-root "<install directory>"
```

`play.sh` and `play.cmd` run that command and pass every argument through. They change to the
repository root first. Run them by their path. From the repository root that path is `./play.sh`
or `.\play.cmd`.

```sh
./play.sh --game-root "<install directory>"
```

```bat
.\play.cmd --game-root "<install directory>"
```

From another directory, use the full path to the script. The prefix stands for your own clone
location:

```sh
"<clone directory>/play.sh" --game-root "<install directory>"
```

Flags, one per line:

- `--scale 2`
- `--fullscreen`
- `--mute`

`dotnet run` builds the Debug configuration by default, with optimizations off. Debug is for
development.

On Windows, `--game-root` is the directory of the installed game. A GOG install and any other
install both work.

Saves and settings go to a separate user directory, never into the install:
`%LOCALAPPDATA%\OpenAoW` on Windows, `$XDG_DATA_HOME/openaow` (by default
`~/.local/share/openaow`) on Linux, and `~/Library/Application Support/OpenAoW` on macOS.
`--user-data "<directory>"` picks another one.

## Linux

The game ships as a Windows installer. On GOG, the game page has "Download offline backup game
installers", which gives `setup_age_of_wonders_1.36.0053_(22161).exe` (version 1.36.0053,
185 MB).

Install the `innoextract` package (Debian, Ubuntu, Fedora and Arch). Unpack the installer with
the file name quoted. The parentheses are shell syntax. If the build number in parentheses on
your download differs from 22161, use the downloaded file name.

```sh
innoextract --exclude-temp -d ~/Games/AgeOfWonders "$HOME/Downloads/setup_age_of_wonders_1.36.0053_(22161).exe"
```

The output folder is the game root. `AoW.exe` sits at its top level. `--exclude-temp` leaves
`tmp/` out entirely. The port ignores the remaining extras (`app/`, `commonappdata/` and
`__redist/`). `--gog` changes nothing for this installer.

SDL3 comes with the `ppy.SDL3-CS` package. For music, install the distribution's libopenmpt
(`libopenmpt0` on Debian and Ubuntu) or build it with vcpkg under Native libraries, after
the prerequisites there. The game loads `libopenmpt.so.0`.

From the repository root, `./play.sh` runs that command. The script changes to the repository
root first. From any other directory, pass the full path to `play.sh`, as under Running.

```sh
dotnet run -c Release --project src/Aow -- --game-root ~/Games/AgeOfWonders
```

```sh
./play.sh --game-root ~/Games/AgeOfWonders
```

Flags, one per line:

- `--scale 2`
- `--fullscreen`
- `--mute`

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

This macOS route has not been tested end to end yet.

Homebrew is a prerequisite. Install it with the command from <https://brew.sh>:

```sh
/bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"
```

On Apple Silicon, the same shell then needs:

```sh
eval "$(/opt/homebrew/bin/brew shellenv)"
```

Intel Macs install Homebrew under `/usr/local` and need nothing further. The installer prints
the same next steps.

Install innoextract, then unpack the installer with the file name quoted. The parentheses are
shell syntax. If the build number in parentheses on your download differs from 22161, use the
downloaded file name.

```sh
brew install innoextract
innoextract --exclude-temp -d ~/Games/AgeOfWonders "$HOME/Downloads/setup_age_of_wonders_1.36.0053_(22161).exe"
```

The output folder is the game root, with `AoW.exe` at the top level. `--exclude-temp` leaves
`tmp/` out entirely. The port ignores the remaining extras (`app/`, `commonappdata/` and
`__redist/`). `--gog` changes nothing for this installer.

SDL3 comes with the `ppy.SDL3-CS` package. For music, build libopenmpt with the triplet under
Native libraries, after the prerequisites there.

From the repository root, `./play.sh` runs that command. The script changes to the repository
root first. From any other directory, pass the full path to `play.sh`, as under Running.

```sh
dotnet run -c Release --project src/Aow -- --game-root ~/Games/AgeOfWonders
```

```sh
./play.sh --game-root ~/Games/AgeOfWonders
```

Flags, one per line:

- `--scale 2`
- `--fullscreen`
- `--mute`
