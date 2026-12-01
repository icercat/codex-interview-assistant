# Codex 面試助手

<img src="assets/brand/logo-256.png" width="96" alt="Codex 面試助手標誌" />

Windows 桌面面試助手。系統音訊可由本機 Whisper 或 Groq 轉成文字，Codex 根據履歷、職缺與問答脈絡提供回答建議。設定介面參考 TypeWhisper Windows 的深色側欄與分組設定列，以繁體中文呈現。

## 第一版功能

- 系統播放音訊／麥克風選擇、裝置清單與不傳送音訊的音量測試。
- 正式聽寫支援 Groq、CPU.Local 與 Vulkan.Local，可選後援、模型保留時間並修正逐字稿。
- 串接本機已登入的 Codex CLI；支援履歷背景、追問、精簡／完整回答與手動圖片輸入。
- 可縮放與置頂的面試浮窗、全域快捷鍵、複製回答。
- Windows 擷取排除、整個程式視窗快速收起／恢復。
- TXT／文字型 PDF／DOCX 履歷匯入，本機問答保存、查看、匯出與刪除。
- 語音金鑰使用 Windows DPAPI 加密，並依 API 端點隔離。
- Whisper Benchmark：內建 CPU／選用 Vulkan GPU，與 Groq 在同一音訊上比較；支援模型下載／匯入、負載情境與 CSV／JSON 結果。

## Whisper Benchmark

1. 開啟側欄「Benchmark」。預設 CPU 與 Groq 開啟、GPU 關閉；CPU 使用約四分之一邏輯執行緒（這台 Ryzen 9 為 6），可調整。
2. 勾選 Tiny、Base、Small、Medium、Large V3 Turbo 或 Large V3，先在「準備模型」下載或匯入相應的 GGML `.bin`。來源固定於 whisper.cpp 官方 Hugging Face 倉庫的已記錄版本；完整大小與 SHA256 必須符合內建清單。可匯入清單內的官方 f16、q5、q8 權重，改檔名仍能辨識實際家族／精度；自訂微調權重與其他格式暫不支援。
3. 使用內建英文語音，或選取五分鐘內的 WAV／MP3／M4A／FLAC（依 Windows 解碼器支援）。音訊正規化一次為 16 kHz 單聲道 PCM；所有測項使用相同 SHA256 音訊與語言提示。
4. 要測面試負載，請自行先開啟 NVIDIA Broadcast、Meet／Teams，再選「Broadcast／會議負載」。程式記錄情境標籤與每項前後的 NVIDIA GPU 快照，不啟動或修改 Broadcast。快照不是整段 GPU 平均值，CPU 使用率未取樣。
5. 選 1／3／5 次重複，按「開始 Benchmark」。雲端沿用「聽寫」的端點與金鑰，畫面列出請求數與目的地；未設定金鑰可關閉雲端測項先測本機。
6. 檢查中位耗時、RTF、相對即時速度及逐字稿。點選結果查看每次計時、首次耗時、載入時間與實際後端；匯出 CSV／JSON 可保留比較。

本機先暖機一次，再測所選次數；首次耗時另含背景程序啟動、載入與第一次推論。模型下載、音訊解碼不計入推論耗時。雲端沒有額外暖機，首筆與中位數包含網路上傳／處理／下載，失敗不重試，無法得知伺服器冷啟動狀態。

本機首次耗時從啟動程序前量到首次推論完成，包含子程序讀取／驗證模型與 WAV、PCM 轉換及傳回完成訊號；中位耗時只計暖機後的推論。下載、主程式的音訊正規化另行完成。關閉視窗會先取消並等待背景工作清理與結果儲存，再結束程式。

測項依序執行；本機引擎放在獨立程序，Vulkan 必須實際啟用 GPU，失敗不會自動改用 CPU。裝置編號依 Vulkan 裝置清單核對。可取消測試／下載，已完成測項會保留；失敗或空逐字稿不參與最快排名。Benchmark 期間阻止開始聆聽與 Codex 回答，不會自動更改正式面試的轉錄引擎。

最近 50 組測試儲存在 `%LOCALAPPDATA%\CodexInterviewAssistant\benchmark`，含逐字稿與硬體資訊；暫存音檔在每次結束後刪除。模型可重複使用，匯出不包含金鑰與來源音訊完整路徑。短語音的快慢不能代表長面試延遲或辨識品質，建議另用實際語言、片段長度與 Broadcast 負載重測。

## 開始使用

