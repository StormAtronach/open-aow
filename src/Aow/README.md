# Aow

The game starts the 77 layout modules in AoW.dpr order, creates MainForm (Delphi TMainForm), loads
RELEASE.HSS and draws the title scene through General.Manager and SdlDisplayController (Delphi TSdlDC). The title
playlist plays Songs/TITLE.IT through libopenmpt and SDL audio. The SDL window presents a streaming RGB555 texture with
integer scaling. Alt+Enter toggles desktop fullscreen.

```
dotnet run --no-build --project src/Aow -- --game-root "<path to Age of Wonders install>" --scale 1
```

Pass `--game-root PATH` or set the `AOW_GAME_ROOT` environment variable to the installed game
directory. Without either (unless `--single-directory PATH` is given), the host exits with an error.

Files and typed JSON settings go to the user data directory. `--user-data PATH`
selects that directory. `--single-directory PATH` selects one directory for both
layers. `--fullscreen` and `--windowed` each override the saved display mode for that
run. A forced run that the player does not touch writes neither the mode nor the
size. Alt+Enter and Apply in the video options still save the mode and the size.
Passing `--fullscreen` and `--windowed` together is refused.

On a touch screen a tap is a left click and a finger that stays down is the right button. One finger
scrolls the map or a list, and drags with the left button elsewhere. Two fingers zoom the whole
picture up to four times and move it. The zoom stays when the mouse is used next, and it ends when
two fingers pinch until the whole picture shows again.

`--min-size WIDTHxHEIGHT` sets the smallest game image of the window, in game pixels. The
window starts at that size, and no resize makes it smaller. Without the switch it is 640x480,
the original's. The smallest value is 320x200 and the largest is 16384x16384. It has no effect in full screen, so pass `--windowed` with it when the saved
mode is full screen. Below 640x480 parts of some screens are cut off, because the original
laid them out for that size.

`--target-device NAME` starts the game as it looks on a device, for a test on the desktop. It
sets the defaults of three other switches, and each of those switches wins over it when it is
passed too:

| Name | `--min-size` | `--scale` | Mode |
|---|---|---|---|
| `iphone-15-pro` | 734x372 | 3 | `--windowed` |
| `ipad-mini-6` | 1133x744 | 2 | `--windowed` |
| `pixel-3` | 720x360 | 3 | `--windowed` |

734x372 is the part of the iPhone's landscape screen that the camera and the home indicator
leave free, in points. Scale 3 draws one game pixel per point. 1133x744 is the whole landscape
screen of the iPad mini, 2266 by 1488 pixels, also with one game pixel per point. 720x360 is the whole landscape
screen of the Pixel 3, 2160 by 1080 pixels, at scale 3. That phone has no notch, and a game can
hide the system bars.

The windows are 2202 by 1116, 2266 by 1488 and 2160 by 1080 pixels. On a desktop without room for
them the game takes the largest scale that fits, as for `--scale`, and the image keeps its size
in game pixels. An unknown name ends the game with the
list of the known names. The mode of the device applies to that run only, as `--windowed` does.

`--no-vsync` presents without waiting for the vertical blank, which the `Video/VSync`
setting 0 also does. Vsync is on by default.

`--mute` sets the SDL stream gain to zero before playback starts. Automated checks
use this option and the dummy audio driver. Music and sound effect volume, enabled
flags and quality come from the Sound settings. Quality zero disables audio. The
four active presets retain the original rates, channel counts and bit depths.
The native libopenmpt library and its codecs are copied from vcpkg_installed next
to the game at build time. A missing library logs a message and leaves music silent.
The intro video stand-in follows the missing-codec path into the title scene.

Automated rendering uses the headless presenter. It initializes neither SDL video
nor audio and writes tightly packed, top-down RGB555LE rows plus JSON metadata.
The title reference numbers presentations, including the initial paint of the
cleared back surface. Presentation 60 contains title scene update 59.

```text
dotnet run --no-build --project src/Aow -- --mute --game-root "<path to Age of Wonders install>" --fixture title-60 --fixtures "<path to fixtures manifest>" --out "<output directory>"
dotnet run --no-build --project src/Aow -- --mute --game-root "<path to Age of Wonders install>" --smoke-test --fixtures "<path to fixtures manifest>"
dotnet run --no-build --project src/Aow -- --mute --game-root "<path to Age of Wonders install>" --verify --source-root "<path to recovered Delphi source>"
```

`--fixture` and `--smoke-test` require `--fixtures PATH` (or the `AOW_FRAME_FIXTURES` environment
variable).

The fixture mode reads its dimensions, pointer, seed, clock and registry inputs
from the TOML file. It currently accepts title scenes. Scripted map and tactical
fixtures remain outside this milestone. The selected frame is recorded through
the same display controller and frame loop as the interactive run.

`--verify` includes memory-only display and presenter checks. `--verify-sdl`
exercises SDL with its dummy video driver and hidden window.
