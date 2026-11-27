$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    # Isolate child-runtime temp I/O; some Windows environments deny inherited TEMP to net48 children.
    $priorTemp = $env:TEMP
    $priorTmp = $env:TMP
    $env:TEMP = Join-Path $repo 'work-temp'
    $env:TMP = $env:TEMP
    New-Item -ItemType Directory -Path $env:TEMP -Force | Out-Null
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    dotnet run --project tests/CoreChecks/CoreChecks.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Core checks failed' }
    & ./tests/Run-LibraryTests.ps1
    & ./tests/Test-LibraryGrid.ps1 -AssemblyPath (Join-Path $repo 'bin/Release/net48/ShadBufferPlus.exe')
    dotnet run --project tests/OverlayControls.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Overlay keyboard/accessibility checks failed' }
    & ./tests/run-obs-protocol-tests.ps1
    dotnet run --project tests/ClipExport.Tests.csproj
    if ($LASTEXITCODE -ne 0) { throw 'Export checks failed (ffmpeg required on PATH)' }
} finally {
    $env:TEMP = $priorTemp
    $env:TMP = $priorTmp
    Pop-Location
}
