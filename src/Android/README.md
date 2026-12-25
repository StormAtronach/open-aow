# OpenAoW for Android (experimental)

This project wraps the game in one Android activity. SDL owns the window, the sound and the input,
as on the desktop. The APK holds no game files.

State: the game starts and plays on a device.

| gesture | mouse |
|---|---|
| tap | left click |
| two taps | double click |
| tap and hold | right button, until the finger lifts |
| drag on the map | scroll the map |
| drag on a list or a text | scroll it |
| drag elsewhere, such as on a scroll bar | drag with the left button |
| hold at the edge of the screen | scroll the map |
| pinch | zoom the whole screen, up to four times |
| drag with two fingers | move the zoomed view, and the map when the view is at its end |

A tap in a text field opens the on-screen keyboard. Back is Escape.

## Build

```sh
src/Android/build-openmpt.sh "$ANDROID_NDK_HOME"   # the music library, once
dotnet workload install android
dotnet build src/Android -c Release
```

The project is not in `OpenAow.slnx`, because it needs the android workload. The workflow
`.github/workflows/android.yml` builds the APK on every push to the `android` branch.

The Android SDK, a JDK from 21 to 25 and their folders go into the build as
`-p:AndroidSdkDirectory=...` and `-p:JavaSdkDirectory=...` where .NET does not find them. The
versions are the ones that the workload names: platform `android-37.0`, build tools `37.0.0` and
NDK `27.2.12479018`. `android sdk install` of Google's `android` tool installs them.

## Install and add the game files

Install the APK and start OpenAoW. It asks for the Windows installer from GOG or a zip file of an
installed game, unpacks it, and starts the game. `src/Ios/README.md` says more about the import.

The game fills the screen at a whole scale near the phone's pixel density, 720 by 360 at scale 3 on
a Pixel 3.

Saves, settings and `openaow.log` are in the `user` folder beside `game`. Android deletes both
folders when the application is uninstalled.
