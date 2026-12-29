# LTCgame 資安威脅模型

## 執行摘要

公開 staging 的優先風險是認知測驗 API 將客戶端提供的分數、品質旗標與逐題事件直接入庫，以及缺少測驗端點專屬的資源上限。登出也未實際撤銷權杖。Unity 的待傳測驗與登入快取另有共用裝置風險。依團隊確認，目前只有開發者或合成測試資料，因此優先保護測試資料完整性與 staging 可用性。導入真實長者資料前，應先完成帳號隔離、資料保存與分享權限驗收。Unity 已有 Google 登入、好友及多個雲端功能的請求程式，但目前作準的後端原始碼沒有對應路由。

## 範圍與假設

- 分析基準為儲存庫 `LTCgame` 的 `main`、短提交 `74842f8`。檢查 `jt/Assets` 中相關 Unity C# 程式、`backend/LtcCognitive.Api` 的 ASP.NET Core API、EF Core／PostgreSQL 資料流，以及 `backend/TaigiAsr` 的 Python／FastAPI 服務。
- 團隊確認 staging 對外開放、供少量測試者使用，只有開發者或合成測試資料，以同一份後端原始碼為準。以「可連線至 staging 的外部使用者」估計風險。入口若另有存取限制，部分可能性可下調。
- `tools/ltc-admin-local-ai`、`jt/Tools/serve_ltc_web.py` 和 `jt/Packages/com.coplaydev.unity-mcp/Editor` 屬管理或開發工具。此處只記錄部署邊界。測試、樣例、第三方套件及依賴版本漏洞掃描排除於此次範圍。
- 本報告採原始碼靜態查核。尚待用部署設定確認代理層 TLS、入口驗證、限流、代理轉送 IP 的信任設定、ASP.NET 環境變數、PostgreSQL 與台語服務網路隔離、雲端 AI 啟用狀態及實際資料留存。未向 staging 發送測試流量。

## 系統模型

### 主要元件

- **Unity 玩家端**：Windows 為主要交付平台，程式另包含 Web 和行動端登入入口。客戶端保存登入狀態、認知測驗及待傳檔案，也組裝認知測驗、好友與其他雲端請求。證據為 `docs/PROJECT_HANDOFF_ZH-TW.md`、`jt/Assets/new LTC/Identity/PlayerIdentityService.cs` 與 `jt/Assets/new LTC/認知評估/CognitiveApiUploader.cs`。
- **ASP.NET Core API 與 PostgreSQL**：`Program.cs` 註冊身份、測驗、助理及健康檢查路由，透過 EF Core／Npgsql 存取玩家資料、測驗場次、逐題事件和衍生指標。證據為 `backend/LtcCognitive.Api/Program.cs` 與 `Data/LtcDbContext.cs`。
- **助理服務**：Unity 可擷取桌面或選取的畫面供分析。後端依設定將影像交給 Gemini 或 OpenAI，語音可交給 Gemini 或台語轉錄服務。證據為 `VisionAnalysisController.cs` 的 `AnalyzeFrameAsync` 及 `backend/LtcCognitive.Api/Services/OpenAiVisionService.cs`。
- **管理與開發工具**：管理擴充預期從 staging 讀取管理彙總，選定欄位經本機橋接交給 Ollama。這份 ASP.NET 原始碼未映射管理路由。橋接程式監聽 loopback 並檢查 Host、Origin。證據為 `tools/ltc-admin-local-ai/README.md` 和 `dashboard_bridge.py`。Web 試跑伺服器預設綁定 loopback。證據為 `jt/Tools/serve_ltc_web.py:81`。

### 資料流與信任邊界

