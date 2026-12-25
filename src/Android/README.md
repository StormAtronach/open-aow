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

## Install and add the game files

1. Install the APK and start OpenAoW once. It creates its folders and says that the files are missing.
2. Copy the contents of an installed game (the GOG release is the reference) into the `game` folder,
   so that `game/Release/Release.hss` exists:

   ```sh
   adb push "Age of Wonders/." /sdcard/Android/data/io.github.int19h.openaow/files/game/
   ```

3. Start OpenAoW again.

Saves, settings and `openaow.log` are in the `user` folder beside `game`. Android deletes both
folders when the application is uninstalled.
