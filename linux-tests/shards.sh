# Run the test assemblies in several processes. Sourced by run.sh after the build.
# Game classes are packed like the Windows shard runner. The last game process
# uses the complement filter. PersistCorpusUnionTests runs after those processes.
# The other assemblies run in one more process. Each process has its own home
# directory, data directory and temp directory.
# A test project with no listed test fails the run and names the assembly.
# Earlier run folders are removed at the start. One folder remains after the run.
# A failed process prints each failure block from its log.

limit_previous_runs() {
    root=/src/artifacts/linux-tests
    mkdir -p "$root" || return 1
    for old in "$root"/run-*; do
        if [ ! -d "$old" ]; then
            continue
        fi
        if [ -L "$old" ]; then
            echo "A run folder is a link: $old" >&2
            return 1
        fi
        base=$(basename "$old")
        rest=${base#run-}
        case "$rest" in
            *[!0-9]*|"")
                continue
                ;;
        esac
        if [ "$old" != "$root/$base" ]; then
            echo "A run folder is outside the work root: $old" >&2
            return 1
        fi
        rm -rf "$root/$base" || return 1
        echo "REMOVED_RUN=$base"
    done
}

print_failure_log() {
    label=$1
    file=$2
    if [ ! -f "$file" ]; then
        echo "SHARD_LOG_MISSING $label"
        return
    fi
    echo "SHARD_LOG_FAILURES $label"
    awk '
        {
            line = $0
            start = (line ~ /^[ \t]*Failed /)
            xstart = (index(line, "[FAIL]") > 0)
            summary = (line ~ /^Test Run Failed\./ || line ~ /^Total tests:/ || line ~ /^[ \t]+Passed:/ || line ~ /^[ \t]+Failed:/ || line ~ /^[ \t]+Skipped:/ || line ~ /^ Total time:/ || line ~ /^Results File:/)
            if (start || xstart) {
                if (blocks >= 30) {
                    if (!told) {
                        print "SHARD_LOG_MORE_FAILURES"
                        told = 1
                    }
                    capture = 0
                } else {
                    capture = 1
                    shown = 0
                    blocks++
                }
            }
            if (capture && shown > 0 && line ~ /^[ \t]*(Passed|Skipped) /) {
                capture = 0
            }
            if (capture) {
                print line
                shown++
                if (shown >= 100) {
                    print "SHARD_LOG_TRUNCATED"
                    capture = 0
                }
            }
            if (summary) {
                print line
            }
        }
        END {
            if (blocks == 0) {
                print "SHARD_LOG_NO_FAILURE_BLOCK"
            }
        }
    ' "$file" > "$work/failure-scan-$label.txt"
    cat "$work/failure-scan-$label.txt"
    if grep -q '^SHARD_LOG_NO_FAILURE_BLOCK$' "$work/failure-scan-$label.txt"; then
        echo "SHARD_LOG_TAIL $label"
        tail -n 80 "$file"
    fi
}

