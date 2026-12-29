# LTCgame 專題資安威脅模型

## Executive summary

目前 staging 沒有真實玩家資料。原始碼審查確認 Unity 會將玩家登入憑證以明文 JSON 存到本機，Encore 玩家憑證有效期為 30 天。另一項優先風險是認知紀錄接收客戶端提供的作答與指標，合法登入只證明上傳者身分，無法證明紀錄反映真實遊玩。在加入真實資料前，應先保護本機憑證、界定哪些認知資料可用於分析，並用合成資料驗證機構隔離、Google 帳號綁定與好友分享權限。

## Scope and assumptions

- Unity 與同庫的 ASP.NET Core API 依據 `main@74842f8`。Encore Go 後台依據本機 `codex/staging-local-ai@e51e5d7`，包含 `analytics/`、資料庫遷移、`encore.app` 和管理頁。以下引用的 `analytics/` 均來自該分支。
- 專題方確認 staging 目前沒有真實玩家資料。線上部署的 commit、對外使用者範圍、入口限流與日誌保留政策待核對。正式資料風險以未來情境評估。
- ASP.NET Core 為庫內可獨立運行的 API，線上暴露範圍未驗證。地端 AI 只涵蓋管理頁送往本機分析服務的介面。本機服務實作、第三方模型基礎設施、CI 及測試工具不在此次範圍。
- 方法為靜態審查。未向 staging 傳送測試請求，也未接觸線上玩家資料。

## System model

### Primary components

- Unity Windows／行動／WebGL 客戶端透過 `PlayerIdentityService` 建立玩家工作階段，透過好友面板與認知上傳器呼叫 API。Encore 分支實作玩家、好友、認知資料、管理後台與 PostgreSQL 遷移。
- 管理員使用 Google 登入網頁。Encore 驗證憑證、以 Cookie 維護工作階段，並從 PostgreSQL 解析角色與機構。後台地端 AI 功能使用目前機構的儀表板摘要。
- 庫內另有 ASP.NET Core API，處理本地開發使用的身分、認知與畫面／語音助理路由。證據見 `backend/LtcCognitive.Api/Program.cs` 及 `Endpoints/AssistantEndpoints.cs`。

### Data flows and trust boundaries

- **B1 Unity → Encore。** HTTPS 預設指向 staging。公開登入接收 Google 憑證或安裝識別碼。玩家 API 以 bearer 憑證識別玩家，包含基本資料、作答、好友、錢包與存檔。證據見 `PlayerIdentityService.cs`、`analytics/auth.go`、`players.go`。
- **B2 客戶端／後台 → Google → Encore。** 玩家服務驗證 ID token 簽章、audience、issuer、期限、subject 與 nonce。桌面另有授權碼與 PKCE 流程。管理員登入檢查已驗證的 email 與登入 Cookie 的 nonce，並查核後台存取資格。證據見 `analytics/google_auth.go`、`google_desktop_auth.go`、`admin_auth.go`。
- **B3 管理員瀏覽器 → Encore。** HTTPS 管理頁與 API 帶登入 Cookie。Cookie 有 HttpOnly、SameSite Strict，Secure 由請求條件決定。角色與啟用狀態由伺服器從 DB 解析，機構人員的儀表板查詢強制使用自己的機構。證據見 `analytics/admin_auth.go`、`admin_permissions.go`、`institutions.go`。
- **B4 Encore → PostgreSQL。** 使用 Encore SQL 介面，好友和管理查詢等使用 SQL 參數。機構儀表板透過範圍 SQL 篩選玩家、場次和指標。部署資料庫連線與備份政策待查。證據見 `analytics/db.go`、`institutions.go`、`migrations/`。
- **B5 Unity → 本機儲存。** 工作階段和安裝識別碼寫入檔案；生日、性別等參與 PlayerPrefs 資料保存。證據見 `jt/Assets/new LTC/Identity/PlayerIdentityService.cs` 的 `SaveCachedSession`、`LoadOrCreateInstallationUid` 及讀取基本資料的區段。
- **B6 管理頁 → 本機分析服務。** 瀏覽器以 HTTP 連線到 127.0.0.1，送出問題和篩選後摘要。請求省略 Cookie，畫面以 `textContent` 顯示回覆。服務自己的來源限制和請求驗證待核對。證據見 `analytics/dashboard_local_analysis.go`。
- **B7 助理客戶端 → ASP.NET Core → 模型服務。** 畫面和 WAV 可經助理 API 送至配置的模型服務。路由會驗證登入，並有大小、格式和 IP 限流。公開部署仍待核對。證據見 `AssistantEndpoints.cs`、`Services/OpenAiVisionService.cs`、`Program.cs`。

