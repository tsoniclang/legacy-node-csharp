import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";

const root = new URL("../../", import.meta.url);
const bytes = path => readFileSync(new URL(path, root));
const digest = data => createHash("sha256").update(data).digest("hex");
const releases = JSON.parse(bytes("native/releases.json"));
const provider = JSON.parse(bytes("package.json")).name;
const linux = "linux-x64", mac = "osx-arm64";
const expected = {
    "@tsonic/globals-csharp": { openssl: [mac] },
    "@tsonic/node-csharp": { "c-ares": [linux, mac], nghttp2: [linux, mac] }
}[provider];
assert(expected, provider);
assert.deepEqual(releases.map(r => r.name).sort(), ["c-ares", "nghttp2", "openssl"]);
for (const [name, targets] of Object.entries(expected)) {
    const release = releases.find(row => row.name === name);
    const license = "licenses/" + name + ".txt";
    assert.equal(digest(bytes(license)), release.licenseSha256, license);
    for (const rid of targets) {
        assert(release[rid], name + " lacks " + rid);
        const file = "runtimes/" + rid + "/native/" + release[rid];
        const binary = bytes(file);
        const stamp = JSON.parse(bytes(file + ".json"));
        assert.equal(stamp.source, release.sha256, file);
        assert.equal(stamp.version, release.version, file);
        assert.equal(stamp.binary, digest(binary), file);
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
