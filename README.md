# Pakvals

Pakvals reads PAK and IoStore bundles without changing them. It lists their internal paths and
reports missing files, duplicate matches and read errors.

## Build and run

Build with the .NET 10 x64 SDK. The executable needs the .NET 10 x64 runtime.

```sh
dotnet build
dotnet run --no-build
```

## Protocol version 2

Send one UTF-8 JSON object per line on stdin. Pakvals writes one reply per line to stdout
with the same string `id`.

`version` returns `worker_version` and `protocol_version`.

```json
{"id":"1","operation":"version"}
```

`inspect_bundles` takes absolute paths. Include any matching `.utoc` and `.ucas` files in the request.
Pakvals groups files by folder and base name.

```json
{"id":"2","operation":"inspect_bundles","files":["C:\\Mods\\Example.pak","C:\\Mods\\Example.utoc","C:\\Mods\\Example.ucas"]}
```

Pakvals handles one request at a time. It inspects up to four bundles at once and returns them in
input order. Each entry in `bundles` lists the format, status, primary file, enabled state, internal
paths and issues. Pakvals uses those paths to assign a category. Unsupported files appear in
`rejected_files`.

- An empty PAK on its own gets status `unknown`. It could be a standalone archive or part of an
  IoStore bundle.
- In `pak_paths` and `io_store_paths`, `null` means Pakvals could not list the paths. An empty
  array means it found no entries.

## Tests

Run the reader tests without mod files:

```sh
dotnet run --project tests/ReaderTests.csproj -c Release
```

The Windows script [smoke.ps1](smoke.ps1) checks the protocol version, bundle order, statuses and
read errors against local mods in `fixtures/`. It uses the Debug build. Override the paths with
`-FixtureRoot` and `-RuntimeRoot`. Keep mods out of Git.

## Attribution

`Readers/` contains modified archive readers from
[mewclouds/UAssetToolRivals at e266253](https://github.com/mewclouds/UAssetToolRivals/tree/e266253f0040dcb0f9160dc74e6789c7998f1b3f).
See the [GPL-3.0 license](LICENSE) and [third-party notices](NOTICE.md).
