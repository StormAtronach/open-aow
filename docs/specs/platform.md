# Platform specification

State: draft, 2026-10-25. Covers the host that runs the transpiled game: process startup and the
main form's role, the window and the presenter's SDL side, input mapping, the clock, audio (music
and sound effects), the intro video, files and paths, settings in place of the registry, message
boxes, the `Application` stub, the networking transport hook, plug-ins, and the headless host.
The graphics contract the host fulfils is `graphics.md` sections 7 and 8; the loaded UI it feeds
input to is `ui-layout.md`; the RTL services it implements are `rtl-shim.md`'s `IRtlHost`. Facts
come from `src/delphi3` of the `aow` recovery repository and the original GOG install
as read on 2026-10-25. Section 7 gained the replacement primitive and the file log of milestone
9.7 on 2026-11-06 (brief 9.7-4).

## 1. Decisions

1. SDL3 through a thin binding, one window, one thread. The original runs everything on the main
   thread in a synchronous frame loop (`graphics.md` 7.2), and the host keeps that: SDL events are
   pumped where the original called `Application.ProcessMessages`, audio mixing is the only other
   thread and it never touches game state.
2. The game root is a directory the user points the port at (the GOG or CD install), or a zip of it
   on mobile. The port never writes into it: a user data directory overlays it for saves, user
   lists, e-mail folders and logs (section 7). File names are resolved case-insensitively with
   either separator, because the source spells the same directories three ways.
3. Audio is rewritten behind the original's own abstraction. `Sound.pas` already defines an
   abstract `TSoundSystem` with one backend, `GalSndS.pas` over `Galaxy.dll`; the port supplies a
   second backend, `SdlSoundSystem` (Delphi `TSdlSoundSystem`), that mixes WAV samples in C# and plays the Impulse Tracker
   songs through libopenmpt, with the Galaxy backend's volume, panning, fade and loop semantics
   (section 5).
4. The intro film plays on every platform without a native library. `INTRO.AVI` is Indeo Video 3.2
   (`IV32`), and the port decodes it with its own C# code (section 6). A missing or unreadable file
   goes on to the title scene. Nothing else in the game is video.
5. Settings replace the registry one to one: the 40 values `GameSettings` (Delphi `TAoWRegistry`) reads and writes under
   `\Software\Triumph Studios\Age of Wonders\<Section>` become entries of a settings file in the
   user data directory, keyed `Section/Name`, read and written through the shim's `Registry` (Delphi `TRegistry`)
   (`rtl-shim.md`). File associations and the DirectPlay lobby registration are no-ops.
6. The CD check and the single-instance mapping go. `CanStartGame` returns `True`; the memory check
   with it is meaningless today. The `dplobby` command line start is ignored until networking
   exists.

## 2. Startup and the main form

`AoW.dpr` (`ui-layout.md` 4.1) is transcribed as `Program.Main`: set the title, create the 77 data
modules in order, create the main form, run. `MainForm` (Delphi `TMainForm`) is the host object. It
owns the UI context (`MainForm.UI`) that holds the 77 modules (issue 196), creates it before the
modules load and disposes it last on exit. It also owns the one game engine (issue 224): after the
startup units run, `Startup.CreateEngine` creates the engine, subscribes the map-load handlers of
`City`, `BehaviorAG`, `MainAG` and `IndependentAG` and registers the game's classes, the order in
which the Delphi units did it after `AoWE` created the engine. The context carries the engine, so
the modules and the form reach it as `UI.Engine`. The headless host and the tools create the engine
the same way and pass it on. The engine objects reach it through their owners or their holder
(`design.md` section 9), so no engine global remains. Its handlers are transcribed, with the Windows parts replaced:

| handler | what it does | host replacement |
|---|---|---|
| `FormCreate` | `RegisterTacticalCombat`; client size 640 by 480; registers the lobby server; loads `RELEASE\RELEASE.HSS` (the scenario set); debug window when debug mode; `DXDC.UseVideoMemory` from detail level; window state and position from settings; sound settings from the registry (section 5.1); `DD.SetCooperativeLevel`; `InitializeSoundSystem('Galaxy', ...)` when sound quality is not 0, then music and Sfx volume; video size and mode from settings, full screen when the mode says so; `General.Manager` size from the back surface; multiplayer names from settings; `RestoreWindowLayout`; `SetCurrentDir(StartupDirectory)`; combat font | the lobby registration, `DXDC`, `WinDC` and `DD` lines fall away or address `SdlDisplayController` (Delphi `TSdlDC`) and the fullscreen flag; `InitializeSoundSystem('SDL', ...)`; the debug window becomes a log |
| `FormShow` | `ParamStr(1)`: `dplobby` starts the lobby, an existing `.asg` or `.acg` queues `DeferredSetupAction := 2` behind the title scene, else splash (demo), intro (`IntroScene.Execute`) unless debug or `Skip Intro`, else the title scene | the same, with the first argument of the port's command line as `ParamStr(1)` |
| `DisplayUpdateFrame` | the frame procedure (`graphics.md` 7.2) | transcribed |
| `DisplayMouseDown`, `DisplayMouseMove`, `DisplayMouseUp`, `DisplayDblClick`, `DisplayKeyDown`, `DisplayKeyPress` | forward to `General.Manager` (`CheckMouseDown` and the others) with modal checks | called by the event pump (section 3) |
| `DisplayResizeBackSurface`, `DisplaySurfaceDataLost`, `DisplayActivateDC`, `DisplaySwapDC` | manager size and layout reset, video mode bookkeeping | transcribed against `SdlDisplayController` |
| `FormCloseQuery` | asks the map to exit (`ExitGame(egmTerminate)`), refuses while in combat with a confirm dialog | the window close event asks the same question |
| `FormDestroy` | releases sound, saves the layout and every setting | the same on exit, except a run forced by `--fullscreen` or `--windowed` writes neither the mode nor the size unless the player chose a mode (section 8) |

Both game hosts create their `ILoggerFactory` immediately after the process safety setup, before the
culture check and every game startup step. `GlobalExceptionHandlers` then logs
unhandled exceptions and unobserved task exceptions to the console and the current run's file. The
`IRtlHost.LoggerFactory` slot travels with the other host services. Tests replace its resolution for
one asynchronous flow with `RtlHost.IsolateLoggerFactory`, which uses `AsyncLocal` and restores the
previous override on disposal.

