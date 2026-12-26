import { reduced, withoutSuffix } from "./path/lexical";
import { cwd } from "./process";

export function basename(path: string): string { return basename(path, ""); }

export function basename(path: string, suffix: string): string {
    const end = trimmed(path);
    return withoutSuffix(path, partStart(path, end), end, suffix);
}

export function dirname(path: string): string {
    if (path.isEmpty) return ".";
    const absolute = path.startsWith("/");
    // The separator in front of the last part. The first character is never that one.
    const before = partStart(path, trimmed(path)).previous();
    if (before === null || before === path.start) return absolute ? "/" : ".";
    if (absolute && (path.start.next() ?? path.start) === before) return "//";
    return path.slice(path.start, before);
}

export function isAbsolute(path: string): boolean { return path.startsWith("/"); }

export function join(...parts: Slice<string>): string {
    let used: string[] = [];
    for (const input of parts) {
        if (!input.isEmpty) used.add(input);
    }
    if (used.count === 0) return ".";
    return normalize(used.join("/"));
}

export function normalize(path: string): string {
    if (path.isEmpty) return ".";
    const absolute = path.startsWith("/");
    let result = reduced(path, !absolute);
    if (result.isEmpty) {
        if (absolute) return "/";
        return path.endsWith("/") ? "./" : ".";
    }
    if (path.endsWith("/")) result += "/";
    return absolute ? "/" + result : result;
}

export function relative(from: string, to: string): string {
    const source = resolve(from);
    const target = resolve(to);
    if (source === target) return "";
    const left = parts(source);
    const right = parts(target);
    let shared: uint32 = 0;
    while (shared < left.count && shared < right.count && left[shared] === right[shared]) shared += 1;
    let result: string[] = [];
    for (let i: uint32 = shared; i < left.count; i += 1) result.add("..");
    for (let i: uint32 = shared; i < right.count; i += 1) result.add(right[i]);
    return result.join("/");
}

export function resolve(...parts: Slice<string>): string { return resolveAll(parts); }

function partStart(path: string, end: Position): Position {
    let place = end;
    while (true) {
        const before = place.previous();
        if (before === null || (before.code ?? 0) === "/".code) return place;
        place = before;
    }
}

function parts(path: string): string[] {
    let found: string[] = [];
    for (const part of path.split("/")) {
        if (!part.isEmpty) found.add(part);
    }
    return move(found);
}

function resolveAll(inputs: Slice<string>): string {
    let result = "";
    let absolute = false;
    let index = inputs.count;
    while (index > 0 && !absolute) {
        index -= 1;
        const input = inputs[index];
        if (input.isEmpty) continue;
        result = input + "/" + result;
        absolute = input.startsWith("/");
    }
    if (!absolute) result = cwd() + "/" + result;
    return "/" + reduced(result, false);
}

// The place behind the last character that is not a "/".
function trimmed(path: string): Position {
    let place = path.end;
    while (true) {
        const before = place.previous();
        if (before === null || (before.code ?? 0) !== "/".code) return place;
        place = before;
    }
}
