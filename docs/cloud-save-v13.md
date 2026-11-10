# 資料庫 v13 與相容連接

## 備份
- 舊文件/原始碼與 Unity Assets/new LTC：D:/LTC-backups/2026-11-10-before-cloud-save/
- staging-ltc.dump：完整 PostgreSQL custom-format 備份（包含玩家資料，勿提交 Git）。
- staging-schema.sql：線上原始 schema。
- deployed-backend-8b3d5bc.zip：修改前最新部署原始碼。
- 已在本機 127.0.0.1:55439 的 ltc_verify 成功還原，9 玩家、93 場次、46 交易。

## 相容策略
保留原有15張業務表與12次Migration，新增Migration13；不可用舊九表覆蓋線上。
新增pet、furniture、placement，合計18張業務表（不含schema_migrations與view）。
trial_test暫不改物理表名，新增trial view；舊端仍可INSERT/ON CONFLICT。
舊場次沒有精確時間，不猜測：start_ts/end_ts為NULL，版本與模式為legacy。
舊API路徑、舊日期與耗時欄位不刪除。新版Unity額外上傳版本及stimulusJson。
目前遊戲沒有可靠的正式/練習模式標記，mode使用legacy，不誤標為test。

## 欄位用途與例子
|表|欄位與用途|例子|
|---|---|---|
|game_session|start_ts/end_ts 開始結束時間；state 狀態；task_ver 玩法版本；mode 模式|同日兩次測驗仍可分辨時間；舊資料標legacy|
|trial_test / trial|event_cd 事件；result_cd 結果；data 原始逐題JSON|保留出題、答錯、難度等證據|
|metric|calc_ver 計算版本|公式修改前後不混淆|
|item|active 是否販售|下架商品仍保留玩家持有物|
|coin_tx|op_id 操作識別最大64字；src_cd 來源擴充PET/TSK|同一次購買重送不重扣|
|pet|p_id 主人；i_id 寵物種類；food 剩餘飽食秒；fed_ts 基準時間|玩家A兔子剩7200秒，從fed_ts起扣時間|
|furniture|i_id 商品；w 寬格數；h 高格數|沙發占2x1格|
|placement|id UUID；p_id 主人；i_id 家具；x/y 格位置；rot 0到3；ver 版本|同款兩沙發各有自己的id，移動後ver加1|

## API
- GET /api/v1/save：只回目前登入玩家的inventory/pets/placements。
- POST /api/v1/save/placement：建立或移動；新建version=0；後續送最後讀到的version；id使用UUID。
- 驗證持有數、同帳號、重疊、旋轉占格、版本衝突；以玩家列鎖序列化同一地圖變更。
- 尚未定義正式地圖尺寸，API只限制非負座標與上限32767，正式地圖推出前應增加地圖邊界規則。
- 寵物/家具表不憑本機共用PlayerPrefs建立所有權；舊本機資產需先確認帳號歸屬。
- 新表與讀取介面不等同已完成寵物抽獎/餵食雲端化或家具拖拉UI，需接上相應玩法流程後驗收。

## 回復
資料庫Migration是新增欄位/表，舊後端可在新版結構運作。不要直接重跑舊migration或刪新表。
若需完整回復，先停止寫入、再備份現況，將staging-ltc.dump還原到另一個資料庫核對，再切換；不可覆蓋掉更新後新增的玩家資料。