The coded factory uses the Microsoft console provider and the port's small file provider. Options
come from code, not an `IConfiguration` binder. The console package carries
`Microsoft.Extensions.Configuration.Binder`, which stays unused. Console entries start at
Information. The file also keeps Debug entries, including the engine debug channel and hot AI loop
fallbacks. The publish check uses a self-contained deployment, not Native AOT or trimming.

`AoWEngine.StartupDirectory` defaults to `ExtractFilePath(Application.ExeName)` (`Engine.pas:8768`)
and the registry's `Startup Directory` can override it; `Root Directory` is a second registry path
the engine reads for data (`GetRootDirectory`). In the port `Application.ExeName` reports
`<game root>\AoW.exe`, so both default to the game root without touching the transpiled code, and
the two settings stay writable for a user who keeps data elsewhere.

## 3. Window, presenter and input

The window is created at the minimum image, 640 by 480 game pixels by default, times the scale the
run took (`graphics.md` 7.4),
title from `Application.Title`, resizable, with `SDL_WINDOW_HIGH_PIXEL_DENSITY` on so that the scale
counts real pixels. A resize changes the game's resolution, never the scale. `IDisplayHost`
(`graphics.md` section 8) is implemented over an `SDL_Renderer` with a streaming
XRGB8888 texture, expanded from the 555 frame. `Present` uploads and draws. `ClientSize` reports the window's
size in pixels divided by the scale when windowed, and the image size in full screen.
`PointerPosition` maps the pointer through the scale and the margin around the image, a margin point
to the nearest edge pixel (`graphics.md` 7.4). `HasFocus` is the keyboard focus flag.
`ShowSystemCursor` toggles `SDL_ShowCursor`.

The application id is `io.github.int19h.OpenAoW`. The macOS bundle identifier, the Linux desktop
file name, `StartupWMClass` and `SDL_APP_ID` all use that id. The host calls `SDL_SetAppMetadata`
and sets `SDL_APP_ID` before `SDL_Init`. The window is created hidden, the host sets the icon
from the embedded PNG, and then the host shows the window. A driver that declines the icon logs
the fact and continues. The headless host (section 10) creates no window and is unaffected.

Window tests that open an SDL window run that work in their own process. The process entry point
runs on the process main thread. SDL 3.5.0 `Cocoa_CreateDevice` returns null off that thread, and
`SDL_Init` then reports that no video device is available. xUnit 2.9 runs test methods on worker
threads, and the test host keeps its own main thread inside the runner. The same process is used
on Windows, Linux and macOS. A machine with no display skips these tests, and the skip reason
names the missing display. A set `DISPLAY` or `WAYLAND_DISPLAY` counts as a configured display,
and a configured display that fails is a failure the run shows. A display that is present and
whose video init fails is a test failure. The failure names SDL's error, the platform and whether
the caller is the process main thread.

Every window test runs through that child process. The build installs a guard in every test project
whose resolved reference closure contains `Aow.Platform`, including a reference that arrives through
another project. A project whose name ends in `.Tests` gets `IsTestProject` from
`Directory.Build.props`, and a final value that is not true fails the build. The guard runs when
`SdlDisplayHost` starts SDL video and when `SdlWindowTestHost` initializes video for the child. It
passes only on the thread that ran the child process entry point. The child records that thread
from `Main` when the entry assembly is the test assembly. An environment variable does not pass the
guard. The same guard refuses `SdlAudioOutput` in every test process, the child included, so a test
does not open an audio device. The hook accepts one install and refuses a clear or a second
install. A test call to `SDL_Init`, `SDL_InitSubSystem`, `SDL_VideoInit`, `SDL_AudioInit`,
`SDL_CreateWindow`, `SDL_CreateWindowWithProperties`, `SDL_CreatePopupWindow`,
`SDL_CreateWindowAndRenderer`, `SDL_CreateRenderer`, `SDL_CreateRendererWithProperties`,
`SDL_CreateGPURenderer`, `SDL_ShowMessageBox`, `SDL_ShowSimpleMessageBox`, `SDL_OpenAudioDevice`,
`SDL_OpenAudioDeviceStream`, `SDL_LoadObject`, `SDL_LoadFunction` or `SDL_UnloadObject` on
SDL.SDL3 in the assembly SDL3-CS is a build error outside the type
`Aow.Game.Tests.SdlWindowTestHost` in the assembly `Aow.Game.Tests`. A window-test attribute does not allow a call.

In test code outside SdlWindowTestHost, every authored DllImport and every authored LibraryImport on any declaration (methods, local functions, operators, conversion operators, and any other member) is refused unless its library and its entry point are in the allow set. The entry point is the EntryPoint argument, or else the declared method symbol name. A DllImport whose ExactSpelling is not true also matches the A and W forms of an allow-set entry. A LibraryImport matches the exact entry point. The allow set is GetCurrentThreadId and SetErrorMode on kernel32.dll, gettid and getpid and pthread_main_np on libc, GetSystemMetrics on user32.dll, and CGGetOnlineDisplayList on /System/Library/Frameworks/CoreGraphics.framework/CoreGraphics. An entry that differs in any way, including a leading underscore, an ordinal, or another library spelling, is outside the set and is refused. That underscore refusal closes the macOS binder spelling with no Mac run. A library whose text contains SDL is refused in every test, including inside SdlWindowTestHost. A ComImport attribute in System.Runtime.InteropServices on any type declaration is refused outside SdlWindowTestHost. A call to any NativeLibrary member, a call or a method reference to Marshal.GetDelegateForFunctionPointer or Marshal.GetFunctionPointerForDelegate, an invocation of an unmanaged function pointer, and an override or a call of AssemblyLoadContext.LoadUnmanagedDll or a call of LoadUnmanagedDllFromPath, are refused outside SdlWindowTestHost. Those three framework names match every carrier of that metadata name in the compilation and its reference set, so an ambiguous metadata name refuses a call on any carrier. The accepted limits are code a source generator emits, an authored file under a generated name (.g.cs, .generated.cs, .designer.cs, or an auto-generated header), an UnsafeAccessor onto a binding entry, reflection, dynamic code (Reflection.Emit, compiled expressions, a dynamically loaded assembly), and a native file renamed so that its name lacks SDL (or planted under an allow-set library name).