#### Diagram

```mermaid
flowchart LR
    U["Unity 玩家端"] -->|B1| E["Encore API"]
    U -->|B2| G["Google 身分服務"]
    B["後台瀏覽器"] -->|B2| G
    G -->|B2| E
    B -->|B3| E
    E -->|B4| D["PostgreSQL"]
    U -->|B5| L["本機憑證與資料"]
    B -->|B6| A["本機分析服務"]
    U -->|B7| N["ASP.NET Core 助理 API"]
    N -->|B7| V["模型服務"]
```

## Assets and security objectives

| 資產 | 重要性 | 安全目標 |
|---|---|---|
| 玩家暱稱、生日、性別、教育資料及機構關聯 | 可與帳號和認知結果連結 | 機密性、完整性 |
| 遊玩場次、逐題作答、分數、追蹤警示 | 影響分析和後台判讀 | 機密性、完整性、可用性 |
| 玩家 bearer、安裝識別碼、管理 Cookie、服務密鑰 | 代表帳號和權限 | 機密性、完整性 |
| 好友關係、頭像、遊玩頻率與趨勢 | 可能被用於辨識或推測個人表現 | 機密性、完整性 |
| 寵物、錢包、存檔、角色與稽核紀錄 | 保持資產和特權操作可追溯 | 完整性、可用性 |
| 分析摘要、提問、畫面和錄音 | 可能帶入識別資訊或機構營運資料 | 機密性、可用性 |

## Attacker model

### Capabilities

未登入的網路使用者、可建立訪客的玩家、擁有正常帳號但試圖越權的玩家或機構人員，以及能讀到受影響裝置資料或備份的本機使用者。一般 Unity 客戶端可由使用者控制其送出的遊戲資料。

### Non-capabilities

風險評估不假設攻擊者持有 Google 簽發金鑰、資料庫或 Encore 管理權限、他人的已驗證 Google 帳號，或可直接存取別人的本機檔案。需要既有裝置、備份或憑證存取的風險均以該前提評估。

## Entry points and attack surfaces

| 入口 | 到達方式 | 邊界 | 驗證及重點 | 證據 |
|---|---|---|---|---|
| 玩家登入、復原與合併 | 訪客和 Google API | B1、B2 | Google 驗證、訪客安裝識別碼、帳號合併 | `analytics/players.go`、`google_auth.go`、`google_desktop_auth.go`、`google_recovery.go` |
| 玩家資料、心跳、遊戲歷史、統計、頭像 | 玩家 bearer | B1、B4 | 取目前玩家身分、欄位校驗、依玩家查詢 | `analytics/auth.go`、`players.go`、`game_history.go`、`player_statistics.go`、`avatar.go` |
| 好友查詢、變更、統計與趨勢 | 玩家 bearer | B1、B4 | 查詢回傳目錄欄位，統計和趨勢要求已接受 | `analytics/friends.go` |
| 認知資料、挑戰與進度 | 玩家 bearer | B1、B4 | 認知場次憑證、交易與重試處理 | `analytics/assessments.go`、`challenge.go`、`level_progress.go` |
| 錢包、商店、寵物與存檔 | 玩家 bearer | B1、B4 | 以目前玩家操作資產 | `analytics/wallet.go`、`pets.go`、`cloud_save.go` |
| 管理登入、登出、角色、機構、玩家查詢、認知比較、追蹤事項、意見及稽核 | 管理頁與 API | B2、B3、B4 | Cookie、角色、機構範圍 | `analytics/admin_auth.go`、`admin_permissions.go`、`admin_access.go`、`institutions.go`、`dashboard.go`、`comparison.go`、`review_tasks.go`、`player_feedback.go` |
| 匿名意見、根路由與問候路由 | 公開 API | B1、B4 | 意見限制輸入大小與內容長度 | `analytics/player_feedback.go`、`hello/` |
| 本機身分與資料快取 | Unity 檔案／偏好設定 | B5 | 快取有到期檢查，磁碟內容為明文 | `jt/Assets/new LTC/Identity/PlayerIdentityService.cs` |
| 地端分析、畫面與語音分析 | 後台 loopback 及另一套 ASP.NET Core API | B6、B7 | 摘要最小化；助理檢查登入、輸入與限流 | `analytics/dashboard_local_analysis.go`、`backend/LtcCognitive.Api/Endpoints/` |

## Top abuse paths

