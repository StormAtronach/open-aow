# OpenAoW for iPhone and iPad

The game on SDL3 under UIKit. The app holds no game files and asks for them at its first start.

It runs on an iPhone 15 Pro and an iPad mini 6. The import, loading and saving a game, the map, the
menus and the on-screen keyboard work by touch. What is missing or not tested:

- The sound is not tested on a device. The silent switch is meant to mute it, and a call to pause it.
- A tactical battle by touch is not tested.
- On an iPhone some windows are cut off at the bottom, because the original made them for 480 rows.

This project is not in `OpenAow.slnx`, because it needs Xcode and the `ios` workload, which
`dotnet workload install ios` adds.

Build the music library once, for devices and the simulator. It needs Xcode, and the game has no music
without it:

```sh
src/Ios/build-openmpt.sh
```

Build and install in the booted simulator:

```sh
export DOTNET_ROOT=~/.dotnet PATH=~/.dotnet:$PATH
dotnet build src/Ios -r iossimulator-arm64
xcrun simctl install booted artifacts/bin/Aow.Ios/debug_iossimulator-arm64/Aow.Ios.app
```

The simulator plays through the computer. `SIMCTL_CHILD_SDL_AUDIO_DRIVER=dummy` before
`xcrun simctl launch` runs the game without sound.

A build stops when the installed Xcode is newer than the one that the workload names. Add
`-p:ValidateXcodeVersion=false` then, as Xcode 27.3 needs with the workload 27.2.

Build for an iPhone and install it. Developer Mode is on in the phone's settings, and the keychain
holds a development certificate with a provisioning profile, which Xcode makes once for any app with
automatic signing:

```sh
dotnet build src/Ios -c Release -r ios-arm64 -p:CodesignKey="Apple Development" -p:CodesignProvision=Automatic
xcrun devicectl device install app --device UDID artifacts/bin/Aow.Ios/release_ios-arm64/Aow.Ios.app
xcrun devicectl device process launch --device UDID org.int19h.OpenAoW
```

## The game files

The app holds no game files. At its first start it asks for one of these and unpacks it into its
own storage, `Library/Application Support/GameData`:

- the Windows installer from GOG (Inno Setup 5.5.7, version 1.36.0053)
- a zip file of an installed game, also in a folder of the zip

`Aow.Platform.Import.GameDataImporter` does the work and has no iOS code. It leaves out the
original's program files. It checks the installer's checksums, and the folder appears only when all
files are complete. A file that is damaged or holds no game gives a message, and the player chooses
again. The files are not part of the phone's backup. To import again, delete the app.

For tests, copy an installed game into the simulator instead:

```sh
container=$(xcrun simctl get_app_container booted org.int19h.OpenAoW data)
mkdir -p "$container/Library/Application Support/GameData"
rsync -a --exclude '*.exe' --exclude '*.dll' --exclude '*.dpl' --exclude '*.DPL' ~/aow/ "$container/Library/Application Support/GameData/"
xcrun simctl launch --console-pty booted org.int19h.OpenAoW
```

## The player's files

Saves and e-mail games are in the app's `Documents` folder. The Files app shows it as "On My iPhone",
"OpenAoW", and a computer shows it over USB. A save that goes into its `Save` folder is in the game's
load window. The settings and the log are in `Library/Application Support/OpenAoW`, which neither of
them shows. An earlier version kept the saves there too, and the app moves them at its first start.

## Touch

| gesture | effect |
|---|---|
| tap | left click |
| two taps | double click |
| tap and hold | right button, until the finger lifts |
| drag on the map, a list or a text | scroll it |
| drag elsewhere, such as on a scroll bar | drag with the left button |
| pinch | zoom the whole screen, up to four times |
| drag with two fingers | move the zoomed view, and the map when the view is at its end |

No cursor shows for a finger or a pencil. A mouse or a trackpad has the game's cursor from its first
movement until the next touch, and the system's pointer stays hidden.

A tap in a text field opens the on-screen keyboard, and SDL moves the view up when the keyboard
covers the field.

The touch code is `TouchGestures` and `ScreenView` in `src/Platform`, from the Android work of
[StormAtronach's fork](https://github.com/StormAtronach/open-aow).

In the simulator SDL sees the computer's keyboard. The on-screen keyboard then stays hidden, and
its Backspace does nothing. This shows it anyway:

```sh
xcrun simctl spawn booted defaults write com.apple.keyboard.preferences AutomaticMinimizationEnabled -bool false
```
