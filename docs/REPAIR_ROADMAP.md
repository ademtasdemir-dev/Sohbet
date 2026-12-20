# Sohbet 2.0 – Repair Roadmap

This document defines the isolated repair effort. The `main` branch remains the untouched reference implementation.

## Product direction

Rebuild the application experience around the supplied WhisPaste reference screenshots while retaining Sohbet's local-first Windows architecture and working dictation capabilities where verified.

## Required navigation

- Übersicht
- Textbausteine
- Notizen
- Aufnahmen
- Smart Mode
- Wörterbuch
- Statistik
- Einstellungen

The navigation and page structure are a design target. Every page must have a real data model, persistence and working interactions; decorative placeholders do not count as implementation.

## Architecture workstreams

1. **UI shell and themes** – consistent sidebar navigation, responsive content layout, bottom dictation bar, Dark and Light themes, consistent component states.
2. **Capture and history** – preserve microphone selection, global hotkey, push-to-talk/toggle, Whisper model selection, local transcript history, search, details, copy and deletion.
3. **Notes** – independent note entity, create/edit/delete, autosave, search, favorites and tags.
4. **Dictionary** – explicit phrase replacement rules, case behavior, ordering, enable/disable, import/export and deterministic tests.
5. **Text templates** – named reusable text blocks, insertion and management.
6. **Statistics** – derived from persisted events: word count, recording count, duration, duration distribution, model usage and clearly disclosed local/cloud cost estimates where applicable.
7. **Transcription quality** – maintain raw Whisper output separately from cleaned/corrected output. Never claim Whisper itself performs grammar correction. Language-aware correction must be opt-in, deterministic where rule-based, testable, reversible, and must preserve German, Turkish and English content.
8. **Reliability** – automated unit tests, Windows build, installer verification, migration checks, error handling and performance measurement.

## Non-negotiable safeguards

- Do not modify `main` during repair work.
- All implementation commits go to `repair/sohbet-2-foundation` or later feature branches derived from it.
- Do not silently rewrite semantic content during correction.
- Keep local data local unless the user explicitly enables a cloud feature.
- No UI control is considered complete unless its interaction and persistence work.
- Build and tests must be reported honestly. A passing static review is not a successful runtime test.

## Current verified baseline

- WPF / .NET 10 Windows application.
- NAudio capture, Whisper.net transcription and global hotkey workflow exist.
- Local history and settings services exist.
- Dark, Light and System palette resources exist.
- Current transcript post-processor removes whitespace and common artifacts only; it is not a German spellchecker or grammar engine.
- Standalone notes, phrase dictionary and full statistics implementation are not present in the inspected repository tree.
- The supplied screenshot set is the visual source of truth for the requested product areas. Details not visible in screenshots must be specified before implementation rather than guessed.

## Acceptance gates

Each workstream must have:
- implementation,
- persistence and migration behavior where relevant,
- automated tests for core logic,
- UI interaction tests or a documented manual test,
- successful Release build on Windows,
- no regression in existing recording, transcription, hotkey and text insertion behavior.