1. **維持玩家帳號存取。** 有裝置或備份讀取權限 → 接觸仍有效的登入快取 → 帳號資料與遊戲資產面臨冒用。
2. **取得訪客資料。** 可讀取某訪客的安裝識別碼 → 訪客復原與 Google 綁定流程依賴該識別碼 → 訪客紀錄和資產可能被移轉。
3. **污染評估。** 合法玩家提交缺乏可信來源的作答或指標 → 資料進入報表與警示 → 研究結果或後台判讀失真。
4. **蒐集好友目錄和活動。** 合法玩家反覆搜尋和發送邀請 → 可收集目錄資訊，獲同意後亦可查看活動或遊戲趨勢 → 隱私與騷擾風險增加。
5. **越過預期的管理職責。** 營運帳號具備帳號角色管理權 → 可變更其他後台帳號的角色 → 若營運預期只做日常管理，影響會擴大至高權限操作。新增機構查詢若漏用範圍限制，也可能跨機構曝露資料，現有查詢已具範圍檢查。
6. **耗用服務。** 公開寫入及訪客註冊帶來 DB 負載 → 若沒有入口配額，累積寫入與人工處理成本 → 儀表板和正常玩家可用性下降。
7. **擴大分析資料暴露。** 操作者在問題、畫面或錄音帶入可識別內容 → 資料交至本機橋接或模型處理 → 保存、委外或裝置存取範圍擴大。

## Threat model table

| 威脅 ID | 來源 | 前提 | 威脅行為 | 影響 | 資產 | 現有控制與證據 | 缺口或待查 | 緩解措施 | 偵測 | 可能性 | 影響程度 | 優先級 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| TM-001 | 本機資料讀取者 | 能讀取玩家資料目錄或備份 | 冒用仍有效的玩家憑證 | 個人紀錄、好友或資產遭讀寫 | bearer、基本資料、錢包 | `auth.go` 驗簽與到期 | 明文 JSON、備份副本；30 天；驗證路徑未見個別工作階段撤銷 | OS 安全儲存、清除歷史快取、短效 access token、可撤銷 refresh session | 監測異常換裝置和撤銷後使用 | 中，需取得本機資料 | 高，可代表整個帳號 | high |
| TM-002 | 訪客憑證持有者 | 安裝識別碼外流，或可介入帳號綁定 | 冒領或移轉訪客資料 | 訪客紀錄、錢包與存檔所有權受影響 | 安裝識別碼、Google 綁定 | `google_auth.go` 驗證 Google、在交易中執行合併；安裝碼以隨機值產生 | 安裝碼是明文持有憑證；綁定未見既有訪客身分的獨立授權。一般玩家 nonce 由請求提供，未見伺服器端一次性挑戰 | 以有效訪客工作階段及限時一次性轉移授權綁定兩方；Google nonce 改為服務端登記、綁定與消耗；核對移轉涵蓋的資料表 | 記錄綁定、合併及失敗原因，遮蔽憑證 | 低至中，需外流或綁定情境 | 高，可能改變所有權 | high |
| TM-003 | 有效玩家 | 能提交玩家端資料 | 使不可信的試次、指標或獎勵依據進入系統 | 研究資料、警示及經濟完整性下降 | 作答、指標、分數、金幣 | `assessments.go` 場次憑證、筆數上限、重試冪等、交易 | 伺服器驗證場次歸屬，作答與提供的指標仍來自客戶端 | 依版本由伺服器從原始事件重算核心指標；加入合理性和頻率驗證；將未驗證紀錄標註並排除於研究匯出 | 比對異常滿分、持續時間和同帳戶完成頻率 | 高，正常玩家即可提交 | 高，會影響報表與研究結論 | high |
| TM-004 | 有效玩家 | 可以使用好友目錄 | 大量查詢目錄、騷擾邀請，或蒐集已同意分享的趨勢 | 暱稱、頭像、活動或認知表現可被推測 | 好友目錄、場次、趨勢 | `friends.go` 搜尋為精確比對、結果有上限、接受限收件人、統計要求已接受 | 未見應用層查詢或邀請配額、封鎖或獨立趨勢分享同意；入口保護待查 | 改以可分享好友碼或可關閉搜尋；加入雙邊配額、冷卻、封鎖和趨勢同意 | 監測不同查詢目標數、邀請量和拒絕比例 | 中，需玩家身分 | 測試資料低；真實資料中至高 | medium |
| TM-005 | 管理帳號或未來程式回歸 | 營運被授予廣泛權限或新增查詢未正確套用機構範圍 | 擴大帳號角色或跨機構查閱 | 改變後台權限或暴露玩家與警示 | 角色、機構資料、稽核 | `admin_auth.go` 驗證 Google、nonce 與 Cookie；`admin_permissions.go` 每次查角色並強制機構範圍；角色變更有稽核 | `operator` 與 `admin` 同具 `ManageUsers` 等權限；需確認是否符合設計。未見個別 Cookie 撤銷機制 | 若職責不同，分割角色授予、機構管理及個案查閱；加入雙機構授權矩陣、角色升級測試和管理工作階段撤銷 | 對角色授予、停用、越權拒絕及跨機構查詢異常告警 | 中，需管理角色或回歸 | 高，影響多帳號 | high |
| TM-006 | 未登入者或大量訪客 | staging 對外且缺少入口配額 | 反覆註冊、提交匿名意見或高頻呼叫 | DB 成長、服務降速和處理成本 | DB、API 可用性 | `players.go` 安裝碼格式、`player_feedback.go` 大小和 UUID 去重；另一套 ASP.NET Core 有部分限流 | Encore 公開寫入與好友路徑未見應用層限流；部署層未驗證 | 入口設每 IP／每帳號配額及全域上限；先覆蓋訪客、意見、好友與認知提交 | 監測 429、寫入增速、查詢耗時與請求失敗 | 中，取決於部署限制 | 中，可拖慢服務 | medium |
| TM-007 | 裝置上的其他程式或分析服務 | 裝置可存取 loopback，或操作者送入敏感內容 | 非預期處理、記錄或保留資料 | 問題與畫面、錄音或小群體彙總外流 | 提問、媒體、分析摘要 | `dashboard_local_analysis.go` 欄位白名單且不轉送 Cookie；ASP.NET 助理有登入、格式、大小與限流 | 本機綁定位址、來源驗證、授權及模型保存政策未查；全螢幕內容可能含無關資料 | 核對 loopback 綁定與精確 Origin，必要時加短效授權；優先擷取遊戲視窗，限制日誌與保存期限 | 只記錄請求量、來源拒絕和逾時，不記內容 | 低至中，需本機或資料輸入條件 | 中，有真實媒體或小群體資料時升高 | medium |

