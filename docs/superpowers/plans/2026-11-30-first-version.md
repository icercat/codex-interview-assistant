# Codex Interview Assistant Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking.

**Goal:** Ship a usable Windows desktop interview assistant and its source to the user's GitHub.
**Architecture:** WPF desktop shell with separate Core services for Groq REST transcription, bounded audio segmentation, Codex CLI invocation and local session storage. Windows integration supplies WASAPI, DPAPI, hotkeys and capture exclusion; no web frontend.
**Tech Stack:** .NET 10 LTS, C#/WPF, NAudio, PdfPig, built-in ZIP/XML DOCX extraction, xUnit.
**Spec:** outputs/Interview-Assistant-Design.txt (copy into repository docs/design.txt).

## Global Constraints
- Windows x64 desktop, Traditional Chinese, TypeWhisper Windows reference screenshots.
- Groq whisper-large-v3-turbo by default; Codex uses existing local login.
- Never commit keys, credentials, runtime history, audio, or user screenshot contents.
- Capture exclusion must report actual API status without claiming every capture method works.
- No shell interpolation; stdin prompts; bounded memory/context; cancel subprocesses.
- User authorized implementation and GitHub publication; use native execution without further approval.

## Review Focus
- HTTP failures and cancellation: no fabricated transcript, unbounded retry, or leaked key.
- Repeated listening sessions: no stale audio delivery after stop and no orphan capture.
- Codex output/exit and instruction isolation: errors remain visible, no shell/tool execution.
- Endpoint change: saved key is bound to normalized endpoint and is not forwarded elsewhere.
- Window recreation/secondary dialogs: protection follows all owned application windows.

## Files and Responsibilities
- src/InterviewAssistant.Core/Models.cs: configuration and session records.
- src/InterviewAssistant.Core/AudioSegmenter.cs: float mono segmentation with silence and maximum duration.
- src/InterviewAssistant.Core/GroqTranscriber.cs: WAV multipart request, bounded retry, errors.
- src/InterviewAssistant.Core/PromptBuilder.cs and CodexService.cs: bounded context, safe CLI arguments and event parsing.
- src/InterviewAssistant.Core/LocalStore.cs: atomic JSON settings/history and export.
- src/InterviewAssistant.Desktop/Platform/: WASAPI, DPAPI, window affinity and hotkeys.
- src/InterviewAssistant.Desktop/Views/: TypeWhisper-inspired settings and compact interview window.
- src/InterviewAssistant.Desktop/Controller.cs: listen/transcribe/answer lifecycle, import/export.
- tests/InterviewAssistant.Tests/: behavior tests using deterministic audio and in-memory HTTP handlers.
- scripts/: build, publish and smoke verification helpers; .github/workflows/: Windows CI.

### Task 1: Testable core and service contracts
**Interfaces:** AppSettings, SessionRecord, TurnRecord; AudioSegmenter.Push(float[])/Flush(); PromptBuilder.Build(settings, turns, question).
- [ ] Scaffold isolated new repository on feat/first-version and projects; install local .NET 10 SDK.
- [ ] Write tests: silence produces no segment; speech flush preserves samples; max duration bounds chunks; prompt keeps recent turns and forbids invented resume facts.
- [ ] Run dotnet test; expect missing implementations (RED).
- [ ] Implement core models, segmentation, prompt/context bounds, atomic local store.
- [ ] Run tests; expect all core behavior tests pass (GREEN); commit.

### Task 2: Groq and Codex integration
**Interfaces:** GroqTranscriber.TranscribeAsync(wav, settings, key, token); CodexService.AnswerAsync(settings, turns, question, imagePath, token).
- [ ] Add failing tests for multipart content, Authorization, model/language, HTTP 401/429, cancellation, Codex message events and endpoint validation.
- [ ] Run filtered tests to observe failures.
- [ ] Implement Groq client, WAV encoding, CLI discovery, readonly execution without user config, JSONL parsing and kill-on-cancel.
- [ ] Run service tests and a real text-only Codex smoke request; commit.

### Task 3: Windows lifecycle and reference-based UI
**Interfaces:** AudioCapture.Start(deviceId, callback)/Stop(); CaptureProtection.Apply(window); SecretStore bound to endpoint; Controller operations cancel safely.
- [ ] Add failing tests for endpoint-key binding and history save/reload/delete; run RED.
- [ ] Implement DPAPI, device capture/resample, protected windows/hotkeys, resume import and session controller.
- [ ] Implement dark sidebar settings with grouped rows, Groq setup and test, profile, history, privacy and compact interview view.
- [ ] Verify builds/tests, actual UI appearance, settings persistence, cancellation and protection status; commit.

### Task 4: Package, independent review and GitHub
- [ ] Add Traditional Chinese README, limitations, license notices, Windows CI and release workflow.
- [ ] Build self-contained Windows x64 ZIP; perform actual startup and capture-exclusion smoke checks.
- [ ] Run full tests; record untested live Groq / video-call combinations explicitly.
- [ ] Request one independent whole-code review; fix important findings with regression tests.
- [ ] Create private GitHub repository, push verified source and attach/offer executable artifact.
- [ ] Verify remote repository state and give repository plus local release links.
