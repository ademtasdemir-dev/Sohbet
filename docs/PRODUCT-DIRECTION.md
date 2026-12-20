# Product direction — WhisperFlow (working name)

Status: initial product brief, not an implementation specification for every subsystem.
Target: Windows desktop, fully local/offline speech-to-text.

## Product principles

- Preserve the proven Sohbet audio capture, global hotkey, Whisper inference and text insertion paths unless a measured test demonstrates a reason to change them.
- No cloud transcription, telemetry, mandatory account, API key or subscription.
- Keep the interface compact, fast and predictable. Do not add verbose status copy where a clear icon, waveform and timer are sufficient.
- Treat gaming compatibility as a regression constraint. Do not inject into games, inspect game memory, hook graphics APIs or modify anti-cheat-sensitive processes. Keep the existing capture and hotkey architecture as the baseline. Never claim universal anti-cheat approval; test against the user's actual game and setup.
- Work on a separate branch. Do not change `main` until the user explicitly approves a tested release.

## Visual identity

Working name: WhisperFlow.

Direction: premium Windows utility, near-black surfaces, deep forest-green depth, electric/lime green accent, restrained white typography. Avoid generic neon cyberpunk effects, excessive glow and decorative clutter. Use consistent spacing, restrained borders, clear hierarchy and Fluent-inspired controls.

The logo must work at tiny sizes in the tray, taskbar, title bar and overlay. Primary concept: a distinctive W/voice mark with a speech or waveform cue. Deliver separate monochrome, dark-surface and light-surface variants, plus a simplified small-size glyph. Do not rely on tiny details or text inside the app icon.

## Main application

Retain the proven functional areas visible in the Sohbet screenshots:
- Dictation: ready/recording/transcribing states, live transcript preview, clear start action and copy action.
- History: searchable local entries, language and timestamp, copy and delete controls.
- Local AI models: installed/downloadable model catalogue, active model, hardware recommendation, backend status and model storage location.
- Settings: microphone and language, hotkey and recording mode, overlay, clipboard/text insertion, performance, appearance, startup and updates.

Use concise labels. Keep advanced controls grouped and out of the primary dictation flow.

## Recording and overlay requirements

- Start/stop with the configured global hotkey; ESC cancels.
- Implement pause/resume as a real recording state, not merely a decorative icon. Define and test how paused audio segments are joined before transcription.
- Provide selectable waveform visualizations. Every active recording overlay must show live audio activity; support at least two visual styles.
- Provide selectable overlay skins in both dark and light appearance. Include icon-led states for recording, paused, stopped/idle and processing. The app mark may be hidden independently to reduce width.
- Default to a compact horizontal capsule that does not cover browser tab titles. The user accepts covering bookmarks if necessary.
- Preserve the existing visual language of the supplied overlay references while reducing dimensions and removing unnecessary explanatory copy.
- Expose opacity/transparency, screen position and a live preview.
- Support moving the overlay with Ctrl + mouse drag. Ordinary interaction must remain click-through where appropriate; drag mode must be deliberate and must not steal focus during normal dictation.
- Ensure all overlay variants are DPI-aware and recover their position if a monitor is disconnected.

## Clipboard behavior

Make clipboard behavior explicit and testable. Do not silently clear the clipboard. Offer a setting that determines whether the dictated text remains on the clipboard after insertion or the previous clipboard contents are restored. Preserve supported clipboard formats where restoration is selected. Never clear the clipboard as a side effect of stopping or pausing a recording.

## Engineering and quality constraints

- Keep the existing .NET/WPF architecture and Whisper.net/NAudio integration unless a documented technical reason requires a change.
- Preserve local settings and history during upgrades; migrations must be backward-compatible.
- Add unit tests for pause/resume state transitions, clipboard policy, overlay settings serialization and hotkey transitions.
- Add integration/manual regression checks for microphone capture, transcription, text injection, multi-monitor/DPI behavior, sleep/resume, and the user's Call of Duty setup.
- Build a reproducible Windows x64 release and installer. Do not label the product finished until Release build, tests, installer launch and core workflows pass.

## Delivery sequence

1. Lock brand assets and compact UI/overlay design.
2. Map current code paths and settings serialization; document reuse versus replacement.
3. Implement the overlay variants, waveform choices, pause/resume and clipboard policy behind persisted settings.
4. Refine the main application visual system without regressing existing features.
5. Run automated tests and Windows manual regression tests.
6. Produce release notes and a signed-off installer candidate.

## Acceptance criteria

A release candidate is acceptable only when:
- existing dictation and model management still work;
- hotkey start/stop and ESC cancellation work globally;
- pause/resume preserves audio correctly;
- overlay stays compact, adjustable, movable in deliberate drag mode and visible over the intended applications;
- active overlays show live visualization;
- clipboard behavior matches the selected policy without accidental clearing;
- dark and light modes are complete;
- settings and history survive an upgrade;
- the Windows x64 build and installer pass smoke tests.
