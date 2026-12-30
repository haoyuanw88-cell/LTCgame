# LTC Cognitive API

Unity 不直接連 PostgreSQL，而是透過此 API 登入、上傳評估與讀取趨勢。登入簽章權杖預設一天到期。登出透過 PostgreSQL 保存撤銷權杖的雜湊，所有 API 實例立即拒絕該權杖。

## 啟動

```powershell
dotnet ef database update --project backend/LtcCognitive.Api/LtcCognitive.Api.csproj
dotnet run --project backend/LtcCognitive.Api/LtcCognitive.Api.csproj --urls http://127.0.0.1:5077
```

連線字串與簽章金鑰存於 .NET User Secrets，不放入 Git。更新 API 前須執行資料庫遷移，建立權杖撤銷表。

## API

- `GET /health`：後端與資料庫健康檢查。
- `POST /api/v2/auth/guest`：以安裝識別碼登入；日後可將 provider 改接 Google。
- `GET /api/v2/auth/me`：讀取目前登入玩家。
- `POST /api/v2/auth/logout`：撤銷目前的 Bearer 權杖。有效權杖的重複登出仍回傳 204。
- `POST /api/v1/assessments`：上傳一場遊戲評估。
- `GET /api/v1/assessments/mine/history`：目前玩家的評估歷史。
- `GET /api/v1/assessments/mine/trends?days=30`：目前玩家的認知趨勢。
- `POST /api/v1/assistant/analyze`：驗證玩家 Token 後，將 JPEG 交給 Gemini 或 OpenAI 視覺模型並回傳結構化 JSON。
- `POST /api/v1/assistant/transcribe`：驗證玩家 Token 後，將不超過 1 MiB 的 WAV 錄音交給 Gemini，回傳 `transcript`。辨識結果會先填入 Unity 的提問框。
- `POST /api/v1/assistant/transcribe/taigi` 接收相同格式，供寵物設定中的「語音語言：台語」使用。設定 Breeze 服務網址後走專用模型，未設定網址時使用已設定的 Gemini，以台語提示轉錄。

## 啟用 AI 畫面分析

1. Gemini 使用伺服器環境變數 `GEMINI_API_KEY`，或在開發環境以 .NET User Secrets 設定 `Gemini:ApiKey`。預設模型為 `gemini-3.1-flash-lite`，可用 `Gemini__VisionModel` 調整。若沒有 Gemini 金鑰，後端會使用已設定的 `OPENAI_API_KEY` 或 `OpenAI:ApiKey`。
2. 將含有新端點的 LTC API 部署到 Unity 登入使用的同一個後端，讓玩家 Token 能在同一服務驗證。若使用本機後端，Unity 的 `LTC_CognitiveApiBaseUrl` 應指向 `http://127.0.0.1:5077`，並使用該後端的玩家登入。
3. 在 Unity 的畫面分析介面切換到後端模式，選擇遊戲視窗，再按「立即擷取」與「分析最新畫面」。後端模式會把擷取的圖片傳給設定的 AI 服務。開啟自動擷取及自動分析後，系統也會送出符合變化與間隔門檻的影格。

Unity 編輯器可使用 `LTC_Assistant_UseLocalGemini` 開發選項，讓寵物提問走 `http://127.0.0.1:5077` 與獨立測試訪客。Windows 發行版使用玩家登入的 LTC 伺服器。

### 台語辨識模型

在 LTC API 的同一台主機部署台語服務。以下指令從儲存庫根目錄執行。首次啟動會下載約 2.9 GB 的模型，之後從 Hugging Face 快取載入。

```powershell
python -m venv .venv-taigi
& ./.venv-taigi/Scripts/python.exe -m pip install -r backend/TaigiAsr/requirements.txt
& ./.venv-taigi/Scripts/python.exe -m uvicorn app:app --app-dir backend/TaigiAsr --host 127.0.0.1 --port 5080
```

在 LTC API 的啟動環境設定 `TaigiAsr__Url=http://127.0.0.1:5080/transcribe` 後重啟 API。服務預設使用 CPU int8。具備相容 CUDA 環境時可設定 `TAIGI_ASR_DEVICE=cuda` 與 `TAIGI_ASR_COMPUTE_TYPE=int8_float16`。語音上傳仍由 LTC API 驗證玩家身分，模型服務只綁定 loopback。

Unity 編輯器使用本機開發模式時，可用 EditorPrefs 整數 `LTC_Assistant_LocalTaigiPort` 指定台語測試 API 的連接埠。未設定時，台語和其他語音都走本機開發 API 的預設埠 5077。

在 Unity 遊戲內右鍵點寵物，開啟「寵物設定」並將「語音語言」切成「台語」。用語音鍵錄製一句台語，停止錄音後確認文字出現在提問框，再手動送出。Breeze-ASR-26 會把台語語音轉成漢字，字詞可能採華語寫法。[開源整合參考](https://github.com/thc1006/breeze-asr-taigi) · [模型卡與授權](https://huggingface.co/paulpengtw/faster-whisper-Breeze-ASR-26)

端點接受第 1.0 版契約、最多 2 MiB、單邊不超過 2048 像素的 JPEG。App 預設為 Mock，方便離線演示。請求與 JSON 欄位見 [Unity 後端契約](../jt/Assets/new%20LTC/DesktopAssistant/Phase3/BackendContract.md)。

完整表格與欄位翻譯見 [9-table-data-dictionary.md](../docs/database/9-table-data-dictionary.md)。
