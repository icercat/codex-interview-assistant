# Whisper Benchmark Implementation Plan
> **For agentic workers:** Use superpowers:executing-plans. User delegated hardware/backend decisions and authorized adding this feature to the existing app.

**Goal:** Let the user benchmark embedded local Whisper CPU/Vulkan and Groq on identical audio and inspect real measured results.
**Architecture:** Core benchmark records/statistics and runner contracts; native Whisper inference in isolated child processes, each loading one backend/model and doing one measured cold inference plus 1–5 warmed repetitions. WPF page selects audio, targets, downloads and exports local history. Cloud timing includes transport and a single attempt per measurement.
**Stack:** existing .NET 10 WPF + NAudio; Whisper.net 1.9.1, CPU and Vulkan runtimes.
**Spec:** design decisions below; existing docs/design.txt still governs style, keys and protection.

## Design decisions
- User delegated hardware choice. Host: Ryzen 9 9900X3D (12 cores/24 threads), RTX 5090 ~32 GB VRAM, ~190 GB RAM, Vulkan present.
- User explicitly expects NVIDIA Broadcast GPU load during interviews. Keep optional Vulkan GPU benchmarking, unchecked by default; CPU and Groq default selected. CPU default 6 threads, configurable. Do not auto-change the live interview engine.
- Record normal vs Broadcast/meeting-load scenario labels, CPU thread count and observed GPU load before/after each target. User starts Broadcast themselves; benchmark never launches or changes its settings. Results compare the actual observed workload, not a claimed simulated Broadcast load.
- Built-in local engines, no separate Python environment or local API. User-triggered model downloads/imports to app data, no model weights in Git or release.
- Tiny/Base/Small/Medium/Large V3 Turbo/Large V3 GGML model choices; Groq Turbo and Large V3 cloud choices. User can choose targets and 1/3/5 repeats.
- Same input normalized once to 16 kHz mono PCM WAV, SHA256 recorded. Default built-in spoken fixture; imported WAV/MP3/M4A/FLAC supported as Windows decoder permits, max 5 minutes.
- Download, decoding and local model load excluded from warmed inference. Local cold end-to-end and setup are reported separately; cloud first request is not claimed to be server cold-start.
- Median/min/max, real-time factor (time/audio duration), realtime speed multiplier, per-run timings, transcript, failures and backend/hardware metadata.
- Sequential execution; no silent GPU-to-CPU fallback. Native failures/cancellation terminate only the worker. Explicit destination/request count before cloud test. No automatic cloud benchmark during development without a test key.
- Cloud benchmark uses saved endpoint-bound key, no automatic retry. Failures/empty transcripts never rank as fastest. Completed rows survive a later cancellation/failure.
- Benchmark audio is temporary, deleted after the suite. Local JSON history bounded to 50 suites; export CSV/JSON excludes keys and original full paths. Results apply only to tested clip/backend/decoder settings, not accuracy rankings.
- Operate surface follows existing dark sidebar/rows. Separate Benchmark page, progress/cancel, model status/download/import, result table and transcript details; disable conflicting live listening/answering while benchmarking.

## Review focus
- Native backend isolation and cancellation must not crash or hang main app.
- Normalization/median/RTF must not include download or rank failed/empty rows.
- Model download cancellation/partial files must not produce a falsely ready model.
- Same WAV/hash/language sent to each target; backend and quantization are explicit.
- Data export contains no keys; cloud tests only after user initiates them.

### Task 1: Core benchmark behavior
- [ ] Add failing tests for summary statistics, invalid/empty samples, ranking, same-audio runner, errors/cancellation and CSV escaping; observe RED.
- [ ] Implement Benchmark models, runner interface, sequential orchestrator, summary/export; run GREEN.

### Task 2: Embedded local engine and preparation
- [ ] Add Whisper.net/runtime packages, model catalogue/downloader, native worker with real timings, audio normalization and hardware discovery.
- [ ] Add tests for model name/path validation and WAV limits; run RED then GREEN.
- [ ] Download Tiny for development and run real CPU/GPU smoke; record backend and transcript, not simulated latency.

### Task 3: Desktop integration
- [ ] Add Benchmark page/controller, target selection, model setup, progress/cancel, persisted history, CSV/JSON export and transcript details.
- [ ] Verify UI composition, state persistence, no overlap with live transcription, process cleanup and normal app startup.

### Task 4: Release
- [ ] Add docs/licenses, independent code review; fix important findings with regression coverage.
- [ ] Full tests, clean build and portable verification; publish v0.2.0 source/tag and confirm GitHub release build.