| 邊界 | 資料流與通道 | 現有控制與驗證 |
| --- | --- | --- |
| B1 | Unity ↔ 本機檔案與 PlayerPrefs。包含安裝識別碼、登入權杖、資料欄位、測驗紀錄及暫存。 | 權杖還原檢查有效期和預期 Google 玩家。JSON 檔案明文寫入，待傳佇列共用目錄。 |
| B2 | Unity／外部請求 → ASP.NET API。預設 staging URL 使用 HTTPS，可由本機設定覆寫。傳送 Bearer 權杖、訪客識別碼、測驗或媒體。 | 測驗及助理端點檢查身份，助理與身份群組依來源 IP 限流。影像與 WAV 有大小上限。測驗上傳未見個別限流，代理設定待查。 |
| B3 | API → PostgreSQL。使用 Npgsql 連線字串與 EF Core。 | 歷程和趨勢查詢以登入身分的 `PlayerId` 過濾。場次重送有主鍵和擁有者檢查。資料庫 TLS、角色權限及備份權限需查部署設定。 |
| B4 | Unity／瀏覽器 ↔ Google。桌面授權含 PKCE、`state`、`nonce`，再將授權碼與相關資料送交 LTC API。其他入口可送出 ID token。 | 桌面端檢查回呼 `state`。目前後端未註冊 Google 登入路由，伺服器驗證和帳號連結尚無法從此版本驗收。 |
| B5 | API → 雲端 AI 或台語 ASR。使用 HTTPS 呼叫雲端。台語 URL 由維運設定，文件示例為 loopback HTTP。 | 上游金鑰由服務端設定。ASR 檢查 WAV 類型、限制上傳大小及同時推論數，服務本身沒有玩家驗證，依靠 API 閘道和網路隔離。 |
| B6 | 管理瀏覽器 → 本機橋接 → Ollama。 | 橋接限制 loopback、路徑、Host 與 Origin。管理端身分與彙總授權依賴其預期的 staging 端點，須在實作時驗收。 |

#### 邊界圖

```mermaid
flowchart LR
    subgraph Device
        U["Unity 玩家端"]
        L["本機登入與測驗檔案"]
        M["管理瀏覽器"]
        O["本機橋接與 Ollama"]
    end
    subgraph Backend
        A["ASP.NET Core API"]
        P["PostgreSQL"]
        T["台語轉錄服務"]
    end
    G["Google 登入"]
    C["雲端 AI"]
    U --> L
    U --> G
    U --> A
    A --> P
    A --> T
    A --> C
    M --> O
```

## 資產與安全目標

| 資產 | 重要性 | 安全目標 |
| --- | --- | --- |
| 玩家 Bearer 權杖、訪客安裝識別碼 | 持有者可能取得玩家身分，存取或寫入該玩家紀錄。 | 機密性、完整性 |
| 玩家暱稱、個人資料、好友與分享狀態 | 能連結玩家身分、社交關係和可見資料。 | 機密性、完整性 |
| 逐題紀錄、反應時間、分數、品質旗標和趨勢 | 決定測試可用性，未來可能影響對個人表現的解讀。 | 機密性、完整性、可用性 |
| 畫面、語音與提問 | 可能包含測試者以外的人員資訊或其他應用程式內容。 | 機密性 |
| 資料庫與 AI 存取憑證、服務額度及建置產物 | 保護服務可用性與資料，避免非預期支出及設定流入發行檔。 | 機密性、完整性、可用性 |

## 可能的威脅來源

### 能力

- 能連線到公開入口的外部使用者可使用允許的訪客流程。登入者能控制自己裝置送出的資料。客戶端輸入、場次內容和數值需由伺服器判定是否可信。
- 使用同一作業系統帳號的測試者，或已取得該帳號檔案權限的程序，有機會接觸其中的快取。合法帳號切換也能觸發資料歸屬錯誤。

### 評估前提

- 假設一般遠端使用者沒有 PostgreSQL、主機、維運設定、外部供應商或其他玩家作業系統帳號的權限。資料庫洩露和主機接管未經證實。
- 代理、雲端供應商設定及尚未映射的路由，依實際部署驗收判定。

## 入口與攻擊面

| 入口 | 使用方式 | 邊界 | 原始碼證據 |
| --- | --- | --- | --- |
| 身分與登出 | `/api/v2/auth` 的 guest、me、logout | B2、B3 | `backend/LtcCognitive.Api/Endpoints/IdentityEndpoints.cs:10` |
| 認知測驗 | 上傳、本人歷程、本人趨勢。Unity 另預期有場次預約路由 | B1、B2、B3 | `AssessmentEndpoints.cs:11`、`CognitiveApiUploader.cs:162` |
| Google 登入與個人資料 | Unity 的 Google 回呼、後端交換請求和個人資料寫入 | B1、B2、B4 | `jt/Assets/new LTC/googlelogin.cs:126`、`PlayerIdentityService.cs:142`、`:378` |
| 好友與其他雲端功能 | Unity 預期可搜尋、邀請與讀取好友統計／趨勢、操作存檔寵物等。後端路由未映射 | B2、B3 | `jt/Assets/Scripts/LTCMainPageTheme.Friends.cs:60`、`:107`、`:124`、`jt/Assets/new LTC/Identity/CloudSaveClient.cs:15` |
| 助理與轉錄 | 帶權杖的影像、一般語音及台語語音上傳 | B2、B5 | `backend/LtcCognitive.Api/Endpoints/AssistantEndpoints.cs:15`、`backend/TaigiAsr/app.py:49` |
| 健康檢查與開發文件 | `/health` 查 DB 連通性，OpenAPI 與開發例外頁依環境啟用 | B2、B3 | `backend/LtcCognitive.Api/Program.cs:45`、`:55` |
| 本機快取與開發管理 | 玩家 JSON、管理橋接、Web 試跑伺服器、Unity Editor 工具 | B1、B6 | `PlayerIdentityService.cs:502`、`tools/ltc-admin-local-ai/dashboard_bridge.py:48`、`jt/Tools/serve_ltc_web.py:81` |

