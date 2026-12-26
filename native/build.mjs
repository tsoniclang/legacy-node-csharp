import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { basename, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = fileURLToPath(new URL("..", import.meta.url));
const globals = resolve(root, "../globals-csharp");
const releases = JSON.parse(readFileSync(new URL("releases.json", import.meta.url)));
const platform = process.platform + "-" + process.arch;
const mac = platform === "darwin-arm64";
if (!mac && platform !== "linux-x64") throw new Error("Build natively on Linux x64 or macOS arm64");
const rid = mac ? "osx-arm64" : platform;
const cache = join(root, ".temp/native");
mkdirSync(cache, { recursive: true });
const sha = file => createHash("sha256").update(readFileSync(file)).digest("hex");

const env = { ...process.env, CFLAGS: "-O2 -DNDEBUG" };
env.PKG_CONFIG_LIBDIR = join(cache, "empty");
env.PKG_CONFIG_PATH = "";
mkdirSync(env.PKG_CONFIG_LIBDIR, { recursive: true });
if (mac) env.MACOSX_DEPLOYMENT_TARGET = "11.0";
else linuxHeaders();

function run(cwd, tool, args) {
    execFileSync(tool, args, { cwd, stdio: "inherit", env });
}

function download({ url, sha256 }) {
    const archive = join(cache, basename(url));
    if (!existsSync(archive)) run(cache, "curl", ["--fail", "--location", "--proto", "=https", "-o", archive, url]);
    if (sha(archive) !== sha256) throw new Error("Source checksum differs for " + url);
    return archive;
}

function linuxHeaders() {
    // Only build inputs. No package scripts run and no system files change.
    const sysroot = mkdtempSync(join(cache, "sysroot-"));
    const pins = JSON.parse(readFileSync(new URL("linux.json", import.meta.url)));
    for (const pin of pins) run(cache, "dpkg-deb", ["-x", download(pin), sysroot]);
    const arch = "x86_64-linux-gnu";
    const lib = join(sysroot, "usr/lib", arch);
    env.CC = "gcc";
    env.CFLAGS += " -std=gnu11 --sysroot=" + sysroot;
    env.CPPFLAGS = "--sysroot=" + sysroot;
    env.LDFLAGS = "--sysroot=" + sysroot + " -B" + lib + "/ -L" + lib + " -L" + join(sysroot, "lib", arch);
}

function unpack({ name, version, url, sha256 }) {
    const archive = download({ url, sha256 });
    const work = mkdtempSync(join(cache, name + "-"));
    run(work, "tar", ["-xzf", archive]);
    return join(work, name + "-" + version);
}

function build(work, release) {
    const file = release[rid];
    if (release.name === "openssl") {
        run(work, "./Configure", ["darwin64-arm64-cc", "shared", "no-tests", "no-apps", "no-docs", "no-module", "no-engine", "no-zlib"]);
        run(work, "make", ["-j2", "build_generated"]);
        run(work, "make", ["-j2", file]);
        return join(work, file);
    }
    const cares = release.name === "c-ares";
    run(work, "./configure", ["--disable-dependency-tracking", "--disable-static", "--enable-shared",
        cares ? "--disable-tests" : "--enable-lib-only"]);
    const folder = cares ? "src/lib" : "lib";
    run(work, "make", ["-j2", "-C", folder, cares ? "libcares.la" : "libnghttp2.la"]);
    return join(work, folder, ".libs", file);
}

function bundle(release) {
    const file = release[rid];
    const work = unpack(release);
    const built = build(work, release);
    const output = join(release.name === "openssl" ? globals : root, "runtimes", rid, "native");
    mkdirSync(output, { recursive: true });
    copyFileSync(built, join(output, file));
    if (mac) {
        run(output, "install_name_tool", ["-id", "@rpath/" + file, file]);
        run(output, "strip", ["-x", file]);
        run(output, "codesign", ["--force", "--sign", "-", file]);
    } else run(output, "strip", ["--strip-unneeded", file]);
    const stamp = { version: release.version, source: release.sha256, binary: sha(join(output, file)) };
    writeFileSync(join(output, file + ".json"), JSON.stringify(stamp) + "\n");
}

for (const release of releases) if (release[rid]) bundle(release);
