#!/bin/sh
# Run every test assembly on Linux in a container. See the repository README,
# section "Linux tests in a container".
# The directory of "$0" is the checkout root. A link used to start the script
# selects the link folder, and the image build then fails.
caller=$(pwd)
cd "$(dirname "$0")" || exit 2
root=$(pwd)

engine=
game_root=
game_root_set=0
dry_run=0

usage() {
    echo "Usage: linux-tests.sh [--engine docker|podman] [--game-root PATH] [--dry-run]" >&2
    exit 2
}

while [ $# -gt 0 ]; do
    flag=$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')
    case "$flag" in
        --help|-h)
            echo "Usage: linux-tests.sh [--engine docker|podman] [--game-root PATH] [--dry-run]"
            echo "Build and run every test assembly on Linux in Docker or Podman."
            echo "Without --game-root the tests that read the installed game skip."
            echo "--dry-run resolves a game folder and prints the mount, then stops."
            exit 0
            ;;
        --engine)
            [ $# -ge 2 ] || usage
            if [ -z "$2" ]; then
                usage
            fi
            engine=$2
            shift 2
            ;;
        --game-root)
            [ $# -ge 2 ] || usage
            game_root=$2
            game_root_set=1
            shift 2
            ;;
        --dry-run)
            dry_run=1
            shift
            ;;
        *)
            echo "Unknown argument: $1" >&2
            usage
            ;;
    esac
done

# A relative folder is resolved from the directory that invoked the script,
# captured before the change of directory above. An empty value and a missing
# folder stop the run before the image build.
if [ "$game_root_set" -eq 1 ]; then
    if [ -z "$game_root" ]; then
        echo "Game root is empty." >&2
        exit 2
    fi
    case "$game_root" in
        /*) ;;
        *) game_root=$caller/$game_root ;;
    esac
    while [ "$game_root" != "/" ] && [ "${game_root%/}" != "$game_root" ]; do
        game_root=${game_root%/}
    done
    if [ ! -d "$game_root" ]; then
        echo "Game root is not a directory: $game_root" >&2
        exit 2
    fi
    game_root=$(cd "$game_root" && pwd) || exit 2
    # A comma splits the mount's comma-separated field. The run rejects it.
    case "$game_root" in
        *,*)
            echo "Game root contains a comma: $game_root" >&2
            exit 2
            ;;
    esac
fi

if [ -n "$game_root" ]; then
    echo "GAME_ROOT=$game_root"
    echo "MOUNT=type=bind,src=${game_root},dst=/game,readonly"
else
    echo "GAME_ROOT=unset"
    echo "MOUNT="
fi

if [ "$dry_run" -eq 1 ]; then
    exit 0
fi

engine_ready() {
    command -v "$1" >/dev/null 2>&1 && "$1" info >/dev/null 2>&1
}

if [ -n "$engine" ]; then
    engine=$(printf '%s' "$engine" | tr '[:upper:]' '[:lower:]')
    if [ "$engine" != "docker" ] && [ "$engine" != "podman" ]; then
        echo "The engine is docker or podman." >&2
        exit 2
    fi
    if ! engine_ready "$engine"; then
        echo "$engine is not available." >&2
        exit 2
    fi
else
    if engine_ready docker; then
        engine=docker
    elif engine_ready podman; then
        engine=podman
    else
        echo "Neither Docker nor Podman is available." >&2
        exit 2
    fi
fi

echo "ENGINE=$engine"
echo "START $(date -u)"
mkdir -p "${root}/artifacts" || exit 2

image_start=$(date +%s)
"$engine" build \
    -f "${root}/linux-tests/Dockerfile" \
    -t openaow-linux-tests:11.0.100 \
    "${root}/linux-tests"
image_status=$?
echo "IMAGE_EXIT=$image_status"
echo "IMAGE_SECONDS=$(( $(date +%s) - image_start ))"
if [ "$image_status" -ne 0 ]; then
    exit "$image_status"
fi

set -- \
    run --rm --init \
    --mount "type=bind,src=${root},dst=/src,readonly" \
    --mount "type=volume,src=openaow-linux-nuget,dst=/nuget" \
    --mount "type=volume,src=openaow-linux-build,dst=/src/artifacts" \
    -w /src
if [ -n "$game_root" ]; then
    set -- "$@" \
        --mount "type=bind,src=${game_root},dst=/game,readonly" \
        -e "AOW_GAME_ROOT=/game"
fi

"$engine" "$@" openaow-linux-tests:11.0.100 sh /src/linux-tests/run.sh
code=$?
echo "END $(date -u)"
echo "EXIT=$code"
exit "$code"
