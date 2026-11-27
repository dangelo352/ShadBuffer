$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char[]]'\/')
$tempName = 'shadbuffer-library-tests-' + [guid]::NewGuid().ToString('N')
$tempProject = [IO.Path]::GetFullPath((Join-Path $tempBase $tempName))
New-Item -ItemType Directory -Path $tempProject | Out-Null
try {
    $sources = @('src/Library.cs', 'src/LibraryFeatures.cs', 'tests/LibraryTests.cs.txt') | ForEach-Object {
        '<Compile Include="' + [Security.SecurityElement]::Escape((Join-Path $repo $_)) + '" />'
    }
    $project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net48</TargetFramework><LangVersion>latest</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Reference Include="System.Drawing"/><Reference Include="System.Web.Extensions"/>' + ($sources -join '') + '</ItemGroup></Project>'
    $projectPath = Join-Path $tempProject 'LibraryTests.csproj'
    [IO.File]::WriteAllText($projectPath, $project)
    & dotnet build $projectPath --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Library test build failed' }
    & (Join-Path $tempProject 'bin/Debug/net48/LibraryTests.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Library tests failed' }
} finally {
    # Verify the absolute destination immediately before recursive cleanup.
    $resolved = [IO.Path]::GetFullPath($tempProject).TrimEnd([char[]]'\/')
    if (![string]::Equals([IO.Path]::GetDirectoryName($resolved), $tempBase, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -ne $tempName -or
        $tempName -notmatch '^shadbuffer-library-tests-[0-9a-f]{32}$') {
        throw "Refusing cleanup outside the exact generated temporary directory: $resolved"
    }
    if (Test-Path -LiteralPath $resolved) {
        $entry = Get-Item -LiteralPath $resolved -Force
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing recursive cleanup of a reparse point: $resolved"
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
