import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { fileURLToPath } from "node:url";

const root = new URL("../", import.meta.url);
const bytes = file => readFileSync(new URL(file, root));
const manifest = JSON.parse(bytes("tsonic.json"));
const pinned = JSON.parse(bytes("form.json"));
const files = readdirSync(new URL("src/", root), { recursive: true, withFileTypes: true })
    .filter(f => f.isFile()).map(f => f.parentPath.slice(fileURLToPath(root).length).replace(/\/$/, "") + "/" + f.name);
for (const [repo, {commit, files: paths}] of Object.entries(pinned)) {
    const sibling = new URL("../" + repo, root);
    const dir = fileURLToPath(existsSync(sibling) ? sibling : new URL("../../speed-hana/" + repo, root));
    const git = (...args) => execFileSync("git", ["-C", dir, ...args]);
    assert.match(commit, /^[0-9a-f]{40}$/);
    for (const file of paths) assert(bytes(file).equals(git("show", commit + ":" + file)), file);
    if (repo === "globals-csharp") {
        const network = git("ls-tree", "-r", "--name-only", commit, "src/network").toString()
            .split("\n").filter(f => f.endsWith(".cs")).sort();
        assert.deepEqual(files.filter(f => f.startsWith("src/network/") && f.endsWith(".cs")).sort(), network);
        for (const f of network) assert(paths.includes(f), f);
    }
}
for (const name of manifest.internal) assert(files.includes("src/" + name + ".ts"), name);
for (const path of files) {
    const text = bytes(path).toString();
    if (path.endsWith(".cs")) assert(text.trimEnd().split("\n").length <= 600, path);
    if (!path.endsWith(".rules.json")) continue;
    const stem = path.slice(0, -11);
    for (const ext of [".ts", ".cs"]) assert(existsSync(new URL(stem + ext, root)), path);
}
