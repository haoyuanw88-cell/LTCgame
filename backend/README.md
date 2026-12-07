# LTC Cognitive API

Unity 不直接連 PostgreSQL，而是透過此 API 登入、上傳評估與讀取趨勢。資料庫採 9 張必要實體表；登入工作階段改為 1 天效期的簽章 Token，不另建 Session 表。

## 啟動

```powershell
dotnet ef database update --project backend/LtcCognitive.Api/LtcCognitive.Api.csproj
dotnet run --project backend/LtcCognitive.Api/LtcCognitive.Api.csproj --urls http://127.0.0.1:5077
```

連線字串與簽章金鑰存於 .NET User Secrets，不放入 Git。

## API

- `GET /health`：後端與資料庫健康檢查。
- `POST /api/v2/auth/guest`：以安裝識別碼登入；日後可將 provider 改接 Google。
- `GET /api/v2/auth/me`：讀取目前登入玩家。
- `POST /api/v2/auth/logout`：本機登出；Token 最長 1 天後失效。
- `POST /api/v1/assessments`：上傳一場遊戲評估。
- `GET /api/v1/assessments/mine/history`：目前玩家的評估歷史。
- `GET /api/v1/assessments/mine/trends?days=30`：目前玩家的認知趨勢。
- `POST /api/v1/assistant/analyze`：驗證玩家 Token 後，將 JPEG 交給 OpenAI 視覺模型並回傳結構化 JSON。

## 啟用 AI 畫面分析

1. 在執行 LTC 後端的環境設定 `OPENAI_API_KEY`，或透過開發環境的 .NET User Secrets 設定 `OpenAI:ApiKey`。模型預設為 `gpt-4.1-mini`，可用 `OpenAI__VisionModel` 指定支援圖片及結構化輸出的模型。
2. 將含有新端點的 LTC API 部署到 Unity 登入使用的同一個後端，讓玩家 Token 能在同一服務驗證。若使用本機後端，Unity 的 `LTC_CognitiveApiBaseUrl` 應指向 `http://127.0.0.1:5077`，並使用該後端的玩家登入。
3. 在 Unity 的畫面分析介面切換到後端模式，選擇遊戲視窗，再按「立即擷取」與「分析最新畫面」。後端模式會把擷取的圖片傳給 OpenAI。開啟自動擷取及自動分析後，系統也會送出符合變化與間隔門檻的影格。

端點接受第 1.0 版契約、最多 2 MiB、單邊不超過 2048 像素的 JPEG。App 預設為 Mock，方便離線演示。請求與 JSON 欄位見 [Unity 後端契約](../jt/Assets/new%20LTC/DesktopAssistant/Phase3/BackendContract.md)。

完整表格與欄位翻譯見 [9-table-data-dictionary.md](../docs/database/9-table-data-dictionary.md)。
