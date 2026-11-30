# v0.2.0 預覽版

新增 Whisper Benchmark：內建 CPU 與選用 Vulkan GPU，可與 Groq Large V3 Turbo／Large V3 在相同音訊上比較。

- GPU 預設關閉；CPU 預設使用約四分之一邏輯執行緒，為 NVIDIA Broadcast 留出資源。
- Tiny 至 Large V3 模型下載／匯入、內建語音與自選音檔、1／3／5 次重複。
- 中位耗時、RTF、即時速度倍數、首次／載入耗時、逐字稿與實際後端。
- Broadcast／會議負載標籤、前後 GPU 快照、取消、最近 50 組歷史及 CSV／JSON 匯出。
- 本機引擎由獨立程序執行，不需 Python 或本機 API；權重依需求另外下載。

Windows x64 原生桌面版，包含 .NET 執行環境。下載 ZIP、解壓縮並執行 `CodexInterviewAssistant.exe`。

包含 TypeWhisper 風格深色設定介面、Groq 語音轉錄、Codex 回答、履歷背景、問答歷史、截圖分析與共享擷取排除。

真實 Groq 比較需自行設定金鑰。速度只反映所測音訊與當時負載，不代表辨識品質。Codex 回答需要本機已登入的 CLI。詳細測試範圍見 README 與 docs/VALIDATION.md。
