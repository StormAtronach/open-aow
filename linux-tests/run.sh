#!/bin/sh
# Build the solution and run every test assembly inside the Linux test image.
# The host launcher mounts the checkout read-only at /src, NuGet state at
# /nuget, and build output at /src/artifacts. A requested game folder is
# /game and AOW_GAME_ROOT points at it. Without that variable the game-root
# tests skip.
# --processes 1, the default, runs every assembly in one process. That order
# shows a test that passes only because an earlier test left state behind.
# --processes N with N above 1 runs the game tests in N processes. The same
# script is what a macOS host starts inside this image. It does not change
# the one-process launch.

set -u

processes=1
class_times=
while [ $# -gt 0 ]; do
    case "$1" in
        --processes)
            [ $# -ge 2 ] || {
                echo "Missing process count." >&2
                exit 2
            }
            processes=$2
            shift 2
            ;;
        --class-times)
            [ $# -ge 2 ] || {
                echo "Missing class time file." >&2
                exit 2
            }
            class_times=$2
            shift 2
            ;;
        *)
            echo "Unknown argument: $1" >&2
            exit 2
            ;;
    esac
done
case "$processes" in
    ""|*[!0-9]*)
        echo "The process count is a positive integer." >&2
        exit 2
        ;;
esac
if [ "$processes" -lt 1 ]; then
    echo "The process count is a positive integer." >&2
    exit 2
fi

cd /src || exit 2

if touch /src/.linux-tests-write-probe 2>/dev/null; then
    rm /src/.linux-tests-write-probe
    echo "The checkout mount is writable. Refusing to run." >&2
    exit 2
fi

mkdir -p /nuget/packages /nuget/http /nuget/dotnet /src/artifacts/test-results || exit 2

export NUGET_PACKAGES=/nuget/packages
export NUGET_HTTP_CACHE_PATH=/nuget/http
export DOTNET_CLI_HOME=/nuget/dotnet
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_NOLOGO=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export NUGET_XMLDOC_MODE=skip
export MSBUILDDISABLENODEREUSE=1
export SDL_VIDEODRIVER=dummy
export SDL_AUDIODRIVER=dummy
export SDL_AUDIO_DRIVER=dummy
export AOW_MUTE=1
export AOW_REQUIRE_NATIVE=1
export DOTNET_DbgEnableMiniDump=0
unset DISPLAY
unset WAYLAND_DISPLAY
unset PULSE_SERVER
mkdir -p /tmp/empty-runtime
export XDG_RUNTIME_DIR=/tmp/empty-runtime

if [ -n "${AOW_GAME_ROOT:-}" ]; then
    if [ ! -d "$AOW_GAME_ROOT" ]; then
        echo "Game root is not a directory: $AOW_GAME_ROOT" >&2
        exit 2
    fi
    echo "GAME_ROOT=$AOW_GAME_ROOT"
else
    unset AOW_GAME_ROOT
    echo "GAME_ROOT=unset"
fi

if [ -d /nuget/packages/microsoft.net.test.sdk ]; then
    echo "NUGET_CACHE=present"
else
    echo "NUGET_CACHE=empty"
fi
if [ -d /src/artifacts/bin ]; then
    echo "BUILD_CACHE=present"
else
    echo "BUILD_CACHE=empty"
fi

build_start=$(date +%s)
dotnet build OpenAow.slnx -m:1 --nologo
build_status=$?
build_end=$(date +%s)
echo "BUILD_EXIT=$build_status"
echo "BUILD_SECONDS=$((build_end - build_start))"
if [ "$build_status" -ne 0 ]; then
    exit "$build_status"
fi

