import { createHash } from "node:crypto";
import { readFileSync, existsSync } from "node:fs";
import assert from "node:assert/strict";

const root = new URL("../", import.meta.url);
const node = existsSync(new URL("node-csharp.csproj", root));
const releases = JSON.parse(readFileSync(new URL(node ? "native/releases.json" : "../node-csharp/native/releases.json", root)));
const bytes = path => readFileSync(new URL(path, root));
for (const release of releases) {
    if (node === (release.name === "openssl")) continue;
    assert(bytes("licenses/" + release.name + ".txt").length > 100);
    for (const rid of ["linux-x64", "osx-arm64"]) {
        if (!release[rid]) continue;
        const file = "runtimes/" + rid + "/native/" + release[rid];
        const binary = bytes(file);
        const stamp = JSON.parse(bytes(file + ".json"));
        assert.equal(stamp.source, release.sha256, file);
        assert.equal(stamp.version, release.version, file);
        assert.equal(stamp.binary, createHash("sha256").update(binary).digest("hex"), file);
        if (rid === "linux-x64") {
            assert.equal(binary.readUInt32BE(), 0x7f454c46, file);
            assert.equal(binary.readUInt16LE(18), 62, file);
            const versions = binary.toString("latin1").match(/GLIBC_[A-Za-z0-9_.]+(?=\0)/g);
            assert(versions?.length, file + " lacks glibc requirements");
            for (const version of versions) {
                const match = /^GLIBC_2\.(\d+)(?:\.\d+)?$/.exec(version);
                assert(match && Number(match[1]) <= 27, file + " requires " + version);
            }
        } else {
            assert.equal(binary.readUInt32LE(), 0xfeedfacf, file);
            assert.equal(binary.readUInt32LE(4), 0x0100000c, file);
        }
    }
}
