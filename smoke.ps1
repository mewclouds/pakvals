param(
    [string]$FixtureRoot = (Join-Path $PSScriptRoot 'fixtures'),
    [string]$RuntimeRoot = 'C:\Program Files\dotnet\x64'
)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$env:DOTNET_ROOT = $RuntimeRoot
$unicodePath = Join-Path $FixtureRoot ("test-{0}.txt" -f [char]0x96ea)
$exe = Join-Path $PSScriptRoot 'bin\Debug\net10.0\Pakvals.exe'
$files = @(Get-ChildItem $FixtureRoot -Recurse -File | Where-Object { $_.Extension -in '.pak', '.pak_disabled', '.utoc', '.ucas' } | ForEach-Object FullName)
$requests = @(
    @{ id='1'; operation='version' },
    @{ id='2'; operation='inspect_bundles'; files=$files },
    @{ id='3'; operation='inspect_bundles'; files=@('') },
    @{ id='4'; operation='inspect_bundles'; files=@() },
    @{ id='2'; operation='inspect_bundles'; files=$files },
    @{ id='5'; operation='inspect_bundles'; files=@($unicodePath) }
)
$lines = @($requests | ForEach-Object { ConvertTo-Json -InputObject $_ -Compress -Depth 10 })
$replies = @($lines | & $exe)
if ($LASTEXITCODE -ne 0 -or $replies.Count -ne 6) { throw 'Worker failed.' }
if ($replies[1] -cne $replies[4]) { throw 'Repeated inspection returned different results or order.' }
$results = @($replies | ForEach-Object { $_ | ConvertFrom-Json })
$expectedFolders = @($files | ForEach-Object { Split-Path $_ -Parent } | Select-Object -Unique)
$actualFolders = @($results[1].bundles | ForEach-Object folder)
if (($expectedFolders -join "`n") -cne ($actualFolders -join "`n")) { throw 'Bundle order changed.' }
if ($results[0].protocol_version -ne 2 -or $results[2].code -ne 'invalid_request' -or $results[3].bundles.Count -ne 0) { throw 'Protocol check failed.' }
if ($results[5].rejected_files[0].path -cne $unicodePath) { throw 'Unicode path was not preserved.' }
$bundles = @{}
foreach ($bundle in $results[1].bundles) { $bundles[(Split-Path $bundle.folder -Leaf)] = $bundle }
$expected = @{
    '01-complete'='inspected'; '02-missing-ucas'='incomplete'; '03-missing-utoc'='incomplete';
    '04-missing-pak'='incomplete'; '05-pak-only'='unknown'; '06-utoc-only'='incomplete';
    '07-disabled'='inspected'; '08-ambiguous'='ambiguous'; '09-classic'='inspected';
    '10-encrypted'='inspected'; '11-corrupt'='error'
}
foreach ($name in $expected.Keys) {
    if ($null -eq $bundles[$name] -or $bundles[$name].status -ne $expected[$name]) { throw "Unexpected status for $name" }
}
$original = $bundles['01-complete']; $encrypted = $bundles['10-encrypted']
if ($original.io_store_encrypted -ne $false -or $encrypted.io_store_encrypted -ne $true) { throw 'Encryption status is wrong.' }
if ($original.io_store_paths.Count -eq 0 -or @(Compare-Object $original.io_store_paths $encrypted.io_store_paths).Count -ne 0) { throw 'Encrypted and original paths differ.' }
if ($original.io_store_paths[0].StartsWith('..')) { throw 'IoStore paths are not normalized.' }
if ($bundles['09-classic'].pak_paths.Count -eq 0) { throw 'Classic PAK listing is empty.' }
if ($null -ne $bundles['02-missing-ucas'].io_store_paths -or $null -ne $bundles['03-missing-utoc'].io_store_paths) { throw 'Unavailable listings must be null.' }
if ($bundles['02-missing-ucas'].io_store_encrypted -ne $false) { throw 'Missing UCAS lost the UTOC encryption flag.' }
if ('ucas_not_supplied' -notin $bundles['02-missing-ucas'].issues.code -or 'utoc_not_supplied' -notin $bundles['03-missing-utoc'].issues.code) { throw 'Missing sidecar issue not reported.' }
$temporary = Join-Path ([IO.Path]::GetTempPath()) ("pakvals-smoke-{0}" -f [Guid]::NewGuid())
try {
    New-Item -ItemType Directory $temporary | Out-Null
    $source = Get-ChildItem (Join-Path $FixtureRoot '01-complete\*.utoc') | Select-Object -First 1
    foreach ($size in @(8, 90)) {
        $utoc = Join-Path $temporary "broken$size.utoc"
        $ucas = Join-Path $temporary "broken$size.ucas"
        Copy-Item $source.FullName $utoc
        $stream = [IO.File]::OpenWrite($utoc)
        try { $stream.SetLength($size) } finally { $stream.Dispose() }
        [IO.File]::WriteAllBytes($ucas, [byte[]]@())
        $request = ConvertTo-Json -Compress -InputObject @{ id='6'; operation='inspect_bundles'; files=@($utoc, $ucas) }
        $reply = $request | & $exe | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or 'iostore_read_failed' -notin $reply.bundles[0].issues.code) { throw 'Truncated UTOC was not reported.' }
        if ($size -eq 90 -and $reply.bundles[0].io_store_encrypted -ne $false) { throw 'Truncated UTOC lost the readable encryption flag.' }
    }
} finally {
    if (Test-Path $temporary) { Remove-Item $temporary -Recurse -Force }
}
Write-Host 'All fixture checks passed.'
