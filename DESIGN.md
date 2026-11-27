---
name: ShadBuffer Plus
description: Native Windows recording controls and a local clip library.
colors:
  background: "#18181B"
  panel: "#27272A"
  bar: "#1F1F23"
  border: "#3F3F46"
  text: "#F4F4F5"
  muted: "#A1A1AA"
  accent: "#6D5EF5"
  error: "#FCA5A5"
typography:
  body:
    fontFamily: "Segoe UI"
    fontSize: "13px"
  title:
    fontFamily: "Segoe UI Semibold"
    fontSize: "19px"
components:
  action:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.text}"
  primary-action:
    backgroundColor: "{colors.accent}"
    textColor: "{colors.text}"
---

# ShadBuffer Plus

## Overview
Precise, familiar dark controls over a game. No perpetual animation or fake activity.

## Colors
Use the tokens above; errors use error text, selection uses the violet accent.

## Typography
Segoe UI labels; Semibold for action emphasis; Segoe MDL2 Assets icons with action names.

## Layout
378-logical-pixel left sidebar, adjacent library. Scale through Ui.S. Group recording
actions tightly; separate compact health and microphone controls. Filters wrap with width.

## Components
Use shared controls from src/OverlayControls.cs. Actions support Tab, Enter/Space, visible
focus, disabled states and accessible names. Decorative paint stays outside Tab order.
Hotkeys edit a draft; Apply validates conflicts. Never seize another app's keys.

## Do's and Don'ts
Keep status factual. Preview is not capture. Test 720p/1080p renders and keyboard paths.
Preserved detail: [.impeccable/design-full.md](.impeccable/design-full.md).
