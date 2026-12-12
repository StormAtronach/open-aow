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