A managed function pointer is allowed. A library or entry name that is not a compile-time constant is not a separate limit. Every attribute argument is a compile-time constant.

A failure names
the test. When no test method is on the stack, it names the thread,
whether that thread is the process main thread, and the process id. On Windows the parent has not
recorded a main thread, and that sentence says the main thread is not known. The message says to
use `[SdlWindowFact]`. The game leaves the hook unset. A game run pays one null check at each window
and one at each audio output.

`--fullscreen` forces full screen for that run and `--windowed` forces a window. With neither
flag the saved `Display Mode` decides (section 8). The two flags together are refused. The
process prints the usage text and exits with code 1.

`--min-size WIDTHxHEIGHT` sets the minimum image, and `--target-device NAME` sets the defaults of
`--min-size`, `--scale` and the display mode from the table in `TargetDevice.All` (issue 663). An
explicit switch wins over the device. `--min-size` takes 320x200 to 16384x16384. The mode of a device counts as forced for that run, as
`--windowed` does. An unknown name or a malformed size prints the reason and the usage text, and
the process exits with code 1.

`Present` waits for the vertical blank (`SDL_SetRenderVSync` with interval 1), so a scrolled frame
never tears. The game's limiter (`graphics.md` 7.2) keeps its 33 ms target, which is two refreshes
at 60 Hz. The port's own setting `Video/VSync` (section 8) turns the wait off at 0, and
`--no-vsync` does the same for one run. A driver without vsync logs the fact and presents without it.
The headless host (section 10) has no renderer and is unaffected.

`PumpEvents` is `Application.ProcessMessages`: it drains the SDL queue and translates:

| SDL event | delivered as |
|---|---|
| mouse button down | `DisplayMouseDown(Sender, Button, Shift, X, Y)` with `mbLeft` or `mbRight` (the game tests both, 32 sites each; the middle button is ignored as the original ignored it), `Shift` with `ssLeft` or `ssRight` plus `ssShift`, `ssCtrl`, `ssAlt` from the modifier state, and `ssDouble` on the second press of a double click. A double click is a second press of the same button within the system double-click time (500 ms) and 4 pixels of the first; the VCL then sent `DblClick` before the second `MouseDown`, so the host calls `DisplayDblClick` and then `DisplayMouseDown` with `ssDouble` |
| mouse button up | `DisplayMouseUp` with the same conventions |
| mouse motion | `DisplayMouseMove(Sender, Shift, X, Y)`; when the pointer leaves the image, one `MouseMove([], -1, -1)` as the display control did |
| mouse wheel | `MouseWheel(steps, shift, x, y)` on `IDisplayEvents` at the pointer mapped through the viewport. Positive steps is a roll away from the user. A flipped wheel is corrected before the steps are counted. Fractional y accumulates until it reaches a whole step. A roll whose sign differs from the remainder clears the remainder first. A point outside the output is ignored and does not add to the remainder. This is a port addition the original does not have. `HeadlessDisplayHost.Wheel` uses the same mapper. Section 7 of `ui-layout.md` says where the wheel goes |
| key down | `DisplayKeyDown(Sender, Key, Shift)` with a Windows virtual key code. The game tests `VK_ESCAPE` (23 sites), the arrows, `VK_SPACE`, `VK_RETURN`, `VK_DELETE`, `VK_PRIOR`, `VK_NEXT` and `VK_F1`, `F3` to `F8`, `F11`, `F12`, and compares letter keys against `Ord('A')` style constants, so the mapping covers the full virtual key set: letters and digits from the SDL keycode (upper-cased ASCII), the rest from a table of SDL scancodes to `VK_*` values. Key repeat is delivered as the original received `WM_KEYDOWN` repeats |
| text input | `DisplayKeyPress(Sender, Key)` with the character converted from UTF-8 to code page 1252; a character outside the code page is dropped. The control characters the VCL delivered through `WM_CHAR` are synthesized from key down: `#13` for Return, `#8` for Backspace, `#27` for Escape, `#9` for Tab |
| window resize, focus gained or lost, close requested | `CustomDisplay.Resize` (Delphi `TCustomDisplay`), `Application.Active`, `FormCloseQuery` |

`ScrollMap` scrolls when the pointer is at the window edge and `Application.Active`; the host's
focus flag is that value. Text input is enabled while the window has focus.

## 4. Clock and pacing

`IClock.ElapsedMilliseconds` is `SDL_GetTicksNS` divided down (the original's
`GetElapsedMilliSeconds` used `QueryPerformanceCounter`); `IClock.WaitMilliseconds` sleeps with
`SDL_DelayPrecise` for all but the last 2 ms of a wait and spins the rest, which the frame limiter
of `graphics.md` 7.2 relies on. `Sleep(0)` and `Sleep(1)` in the frame procedure become a yield and
a 1 ms delay. `Now`, `Date` and `Time` do not occur in the game code; `timeGetTime` occurs only in
the editor's profiling and the DirectPlay ping (`testing.md` 3.3). The headless host's clock is fixed
(`testing.md` 3.2).

## 5. Audio

### 5.1 The contract

`Sound.pas` is transpiled: `TSampleData`, `Sample`, `TSoundSystem` (abstract), `TSongPlayer`,
`SongList` (Delphi `TSonglist`), the sample cache (`LockSampleData`, `CreateSampleData`, `PlaySample`, `PlaySampleEx`)
and the unit routines (`InitializeSoundSystem(Name, Settings)`, `ProcessSound`, `SetMusicVolume`,
`FadeMusicVolume`, `PlaySong`, `PlaySongEx`, `StopSong`, `BackupSongStatus`, `RestoreSongStatus`
and the rest). `GalSndS.pas` and `Galaxy.pas` are dropped and `TSdlSoundSystem` registers itself
under the name `'Galaxy'` as well as `'SDL'`, so the transpiled `FormCreate` finds it. The
behavior it must reproduce is the Galaxy backend's, read from `GalSndS.pas`:

