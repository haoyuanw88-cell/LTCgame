# LTC 後台地端分析

此 Chromium 擴充功能使用瀏覽器現有的 Google 管理員登入，從 staging 的唯讀 `/api/v1/admin/overview` 取得彙總數字。營運摘要與問題會送到這台電腦的 Ollama，由 `gemma3:4b` 回答。傳給模型的欄位限完成場次、今日場次、在線人數、待追蹤警示和日期趨勢。

1. 在 Windows 開啟 Unity 專案時，專案會啟動 Ollama。若自行啟動，請在啟動前設定 `OLLAMA_HOST=127.0.0.1:11434`、`OLLAMA_NO_CLOUD=1`、`OLLAMA_ORIGINS=chrome-extension://lachbdfpbhgddnfmncfmpccflfoobcji`，並確認模型 `gemma3:4b` 已下載。
2. 在 Chrome 的 `chrome://extensions` 打開開發人員模式，選擇「載入未封裝項目」，開啟此資料夾。
3. 在同一個 Chrome 登入 [LTC 管理後台](https://staging-hello-8shi.encr.app/admin/login)，切換到「全部機構」，再從擴充功能選單開啟「LTC 後台地端分析」。
4. 輸入問題並按「分析」。測試時可詢問目前完成遊戲的紀錄筆數及待追蹤警示筆數，並與營運儀表板比對。

## 整合原本的「AI 數據分析」頁

在這台 Windows 電腦執行 `py -3 tools/ltc-admin-local-ai/dashboard_bridge.py`，並保持 Ollama 啟動。連接服務只綁定 `127.0.0.1:11435`，只接受 staging 的網站來源及分析請求。

從現行 Encore 後台原始碼執行 `embed_dashboard.py <dashboard 原始碼路徑>`，會在 `aiInsightList` 旁加入提問表單。部署到同一個 staging 後，使用 Google 管理員登入，進入「AI 數據分析」並提問。Chrome 第一次詢問本機網路權限時，需允許該 staging 網站。若部署設定 `Content-Security-Policy`，請使用既有 script nonce 或外部同源腳本載入 `dashboard.js`，並允許連往 `http://127.0.0.1:11435` 的 `connect-src`。

頁面同源讀取 `/api/v1/admin/overview`，並只把選定的彙總欄位傳給本機服務。管理員憑證留在原網站。前述 Chrome 擴充功能可以獨立使用，直到新版後台部署完成。
