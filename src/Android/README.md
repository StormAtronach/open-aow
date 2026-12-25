# OpenAoW for Android

The game on SDL3 in an Android activity. SDL owns the window, the sound and the input, as on the
desktop. A first activity asks for the game files, and the APK holds none. The application, its
touch gestures and its zoom come from [StormAtronach's fork](https://github.com/StormAtronach/open-aow).

This version ran in an emulator of a Pixel 3 with Android 12. The import of the game files, loading
a game, the map, the menus and Back work there. What is missing or not tested:

- This version has not run on a real phone or tablet. The fork's version plays on a device.
- A tactical battle by touch, the zoom, the on-screen keyboard and the sound are not tested.
- On a phone some windows are cut off at the bottom, because the original made them for 480 rows.
  On a Pixel 3 the name field of the save window is one of the hidden parts.

GitHub builds an APK when a push to the main branch changes this project, the platform project or
the icon. The workflow also runs by hand.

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

The project is not in `OpenAow.slnx`, because it needs the android workload. The workflow is
`.github/workflows/android.yml`.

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