| operation | Galaxy backend | port |
|---|---|---|
| `Activate(Settings)` | `glxInit`, sample volume 127, music volume 127, then `SetSoundSettings` | open the device |
| `SetSoundSettings` | output flags mono or stereo, 8 or 16 bit, high quality; `SampleVoices` (16 in the game); `SampleRate` 22050 or 44100; a 200 ms buffer with DirectSound, 20 ms without | an `SDL_AudioStream` at the requested rate and format, 16 voices, buffer about 50 ms. The four quality presets the main form builds from the `Sound Quality` setting (1: mono 8-bit 22050, 2: mono 16-bit 44100, 3: stereo 16-bit 44100, 4: stereo 16-bit 44100 high quality) are kept |
| `SetMusicVolume(V)` | clamps 0..100, scales to 0..127, applies at once unless a fade-in is pending | the same scale, applied to the song's gain |
| `SetSFXVolume(V)` | 0..100 to 0..127 | master gain of the sample voices |
| `FadeMusicVolume(Volume, Speed)`, `PlaySongEx(File, FadeOut, FadeIn, Loop)` | Galaxy ramps the music volume with a speed parameter; a song change with `FadeOut` sets the status `pssWaitingForFadeIn`, ramps the volume to 0, and `Process` starts the new song with `FadeIn` once the ramp reaches 0, restoring the saved order position with `glxControlMusic(1, Order)` | the same state machine, transcribed. The ramp speed unit of Galaxy is not documented; the port ramps linearly over `Speed` frames of its mixer callback and tunes the constant by ear against the original (section 11) |
| `PlaySong` | stops and unloads the current music, opens `BaseSoundEnginePath + FileName`, loads the module, loop flag through `glxControlMusic(3, 0 or 1)`, starts | libopenmpt: load the `.IT`, set repeat count 0 or infinite, render into the mixer |
| `BackupSongStatus`, `RestoreSongStatus` | file name, loop, volume and order position | the module's current order from libopenmpt |
| sample `Play` | panning left 0, center `$4000`, right `$7FFF`, surround `$8000`; volume `Round(V * $7FFF / 100)` or the sample's own; looped samples set the loop over the whole sample; `glxStartSample` on a free voice | a voice with the same gain and pan, surround treated as center |
| `SetVolume`, `SetPanning` on a playing sample | `glxControlSample(Voice, -1, Volume, Pan)` | adjust the voice |
| `Stop`, `GetPlaying` | voice stop and status | the same |
| `SampleData.Create(Name)` | `glxfOpen(BaseSoundEnginePath + Name)` and `glxLoadSample`: a RIFF WAV file | the WAV reader of section 5.2 |
| `CreateEx(Format, Data, Size)` | a raw PCM buffer with a `WAVEFORMATEX` | the same buffer path |
| the DirectSound buffer of `AoWIntroScene.pas` | a looping buffer beside Galaxy that the film fills, at full volume | `OpenStream(Format, Milliseconds)`, a stream in the mixer at the music volume (section 6) |

### 5.2 The assets

