$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    $artifacts = Join-Path $repo 'artifacts'
    New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
    $output = Join-Path $artifacts ('ShadBufferPlus-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
    Compress-Archive -LiteralPath @(
        (Join-Path $repo 'bin/Release/net48/ShadBufferPlus.exe'),
        (Join-Path $repo 'bin/Release/net48/ShadBufferPlus.exe.config'),
        (Join-Path $repo 'README-PLUS.md'),
        (Join-Path $repo 'LICENSE')
    ) -DestinationPath $output
    Get-FileHash -LiteralPath $output -Algorithm SHA256
    Write-Output $output
} finally { Pop-Location }
