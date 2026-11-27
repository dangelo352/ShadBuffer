param([string]$AssemblyPath)
$ErrorActionPreference = 'Stop'
if (!$AssemblyPath) { $AssemblyPath = Join-Path (Split-Path $PSScriptRoot -Parent) 'bin/Debug/net48/ShadBufferPlus.exe' }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($AssemblyPath))
$cache = New-Object ShadBuffer.MediaCache
$grid = New-Object ShadBuffer.LibraryGrid($cache)
$bitmap = New-Object Drawing.Bitmap(800, 500)
try {
    $grid.Size = New-Object Drawing.Size(800, 500)
    $file = New-Object ShadBuffer.LibraryFile
    $file.Path = 'C:\test\sample.mp4'
    $file.Name = 'sample.mp4'
    $files = New-Object 'Collections.Generic.List[ShadBuffer.LibraryFile]'
    $files.Add($file)
    $grid.ShowFiles($files, 'No matches')
    $script:stars = 0
    $script:opens = 0
    $grid.add_FavoriteToggled({ param($item) $script:stars++ })
    $grid.add_FileOpened({ param($item) $script:opens++ })
    $flags = [Reflection.BindingFlags]'NonPublic,Instance'
    $tile = $grid.GetType().GetMethod('Tile', $flags).Invoke($grid, @([int]0))
    $star = $grid.GetType().GetMethod('FavoriteBox', $flags).Invoke($grid, @($tile.PSObject.BaseObject))
    $up = $grid.GetType().GetMethod('OnMouseUp', $flags)
    $mouse = New-Object Windows.Forms.MouseEventArgs([Windows.Forms.MouseButtons]::Left, 1, ($star.X + 3), ($star.Y + 3), 0)
    [void]$up.Invoke($grid, @($mouse.PSObject.BaseObject))
    $mouse = New-Object Windows.Forms.MouseEventArgs([Windows.Forms.MouseButtons]::Left, 1, ($tile.X + 3), ($tile.Y + 60), 0)
    [void]$up.Invoke($grid, @($mouse.PSObject.BaseObject))
    if ($script:stars -ne 1 -or $script:opens -ne 1) { throw 'Favorite hit target interfered with playback' }
    $folders = New-Object 'Collections.Generic.List[ShadBuffer.LibraryFolder]'
    $folder = New-Object ShadBuffer.LibraryFolder
    $folder.Name = 'Space Game'
    $folder.Files.Add($file)
    $folders.Add($folder)
    $grid.ShowFolders($folders, 'clip', 'Empty')
    $grid.DrawToBitmap($bitmap, (New-Object Drawing.Rectangle(0, 0, 800, 500)))
    $files.Clear()
    $grid.ShowFiles($files, 'No matches. Clear filters.')
    $grid.DrawToBitmap($bitmap, (New-Object Drawing.Rectangle(0, 0, 800, 500)))
    Write-Output 'PASS: grid favorite/playback hit targets, folder rendering and empty search rendering; no recorder launched.'
} finally {
    $bitmap.Dispose()
    $grid.Dispose()
    $cache.Dispose()
}

