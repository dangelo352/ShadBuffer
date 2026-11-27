$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    $artifacts = Join-Path $repo 'artifacts'
    New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
    $output = Join-Path $artifacts ('ShadBufferPlus-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
    $package = Join-Path $artifacts ('package-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path (Join-Path $package 'docs') -Force | Out-Null
    foreach ($relative in @('bin/Release/net48/ShadBufferPlus.exe', 'bin/Release/net48/ShadBufferPlus.exe.config', 'README-PLUS.md', 'LICENSE')) {
        Copy-Item -LiteralPath (Join-Path $repo $relative) -Destination $package
    }
    Copy-Item -Path (Join-Path $repo 'docs/*.md') -Destination (Join-Path $package 'docs')
    Copy-Item -LiteralPath (Join-Path $repo 'DESIGN.md') -Destination $package
    Compress-Archive -Path (Join-Path $package '*') -DestinationPath $output
    Get-FileHash -LiteralPath $output -Algorithm SHA256
    Write-Output $output
} finally { Pop-Location }
