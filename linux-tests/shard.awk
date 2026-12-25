# Split Aow.Game.Tests by class the way the Windows shard runner does.
# Collections named "SDL window" and "Published custom maps" stay in one process.
# PersistCorpusUnionTests runs after the other game shards.
# The last game shard uses the complement filter, so a class with no named shard still runs.
# Other test assemblies run whole.
# A list with no test name, or a list that never starts, stops the plan and names the assembly.
# mode=plan reads a manifest on stdin and writes the plan under outdir.
# mode=count reads a manifest of the expected list and the trx files and checks each test once.

function trim(value) {
    sub(/^[ \t\r]+/, "", value)
    sub(/[ \t\r]+$/, "", value)
    return value
}

function die(text) {
    print text > "/dev/stderr"
    exit 1
}

function append_sep(text, item, sep) {
    if (item == "") {
        return text
    }
    if (text == "") {
        return item
    }
    return text sep item
}

function sort_sep(text,    count, items, slot, cursor, carry, sorted) {
    count = split(text, items, "\034")
    for (slot = 2; slot <= count; slot++) {
        carry = items[slot]
        cursor = slot - 1
        while (cursor >= 1 && items[cursor] > carry) {
            items[cursor + 1] = items[cursor]
            cursor--
        }
        items[cursor + 1] = carry
    }
    sorted = ""
    for (slot = 1; slot <= count; slot++) {
        if (items[slot] == "") {
            continue
        }
        sorted = append_sep(sorted, items[slot], "\034")
    }
    return sorted
}

function xml_text(value,    out, mark, rest) {
    out = ""
    while (value != "") {
        mark = index(value, "&")
        if (mark == 0) {
            return out value
        }
        out = out substr(value, 1, mark - 1)
        rest = substr(value, mark)
        if (index(rest, "&amp;") == 1) {
            out = out "&"
            value = substr(rest, 6)
        } else if (index(rest, "&quot;") == 1) {
            out = out "\""
            value = substr(rest, 7)
        } else if (index(rest, "&apos;") == 1) {
            out = out "'"
            value = substr(rest, 7)
        } else if (index(rest, "&lt;") == 1) {
            out = out "<"
            value = substr(rest, 5)
        } else if (index(rest, "&gt;") == 1) {
            out = out ">"
            value = substr(rest, 5)
        } else {
            out = out "&"
            value = substr(value, mark + 1)
        }
    }
    return out
}

function attr_value(tag, key,    pattern, rest, end, mark) {
    pattern = key "=\""
    mark = index(tag, pattern)
    if (mark == 0) {
        return ""
    }
    rest = substr(tag, mark + length(pattern))
    end = index(rest, "\"")
    if (end == 0) {
        return ""
    }
    return xml_text(substr(rest, 1, end - 1))
}

function duration_seconds(value,    parts, count) {
    if (value == "") {
        return 0
    }
    count = split(value, parts, ":")
    if (count == 3) {
        return parts[1] * 3600 + parts[2] * 60 + parts[3]
    }
    return value + 0
}

function class_from_name(name,    method, paren, count, parts, slot, class_name) {
    method = name
    paren = index(method, "(")
    if (paren > 0) {
        method = substr(method, 1, paren - 1)
    }
    if (method in display_class) {
        return display_class[method]
    }
    count = split(method, parts, ".")
    if (count < 2) {
        return ""
    }
    class_name = parts[1]
    for (slot = 2; slot < count; slot++) {
        class_name = class_name "." parts[slot]
    }
    return class_name
}

function remember_display(class_name, line,    mark, rest, end, shown) {
    mark = index(line, "(DisplayName = \"")
    if (mark == 0) {
        return
    }
    rest = substr(line, mark + length("(DisplayName = \""))
    end = index(rest, "\"")
    if (end == 0 || class_name == "") {
        return
    }
    shown = substr(rest, 1, end - 1)
    display_class[shown] = class_name
}