1. 完整解壓縮 Windows x64 可攜版，執行外層的 `CodexInterviewAssistant.exe`。DLL 與 .NET 執行環境放在同層的 `app` 資料夾，請一起保留。
2. 先安裝並登入 [Codex CLI](https://learn.chatgpt.com/docs/cli)。記憶功能以 **0.172.0** 驗證；執行 `codex login` 完成登入。
3. 在「Codex」查看實際執行位置，選擇模型或保留「CLI 預設」。若找不到 CLI，可以手動選擇 `codex.exe`。
4. 在「聽寫」選擇提供商。本機提供商需要先下載或匯入模型，可沿用 Benchmark 的權重。若主要或後援選用 Groq，請儲存自己的 [Groq API 金鑰](https://console.groq.com/keys)。按「測試聽寫」會以內建合成英文語音測試目前配置。
5. 在「面試背景」輸入公司、職位、履歷與職缺描述。
6. 在「音訊」選擇系統播放音訊，以及與會議軟體喇叭相同的裝置；播放通話聲音並確認音量條有反應。
7. 從首頁開啟面試助手，開始聆聽；輸入問題，或選取／修正逐字稿後按「提供建議」。`Ctrl + Enter` 也可送出。

本機模型可設定閒置 1、5、15 或 30 分鐘後釋放。閒置時可看卸載倒數，或在「聽寫」按「立即卸載」，下次轉錄會重新載入。「持續整場會議」會在暫停聆聽時保留模型，按浮窗的「結束會議」才卸載。浮窗與聽寫設定會顯示 RAM 或 Vulkan GPU 的載入狀態。本機聽寫設定於下場會議生效。

後援預設關閉；設定後，主要提供商發生錯誤會將同一片段交給後援，狀態列會顯示實際提供商。Groq 後援會上傳該片段。自動回答預設關閉。

浮窗的「回答紀錄」保留本場問答。向上捲動時，新回答會接在下方；按「跳到最新」回到末尾。結束場次後，可從「歷史紀錄」查看已儲存的問答。

「設定 → 一般 → 軟體更新」可檢查並下載新版。按「下載並安裝」後，程式會核對 GitHub 公布的 SHA-256、解壓、關閉程式、替換目前資料夾中的程式檔，再重新啟動。請先結束會議。設定與紀錄留在原本的本機資料位置。從 v0.3.2 或更早版本升到 v0.3.3，仍需手動解壓一次。

在「設定 → Codex」可開啟「使用 Codex 記憶」，預設關閉。開啟後，Codex CLI 會將該機器已有的本機記憶摘要帶進回答；本次面試不會寫回 Codex 記憶。Codex 尚未建立摘要時，回答仍使用面試背景和本場問答。[Codex 本機記憶](https://learn.chatgpt.com/docs/customization/memories?surface=cli)和 ChatGPT 網頁版的個人記憶分開。

## Meet 與 Teams，包括瀏覽器版

本程式透過 Windows WASAPI loopback 讀取所選播放裝置的聲音，不依賴會議平台外掛或瀏覽器擴充功能。系統播放聲音會包含該裝置上的其他應用程式，建議暫停無關的音樂或影片。

| 會議方式 | 裝置檢查 |
| --- | --- |
| Google Meet 網頁版 | Meet 喇叭與本程式擷取裝置相同；分頁未靜音。 |
| Teams 網頁版 | 檢查網站聲音與 Teams 裝置設定，再確認本程式音量條。 |
| Teams 桌面版 | Teams 的喇叭若指定另一組耳機，本程式也選相同端點。 |

Chrome、Edge 等瀏覽器播放到該 Windows 裝置的聲音可走同一條擷取路徑。藍牙通話模式、虛擬音效裝置、裝置拔除或切換後，請暫停並重新選擇裝置。

**實際測試範圍請看 [驗證紀錄](docs/VALIDATION.md)**。系統音訊測試不等於每個版本的 Meet／Teams 真實通話已驗證。

## 共享畫面隱藏

預設使用 Windows `WDA_EXCLUDEFROMCAPTURE`，需要 Windows 10 2004 或更新版本。對程式本身的視窗、浮窗、彈出選單與同程序原生檔案選擇視窗套用；設定頁顯示 API 成功或失敗狀態。

這是作業系統提供的擷取排除功能，不能保證所有會議、錄影、遠端控制或外部拍攝方式均看不到。正式使用前，請從另一台裝置或其他參與者的觀看端確認結果。程式不繞過會議軟體或偵測機制。

| 快捷鍵 | 動作 |
| --- | --- |
| Ctrl + Alt + H | 收起／恢復本程式的全部可見視窗 |
| Ctrl + Alt + L | 開始／暫停聆聽 |
| Ctrl + Alt + A | 送出浮窗問題／停止生成 |

快捷鍵可整體停用；發生衝突時仍可使用畫面按鈕。

## 資料與限制

- 設定、加密金鑰與面試紀錄位於 `%LOCALAPPDATA%\CodexInterviewAssistant`，不會寫進原始碼目錄。
- 聆聽時，音訊傳送至選定語音 API；預設為 Groq。音量測試不傳送音訊，預設不保留音檔。
- 履歷、職缺、目前問題、最近問答與手動選擇的圖片會交給 Codex。程式不讀出或複製 Codex 憑證。
- Groq 目前使用分段 REST 轉錄，並非逐字 WebSocket 串流；延遲受到停頓、片段長度、網路與服務狀態影響。Groq 服務用量由其帳戶計費／限額處理。
- Codex 回答按完成的回答更新；第一版不提供逐字生成、說話者辨識、多音源混音或掃描 PDF OCR。
- Codex 子程序關閉 shell、瀏覽器、電腦控制與自訂 MCP／使用者設定，採唯讀與暫存會話模式。面試內容經標準輸入送入。
- 此版是未簽章的預覽版；沒有自動更新或安裝器。

## 從原始碼建置

需求：Windows x64、.NET **10 SDK**、Codex CLI。`global.json` 允許使用已安裝的 .NET 10 feature band。

```powershell
dotnet test tests/InterviewAssistant.Tests -c Release
dotnet run --project src/InterviewAssistant.Desktop -c Release
pwsh -File scripts/build.ps1
```

建置腳本產出 `artifacts/CodexInterviewAssistant-<version>-win-x64.zip`。GitHub Actions 在 Windows 執行測試與封裝；推送 `v*` 標籤會建立含可攜版的 Release。

開發可用 `INTERVIEW_ASSISTANT_DATA_DIR` 指定獨立測試資料目錄。`--smoke` 執行裝置／加密／擷取旗標檢查；加上 `--codex` 測試真實文字問答，`--audio-probe` 執行 30 秒 loopback 音量探測，僅記錄樣本數及峰值，不保存或上傳錄音。

## 授權

原創程式碼使用 MIT，詳見 [LICENSE](LICENSE)。第三方套件與參考資料見 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。設定介面為依視覺參考重新實作，未納入 TypeWhisper 程式碼或使用者截圖內容。
