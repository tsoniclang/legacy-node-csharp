export function reduced(path: string, above: boolean, rooted: boolean, trailing: boolean): string {
    let bytes = path.toBytes();
    const root: uint32 = rooted ? 1 : 0;
    let floor = root;
    let used = root;
    let read = root;
    while (read < bytes.count) {
        if (bytes[read] === 47) {
            read += 1;
            continue;
        }
        let first = read;
        while (read < bytes.count && bytes[read] !== 47) read += 1;
        const dot = bytes[first] === 46;
        if (dot && read - first === 1) continue;
        const parent = dot && read - first === 2 && bytes[first + 1] === 46;
        if (parent && used > floor) {
            while (used > floor && bytes[used - 1] !== 47) used -= 1;
            if (used > floor) used -= 1;
            continue;
        }
        if (parent && !above) continue;
        if (used > root) {
            bytes[used] = 47;
            used += 1;
        }
        if (used === first) {
            used = read;
        } else {
            while (first < read) {
                const byte = bytes[first];
                bytes[used] = byte;
                used += 1;
                first += 1;
            }
        }
        if (parent) floor = used;
    }
    if (used === 0) return "";
    if (trailing && used > root) {
        bytes[used] = 47;
        used += 1;
    }
    return string.fromBytes(bytes.slice(0, used)) ?? "";
}

// Node keeps trailing separators when a longer suffix matches the whole component.
export function withoutSuffix(path: string, start: Position, end: Position, suffix: string): string {
    const name = path.slice(start, end);
    if (suffix.isEmpty) return name;
    if (suffix === path) return "";
    if (name === suffix) return name;
    if (name.endsWith(suffix)) return name.slice(name.start, name.findLast(suffix) ?? name.end);
    if (suffix.endsWith(name) && suffix.byteCount <= path.byteCount) return path.slice(start);
    return name;
}
