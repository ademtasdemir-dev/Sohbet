# Investigation: inconsistent capitalization and punctuation

Date: 2026-12-20
Branch: whisperflow/product-redesign

## Finding from current source

The current text pipeline does not implement a casing or punctuation correction stage.

- `WhisperTranscriptionService` concatenates the text returned by Whisper segments in order.
- It passes that string to `TranscriptPostProcessor.Clean`.
- `TranscriptPostProcessor.Clean` removes selected bracketed artifacts, collapses whitespace and optionally appends a trailing space.
- It does not lowercase, uppercase, capitalize sentence starts, add punctuation or perform spell checking.
- `KeepModelInMemory` and `AutoUnloadMinutes` control model lifetime only. They do not control text casing or punctuation.
- `LanguageMode = auto` uses language detection. A fixed language mode may be a useful controlled diagnostic when dictating a single-language sample, but should not be imposed globally because the product supports German, Turkish and English.

## Working hypothesis

The observed variation is most likely present in the raw Whisper segment output, or related to language detection, audio segmentation and decoding context. This is not yet proven without comparing raw segment text with final inserted text.

## Diagnostic plan

1. Capture the raw segment text and detected language for a short test, before cleanup.
2. Record the cleaned result immediately after `TranscriptPostProcessor.Clean`.
3. Compare it with the text stored in history and the text inserted into the target application.
4. Repeat the same short sentence several times with the current automatic language setting.
5. For a German-only control sample, compare with fixed `de` language mode, then restore the user's preferred setting.
6. Only implement deterministic sentence-boundary formatting if the evidence shows a defect in our own post-processing. Do not globally capitalize arbitrary words: German noun capitalization, Turkish dotted/dotless I and English proper nouns require language-aware handling.

## User-facing recommendation during investigation

Do not change the model-memory setting to troubleshoot capitalization. It is unrelated. Do not add a generic spell checker or an LLM rewriting pass as a quick fix; both can silently alter meaning, names and multilingual text.
