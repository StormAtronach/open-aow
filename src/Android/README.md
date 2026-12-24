# OpenAoW for Android (experimental)

This project wraps the game in one Android activity. SDL owns the window, the sound and the input,
as on the desktop. The APK holds no game files.

State: the game starts and plays on a device. There is no on-screen keyboard and no music library
yet.

| gesture | mouse |
|---|---|
| tap | left click |
| two taps | double click |
| tap and hold | right button, until the finger lifts |
| drag | drag with the left button |
| hold at the edge of the screen | scroll the map |

## Build

```sh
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