## 主要風險情境

1. **測驗資料失真**。已登入的測試者送出非可信的測驗結果，測驗 API 儲存後，測試趨勢可能反映輸入資料而非遊戲實際表現。
2. **登出後憑證仍有效**。裝置曾保存能登入的權杖，登出回應成功後，已外流的權杖仍可在有效期內代表該玩家。
3. **更換帳號造成場次誤歸**。玩家 A 的紀錄尚未上傳便切換到玩家 B，佇列若用 B 的身份取得新的上傳場次，可能將 A 的測驗掛到 B。
4. **服務資源不足**。公開測驗 API 的寫入、趨勢查詢及健康檢查均會消耗資料庫資源。助理另會消耗外部額度或本機推論時間。
5. **好友資料超出分享範圍**。日後部署好友 API 時，若伺服器只驗證登入且缺少物件層授權，個人趨勢可能顯示給未獲准的帳號。
6. **桌面內容送出過多**。使用畫面分析或語音時，其他應用程式或旁人資訊可能隨媒體送出。實際風險取決於擷取設定與供應商。

## 威脅與修正優先順序

優先度反映目前公開、少量測試、合成資料為主的情境。標記為「條件式」的項目在列出的功能或部署條件成立時重估。

| 威脅 ID | 來源 | 前提 | 風險行為 | 影響 | 資產 | 現有控制與證據 | 缺口 | 修正建議 | 偵測方式 | 可能性 | 影響程度 | 優先度 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| TM-001 | 訪客或已登入玩家 | 可連線至測驗 API。 | 送出不可信的逐題事件、指標與品質旗標。 | 測試數據、趨勢與後續驗證失真。 | 測驗、衍生指標 | `AssessmentEndpoints.cs:23–37` 驗證身分、場次 GUID、時間順序、遊戲和題號。 | `:53–85` 直接存入客戶端數值及品質。趨勢 `:132–139` 信任 `valid`。 | 以服務端發出的場次綁定玩家、遊戲、版本與有效期。驗證逐題結構、數值範圍與時間線，服務端重算研究用指標與品質。標記歷史資料來源。 | 記錄驗證拒絕率與服務端重算差異。 | 高，訪客可以建立自己的身份 | 高，影響核心測驗資料 | **high** |
| TM-002 | 可存取本機帳號檔案的程序或人員 | 可讀取本機登入檔，且權杖仍有效，或取得仍可用的訪客安裝識別碼。 | 登出後延續玩家身分，接觸或寫入該帳號資料。 | 帳號與測試紀錄受影響。 | 權杖、玩家資料 | `IdentityService.cs:72–84` 檢查權杖與玩家狀態。`PlayerIdentityService.cs:458–480` 檢查快取有效期。 | `RevokeAsync` 只驗證權杖，`IdentityEndpoints.cs:37` 仍回傳成功。客戶端明文保存權杖與上一版備份，刪除函式只處理主檔。後端程式預設權杖一天到期。 | 以可撤銷的服務端工作階段實作登出，縮短存取權杖有效期。使用平台憑證儲存保護權杖與訪客憑證，清理遺留 `.previous` 和 `.tmp`。 | 記錄撤銷事件、撤銷後拒絕數及異常訪客登入。避免記錄憑證內容。 | 中，需存取快取或取得憑證 | 中，目前多為測試帳號 | **medium** |
| TM-003 | 正常帳號切換或能存取同一裝置的人員 | 共用裝置、尚有待傳測驗，且未來使用相容的場次預約後端。 | 將 A 的場次用 B 的身分上傳，或留下可讀取的本機明文紀錄。 | 跨帳號資料混淆。真實測驗資料可能外露。 | 本機測驗、雲端歸屬 | 場次模型有 `anonymousUserId`，成功上傳後會嘗試移除待傳檔。 | `CognitiveApiUploader.cs:41–48,76–80,99–142,162–198` 的佇列與認證請求沒有場次擁有者比對。`CognitiveAssessmentService.cs:23,274` 另保存本機測驗。 | 以玩家分區保存待傳檔，鎖定同一份帳號上下文完成預約與上傳。切換帳號時暫停該帳號的佇列，異常歸屬先隔離。設定本機資料保護和留存期限。 | 計數歸屬不符、長期滯留及清除失敗的檔案。 | 中，需共用裝置與完整上傳流程 | 中，目前主要影響測試資料 | **medium** |
| TM-004 | 公開入口使用者或登入玩家 | staging 可對外存取，代理未實施足夠的入口配額。 | 增加解析、資料庫寫入、趨勢查詢或健康檢查負載。 | staging 服務延遲、中斷或資料膨脹。 | API、DB | `Program.cs:21–42` 對身份與助理按 IP 限流。`AssessmentEndpoints.cs:115,130` 限制歷程場次與趨勢天數。 | 測驗路由未見個別限流、獨立的請求大小及集合數量上限。趨勢查詢期間雖有限，輸出點數未分頁。`/health` 回應依賴 DB。 | 認證在測驗內容繫結前執行。設定端點大小、題數、指標數、欄位長度、逐帳號與全域上限。對趨勢分頁或聚合，將詳細 DB readiness 限制於維運入口。 | 追蹤請求大小、拒絕率、查詢延遲、資料列增量及資源水位。 | 中，目前入口公開且代理限額未知 | 高，核心服務可能不可用 | **high** |
| TM-005 | 合法玩家或未經允許的使用者 | 條件式，日後部署 Google 或好友端點。 | 未經同意的跨帳號資料存取、好友狀態修改或帳號連結。 | 好友圖譜、個人趨勢及玩家資料外露或歸屬錯誤。 | Google 身分、好友與趨勢 | `googlelogin.cs:126–197` 實作 PKCE 和 `state` 檢查。個人歷程有玩家篩選。好友 UI 的顯示條件可見於 `LTCMainPageTheme.Friends.cs:60`。 | 這份後端缺少 Google 和好友路由。UI 不能替代服務端授權。認知預約路由亦缺，故客戶端與後端合約不一致。 | 建立部署路由合約驗收。以 Google 標準程式庫驗證登入回應，依平台綁定 `nonce` 或授權交易。對每筆好友統計或趨勢讀取檢查伺服器端好友狀態與分享同意，並涵蓋封鎖、移除與待接受狀態。 | 記錄 OAuth 驗證失敗、未授權資料請求和好友狀態異動，省略權杖與分數內容。 | 低，目前路由未映射 | 高，若日後上線並使用真實資料 | **medium** |
| TM-006 | 服務使用者或操作失誤 | 助理功能已啟用。台語服務的直接可達性取決於部署。 | 將含個資的畫面或語音送往不預期的處理方，或消耗服務額度與推論資源。 | 非預期資料轉移、成本增加或轉錄不可用。 | 影像、語音、供應商配額 | `AssistantEndpoints.cs:15–98` 有權杖、大小和格式檢查。`Program.cs:21–32` 有 IP 限制。`TaigiAsr/app.py:49–69` 限制請求及單一同時推論。 | API 未見逐玩家媒體額度和全域花費上限，ASR 的網路隔離依靠部署。 | 預設選定視窗，傳輸前清楚顯示擷取範圍與處理方。審核資料留存與外部送出，加入逐玩家與全域額度，維持 ASR 內部綁定或服務間驗證。 | 監看供應商花費、媒體提交量、ASR 忙碌率和處理錯誤。 | 中，功能啟用後仍需使用或登入 | 中，目前無真實受試者資料 | **medium** |
| TM-007 | 外部使用者或部署操作失誤 | 條件式，staging 誤用 Development 環境或暴露管理工具。 | 收到開發例外細節或讓本機工具超出原本信任邊界。 | 設定與內部結構曝光，或影響管理工作站。 | 設定、管理資料、建置產物 | `Program.cs:45–53` 將開發例外和 OpenAPI 限於 Development。Web 試跑與管理橋接預設 loopback。 | 尚未驗證 staging 的實際環境與入口。Git 追蹤 `backend/LtcCognitive.Api/bin` 的建置輸出和設定副本，增加過期產物被誤用的機會。抽查目前設定檔未見非空 DB 密碼、身分金鑰與 OpenAI 金鑰。 | 讓公開 staging 使用非 Development，從受審提交重建部署檔，排除 `bin`／`obj` 與本機工具。密鑰留在部署系統，啟用提交與建置產物的機密掃描。 | 在部署時檢查環境與封包內容，觀察代理的診斷路由請求。 | 低，需環境或封包設定錯誤 | 中，依暴露內容而定 | **low** |

