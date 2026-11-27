# Combined-build validation — 2026-11-27

Base: ShadBuffer commit `8b161814b8e9f680ea821c265c4ccb7615cf48b6` (MIT).
Segra was inspected as a feature reference only; no source was copied from it.

## Executed

| Check | Result |
| --- | --- |
| Release net48 build | Pass, zero warnings/errors |
| Core behavior and shortcuts | 45 checks passed, including temporary real Windows hotkey registration/conflict/release |
| Custom control keyboard/accessibility | 86 checks passed |
| Library/query/favorites | 21 checks passed |
| Grid | Favorite/playback hit targets, folders and empty-result rendering passed |
| C# protocol | 19 checks passed, including 12 concurrent commands and four separate sender processes |
| Lua | 16 checks passed executing the actual Lua script with mocked OBS/Win32 |
| Clip export | 38 checks passed, including actual FFmpeg synthetic video/audio, export and decode |
| Export integrity | Original SHA256 unchanged; cancellation, staging cleanup and destination-race checks passed |
| Native sidebar rendering | Actual WinForms preview rendered and visually inspected |
| Packaging | ZIP containing executable, config, fork readme and MIT license built successfully |

225 enumerated checks, plus grid interaction/rendering checks. Protocol tests use doubles:
they establish the command/state behavior, not successful capture in a real OBS process.
The render preview contains generated/empty test content and does not capture the desktop.
Sidebar and Hotkeys settings renders were inspected at 1280x720 and 1920x1080; the
library was inspected at 1280x720, including its filters, empty state and native dropdown.
The Impeccable design skill's scoped polish guidance was applied. Its changed-file detector
returned no findings; that does not certify this native WinForms UI or replace render checks.
The Computer Use window inventory did not expose the background preview, so an interactive
end-to-end sidebar session was not established with that helper; the render/hit-target checks
are narrower evidence and are reported as such.

Tests used a workspace-owned TEMP directory because an initial net48 test process was
denied access to the inherited Windows TEMP path. No OS permission or security policy was
changed. Windows PowerShell's signed-script policy also blocked direct -File execution;
the scripts ran in the already-permitted PowerShell host without changing that policy.
The optional Lua run used an isolated existing lupa installation through PYTHONPATH;
normal app usage has no Python/lupa dependency.

## Not established

* Real OBS startup, capture, replay-save/screenshot completion and output finalization.
* Hardware encoding correctness on the user's 3090, quality, VRAM consumption, or FPS impact.
* Elevated/non-elevated named-mutex permissions or behavior while games/other recorders run.
* Specific anti-cheat acceptance; no anti-cheat certification is implied.
* Segra game highlights, HDR, device-loss recovery, signed updates or complete feature parity.

No NVIDIA recording, model server, DSH service, game, installed OBS settings or original
video was stopped, changed, or replaced for these tests. Tests created their own synthetic
fixtures and isolated settings. Development preview processes were stopped before rebuilds.

## Reproduce

From an allowed PowerShell host with .NET SDK and FFmpeg on PATH:

```powershell
.\scripts\Test-All.ps1
# Optional after installing lupa in an isolated Python environment:
python tests/test_obs_lua_protocol.py
.\scripts\Build-Portable.ps1
```

Each script fails if a required check fails. The export suite deliberately requires a real
FFmpeg executable; it does not silently count a missing executable as a passing test.
No trial recording software or media runtime is downloaded by these checks.