## Criticality calibration

- **critical**：已確認未登入者可讀取全站真實玩家與認知紀錄，或未授權者可取得可控制全站的管理權。目前沒有這類已證實結果。
- **high**：可在一定前提下冒用帳號、改變帳號所有權，或系統性污染評估與警示。
- **medium**：好友資料收集或邀請騷擾、有限的分析資料外流、重複寫入造成服務降速。
- **low**：孤立且無敏感內容的錯誤訊息，或只影響少量合成資料且可立即復原的顯示問題。

## Focus paths for security review

| 路徑 | 建議核查 | 相關威脅 |
|---|---|---|
| `jt/Assets/new LTC/Identity/PlayerIdentityService.cs` | 玩家 bearer、安裝識別碼、快取和備份生命週期 | TM-001、TM-002 |
| `analytics/auth.go`、`analytics/players.go` | 玩家工作階段撤銷、訪客復原、公開註冊配額 | TM-001、TM-002、TM-006 |
| `analytics/google_auth.go`、`analytics/google_desktop_auth.go`、`analytics/google_recovery.go` | nonce、合併權限、資料移轉完整性 | TM-002 |
| `analytics/assessments.go`、`analytics/dashboard.go` | 隔離不可信指標、統計與警示來源 | TM-003、TM-005 |
| `analytics/friends.go`、`analytics/migrations/16_friendships.up.sql` | 刪除好友後的存取、邀請配額和趨勢同意 | TM-004、TM-006 |
| `analytics/admin_auth.go`、`analytics/admin_permissions.go`、`analytics/admin_access.go`、`analytics/institutions.go` | Cookie 撤銷、角色授予及跨機構查詢 | TM-005 |
| `analytics/player_feedback.go`、`encore.app` | 公開寫入限制及部署入口配額 | TM-006 |
| `analytics/dashboard_local_analysis.go`、`backend/LtcCognitive.Api/Endpoints/AssistantEndpoints.cs` | 分析來源、媒體範圍及保存政策 | TM-007 |

## Notes on use

- 驗收使用兩個合成玩家、兩個合成機構與各角色的測試帳號，核對好友未接受與移除後的統計權限、機構資料隔離、管理員停用與登出撤銷、Google 綁定所有權，以及評估紀錄的來源標示。各項以伺服器回應與資料庫狀態判斷。
- 品質核對已涵蓋原始碼中發現的入口、七條信任邊界及目前沒有真實玩家資料的回覆。線上部署、入口控制、保留政策與地端分析服務配置仍需驗證。
- Google 登入核對依據 [Google OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect?hl=en)。玩家、好友與機構的物件授權核對依據 [OWASP API1:2023](https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization/)。