在新增好友或 Google 路由前，可用 Google 的伺服器驗證指引和 OWASP 的物件層授權原則核對實作。測驗及助理的配額可參照 OWASP 的資源消耗指引。 [Google 伺服器端 ID token 驗證](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token?hl=en) · [OWASP API1 物件層授權](https://owasp.org/API-Security/editions/2023/en/0xa1-broken-object-level-authorization/) · [OWASP API4 資源消耗](https://owasp.org/API-Security/editions/2023/en/0xa4-unrestricted-resource-consumption/)

## 嚴重程度準則

| 優先度 | LTCgame 情境 |
| --- | --- |
| critical | 大量真實受試者的逐題或個人資料外露。服務層憑證外流並造成跨帳號全面控制。本次靜態證據未達此級。 |
| high | 公開 staging 的核心測驗寫入可破壞整體測試資料可信度，或核心 API／資料庫可用性受到重大影響。 |
| medium | 個別測試帳號的權杖、跨帳號待傳資料或助理使用額度受到影響。開放真實資料或擴大分享時需重估。 |
| low | 倚賴環境設定錯誤的開發資訊暴露，或可控範圍內的建置產物管理問題。 |

## 優先複核路徑

| 路徑（相對於儲存庫根目錄） | 檢查重點 | 相關威脅 |
| --- | --- | --- |
| `backend/LtcCognitive.Api/Endpoints/AssessmentEndpoints.cs` | 測驗內容驗證、可信指標及查詢上下限。 | TM-001、TM-004 |
| `backend/LtcCognitive.Api/Services/IdentityService.cs`、`Endpoints/IdentityEndpoints.cs` | 訪客憑證、工作階段失效及登出契約。 | TM-002、TM-005 |
| `jt/Assets/new LTC/Identity/PlayerIdentityService.cs` | 權杖存取、API 目的地設定、遺留備份與帳號切換。 | TM-002、TM-003、TM-005 |
| `jt/Assets/new LTC/認知評估/CognitiveApiUploader.cs` | 待傳檔歸屬、登入切換與預約路由相容性。 | TM-003、TM-005 |
| `jt/Assets/Scripts/LTCMainPageTheme.Friends.cs` | 搜尋、邀請與資料讀取所需的服務端權限規格。 | TM-005 |
| `jt/Assets/new LTC/googlelogin.cs` | 授權交易與後端契約。 | TM-005 |
| `backend/LtcCognitive.Api/Program.cs` | 入口限流、開發環境、健康檢查與執行期路由版本。 | TM-004、TM-006、TM-007 |
| `backend/LtcCognitive.Api/Endpoints/AssistantEndpoints.cs`、`Services/OpenAiVisionService.cs` | 媒體驗證、處理方選擇與額度。 | TM-006 |
| `backend/TaigiAsr/app.py` | 服務間邊界與並行限制。 | TM-006 |
| `tools/ltc-admin-local-ai/dashboard_bridge.py`、`jt/Tools/serve_ltc_web.py` | 確認本機工具和管理資料流維持原定的部署範圍。 | TM-007 |

## 檢查紀錄

- 涵蓋原始碼中已註冊的身份、測驗、助理、健康與開發路由，並列出 Unity 端對應後端尚缺的功能。
- 已檢查 B1 至 B6 的本機、API、資料庫、Google、AI 與管理邊界，區分執行期和開發工具。
- 優先度已採用使用者確認的 staging、原始碼版本及測試資料情況。部署控制、以合成資料驗證登出撤銷、帳號隔離和服務端路由合約，仍待修正或部署驗收。