`Sfx\` holds 214 WAV files (59 MB): 147 stereo 16-bit 44100, 58 mono 16-bit 44100, 6 at 22050 or
odd rates (39062, 28409), 2 mono 8-bit 16000, and one stereo 8-bit 44100 file in mu-law (format tag
7). The reader accepts PCM 8 and 16 bit and mu-law, any rate, and the mixer resamples to the output
rate with linear interpolation. `Songs\` holds 24 Impulse Tracker modules (22 MB; `TITLE.IT` for the
title scene, `Combat\` for battles, `Special\Sunset.it`). The game refers to sounds by relative path
(`'Sfx\EVENTS\NEWEVENT.WAV'`, `'Sfx\Int\Pagef1.wav'`, `'Songs\Combat\Defend.IT'`) with inconsistent
case, resolved by the file service of section 7.

### 5.3 Fidelity

Music is not held to the oracle: libopenmpt's rendering of an `.IT` differs from Galaxy's in
interpolation and effects, and `../design.md` open question 4 accepts that. Sound effects are a
mix of the original samples at the original gains and pans, so their content matches up to
resampling. Neither affects the save or frame oracles.

## 6. Video

`IMAGES\SCENES\INTRO.AVI` is the only film of the game: 94 MB, 640 by 480, 15 frames per second,
2,033 frames, video `IV32` (Indeo 3.2), sound PCM stereo 16-bit at 22,050 Hz. `Video.pas` (665
lines, Video for Windows) and the DirectSound buffer of `AoWIntroScene.pas` are rewritten in
`src/Game/Video`, in C# without a native library:

| type | what it does |
|---|---|
| `AviFile` | reads the headers and the index and keeps the position of every frame and sound part. It reads one part at a time, so the film never lies in memory as a whole. A file without an index is searched from the start |
| `Indeo3Decoder`, `Indeo3Tables` | decode a frame into planes of seven-bit brightness and color difference values. They are adapted from the decoder of FFmpeg (`libavcodec/indeo3.c`, LGPL version 2.1 or later), and the planes equal FFmpeg's bit by bit over the whole film. Damaged data throws `InvalidDataException`: every read has a bound and every step of the cell tree uses up data |
| `FilmColors` | turns the planes into the 555 format of the back surface. The values are those of ITU-R BT.601, one color stands for four by four pixels, and the low bits are cut as in `PixelRemap` |
| `FilmPlayer` | the part of `TVideoPlayer` that the intro uses: the position, the sound stream, the current frame and the drawing |

`IntroScene` opens the film and plays it with half a second of black before it. Per frame it calls
`Update` and `Show`. The picture keeps its size and lies in the middle of the back surface, on the
background of the window manager. In full screen with resolution switches on, the scene is 640 by
480, so the presenter scales the film to the screen as it scales every scene. With the option off
the surface keeps the chosen display size, as in the original. A frame shows from half a frame
before its time, and the film ends at the end of the pictures or the sound, whichever is later.
Escape, the space bar and every mouse button skip it.

The sound goes through the mixer. `SoundSystem.OpenStream` returns an `ISoundStream`, a ring of five
seconds that the film fills while it plays. It plays at the music volume. A change of the volume
takes effect while the film plays, and the film is silent when the music is off (`deviations.md`
section 118). Sound quality 0 has no sound system, so the film is silent.

The sound leads the picture, also while the volume is 0: the stream reports between which two
positions the player hears it (the mixer hands out blocks of 50 ms and the output holds two of
them), the game clock moves the film between them, and the film never goes back. When the game
stops for a while, the sound plays on for up to five seconds and then waits, and the picture goes on
from the heard position. Without sound the picture jumps ahead by the pause, as in the original. An
output that takes no sound for two seconds is given up, and the film goes on silent.

A file that is missing, is no such film or cannot be opened leads to the title scene at once, with
one line in the log. Damage inside the film ends it there, with one line in the log.

The film plays only when the desktop program asks for it (`MainForm.Create` with `playIntro`), and
`Skip Intro` and debug mode are off. The tests, the frame fixtures and the headless host do not ask
for it.

## 7. Files and paths

`IRtlHost.Files` is a virtual file system with these rules:

1. Two layers: the game root (read only) and the user data directory (read and write). A read looks
   in the user layer first, then the root, so a user file shadows a shipped one of the same
   case-insensitive relative path. A write goes to the user layer, creating directories, and a
   shipped file is never written. Directory listings merge both layers. Reading, listing and
   previewing copy nothing into the user layer. On Windows the user layer defaults to
   `%LOCALAPPDATA%\OpenAoW`, on Linux `$XDG_DATA_HOME/openaow` (`~/.local/share/openaow` when the
   variable is unset or not absolute), on macOS `~/Library/Application Support/OpenAoW`
   (`SdlHost.DefaultUserDirectory`). `--user-data <dir>` picks another user directory, and
   `--single-directory <dir>` puts both layers on one directory, which is how the oracle runs
   reproduce the original's layout (`testing.md`). The Headless host layers the game root under
   the run directory. A desktop host also opens an explicitly named host file or directory outside
   both layers for reading. This covers a command-line save and the Root Directory and Startup
   Directory settings, including relative reads after SetCurrentDirectory. A relative command-line
   save first resolves against the process working directory. Reading beside the named outside
   folder, dot-dot included, stays read-only. Every mutation of that external path is refused. The
   attachment folder stays inside the user directory because Check E-mail deletes each source attachment.
2. Case-insensitive names, both separators. The source spells `Int\`, `INT\`, `Sfx\`, `Sfx\`,
   `IMAGES\SCENES\INTRO.AVI` against an install that has `Images\Scenes\Intro.avi`. The service
   resolves each path component live. Two names that differ only in case have one winner, the
   ordinal-first entry, including a lookup that spells the other name exactly. A lookup and a
   listing pick that same name. The extra listing that finds the winner runs only for a directory
   that can hold both spellings. A user entry still
   shadows a shipped entry of the same case-insensitive path. The user layer's listings are not
   cached, so a file another program creates, renames or deletes is seen on the next lookup. The
   game root's own tree is read once at startup. The SDL host and the headless host install this
   layered service, and player paths use it. PhysicalFileSystem is the default and the tool host.
   On Windows it keeps the given spelling. On other hosts the directory listing is the case
   source. The lookup does not infer case sensitivity from the operating system. File.Exists
   is true for another spelling on a case-insensitive volume, so it is not the case test. A
   case-sensitive APFS volume and a case-insensitive Linux mount both take the name the listing
   stores. An exact spelling wins. A name that matches neither exactly takes the ordinal-first
   twin. A part the listing does not hold, and a listing that fails, keeps the given spelling.
   A name compare folds to Unicode form C and then uses ordinal ignore case, so two names that
   are canonically equivalent are one name, as on APFS. The process runs with invariant
   globalization, and the runtime normalizer returns its input unchanged, so the fold is the
   Unicode 17.0.0 form C tables. Ordinal ignore case stays the case rule. Turkish dotless
   i and German sharp s follow the .NET ordinal case rule, and that rule can differ from a
   volume's own folding.
   The walk does not follow a symbolic link, so an ancestor such as /var stays the path the
   caller gave. It does not apply the layered raced-delete guards.
   On non-Windows hosts a single name part holds no backslash and no colon. The game stores its
   startup directory and its set name in Delphi form, where both characters read as separators,
   and the file service reads them as separators at open time. A folder or file with such a
   character in its name gets no support on those hosts. The shipped data holds no such names,
   and a Windows name part bars both characters already.
3. An emulated current directory. The game calls `SetCurrentDir` 20 times and `GetCurrentDir` 8
   times: to the startup directory, to `Scenario\Custom\`, `Scenario\Campaign\`, `Int\Scenes`,
   `EmailIn\`, `Songs`, and the file dialog (`AoWFileDialog`) browses with `SetCurrentDir('..')`,
   drive letters and `ExtractFileDrive`. The shim's `SetCurrentDir`, `GetCurrentDir`,
   `ExpandFileName` and `ExtractRelativePath` work on a current directory kept by the service,
   never on the process's. The drive list offered to the file dialog is one virtual drive, the
   game root, on every platform, and `ExtractFileDrive` returns its letter.
4. The directory search `IFileSystem.FindEntries` (Delphi `FindFirst` and `FindNext`, replaced by
   issue 193) returns entries in upper-cased name order (`rtl-shim.md` 3.5), merged over both
   layers, with `faDirectory` honored.
5. The directories the game uses: `Release\` (`RELEASE.HSS`, `GENERAL.PFS`), `Scenario\Custom\`,
   `Scenario\Campaign\`, `TCMaps`, `Save\` (saves and autosaves, user layer), `User\` (`.ahl` hero
   and `.ail` item lists, user layer), `EmailIn\` and `EmailOut\` (play by e-mail, user layer),
   `Images\`, `Int\`, `Dict\`, `Sfx\`, `Songs\`, `DEBUG\` (sync logs when enabled, user layer),
   `Postmortem\` (a save written after an ignored input exception, user layer, never a player save
   and never the autosave).
   The port does not scan the original's `PLUGINS` directory (section 9). `.hsm` maps and `.hss`
   sets are listed by a recursive scan
   (`HSEngine.pas:4968`) that reads each candidate's header, so every `.hsm` under the scenario
   directories is found regardless of name.
6. Mobile later: the root layer is a zip the user supplies (`../design.md`), read through the same
   interface; the listing and the case-insensitive lookup come from the archive's central directory.
7. Diagnostic logs. `openaow.log` is the current run. Creating a host factory at every game start
   shifts the previous current file to `openaow.1.log`, increments the older numbered files and
   deletes the file beyond the kept count. The factory holds an advisory lock on `openaow.lock`
   while it owns the current file. A second factory that cannot take that lock skips rollover and
   uses a unique `openaow.pid.<pid>.<guid>.log`. Rollover touches only its numbered names. The main
   lock holder removes a process log only after its owner has exited, which also releases its lock.
   A network drive that does not carry `flock` between machines is outside this guarantee. The
   process-log cleanup has that same limit. The operating system releases the lock when the owner
   closes it or exits, including a crash. The
   default count is 10 numbered files. The desktop
   directory defaults to the user data directory and the headless directory to its run directory.
   `FileLoggerSettings.Directory` and `RetainedFileCount` configure these values in code.
   `OPENAOW_LOG_DIRECTORY` overrides the directory and `OPENAOW_LOG_RETAINED_COUNT` overrides the
   count, which ranges from 0 to 100. An invalid value keeps its default and logs an Error. A
   directory or file that cannot be opened leaves console-only logging. A locked current log skips
   rollover and uses the unique process form for that process. Test, fixture and tool hosts ignore both
   environment overrides and give the file provider a separate test directory, never the playtest
   directory. The next playtest build's `play.cmd` has no `last-run.log` redirection because console
   and file logging are both active without shell redirection.
8. A name the host file system refuses is a missing file for every query. An explicitly named
   external host path instead follows the read-only input rule of point 1. `FileExists` and
   `DirectoryExists` return false for a refused name. `GetAttributes`
   returns -1. `LastWriteTime` returns null. `Enumerate` and `FindEntries` return an empty listing.
   `Layer` returns `none`. `SetCurrentDirectory` returns false and leaves the current directory. A
   read of that name, `ShareDenyWrite` included, throws `FileNotFoundException` whose text is
   `No such file`. A create or a write of a malformed name throws `IOException`, which the save
   path already handles. A create or a write of a drive letter other than the virtual drive throws
   `UnauthorizedAccessException` with the text `Unknown virtual drive.`. The save path already
   handles that exception, and the host check pins it. A query does not throw and does not log.
   OverflowException from an attribute read or a directory listing is one of those failures, and
   it keys on ownership of the node itself.
   Windows refuses the Win32 invalid file name characters,
   `?` included. A colon is a drive mark only as the second character, so `ab:c` is a refused name
   and `a:b` is drive `A:`. Linux and macOS accept `?`. .NET on those hosts refuses only NUL and
   `/` in a name part, so `:` is a real character there. Historic HFS refused `:`. APFS does not,
   and the physical service does not add that refusal. The layered service refuses a colon in a
   name part on every host, because the game reads a colon as a drive mark. `ExpandPath` stays a
   path computation. On this runtime it accepts `ab:c` and `a?b` as path text, and the query
   refusal is a separate check. A query whose walk meets a link that `RejectLink` refuses returns
   the same failure value and does not throw. `FileExists`, `DirectoryExists`, `GetAttributes`,
   `LastWriteTime`, `Layer`, `SetCurrentDirectory` and `Enumerate` follow that rule. A read or a
   write of that link still throws. `RejectLink` refuses a layer root that is itself a link, and
   a link below a layer root. It does not refuse an ancestor of the root. On macOS and on iOS,
   `/var` is a link to `/private/var`. A layer under `/var/folders` or under
   `/var/mobile/Containers` is a normal directory and is accepted. A link inside that layer is
   still refused. Windows reads the reparse bit with `GetFileAttributesW`. That one call
   returns the bit of the name itself, including a dangling link, and it does not throw. A
   missing name is not a link, and a dangling junction keeps the bit, so a lookup of a missing
   name is not a gameplay fault. Unix reads `FileSystemInfo.LinkTarget` and does not call
   `GetAttributes`. `File.GetAttributes` throws for a missing name, and a caught throw is still
   a gameplay fault, so the check does not call it. A junction stays refused. A dangling link
   at a layer root or inside a layer is refused, and the snapshot skips a dangling link inside
   the game root. The game file service keeps the stored spelling from `GetFullPath` for later
   work. The constructor compares the two roots on their canonical forms, after resolving links
   in the existing ancestors and taking the listed case. A fully qualified path that already
   lies inside a stored root spelling skips the link walk. A remainder inside the game
   root takes the spelling the install snapshot stored. A name the snapshot does not hold
   keeps the given spelling, so a link stays in the path. A remainder whose form C length
   differs from the given text is listed live, and a link stops that listing. A remainder
   inside the user directory is listed live in the same way. Any other path that enters from
   outside those stored roots is followed only until the accumulated path equals one canonical
   root, and the unconsumed parts then take the listed spelling in the same way. A link below
   the root stays in the path for the layer to refuse.
   A path derived from a stored root stays lexical. `SafeOutput.Resolve` walks to a fixed
   point. Each existing part takes the listed case, and the parts of a link target go back
   through that listing. A dangling final link resolves by its target text. More than 40 link
   steps is refused and the path is named. A cycle reaches that same bound. A path under `/var/folders` or
   `/var/mobile/Containers` comes back under `/private`. That canonical path is what makes an
   output that is the input under another name collide. On the physical
   service, `ExtractRelativePath` returns the destination unchanged when either name is refused,
   and `CreateDirectory` returns false for a refused name. A player-typed save name that expansion
   refuses shows the same file error as a failed write, the text `The file cannot be written` with
   code `E_OUTPUT`, and the dialog keeps `LastFileName`, `Directory` and the typed text. A refused
   command-line name is a missing file, so startup does not load it. On Windows, `HostRefuses`
   skips a leading `\\?\` prefix before it walks invalid characters, so an extended path to a real
   file is found. A bad character after that prefix is still refused. A stored file name on the exit prompt and on the save dialog, when expansion refuses it, stays the unexpanded name, with no postmortem and no fault mark. A stored map or campaign name on the load dialog, when expansion refuses it, stays the unexpanded name. The compare reads it as a different file and the load goes on, with no postmortem and no fault mark.

`FastLoadFileStream` (Delphi `TFastLoadFileStream`) and `TFileStream` open through the service. `DeleteFile` (4 sites: user lists,
e-mail attachments) acts on the user layer only.

Saves, maps, campaigns, the scenario set and the user lists pass through the game's file boundary
(`own-formats.md` 4.1 and 4.2), which layers two services on this one:

- Replacement. `IFileSystem.ReplaceFile(source, target)` moves a finished, closed file over its
  target in one step. The default implementation returns false. `LayeredFileSystem` resolves both
  paths in the user layer, so the move stays on one volume and replaces only the user copy, and
  `PhysicalFileSystem` moves with overwrite. A save converts, validates and serializes the
  document first, then writes the sibling temporary `<name>.openaow-tmp` through the service,
  flushes it to the disk, closes it and replaces the target. A failure at any step keeps the old
  file and removes the temporary, and a service without the primitive refuses the save, so a
  save never truncates the file it replaces. An original save in the user layer saved under its
  own name becomes an own document. A shipped file saved under its name gets a user copy that
  shadows it.
- The file log. `IFileSystem.Layer(path)` names the layer a path resolves to (`root`, `user`,
  `single` or `none` in `LayeredFileSystem`, `input` for the Headless host's command-line save),
  for logs only. `OpenAoW --file-log <path>` and the Headless host's `--file-log <path>` write one
  JSON line per open, preview, header listing, CRC read and write at the boundary, refusals
  included: the operation, the path as the engine names it, the layer, the profile and the
  caller's use, the kind, the detected format, the version, the G1 result or why it does not
  apply, the validation outcome, the error code and diagnostic, and whether a preview came from
  the session cache. Paths appear in the log and in diagnostics, never in a document.

## 8. Settings

`GameSettings` (transpiled) reads and writes these values through `rwInteger`, `rwBool`,
`rwString`, `rwRect` and `rwBinaryData` under `\Software\Triumph Studios\Age of Wonders\<Section>`:

| section | values |
|---|---|
| `General` | `Debug Mode`, `Skip Intro`, `Auto Save`, `Auto Debug Save`, `Fast Movement Enabled`, `Log Token Events`, `Language`, `Root Directory`, `Startup Directory`, `Serial number`, `D`, and the binary blocks `Classic Window Popup Events`, `Simultaneous Window Popup Events`, `Combat Resolve Mode`, `Movement Speed`; plus the generic indexed stores `General\rectangles`, `booleans`, `strings`, `integers` used by the window layout and the multiplayer names |
| `Video` | `Display Mode`, `Display Width`, `Display Height`, `Allow Resolution Switches`, `Shadows Enabled`, `Surface In VMem` |
| `Sound` | `Sound Quality`, `Music Volume`, `Sfx Volume`, `Music Enabled`, `Sound Effects Enabled`, `Use DirectSound` |
| `Workspace` | `Detail Level`, `Main Window State`, `Main Window Position`, `Map Window Position` |
| `Email` | `SMTP Server`, `POP3 Server`, `POP3 UserName`, `POP3 Password`, `Local Email Address`, `Attachment Directory`, `Check Email Frequency` |

The shim's `Registry` stores them in `settings.json` in the user layer as `Section/Name` with the
value's kind (integer, boolean, string, rectangle, bytes). A rectangle that is not four integers
is refused with the other bad settings, so a later write does not throw. A missing value reads as
the original's default, which the transpiled getters supply. `AssociateMapFiles` (file association under
`\Software\Classes`), `RegisterDPlayLobbyServer` and `GetDeveloper`'s GUID key are no-ops.
`Display Mode` 1 maps to the fullscreen flag, `Use DirectSound` is read and ignored. A mode forced
by `--fullscreen` or `--windowed` applies to that run. A forced run that the player does not touch
writes neither the mode nor the size at exit. Alt+Enter and Apply in the video options are the player
choosing a mode, the mode already on screen included, and that run writes the mode and the size.
A run with neither flag writes the mode and the size at exit. `Video/VSync`
is the port's own setting, absent from the original: missing or nonzero means vsync on (section 3).

## 9. Message boxes, plug-ins, networking, e-mail

Message boxes. `ShowMessage` has 173 call sites (AoWEPACK 105, AoW 43, AoWTCPCK 23), `MessageBox`
82 (AoWTCPCK 37, aowInt 36, AOWTools 7, AoWEPACK 2), `MessageDialog` 4. Most report exceptions or
engine errors, some are game messages (`GameSavedRStr`, `NoHeroAnswersYourCallRStr`). All go to
`IDialogService` (`rtl-shim.md`), which the desktop host implements with `SDL_ShowMessageBox`: a
modal call that blocks the game loop exactly as the VCL dialog did, returning the button for the 20
result comparisons. The headless host answers the default button and logs.

The playable SDL host catches an exception that leaves a pumped event handler. It logs the
exception at error level, writes a postmortem save under the user directory in `Postmortem`, shows
a message that names the file or says the save failed, and runs the next frame. Nothing on that
path starts the path again. The test hosts and the headless host do not catch, so a defect still
fails the run. From the first ignored exception until the process ends, the host draws a 2-pixel
flashing red border over the presented frame and outside the game surfaces, so a captured frame
does not show it. A later save in that process logs a warning that it was written after an ignored
exception.

A draw, and a per-frame call the game skips when it throws, is recorded once for each distinct
failure. The playable host tells the player once, after the frame, and the message names the log.
A draw has no postmortem and no fault border. The test hosts and the headless host do not catch.

Plug-ins. `LoadExternalPlugIns(StartupDirectory + 'PLUGINS')` scans for `.DPL` packages and loads
them with `LoadPackage`. The shipped game has no `PLUGINS` directory, and `AbilityP.dpl` in the game
root is loaded by neither executable (`data/initialization-order.json` lists 21 statically loaded
packages, AbilityP not among them). Native Delphi packages never load in the port, so it has no
package loader (#199): the startup scan of `PLUGINS`, `LoadExternalPlugIns`, the matching unload and
the package list are gone. The one built-in plug-in was `AbilityPlugin` (Delphi `TAbilityPlugIn`,
named "Abilities"), whose initialization and finalization only counted the engines that used it.
The `Plugin` (Delphi `TPlugIn`) registry and that plug-in are gone with the engine globals (issue
224). `PluginControl` (Delphi `TPlugInControl`, slot 7 of a scenario set) keeps reading and writing
the names of the plug-ins a set uses (`Release.hss` names "Abilities") and raises
`PluginMissingException` for any other name, as the original did for a set that names a package
the install lacks. `AbilityP` and `Adcpack` are outside the transpile
set. External plug-ins wait for the mod specification, which decides what replaces them (code mods,
`../design.md` section 6, data mods, or both) and how stored plug-in names map onto its modules.

Networking. The engine's transport hook is small: `RemotePlayerCommunicationControl.OnSendData(Data, Size, SystemID)` sends
a package and `ReceiveDataPackage` takes one in; `aowSetupEvents` wires both to `GDPlay` (Delphi `TGDPlay`)
(`aowDPlayComp`, 68 call sites in `AoW`, none in the rules). The host supplies a `GDPlay` stand-in
whose `GetConnections` lists the TCP/IP provider alone, as DirectPlay does on any current Windows.
The New Game window then shows "TCP Internet" and hides "IPX LAN" by the original's own logic, as
the native frames show. `Connect` and `CreateSession` return `E_FAIL`, and `ConnectProvider` tells
the player "Network play is not available in this version." through `ShowMessage`, leaving the
window as it was. This holds until `networking.md` puts a socket transport behind the same
component.

The desktop. The original's one `ShellExecute` of the game (Help, third item) opens
`http://www.ageofwonders.com`. It goes to the host's `IShellService.OpenUrl`, which the desktop
host implements with `SDL_OpenURL`. The port skips the original's switch to windowed mode before
it. The headless host and the frame fixture host record the address and open nothing, and a host
that supplies no shell service refuses the request.