function remember_collection(path,    line, namespace, pending, trimmed, mark, rest, end, name, class_name) {
    namespace = ""
    pending = ""
    while ((getline line < path) > 0) {
        sub(/\r$/, "", line)
        trimmed = trim(line)
        if (namespace == "" && trimmed ~ /^namespace[ \t]+[A-Za-z0-9_.]+/) {
            rest = trimmed
            sub(/^namespace[ \t]+/, "", rest)
            sub(/[^A-Za-z0-9_.].*$/, "", rest)
            namespace = rest
        }
        if (trimmed ~ /^\/\// || trimmed == "") {
            continue
        }
        if (index(trimmed, "[Collection(\"") == 1) {
            rest = substr(trimmed, length("[Collection(\"") + 1)
            end = index(rest, "\"")
            name = end > 0 ? substr(rest, 1, end - 1) : ""
            if (name == "SDL window" || name == "Published custom maps") {
                pending = name
            } else {
                pending = ""
            }
            continue
        }
        if (pending != "" && trimmed ~ /^\[/) {
            continue
        }
        if (trimmed ~ /^((public|internal|sealed|abstract|partial)[ \t]+)*class[ \t]+[A-Za-z_][A-Za-z0-9_]*/) {
            rest = trimmed
            sub(/^((public|internal|sealed|abstract|partial)[ \t]+)*/, "", rest)
            sub(/^class[ \t]+/, "", rest)
            sub(/[^A-Za-z0-9_].*$/, "", rest)
            class_name = namespace "." rest
            if (pending != "" && rest != "") {
                keep_group[class_name] = pending
            }
            pending = ""
            continue
        }
        pending = ""
    }
    close(path)
}

function remember_displays(path,    line, namespace, class_name, trimmed, rest) {
    namespace = ""
    class_name = ""
    while ((getline line < path) > 0) {
        sub(/\r$/, "", line)
        trimmed = trim(line)
        if (namespace == "" && trimmed ~ /^namespace[ \t]+[A-Za-z0-9_.]+/) {
            rest = trimmed
            sub(/^namespace[ \t]+/, "", rest)
            sub(/[^A-Za-z0-9_.].*$/, "", rest)
            namespace = rest
        }
        if (trimmed ~ /^((public|internal|sealed|abstract|partial)[ \t]+)*class[ \t]+[A-Za-z_][A-Za-z0-9_]*/) {
            rest = trimmed
            sub(/^((public|internal|sealed|abstract|partial)[ \t]+)*/, "", rest)
            sub(/^class[ \t]+/, "", rest)
            sub(/[^A-Za-z0-9_].*$/, "", rest)
            if (rest != "") {
                class_name = namespace "." rest
            }
        }
        if (index(line, "(DisplayName = \"") > 0) {
            remember_display(class_name, line)
        }
    }
    close(path)
}

function load_times(path,    line, class_name, seconds, parts) {
    if (path == "") {
        return
    }
    while ((getline line < path) > 0) {
        sub(/\r$/, "", line)
        if (split(line, parts, ",") < 2) {
            continue
        }
        class_name = parts[1]
        seconds = parts[2] + 0
        if (index(class_name, ".") == 0) {
            continue
        }
        class_seconds[class_name] = seconds
        times_loaded++
    }
    close(path)
    if (times_loaded > 0) {
        timed = 1
    }
}

function load_list(path, assembly,    line, armed, name, class_name, key, names_read) {
    armed = 0
    names_read = 0
    if (assembly in listed_project_names) {
        die("test project listed twice: " assembly)
    }
    while ((getline line < path) > 0) {
        sub(/\r$/, "", line)
        if (armed == 0) {
            if (index(line, "The following Tests are available:") > 0) {
                armed = 1
            }
            continue
        }
        if (trim(line) == "") {
            continue
        }
        # Four spaces or a tab, the same name lines the Windows runner keeps.
        # A failed list still exits 0 and then prints an exception. Those lines
        # are not names, so an empty accepted list fails below.
        if (index(line, "    ") == 1 || index(line, "\t") == 1) {
            name = trim(line)
            class_name = class_from_name(name)
            if (class_name == "") {
                die("cannot infer the test class from its display name: " name)
            }
            key = assembly SUBSEP name
            if (name in listed_assembly && listed_assembly[name] != assembly) {
                die("test listed by two assemblies: " name)
            }
            listed_assembly[name] = assembly
            listed_class[name] = class_name
            listed_count[name]++
            if (index(name, "(") == 0) {
                listed_method[name] = 1
            }
            if (assembly == game_assembly) {
                game_class[class_name] = 1
            } else {
                small_assembly[assembly] = 1
            }
            names_read++
        }
    }
    close(path)
    listed_project_names[assembly] = names_read
    if (armed == 0) {
        die("dotnet test --list-tests wrote no test list for " assembly)
    }
    if (names_read == 0) {
        die("dotnet test --list-tests listed no tests for " assembly)
    }
}

function member_less(left, right) {
    if (timed) {
        if (unit_seconds[left] != unit_seconds[right]) {
            return unit_seconds[left] > unit_seconds[right]
        }
    }
    return unit_key[left] < unit_key[right]
}

function choose_shard(    slot, best) {
    best = 1
    for (slot = 2; slot <= processes; slot++) {
        if (shard_seconds[slot] < shard_seconds[best]) {
            best = slot
        } else if (shard_seconds[slot] == shard_seconds[best] && shard_counts[slot] < shard_counts[best]) {
            best = slot
        } else if (shard_seconds[slot] == shard_seconds[best] && shard_counts[slot] == shard_counts[best] && slot < best) {
            best = slot
        }
    }
    return best
}

function place_units(    slot, chosen, count, members, member) {
    for (slot = 1; slot <= unit_count; slot++) {
        if (timed) {
            chosen = choose_shard()
        } else {
            chosen = (slot - 1) % processes + 1
        }
        count = split(unit_members[order[slot]], members, "\034")
        for (member = 1; member <= count; member++) {
            if (members[member] == "") {
                continue
            }
            shard_classes[chosen] = append_sep(shard_classes[chosen], members[member], "\034")
        }
        shard_seconds[chosen] += unit_seconds[order[slot]]
        shard_counts[chosen]++
    }
    for (slot = 1; slot <= processes; slot++) {
        shard_classes[slot] = sort_sep(shard_classes[slot])
    }
}

function pack_game(    class_name, group, seen_group, slot, cursor, carry) {
    for (class_name in game_class) {
        if (class_name == corpus_class) {
            continue
        }
        group = (class_name in keep_group) ? keep_group[class_name] : class_name
        if (!(group in group_members)) {
            group_order[++group_count] = group
        }
        group_members[group] = append_sep(group_members[group], class_name, "\034")
        group_seconds[group] += (class_name in class_seconds ? class_seconds[class_name] : 0)
    }
    unit_count = group_count
    for (slot = 1; slot <= group_count; slot++) {
        group = group_order[slot]
        unit_key[slot] = group
        unit_seconds[slot] = group_seconds[group]
        unit_members[slot] = sort_sep(group_members[group])
        order[slot] = slot
    }
    for (slot = 2; slot <= unit_count; slot++) {
        carry = order[slot]
        cursor = slot - 1
        while (cursor >= 1 && member_less(carry, order[cursor])) {
            order[cursor + 1] = order[cursor]
            cursor--
        }
        order[cursor + 1] = carry
    }
    for (slot = 1; slot <= processes; slot++) {
        shard_seconds[slot] = 0
        shard_counts[slot] = 0
        shard_classes[slot] = ""
    }
    place_units()
}

function filter_of(text, complement,    count, items, slot, piece, operator, separator, filter) {
    count = split(text, items, "\034")
    operator = complement ? "!~" : "~"
    separator = complement ? "&" : "|"
    filter = ""
    for (slot = 1; slot <= count; slot++) {
        if (items[slot] == "") {
            continue
        }
        piece = "FullyQualifiedName" operator items[slot] "."
        filter = append_sep(filter, piece, separator)
    }
    if (filter == "" && complement == 0) {
        return "FullyQualifiedName~__no_such_test_class__."
    }
    return filter
}

function write_filter(name, text) {
    filter_path = outdir "/" name ".filter"
    print text > filter_path
    close(filter_path)
}

function write_plan(    slot, name, complement, listed, class_name, excluded, filter, path) {
    pack_game()
    for (slot = 1; slot <= processes; slot++) {
        name = "shard-" slot
        complement = (slot == processes)
        if (complement) {
            excluded = ""
            split(shard_classes[slot], in_last, "\034")
            delete in_last_set
            for (class_name in in_last) {
                if (in_last[class_name] != "") {
                    in_last_set[in_last[class_name]] = 1
                }
            }
            for (class_name in game_class) {
                if (!(class_name in in_last_set)) {
                    excluded = append_sep(excluded, class_name, "\034")
                }
            }
            listed = sort_sep(excluded)
        } else {
            listed = shard_classes[slot]
        }
        filter = filter_of(listed, complement)
        if (filter == "") {
            filter = filter_of(shard_classes[slot], 0)
        }
        write_filter(name, filter)
        print "game\t" name "\t" game_assembly "\t" (complement ? "1" : "0") "\t" name ".filter" > (outdir "/plan.tsv")
        print "PLAN " name " classes=" split(shard_classes[slot], unused, "\034") " estimated=" sprintf("%.1f", shard_seconds[slot])
    }
    if (corpus_class in game_class) {
        write_filter("corpus-union", filter_of(corpus_class, 0))
        print "union\tcorpus-union\t" game_assembly "\t0\tcorpus-union.filter" > (outdir "/plan.tsv")
        print "PLAN corpus-union classes=1 estimated=0.0"
    }
    write_small()
    close(outdir "/plan.tsv")
    write_expected()
}

function write_small(    slot, name, rest, count, items) {
    split("", wrote)
    ordered_small[1] = "Aow.Formats.Tests"
    ordered_small[2] = "Aow.Rtl.Tests"
    ordered_small[3] = "Aow.Analyzers.Tests"
    for (slot = 1; slot <= 3; slot++) {
        name = ordered_small[slot]
        if (name in small_assembly) {
            print "small\t" name "\t" name "\t0\t-" > (outdir "/plan.tsv")
            wrote[name] = 1
            print "PLAN " name " whole=1"
        }
    }
    rest = ""
    for (name in small_assembly) {
        if (!(name in wrote)) {
            rest = append_sep(rest, name, "\034")
        }
    }
    rest = sort_sep(rest)
    count = split(rest, items, "\034")
    for (slot = 1; slot <= count; slot++) {
        if (items[slot] == "") {
            continue
        }
        print "small\t" items[slot] "\t" items[slot] "\t0\t-" > (outdir "/plan.tsv")
        print "PLAN " items[slot] " whole=1"
    }
}

function write_expected(    name, path) {
    path = outdir "/expected.tsv"
    for (name in listed_count) {
        print listed_assembly[name] "\t" listed_class[name] "\t" listed_count[name] "\t" name > path
    }
    close(path)
}

function do_plan(    slot, kind, assembly, path, count, fields) {
    if (outdir == "") {
        die("plan output directory is unset")
    }
    if (processes < 1) {
        die("the process count is positive")
    }
    game_assembly = "Aow.Game.Tests"
    corpus_class = "Aow.Game.Tests.PersistCorpusUnionTests"
    for (slot = 1; slot <= manifest_count; slot++) {
        count = split(manifest[slot], fields, "\t")
        kind = fields[1]
        if (kind == "TIMES") {
            load_times(fields[2])
        } else if (kind == "DISPLAY") {
            remember_displays(fields[2])
        } else if (kind == "COLLECTION") {
            remember_collection(fields[2])
        } else if (kind == "PROJECT") {
            remember_project(fields[2])
        } else if (kind == "LIST") {
            list_file_count++
            load_list(fields[3], fields[2])
        } else if (kind != "") {
            die("unknown plan line: " manifest[slot])
        }
    }
    check_projects()
    write_plan()
}

function remember_project(name,    slot) {
    if (name == "") {
        die("a test project line has no name")
    }
    for (slot = 1; slot <= expected_project_count; slot++) {
        if (expected_projects[slot] == name) {
            die("test project listed twice: " name)
        }
    }
    expected_projects[++expected_project_count] = name
}

function check_projects(    slot, project_name, found) {
    if (expected_project_count < 1) {
        die("no test project was listed")
    }
    for (slot = 1; slot <= expected_project_count; slot++) {
        project_name = expected_projects[slot]
        if (!(project_name in listed_project_names) || listed_project_names[project_name] == 0) {
            die("dotnet test --list-tests listed no tests for " project_name)
        }
    }
    for (project_name in listed_project_names) {
        found = 0
        for (slot = 1; slot <= expected_project_count; slot++) {
            if (expected_projects[slot] == project_name) {
                found = 1
            }
        }
        if (found == 0) {
            die("test list has no project line: " project_name)
        }
    }
    if (list_file_count != expected_project_count) {
        die("the solution lists " expected_project_count " test projects and the plan read " list_file_count " lists")
    }
}

function load_expected(path,    line, count, fields) {
    while ((getline line < path) > 0) {
        sub(/\r$/, "", line)
        if (line == "") {
            continue
        }
        count = split(line, fields, "\t")
        if (count < 4) {
            die("short expected row: " line)
        }
        listed_assembly[fields[4]] = fields[1]
        listed_class[fields[4]] = fields[2]
        listed_count[fields[4]] = fields[3] + 0
        if (index(fields[4], "(") == 0) {
            listed_method[fields[4]] = 1
        }
    }
    close(path)
}

function add_id(name, id_key) {
    if ((name SUBSEP id_key) in name_id_seen) {
        return
    }
    name_id_seen[name SUBSEP id_key] = 1
    name_id_count[name]++
}

function read_trx(path, shard,    line, tag, extra, name, id, outcome, duration, message, have) {
    have = 0
    while ((getline line < path) > 0) {
        if (index(line, "<UnitTestResult ") > 0) {
            if (have) {
                store_result(shard, name, id, outcome, duration, message)
            }
            tag = line
            while (index(tag, ">") == 0 && (getline extra < path) > 0) {
                tag = tag " " extra
            }
            name = attr_value(tag, "testName")
            id = attr_value(tag, "testId")
            outcome = attr_value(tag, "outcome")
            duration = attr_value(tag, "duration")
            message = ""
            have = 1
            if (index(tag, "<Message") > 0) {
                message = tag
            }
            continue
        }
        if (have && message == "" && index(line, "<Message") > 0) {
            message = line
            while (index(message, "</Message>") == 0 && (getline extra < path) > 0) {
                message = message "\n" extra
            }
        }
    }
    if (have) {
        store_result(shard, name, id, outcome, duration, message)
    }
    close(path)
}

function first_line(text,    start, end, body, mark) {
    mark = index(text, "<Message")
    if (mark == 0) {
        return ""
    }
    body = substr(text, mark)
    start = index(body, ">")
    if (start == 0) {
        return ""
    }
    body = substr(body, start + 1)
    end = index(body, "</Message>")
    if (end > 0) {
        body = substr(body, 1, end - 1)
    }
    sub(/^[ \t\r\n]+/, "", body)
    end = index(body, "\n")
    if (end > 0) {
        body = substr(body, 1, end - 1)
    }
    sub(/[ \t\r]+$/, "", body)
    return xml_text(body)
}

function store_result(shard, name, id, outcome, duration, message,    id_key, base, listed_name, reason) {
    if (name == "") {
        return
    }
    id_key = id SUBSEP name
    if ((name SUBSEP id_key) in name_id_seen && (id_key in id_shards)) {
        id_dup[id_key] = append_sep(id_shards[id_key], shard, ",")
    }
    if (!(id_key in id_shards)) {
        id_shards[id_key] = shard
    }
    id_name[id_key] = name
    trx_seen[name] = 1
    add_id(name, id_key)
    result_shard[name] = append_sep(result_shard[name], shard, ",")
    base = name
    if (index(base, "(") > 0) {
        base = substr(base, 1, index(base, "(") - 1)
    }
    if (name in listed_count) {
        listed_name = name
    } else if (base in listed_method) {
        listed_name = base
    } else {
        listed_name = ""
    }
    if (listed_name == "") {
        unexpected[name] = 1
    } else {
        covered[name] = listed_name
        covered_listed[listed_name] = 1
        assembly_results[listed_assembly[listed_name]]++
        if (listed_name in listed_class) {
            class_duration[listed_class[listed_name]] += duration_seconds(duration)
        }
    }
    if (outcome != "Passed" && outcome != "Skipped" && outcome != "NotExecuted") {
        reason = first_line(message)
        fail_row[++fail_count] = "  Failed " shard " " name (reason == "" ? "" : ": " reason)
    }
    outcome_count[outcome]++
    ran_ids[id_key] = 1
}

function do_count(    slot, count, fields, kind, name, actual, expected_count, listed_name, id_key, summary, class_name, assembly_name) {
    for (slot = 1; slot <= manifest_count; slot++) {
        count = split(manifest[slot], fields, "\t")
        kind = fields[1]
        if (kind == "EXPECTED") {
            load_expected(fields[2])
        } else if (kind == "TRX") {
            if (fields[3] != "" && (getline probe < fields[3]) >= 0) {
                close(fields[3])
                read_trx(fields[3], fields[2])
            } else {
                close(fields[3])
                fail_row[++fail_count] = "FAIL " fields[2] ": no TRX file"
            }
        } else if (kind != "") {
            die("unknown count line: " manifest[slot])
        }
    }
    for (name in trx_seen) {
        if (!(name in covered)) {
            fail_row[++fail_count] = "FAIL unexpected: " name
            continue
        }
        listed_name = covered[name]
        actual = name_id_count[name]
        if (listed_name == name && actual > listed_count[name]) {
            fail_row[++fail_count] = "FAIL ran " actual " times, expected " listed_count[name] " (" result_shard[name] "): " name
        }
    }
    for (id_key in id_dup) {
        fail_row[++fail_count] = "FAIL ran more than once (" id_shards[id_key] "," id_dup[id_key] "): " id_name[id_key]
    }
    for (name in listed_count) {
        if (name in trx_seen) {
            if (name_id_count[name] < listed_count[name]) {
                fail_row[++fail_count] = "FAIL missing: " name " (x" (listed_count[name] - name_id_count[name]) ")"
            }
        } else if (!(name in covered_listed)) {
            fail_row[++fail_count] = "FAIL missing: " name
        }
    }
    for (name in listed_count) {
        assembly_expected[listed_assembly[name]] += listed_count[name]
    }
    for (assembly_name in assembly_expected) {
        if ((assembly_results[assembly_name] + 0) == 0) {
            fail_row[++fail_count] = "FAIL " assembly_name ": no result"
        }
    }
    ran = 0
    for (id_key in ran_ids) {
        if (id_name[id_key] in covered) {
            ran++
        }
    }
    listed_total = 0
    for (name in listed_count) {
        listed_total += listed_count[name]
    }
    for (class_name in class_duration) {
        printf "CLASS_SECONDS\t%s\t%.3f\n", class_name, class_duration[class_name]
    }
    print "LISTED=" listed_total
    print "RAN=" ran
    print "PASSED=" (outcome_count["Passed"] + 0)
    print "FAILED_OUTCOME=" (outcome_count["Failed"] + outcome_count["Error"] + outcome_count["Timeout"] + outcome_count["Aborted"] + 0)
    print "SKIPPED=" (outcome_count["Skipped"] + outcome_count["NotExecuted"] + 0)
    if (fail_count == 0) {
        print "COUNT_OK tests=" ran " each_once=yes"
        print "PASS: " ran " tests, each exactly once"
    } else {
        count_bad = 0
        for (slot = 1; slot <= fail_count; slot++) {
            if (index(fail_row[slot], "FAIL ") == 1) {
                count_bad++
            }
            print fail_row[slot]
        }
        if (count_bad == 0) {
            print "COUNT_OK tests=" ran " each_once=yes"
        } else {
            print "COUNT_OK tests=" ran " each_once=no"
        }
        print "TEST_FAILURES=" fail_count
    }
}

BEGIN {
    game_assembly = "Aow.Game.Tests"
    corpus_class = "Aow.Game.Tests.PersistCorpusUnionTests"
    FS = "\t"
}

{
    sub(/\r$/, "", $0)
    if ($0 != "") {
        manifest[++manifest_count] = $0
    }
}

END {
    if (mode == "plan") {
        do_plan()
    } else if (mode == "count") {
        do_count()
    } else {
        die("shard.awk mode is plan or count")
    }
}
