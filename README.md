# @tsonic/node-csharp

This package provides the Tsonic `node:` modules for .NET 11 on Linux x64
and macOS on Apple silicon. Reference `node-csharp.csproj` from the program.
The project copies the native libraries for the selected runtime beside
the program on build and publish, including NativeAOT.

Start in a [C# application](https://github.com/tsoniclang/tsonic/blob/main/docs/handbook/csharp/build.md) with SDK `11.0.100`
and target framework `net11.0`. Keep the `node:path` import when switching targets. Install the
[matching package for JavaScript, Mojo, C# or Rust](https://github.com/tsoniclang/tsonic/blob/main/docs/handbook/modules/packages.md#match-the-import-to-the-package)
for Tsonic 0.3.0.

```sh
npm install @tsonic/node-csharp
dotnet add reference node_modules/@tsonic/node-csharp/node-csharp.csproj
dotnet restore
```

## Native dependencies

DNS and HTTP/2 need no separate installation. The package includes c-ares
and nghttp2. macOS builds use libcrypto 3 from @tsonic/globals-csharp for operations outside
.NET cryptography. Linux uses the system libcrypto.so.3. Install an updated
package to receive fixes for bundled libraries. See [host differences](docs/differences.md).

Compression loads `libz.so.1` on Linux or `libz.1.dylib` on macOS.
Keep `licenses/c-ares.txt` and `licenses/nghttp2.txt` with the corresponding
binaries when redistributing them. Keep the OpenSSL notice from
`@tsonic/globals-csharp` with its bundled libcrypto.

## Prepare the npm package

Keep `globals-csharp` beside this repository.
From `node-csharp`, run `npm run build:native` on each supported host with a C toolchain, make,
pkg-config, Perl, curl and tar. Linux also needs GCC and dpkg-deb to unpack the checksummed build inputs in `native/linux.json`. The sysroot stays under `.temp`. Collect both runtime folders with the binaries and their JSON stamps before running
`node test/architecture/package.mjs` in each repository. The release pins and checksums
are in `native/releases.json`. The generated binaries stay out of Git.