E-mail play. `ims.dpl`'s `TmsSMTP`, `TmsPOP3` and `TmsMessage` components get stand-ins that load
from the form files, pending `../design.md` open question 7. The message stand-in keeps its
recipients, attachments and body as data. Every send fails. The send dialog's automated send
(mode 0 of `PbemPlayerControl.SendEmailGameCallback`) tells the player "Sending games by e-mail
(SMTP) is not available in this version." (`SmtpSender.NotAvailableText`) through `ShowMessage`,
as the networking stand-in does, and asks again for a manual send, as the original does after a
failed send. The original shows the SMTP dialog before that question. The port skips the dialog,
and no game path raises `SmtpEventLog` until open question 7 is decided. Only tests reach the SMTP
dialog, whose send says the same message and shows its failure panel. The manual send (mode 1)
saves the next seat's turn file to `EmailOut` in the user directory, and the game's "saved"
message names the host path of that file. Exit (mode 2) ends the game.

The Check E-mail dialog needs no mail service. It moves the local player's turn files from the
attachment folder to `EmailIn` (`Pop3Dialog.CheckAttachments`). The attachment folder lies inside
the user directory, whose place on each platform section 7 gives. The e-mail settings take the
folder relative to the user directory, such as `Attachments`, or as its full host path, the user
directory followed by `Attachments` (`IFileSystem.UserFolder`). The player sets the mail program
to save turn attachments there. Any other setting, an empty one included, gets one message per
opening of the dialog that names the user directory and says how to set the folder
(`Pop3Dialog.AttachmentFolderText`), and the dialog's label names the folder by its host path.

