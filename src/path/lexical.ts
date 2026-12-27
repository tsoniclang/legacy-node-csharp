// What the rules of both kinds of path share.
import { ParsedPath } from "./parts";

// The extension of a last part, with its point.
export function extensionOf(name: string): string {
    if (name === "..") return "";
    const dot = name.findLast(".");
    if (dot === null || dot === name.start) return "";
    return name.slice(dot);
}

// The text a ParsedPath formats to, with the separator of one path syntax.
export function formatted(path: ParsedPath, separator: string): string {
    const dir = path.dir.isEmpty ? path.root : path.dir;
    let base = path.base;
    if (base.isEmpty) {
        let ext = path.ext;
        if (!ext.isEmpty && !ext.startsWith(".")) ext = "." + ext;
        base = path.name + ext;
    }
    if (dir.isEmpty) return base;
    if (dir === path.root) return dir + base;
    return dir + separator + base;
}

export declare function reduced(path: string, above: boolean, rooted: boolean, trailing: boolean): string;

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
