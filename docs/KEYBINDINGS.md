# Recording shortcuts

| Action | NVIDIA-style default |
| --- | --- |
| Open/close sidebar | Alt+Z |
| Save replay | Alt+F10 |
| Start/stop recording | Alt+F9 |
| Screenshot | Alt+F1 |
| Toggle instant replay | Alt+Shift+F10 |
| Toggle microphone | Ctrl+Alt+M |

All six route through the tray helper's Windows RegisterHotKey handler. Replay save is
not also bound in OBS: that avoids dispatching the same save through two independent
paths. Press-and-hold is registered with MOD_NOREPEAT. The sidebar also has clickable actions.

In Settings > Hotkeys, select a field and press its replacement. Escape cancels capture;
Tab moves on; Delete disables optional actions. Overlay and replay-save require a binding.
Restore NVIDIA-style keys changes the draft and is not active until Apply.

Parsing accepts case and whitespace variations and canonicalizes Ctrl/Control, Alt and
Shift. Duplicate modifier words, unknown modifiers, duplicate assigned chords, plain typing
keys and reserved Alt+F4/Ctrl+Alt+Delete are rejected. Global function keys and appropriate
modified keys remain available.

Apply temporarily releases only this helper's own registrations, probes the complete new
set against Windows, then restores the old set before applying. Registration is checked
again at activation; a race with another app is reported. It never unregisters another app's
keys or modifies NVIDIA configuration. Windows registration cannot diagnose a third-party
low-level keyboard hook; live game/default-key behavior still needs testing with that setup.

NVIDIA's overlay can already own these defaults. Rebind in one app before expecting both
to work. The tray icon remains a path to Settings if the overlay shortcut is unavailable.
Conflicts show a notification and a key-in-use hint in the sidebar.

Shortcut-only edits do not restart OBS. An older Plus profile with its own OBS replay-save
binding needs one explicit Apply to migrate it; Apply refuses to restart an active recording.
Until migration the helper does not add a second replay-save registration.

Validation includes all default round-trips, parser and duplicate checks, profile output,
old-profile detection, plus real Windows registration/conflict/release/re-registration using
a temporary Ctrl+Alt+Shift+F20–F24 test chord. Tests do not seize the shipped default keys.
