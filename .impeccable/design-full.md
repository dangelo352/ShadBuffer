# ShadBuffer Plus interface

Native Windows capture controls, intended to be glanced at over a game. Preserve the
existing dark graphite and violet identity. Aim for precise, familiar controls rather
than a decorated dashboard. No perpetual animation, GPU-heavy blur or fake activity.

## Shared language

* Segoe UI for native labels; Segoe UI Semibold for compact section/action emphasis.
* Segoe MDL2 Assets icon family. Icons pair with labels or have an accessible action name.
* Background #18181B; panel #27272A; top bar #1F1F23; borders #3F3F46.
* Main text #F4F4F5; secondary #A1A1AA; accent #6D5EF5; error text #FCA5A5.
* Use the existing Ui.S scaling and shared components, not unscaled one-off controls.
* Focus has a visible light outline. Selection uses the established violet marker.
* Tight grouping within recording actions; distinct separation from health and microphone.

## Sidebar and library

Keep the left-edge sidebar at 378 logical pixels. Header has a legible wordmark, Settings
and Close. Replay-save is the primary explicit action. Capture/storage health is compact,
factual, and visually secondary. Preview and unavailable states must not imply capture.

The adjacent library uses the same dark text fields, dropdowns and action styling. Filters
wrap with width; the grid uses visible-row drawing. Empty results explain the next action.
Settings reuse the same panels and controls; shortcut editing lives in the Hotkeys tab.

## Input

Every actionable custom control participates in Tab order, has visible focus, and responds
to Enter/Space without key-repeat triggering extra recording actions. Decorative controls
remain outside Tab order. Disabled controls cannot dispatch actions. Icon controls expose
accessible names; toggles expose checked state.

Shortcut labels show the actual settings. They are editable, validated as a complete set,
and checked against Windows before Apply. Restore defaults edits a draft; Apply activates
it. No silent reassignment, capture restart or takeover of another app's keys.

## Evidence

Native preview renders inspected at 1280x720 and 1920x1080. Controls are also tested for
keyboard, disabled, focus-loss and accessibility activation. A preview render is narrower
evidence than live game capture; keep that distinction in validation notes.
