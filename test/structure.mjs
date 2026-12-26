import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { fileURLToPath } from "node:url";

const root = new URL("../", import.meta.url);
const bytes = file => readFileSync(new URL(file, root));
const manifest = JSON.parse(bytes("tsonic.json"));
assert(["js:", "node:"].includes(manifest.name));
const provider = manifest.name === "js:" ? "globals" : "node";
const namespaceLine = "namespace tsonic." + provider + "_csharp;\n";
const pinned = JSON.parse(bytes("form.json"));
const files = readdirSync(new URL("src/", root), { recursive: true, withFileTypes: true })
    .filter(f => f.isFile()).map(f => f.parentPath.slice(fileURLToPath(root).length).replace(/\/$/, "") + "/" + f.name);
for (const [repo, {commit, files: paths}] of Object.entries(pinned)) {
    const sibling = new URL("../" + repo, root);
    const dir = fileURLToPath(existsSync(sibling) ? sibling : new URL("../../speed-hana/" + repo, root));
    const git = (...args) => execFileSync("git", ["-C", dir, ...args]);
    assert.match(commit, /^[0-9a-f]{40}$/);
    for (const file of paths) {
        const source = git("show", commit + ":" + file);
        const local = bytes(file);
        if (repo === "globals-csharp" && file.startsWith("src/") && file.endsWith(".cs")) {
            const header = "namespace tsonic.globals_csharp;\n";
            assert(source.toString().startsWith(header), file);
            assert(local.subarray(namespaceLine.length).equals(source.subarray(header.length)), file);
        } else assert(local.equals(source), file);
    }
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
    if (path.endsWith(".cs")) {
        assert(text.startsWith(namespaceLine), path);
        assert(text.trimEnd().split("\n").length <= 600, path);
    }
    if (!path.endsWith(".rules.json")) continue;
    const stem = path.slice(0, -11);
    for (const ext of [".ts", ".cs"]) assert(existsSync(new URL(stem + ext, root)), path);
}

// A .ts file, its .cs and .rules.json companions and its subfolder form one unit.
function checkFolder(path) {
    const units = new Set();
    for (const entry of readdirSync(new URL(path + "/", root), { withFileTypes: true })) {
        if (entry.isDirectory()) checkFolder(path + "/" + entry.name);
        units.add(entry.name.replace(/\.(?:rules\.json|ts|cs)$/, ""));
    }
    if (path === "src") {
        for (const name of units) {
            if (files.includes("src/" + name + ".ts") && !manifest.internal.includes(name)) units.delete(name);
        }
    }
    assert(units.size <= 20, path + " has " + units.size + " units");
}
for (const path of ["src", "test/native", "test/cost"]) checkFolder(path);
