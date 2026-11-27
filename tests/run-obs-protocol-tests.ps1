$ErrorActionPreference = 'Stop'
# All runtime I/O and build products are isolated; no OBS process is launched or inspected.
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
$run = Join-Path $tempRoot ('ShadBuffer-protocol-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
try {
    $project = Join-Path $PSScriptRoot 'ObsProtocolTests.csproj'
    dotnet build $project -v minimal "-p:BaseIntermediateOutputPath=$run/obj/" "-p:BaseOutputPath=$run/bin/"
    if ($LASTEXITCODE -ne 0) { throw 'Protocol test build failed.' }
    & (Join-Path $run 'bin/Debug/net48/ObsProtocolTests.exe') $run
    if ($LASTEXITCODE -ne 0) { throw 'Protocol tests failed.' }
}
finally {
    # Verify the absolute target immediately before recursive cleanup.
    $target = [IO.Path]::GetFullPath($run)
    if ([IO.Path]::GetDirectoryName($target) -ne $tempRoot -or
        [IO.Path]::GetFileName($target) -notmatch '^ShadBuffer-protocol-[a-f0-9]{32}$') {
        throw 'Refusing to clean an unexpected test path.'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