Check E-mail and the attachment folder on iOS wait for iOS host support.

A move happens whole or not at all. The game skips a file it cannot open for writing, as the
original does (AoWPOP3Dlg.pas:101), reads the file once, stages those bytes in `EmailIn` under
its own `.openaow-incoming` suffix (distinct from `FileBoundary`'s `.openaow-tmp` save
temporary), validates the staged copy, deletes the original and then gives the staged copy its
turn file name. A refused delete removes the staged copy, so the file stays where the mail
program saved it and nothing is listed or counted. A failed rename writes the bytes back to the
original name and removes the staged copy. When that write fails too, the staged copy moves to a
kept name staging never uses (`<file>.kept.asg`, with a free number when that name exists), or
stays at the staged name if that rename also fails, and the game names its place. Check E-mail
skips any later attachment whose staged name already exists, logs and shows both paths once per
dialog opening, and tells the player to move the earlier copy out of `EmailIn`.

Text shown to the player names a file by its host path (`IFileSystem.HostPath`): the place the file
is, else the place a write of it lands. A name the layered service refuses is the user-layer
place of that name. The game's own paths keep the Delphi form inside the game.

## 10. The headless host

`src/Headless` (`testing.md` 3.2) implements `IRtlHost` with a fixed clock, a null display (no
`SdlDisplayController`, `CustomDisplay` not created, `DisplayUpdateFrame` runs with `DC = nil`), a null sound
system registered under `'Galaxy'` that accepts every call, the scripted dialog service, the same
file service with both layers on the run directory, and settings from a JSON given on the command
line. It shares every line of the game and the shim with the desktop host; only the service
implementations differ. Its first-chance handler keeps the TODO, runtime-error and exception
collections and forwards every entry to the run's `openaow.log`. The former separate
`exceptions.log` stream is gone.

