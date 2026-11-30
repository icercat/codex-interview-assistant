# v0.3.0 預覽版

- 「聽寫」新增 CPU.Local 與 Vulkan.Local，可沿用 Benchmark 的 Whisper 模型。
- 本機模型可在閒置 1、5、15 或 30 分鐘後釋放，也可保留整場會議。
- 可選另一個聽寫提供商作後援，狀態列會顯示實際使用的提供商。後援預設關閉。
- 「Codex」設定顯示實際 CLI 路徑，可從 CLI 提供的模型清單選擇模型，或使用 CLI 預設。
- Windows x64 可攜版的 DLL 與 .NET 執行環境集中在 `app` 資料夾。完整解壓縮後，執行外層的 `CodexInterviewAssistant.exe`。
