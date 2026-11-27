# Library upgrade

Original implementation inspired by library discovery/storage ideas, with no Segra source copied.

- Root view retains game folders until search, a date filter, or Favorites only is active. Filtered root results span all game folders; inside a folder they remain scoped to that folder.
- Search matches every whitespace-separated word against the combined filename and game folder, ignoring case. Ctrl+F selects the search field.
- Date filters use rolling 24-hour, 7-day and 30-day windows based on file modification time. Recently modified / Biggest first sorting applies to results.
- The star at the top right of each video toggles its favorite without opening playback. Clicking elsewhere opens the existing player, using the displayed results as its playlist. Existing player actions remain available.
- Favorites use absolute Windows paths, compared ignoring case, and persist in `library-favorites.json` under `Context.AppDir`, next to settings. Saves use atomic replacement with a `.bak` of the previous successful version. Invalid JSON is preserved and blocks writes; failures are shown in the summary. Missing media is not removed from favorites automatically. Moving a file does not transfer its favorite.
- The summary shows displayed video count/bytes, whole-current-library count/bytes, and available drive space. Values refresh on library scan, not continuously. F5 or Refresh rescans; Clear filters resets search/date/favorites.
- Empty-result guidance distinguishes filtering from an empty library. Filenames are shown on video cards. Grid painting visits visible rows and hit testing computes the tile directly.
- Active-recording exclusion now also applies inside game folders. No automatic deletion or media modification is performed.

Run from the repository root on Windows with the .NET SDK:

```powershell
dotnet build ShadBuffer.csproj --no-restore
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-LibraryTests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-LibraryGrid.ps1
```

The first test script compiles an isolated net48 console test in a fresh temporary directory (21 checks). The second loads the built assembly without executing its entry point, exercises favorite/playback hit targets, and renders folder/empty-result grids to an in-memory bitmap. Neither test installs or starts OBS. The control test defaults to `bin/Debug/net48/ShadBufferPlus.exe`; use `-AssemblyPath` for another output name.