run_sharded() {
    processes=$1
    class_times=$2
    if [ -n "$class_times" ] && [ ! -f "$class_times" ]; then
        echo "Class time file is missing: $class_times" >&2
        exit 1
    fi
    limit_previous_runs || exit 1

    stamp=$(date +%s)
    work=/src/artifacts/linux-tests/run-$stamp
    mkdir -p "$work/log" "$work/corpus-parts" || exit 1
    echo "PROCESSES=$processes"
    echo "SHARD_WORK=$work"

    list_start=$(date +%s)
    while IFS= read -r proj; do
        if [ -z "$proj" ]; then
            continue
        fi
        base=$(basename "$proj")
        name=${base%.*}
        dll=/src/artifacts/bin/$name/debug/$name.dll
        if [ ! -f "$dll" ]; then
            echo "Missing test assembly: $dll" >&2
            exit 1
        fi
        list=$work/list-$name.txt
        dotnet test "$dll" --no-build --nologo --list-tests > "$list" 2>&1 || {
            echo "Failed to list tests: $name" >&2
            exit 1
        }
    done < /tmp/linux-tests-projects.txt
    list_end=$(date +%s)
    echo "LIST_SECONDS=$((list_end - list_start))"

    manifest=$work/manifest.txt
    : > "$manifest"
    if [ -n "$class_times" ]; then
        printf 'TIMES\t%s\n' "$class_times" >> "$manifest"
    fi
    # Display names live under src/*.Tests, the same tree the Windows runner reads.
    find src -type f -name '*.cs' ! -path '*/obj/*' ! -path '*/bin/*' | while IFS= read -r file; do
        case "$file" in
            src/*.Tests/*) ;;
            *) continue ;;
        esac
        printf 'DISPLAY\t%s\n' "$file" >> "$manifest"
        rest=${file#src/Game.Tests/}
        if [ "$rest" != "$file" ]; then
            case "$rest" in
                */*) ;;
                *.cs) printf 'COLLECTION\t%s\n' "$file" >> "$manifest" ;;
            esac
        fi
    done
    project_count=0
    while IFS= read -r proj; do
        if [ -z "$proj" ]; then
            continue
        fi
        base=$(basename "$proj")
        name=${base%.*}
        project_count=$((project_count + 1))
        printf 'PROJECT\t%s\n' "$name" >> "$manifest"
        printf 'LIST\t%s\t%s\n' "$name" "$work/list-$name.txt" >> "$manifest"
    done < /tmp/linux-tests-projects.txt
    if [ "$project_count" -eq 0 ]; then
        echo "No test projects were found." >&2
        exit 1
    fi
    echo "TEST_PROJECT_COUNT=$project_count"

    awk -f /src/linux-tests/shard.awk -v mode=plan -v processes="$processes" -v outdir="$work" < "$manifest" || exit 1

    tab=$(printf '\t')
    : > "$work/pids"
    while IFS="$tab" read -r role name assembly complement filterfile; do
        if [ "$role" != "game" ]; then
            continue
        fi
        echo "SHARD_START $name"
        (
            launch_test "$name" "$assembly" "$filterfile"
        ) > "$work/log/$name.log" 2>&1 &
        echo "$! $name" >> "$work/pids"
    done < "$work/plan.tsv"

    echo "SHARD_START small"
    (
        small_status=0
        while IFS="$tab" read -r role name assembly complement filterfile; do
            if [ "$role" != "small" ]; then
                continue
            fi
            echo "ASSEMBLY_START $name"
            if ! launch_test "$name" "$assembly" "-"; then
                small_status=1
            fi
        done < "$work/plan.tsv"
        exit "$small_status"
    ) > "$work/log/small.log" 2>&1 &
    echo "$! small" >> "$work/pids"

    any_failed=0
    while read -r pid name; do
        if wait "$pid"; then
            echo "SHARD_EXIT $name 0"
        else
            echo "SHARD_EXIT $name 1"
            any_failed=1
        fi
    done < "$work/pids"

    if [ -f "$work/corpus-union.filter" ]; then
        echo "SHARD_START corpus-union"
        if (
            launch_test "corpus-union" "Aow.Game.Tests" "corpus-union.filter"
        ) > "$work/log/corpus-union.log" 2>&1; then
            echo "SHARD_EXIT corpus-union 0"
        else
            echo "SHARD_EXIT corpus-union 1"
            any_failed=1
        fi
    fi

    small_failed=0
    while IFS="$tab" read -r role name assembly complement filterfile; do
        if [ -f "$work/log/$name.status" ]; then
            read -r status seconds < "$work/log/$name.status"
            echo "SHARD_STATUS $name $status $seconds"
            if [ "$status" != "0" ]; then
                if [ "$role" = "small" ]; then
                    small_failed=1
                else
                    print_failure_log "$name" "$work/log/$name.log"
                fi
            fi
        fi
    done < "$work/plan.tsv"
    if [ "$small_failed" -ne 0 ]; then
        print_failure_log "small" "$work/log/small.log"
    fi

    count_manifest=$work/count-manifest.txt
    : > "$count_manifest"
    printf 'EXPECTED\t%s\n' "$work/expected.tsv" >> "$count_manifest"
    while IFS="$tab" read -r role name assembly complement filterfile; do
        printf 'TRX\t%s\t%s\n' "$name" "$work/results/$name/$name.trx" >> "$count_manifest"
    done < "$work/plan.tsv"
    if ! awk -f /src/linux-tests/shard.awk -v mode=count < "$count_manifest" > "$work/count.txt"; then
        any_failed=1
    fi
    cat "$work/count.txt"
    if grep -q 'each_once=no' "$work/count.txt"; then
        any_failed=1
    fi
    if grep -q '^  Failed ' "$work/count.txt"; then
        any_failed=1
    fi
    if grep -q '^FAIL ' "$work/count.txt"; then
        any_failed=1
    fi
    echo "RESULT_EXIT=$any_failed"
    return "$any_failed"
}

launch_test() {
    name=$1
    assembly=$2
    filterfile=$3
    account=$work/account/$name
    tmp=$work/tmp/$name
    runtime=$work/runtime/$name
    results=$work/results/$name
    mkdir -p "$account/.local/share/openaow" "$account/.config" "$account/.cache" "$tmp" "$runtime" "$results" "$work/log" || return 1
    chmod 700 "$runtime" || return 1
    dll=/src/artifacts/bin/$assembly/debug/$assembly.dll
    if [ ! -f "$dll" ]; then
        echo "Missing test assembly: $dll" >&2
        return 1
    fi
    export HOME="$account"
    export XDG_DATA_HOME="$account/.local/share"
    export XDG_CONFIG_HOME="$account/.config"
    export XDG_CACHE_HOME="$account/.cache"
    export XDG_RUNTIME_DIR="$runtime"
    export TMPDIR="$tmp"
    export TEMP="$tmp"
    export TMP="$tmp"
    export OPENAOW_CORPUS_PARTS="$work/corpus-parts"
    export DOTNET_GCHeapHardLimit="0x100000000"
    start=$(date +%s)
    if [ "$filterfile" = "-" ]; then
        dotnet test "$dll" --no-build --nologo --blame-hang-timeout 10m \
            --results-directory "$results" \
            --logger "console;verbosity=normal" \
            --logger "trx;LogFileName=${name}.trx"
    else
        filter=$(cat "$work/$filterfile")
        dotnet test "$dll" --no-build --nologo --blame-hang-timeout 10m \
            --results-directory "$results" \
            --logger "console;verbosity=normal" \
            --logger "trx;LogFileName=${name}.trx" \
            --filter "$filter"
    fi
    status=$?
    end=$(date +%s)
    printf '%s %s\n' "$status" "$((end - start))" > "$work/log/$name.status"
    return "$status"
}