## 11. Done measures

- P1: the port starts from the GOG data directory on Windows and Linux, plays `TITLE.IT`, shows the
  title scene, and the frame fixture of the title scene (`graphics.md` section 9) compares equal.
- P2: the input mapping table is covered by a unit test for every virtual key the game tests and
  for the double-click synthesis.
- P3: every setting of section 8 round-trips through the shim's `Registry` with the type the
  transpiled getter expects, and a missing setting yields the default.
- P4: the file service resolves every path literal of the game code (including the 45 most frequent
  path literals surveyed from the source) against the game install tree, case-insensitively, and the current
  directory emulation passes the file dialog's browse sequence.
- P5: all 214 WAV files load and decode, all 24 songs play for five seconds without error, and the
  fade state machine passes a unit test transcribed from `GalSndS.pas`.
- P6: the intro film plays with its sound, its frames equal those of FFmpeg's decoder, and a missing
  or damaged file leads to the title scene. The tests cover the parts with small films made in memory
  and the installed film.

## 12. Open points

1. The Galaxy fade speed unit. Settled by ear against the original (title music fade on game
   start) once the port runs.
2. Settled. The port has its own decoder for the intro film (section 6), so it needs no FFmpeg.
3. Settled. The mouse wheel and the remembered file-dialog sort order are port additions. Section 7 of `ui-layout.md` describes the routing. The original has neither.
4. Mobile input and the zip root are not specified yet beyond the file service's interface.
   `../design.md` open question 10 records what is known: the toolkit's minimum is 640 by 480 and
   it reflows above that, a tap is a left click, tap and hold is a right click, and the one drag
   gesture (multi-unit selection) needs its own gesture or a button. Specified after the desktop
   release.
