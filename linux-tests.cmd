@echo off
setlocal EnableExtensions

rem The script directory is captured before argument shifts. A shift inside
rem parentheses moves argument zero, and later shifts keep that base.
rem %~dp0 is the path used to start this file. A link used as that path
rem selects the link folder, and the image build then fails.
set "SCRIPT_DIR=%~dp0"
set "ENGINE="
set "GAME_ROOT="
set "GAME_ROOT_SET="
set "DRY_RUN="

:parse
if "%~1"=="" goto parsed
if /I "%~1"=="--help" goto help
if /I "%~1"=="-h" goto help
if /I "%~1"=="/?" goto help
if /I "%~1"=="--dry-run" goto take_dry_run
if /I "%~1"=="--engine" goto take_engine
if /I "%~1"=="--game-root" goto take_game_root
rem The value is printed with delayed expansion so a separator in it stays text.
set "UNKNOWN=%~1"
setlocal EnableDelayedExpansion
>&2 echo Unknown argument: !UNKNOWN!
endlocal
goto usage

:parsed
rem Resolve while the current directory is still the caller's. A relative
rem folder then starts there, and an empty or missing folder stops the run
rem before the image build. Delayed expansion stays off so a caret or an
rem exclamation mark in the folder stays in the value. The expansions sit
rem inside quotes, so a separator in the folder stays text.
if not defined GAME_ROOT_SET goto game_root_done
for %%I in ("%GAME_ROOT%") do set "GAME_ROOT=%%~fI"
if not "%GAME_ROOT:~3%"=="" if "%GAME_ROOT:~-1%"=="\" set "GAME_ROOT=%GAME_ROOT:~0,-1%"
pushd "%GAME_ROOT%\." >nul 2>&1
if errorlevel 1 goto game_root_missing
popd
rem A comma splits the mount's comma-separated field. The run rejects it.
if not "%GAME_ROOT:,=%"=="%GAME_ROOT%" goto game_root_comma

:game_root_done
cd /d "%SCRIPT_DIR%." || exit /b 2

setlocal EnableDelayedExpansion
if defined GAME_ROOT (
    echo GAME_ROOT=!GAME_ROOT!
    echo MOUNT=type=bind,src=!GAME_ROOT!,dst=/game,readonly
) else (
    echo GAME_ROOT=unset
    echo MOUNT=
)
if defined DRY_RUN (
    endlocal
    exit /b 0
)
endlocal

if defined ENGINE (
    if /I "%ENGINE%"=="docker" (
        set "ENGINE=docker"
    ) else if /I "%ENGINE%"=="podman" (
        set "ENGINE=podman"
    ) else (
        echo The engine is docker or podman. 1>&2
        exit /b 2
    )
    call :ready "%ENGINE%"
    if errorlevel 1 (
        echo %ENGINE% is not available. 1>&2
        exit /b 2
    )
) else (
    call :ready docker
    if not errorlevel 1 (
        set "ENGINE=docker"
    ) else (
        call :ready podman
        if not errorlevel 1 (
            set "ENGINE=podman"
        ) else (
            echo Neither Docker nor Podman is available. 1>&2
            exit /b 2
        )
    )
)

echo ENGINE=%ENGINE%
echo START %DATE% %TIME%
if not exist "%CD%\artifacts\" (
    mkdir "%CD%\artifacts"
    if errorlevel 1 (
        echo Failed to create the artifacts folder. 1>&2
        exit /b 2
    )
)

"%ENGINE%" build -f "%CD%\linux-tests\Dockerfile" -t openaow-linux-tests:11.0.100 "%CD%\linux-tests"
if errorlevel 1 (
    echo IMAGE_EXIT=1
    exit /b 1
)
echo IMAGE_EXIT=0

if defined GAME_ROOT (
    "%ENGINE%" run --rm --init ^
        --mount "type=bind,src=%CD%,dst=/src,readonly" ^
        --mount "type=volume,src=openaow-linux-nuget,dst=/nuget" ^
        --mount "type=volume,src=openaow-linux-build,dst=/src/artifacts" ^
        --mount "type=bind,src=%GAME_ROOT%,dst=/game,readonly" ^
        -e AOW_GAME_ROOT=/game ^
        -w /src ^
        openaow-linux-tests:11.0.100 ^
        sh /src/linux-tests/run.sh
) else (
    "%ENGINE%" run --rm --init ^
        --mount "type=bind,src=%CD%,dst=/src,readonly" ^
        --mount "type=volume,src=openaow-linux-nuget,dst=/nuget" ^
        --mount "type=volume,src=openaow-linux-build,dst=/src/artifacts" ^
        -w /src ^
        openaow-linux-tests:11.0.100 ^
        sh /src/linux-tests/run.sh
)
set "CODE=%ERRORLEVEL%"
echo END %DATE% %TIME%
echo EXIT=%CODE%
exit /b %CODE%

:take_dry_run
set "DRY_RUN=1"
shift
goto parse

:take_engine
if "%~2"=="" goto usage
set "ENGINE=%~2"
shift
shift
goto parse

:take_game_root
if "%~2"=="" goto game_root_blank
set "GAME_ROOT=%~2"
set "GAME_ROOT_SET=1"
shift
shift
goto parse

:game_root_blank
if "%2"=="" goto usage
echo Game root is empty.>&2
exit /b 2

:game_root_missing
setlocal EnableDelayedExpansion
>&2 echo Game root is not a directory: !GAME_ROOT!
endlocal
exit /b 2

:game_root_comma
setlocal EnableDelayedExpansion
>&2 echo Game root contains a comma: !GAME_ROOT!
endlocal
exit /b 2

:ready
where "%~1" >nul 2>&1 || exit /b 1
"%~1" info >nul 2>&1
exit /b %ERRORLEVEL%

:help
echo Usage: linux-tests.cmd [--engine docker^|podman] [--game-root PATH] [--dry-run]
echo Build and run every test assembly on Linux in Docker or Podman.
echo Without --game-root the tests that read the installed game skip.
echo --dry-run resolves a game folder and prints the mount, then stops.
exit /b 0

:usage
echo Usage: linux-tests.cmd [--engine docker^|podman] [--game-root PATH] [--dry-run] 1>&2
exit /b 2