# AOW_GAME_MIRROR names a directory. The copy is opt-in.
# The macOS launcher does not set it, so that launch keeps the mounted folder.
# The copy is checked by file count and size, then write permission is removed.
# The mounted game folder stays read only.
if [ -n "${AOW_GAME_MIRROR:-}" ]; then
    if [ -z "${AOW_GAME_ROOT:-}" ]; then
        echo "A game mirror needs a game root." >&2
        exit 2
    fi
    case "$AOW_GAME_MIRROR" in
        /*) ;;
        *)
            echo "The game mirror path is absolute." >&2
            exit 2
            ;;
    esac
    case "$AOW_GAME_MIRROR" in
        /|/tmp|/var|/game|/src|/nuget|/src/artifacts)
            echo "The game mirror path is not a usable directory." >&2
            exit 2
            ;;
    esac
    case "$AOW_GAME_MIRROR" in
        "$AOW_GAME_ROOT"|"${AOW_GAME_ROOT}"/*)
            echo "The game mirror is inside the game root." >&2
            exit 2
            ;;
    esac
    mkdir -p "$AOW_GAME_MIRROR" || exit 2
    mirror_start=$(date +%s)
    if ! cp -a "${AOW_GAME_ROOT}/." "$AOW_GAME_MIRROR/"; then
        echo "GAME_COPY_PRESERVE=failed"
        find "$AOW_GAME_MIRROR" -mindepth 1 -maxdepth 1 -print > /tmp/game-mirror-children.txt || exit 1
        while IFS= read -r child; do
            if [ -z "$child" ]; then
                continue
            fi
            if [ -L "$child" ]; then
                echo "The game mirror contains a link: $child" >&2
                exit 1
            fi
            base=$(basename "$child")
            if [ "$child" != "$AOW_GAME_MIRROR/$base" ]; then
                echo "The game mirror child is outside the mirror: $child" >&2
                exit 1
            fi
            rm -rf "$AOW_GAME_MIRROR/$base" || exit 1
        done < /tmp/game-mirror-children.txt
        rm -f /tmp/game-mirror-children.txt
        cp -R "${AOW_GAME_ROOT}/." "$AOW_GAME_MIRROR/" || {
            echo "Failed to copy the game folder." >&2
            exit 1
        }
    else
        echo "GAME_COPY_PRESERVE=ok"
    fi
    mirror_end=$(date +%s)
    echo "GAME_COPY_SECONDS=$((mirror_end - mirror_start))"
    (cd "$AOW_GAME_ROOT" && find . -type f -printf '%s %p\n' | sort) > /tmp/game-source-files.txt || exit 1
    (cd "$AOW_GAME_MIRROR" && find . -type f -printf '%s %p\n' | sort) > /tmp/game-mirror-files.txt || exit 1
    (cd "$AOW_GAME_ROOT" && find . -type d | sort) > /tmp/game-source-dirs.txt || exit 1
    (cd "$AOW_GAME_MIRROR" && find . -type d | sort) > /tmp/game-mirror-dirs.txt || exit 1
    source_files=$(wc -l < /tmp/game-source-files.txt | tr -d '[:space:]')
    mirror_files=$(wc -l < /tmp/game-mirror-files.txt | tr -d '[:space:]')
    source_bytes=$(awk '{ total += $1 } END { printf "%d\n", total + 0 }' /tmp/game-source-files.txt)
    mirror_bytes=$(awk '{ total += $1 } END { printf "%d\n", total + 0 }' /tmp/game-mirror-files.txt)
    echo "GAME_SOURCE_FILES=$source_files"
    echo "GAME_COPY_FILES=$mirror_files"
    echo "GAME_SOURCE_BYTES=$source_bytes"
    echo "GAME_COPY_BYTES=$mirror_bytes"
    if [ "$source_files" -eq 0 ] || [ "$mirror_files" -eq 0 ]; then
        echo "The game copy is empty." >&2
        exit 1
    fi
    if [ "$source_files" -ne "$mirror_files" ] || [ "$source_bytes" -ne "$mirror_bytes" ]; then
        echo "The game copy does not match the game folder." >&2
        exit 1
    fi
    if ! cmp -s /tmp/game-source-files.txt /tmp/game-mirror-files.txt; then
        echo "The game copy does not match the game folder file sizes." >&2
        exit 1
    fi
    if ! cmp -s /tmp/game-source-dirs.txt /tmp/game-mirror-dirs.txt; then
        echo "The game copy does not match the game folder directories." >&2
        exit 1
    fi
    echo "GAME_COPY_MATCH=yes"
    chmod -R a-w "$AOW_GAME_MIRROR" || {
        echo "Failed to remove write permission from the game copy." >&2
        exit 1
    }
    echo "GAME_COPY_READONLY=yes"
    AOW_GAME_ROOT=$AOW_GAME_MIRROR
    export AOW_GAME_ROOT
    echo "GAME_ROOT=$AOW_GAME_ROOT"
fi

# The test projects are the solution projects whose evaluated IsTestProject
# property is true. The file name is not a filter. A header line is not a file.
dotnet sln OpenAow.slnx list > /tmp/linux-tests-sln.txt || exit 1
: > /tmp/linux-tests-projects.txt
while IFS= read -r line || [ -n "$line" ]; do
    proj=$(printf '%s' "$line" | tr '\\' '/')
    if [ ! -f "$proj" ]; then
        continue
    fi
    value=$(dotnet msbuild "$proj" -getProperty:IsTestProject -nologo) || {
        echo "Failed to read IsTestProject from $proj" >&2
        exit 1
    }
    value=$(printf '%s' "$value" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')
    case "$value" in
        true)
            printf '%s\n' "$proj" >> /tmp/linux-tests-projects.txt
            ;;
        false|"")
            ;;
        *)
            echo "Unexpected IsTestProject value for $proj: $value" >&2
            exit 1
            ;;
    esac
done < /tmp/linux-tests-sln.txt
sort -o /tmp/linux-tests-projects.txt /tmp/linux-tests-projects.txt

echo "TEST_PROJECTS"
cat /tmp/linux-tests-projects.txt

if [ "$processes" -gt 1 ]; then
    # The sourced file runs the split and returns its status through exit.
    . /src/linux-tests/shards.sh
    run_sharded "$processes" "$class_times"
    exit $?
fi

any_failed=0
ran_any=0
: > /tmp/linux-tests-rows.txt

while IFS= read -r proj; do
    if [ -z "$proj" ]; then
        continue
    fi
    ran_any=1
    base=$(basename "$proj")
    name=${base%.*}
    echo "ASSEMBLY_START $name"
    assembly_start=$(date +%s)
    trx="/src/artifacts/test-results/${name}.trx"
    # Delete the previous result so the counts come from this run.
    # A failed delete leaves the old file, so the run stops.
    if ! rm -f "$trx"; then
        echo "Failed to delete the result file: $trx" >&2
        exit 1
    fi
    dotnet test "$proj" --no-build -m:1 --nologo \
        --results-directory /src/artifacts/test-results \
        --logger "console;verbosity=normal" \
        --logger "trx;LogFileName=${name}.trx"
    status=$?
    assembly_end=$(date +%s)
    echo "ASSEMBLY_EXIT $name $status"
    echo "ASSEMBLY_SECONDS $name $((assembly_end - assembly_start))"
    passed="?"
    failed_count="?"
    skipped="?"
    if [ -f "$trx" ]; then
        # The Counters element leaves notExecuted at 0 when tests skip.
        # Each UnitTestResult carries the outcome. A skip is NotExecuted.
        counts=$(awk '
            index($0, "<UnitTestResult ") {
                line = $0
                while (index(line, ">") == 0 && (getline extra) > 0) {
                    line = line " " extra
                }
                if (match(line, /outcome="[^"]+"/)) {
                    n[substr(line, RSTART, RLENGTH)]++
                }
            }
            END {
                passed = n["outcome=\"Passed\""] + 0
                failed = n["outcome=\"Failed\""] + n["outcome=\"Error\""] + n["outcome=\"Timeout\""] + n["outcome=\"Aborted\""] + 0
                skipped = n["outcome=\"NotExecuted\""] + n["outcome=\"Skipped\""] + 0
                other = 0
                for (k in n) {
                    if (k != "outcome=\"Passed\"" && k != "outcome=\"Failed\"" && k != "outcome=\"Error\"" && k != "outcome=\"Timeout\"" && k != "outcome=\"Aborted\"" && k != "outcome=\"NotExecuted\"" && k != "outcome=\"Skipped\"") {
                        other += n[k]
                    }
                }
                printf "%d %d %d %d\n", passed, failed, skipped, other
            }
        ' "$trx")
        passed=$(printf '%s\n' "$counts" | awk '{print $1}')
        failed_count=$(printf '%s\n' "$counts" | awk '{print $2}')
        skipped=$(printf '%s\n' "$counts" | awk '{print $3}')
        other=$(printf '%s\n' "$counts" | awk '{print $4}')
        if [ -n "$other" ] && [ "$other" -ne 0 ]; then
            failed_count="?"
        fi
    fi
    if [ -z "$passed" ] || [ -z "$failed_count" ] || [ -z "$skipped" ]; then
        passed="?"
        failed_count="?"
        skipped="?"
        any_failed=1
    fi
    printf '%s %s %s %s\n' "$name" "$passed" "$failed_count" "$skipped" >> /tmp/linux-tests-rows.txt
    if [ "$passed" != "?" ] && [ "$failed_count" != "?" ] && [ "$skipped" != "?" ]; then
        total=$((passed + failed_count + skipped))
        # An assembly that ran and reported nothing is a failed run.
        if [ "$total" -eq 0 ]; then
            echo "ASSEMBLY_EMPTY $name"
            any_failed=1
        fi
    fi
    if [ "$status" -ne 0 ] || [ "$failed_count" != "0" ]; then
        any_failed=1
    fi
done < /tmp/linux-tests-projects.txt

if [ "$ran_any" -eq 0 ]; then
    echo "No test projects were found." >&2
    exit 1
fi

echo "ASSEMBLY_TABLE"
printf '%-28s %8s %8s %8s\n' "Assembly" "Passed" "Failed" "Skipped"
while read -r name passed failed_count skipped; do
    printf '%-28s %8s %8s %8s\n' "$name" "$passed" "$failed_count" "$skipped"
done < /tmp/linux-tests-rows.txt

project_count=$(wc -l < /tmp/linux-tests-projects.txt | tr -d '[:space:]')
row_count=$(wc -l < /tmp/linux-tests-rows.txt | tr -d '[:space:]')
echo "TEST_PROJECT_COUNT=$project_count"
echo "ROW_COUNT=$row_count"
if [ "$project_count" -ne "$row_count" ]; then
    echo "Printed rows do not match the test projects." >&2
    exit 1
fi

echo "RESULT_EXIT=$any_failed"
exit "$any_failed"
