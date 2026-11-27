# ShadBuffer Plus

Personal Windows recorder fork: ShadBuffer's left-edge overlay and OBS capture,
with an expanded local library and Segra-inspired workflow features.

This is an **alpha**, not a claim of complete Segra feature parity. The implementation
is original MIT code on top of ShadBuffer. No GPL Segra source was incorporated.
The original [ShadBuffer](https://github.com/seandotnet/ShadBuffer) license and attribution
remain in LICENSE. [Segra](https://github.com/Segergren/Segra) informed the feature comparison.

## Included

* Alt+Z left sidebar; customizable replay, recording, microphone and screenshot shortcuts.
  See docs/KEYBINDINGS.md. All six keys have one helper owner; conflicts are reported.
* Native dark controls with visible keyboard focus, Tab navigation, Enter/Space activation,
  and accessible names/states. Hotkeys has a restore-defaults action.
* OBS hardware-encoder selection and H.264/HEVC/AV1 capability detection.
* One OBS capture backend, not simultaneous Segra and ShadBuffer instances.
* Game-organized clips and recordings, thumbnails, playback, recent/largest sorting.
* Filename/game search (Ctrl+F), date filters, persistent favorites, F5 refresh,
  storage totals and available drive space. Grid painting visits visible rows only.
* Non-destructive, cancellable stream-copy trimming using a separately installed FFmpeg.
  Cuts approximate keyframes; originals and existing destinations are never overwritten.
* Separate audio tracks and crash-safe MKV output enabled by default.
* Balanced NVENC P5 or lower-impact P3. Lookahead, multipass and psycho-visual AQ are off.
  P3 is a speed/efficiency tradeoff, not guaranteed identical quality or measured lower VRAM.
* Adjustable compressed replay RAM ceiling. This is system RAM, not a GPU VRAM reservation;
  limiting it can shorten the retained replay below the requested time.
* Optional allowlisted game-process recording. Enter executable names in Settings > Games.
  It polls process existence, not game memory. Alt-tab does not stop a session. Only the
  recording it started is stopped on game exit; manual stop suppresses auto-restart until exit.
* Actual backend heartbeat/profile/PID validation, correlated dispatch acknowledgments,
  cross-process serialization, and observed recording-state transitions. Ambiguous
  commands are not silently retried. See tests/OBS-PROTOCOL.md for exact guarantees.
* Sidebar health and low-space warnings. Warnings never delete recordings.
* Atomic settings replacement with a previous-version .bak file.

## Launch and build

Requires Windows 10/11 and .NET Framework 4.8. Building requires a current .NET SDK
and .NET Framework reference assemblies (SDK restore supplies them on this build).

```powershell
dotnet build -c Release
.\bin\Release\net48\ShadBufferPlus.exe --preview
```

Preview does not start capture, register global hotkeys, modify real OBS settings, or
apply settings. It uses an isolated preview directory below TEMP. Close the sidebar to exit.
The normal executable opens the upstream OBS setup screen. Its setup backs up OBS config
but does change the active OBS profile/collection and installs its helper. Close any active
recording before setup. Existing NVIDIA/OBS Alt+Z/Alt+F10 keys can conflict; rebind one app.

The fork uses its own ShadBufferPlus app directory, profile, scene collection, startup-task
names, mutex and media folders. Startup-at-login, administrator mode and Game Bar changes
are **off by default**. They can be enabled in settings. Setup still contains upstream
administrative OBS installation/task plumbing; non-admin capture alone is not a promise
that initial setup will never ask for elevation.

```powershell
.\scripts\Test-All.ps1
.\scripts\Build-Portable.ps1
```

Portable here means a zipped executable/config file, not a bundled portable OBS runtime.
OBS must already be installed or be installed through normal setup. FFmpeg is optional
unless using trim/export; it is discovered on PATH or browsed for explicitly. No automatic
FFmpeg download occurs. Optional Lua protocol checks need Python + lupa.

## Validation and limits

See docs/VALIDATION.md for results. Tests exercise real FFmpeg encode/export/decode on a
synthetic clip, rendering/hit targets, state policy, and actual Lua under mocked OBS/Win32.
No live game capture, end-to-end OBS finalization, anti-cheat certification, comparative
GPU usage, HDR capture or elevated/non-elevated mutex behavior has been established.

Not implemented from Segra: game-event automatic highlights, per-game integrations,
HDR capture pipeline, bundled libobs runtime, signed updates, or device-loss recovery
equivalent to Segra. We have not copied its whole application or its branding.

Game capture uses OBS's capture hook; the separate sidebar is a normal window. Desktop
capture creates no game capture source but records other windows/notifications too. No
universal anti-cheat compatibility is promised. The inherited uploader is manual and
requires its existing disclosure before sending a clip; nothing is automatically uploaded.

To roll back development: upstream remains configured as the upstream git remote. Our
changes live on feature/unified-recorder in the personal fork. Quit the helper before
replacing binaries. Use the app's Remove action to restore backed-up OBS settings if setup
was performed; merely closing the overlay does not stop the backend.
