# 里程碑 21 驗收

2026-12-05，以 Unity Editor `6000.3.27f2` 的據點與正式出勤場景驗證。使用 1280 × 720 Game View、隔離測試存檔及標準難度。據點、貨幣與 NPC 驗證繁體中文和英文。出勤生成使用種子 17、1749。

## 遊戲內功能與圖片

| 功能 | 操作與實際結果 |
| --- | --- |
| 地面掉落 | 8/8 種情境。普通材料一列顯示材料圖；同一疊三瓶藥水顯示藥水圖；在已有戰利品的格子丟藥水後顯示袋子；撿剩一疊立即恢復該品項圖；背包只剩一件的容量時，從三件中只拿走一件，地上兩件仍用一張品項圖；拾取替換後顯示換出的布料；撿空移除標記；續玩仍顯示存檔中的品項圖。裝備與試用品另抽查各 1 張，和背包使用同一張圖。 |
| 補給券 | 3/3 種情境，沿用 1 張票券圖。只有券時直接顯示票券；與材料同格時顯示袋子且拾取清單中的券列沿用同圖；拾券後增加券數並顯示剩下的材料。在商店使用補給券的圖示和地面相同。 |
| 澤恩 | 新增 1 張黃銅幣，據點餘額、補給商店總價與撤離結算共 3 處都引用同一張 Sprite。繁中、英文共 6 組金額與貨幣名稱通過。畫面可辨識壓印的 Z 字及旁邊的金額。 |
| 據點角色狀態 | 3 個裝備欄、4 個數值。驗證空配裝、預設武器、倉庫瀏覽與穿脫防具、強化防具與訓練。裝卸後倉庫摘要立即更新，從角色狀態返回維持倉庫頁。由同一配裝進入正式出勤，起始 HP、上限、攻擊力和防禦力一致。 |
| 工作臺消耗品 | 4/4 張配方卡，8 列素材與 4 張成品圖，合計檢查 12 個圖示參照。正式目錄的 4 張配方均有兩種素材。驗證素材列顯示各自庫存／需求量、有來源資訊的素材列選取後會顯示來源。成品數量，以及足料與缺料時的按鈕狀態均通過。 |
| 工作臺裝備升級 | 兩語言各驗證 4 種情境。未投保顯示零件一列，已投保顯示零件及保費兩列，缺資源與達上限均停用升級。裝備說明維持 19 點、自動換行，與需求區各自捲動。 |
| 據點版面 | 六個入口與主頁均核對繁中和英文。1280 × 720 下，共用服務面板高度從 482 增為 547 px。通用清單捲動視窗從 197 增為 307 px，以升級裝備的列高與間距可完整顯示的列數由 3 增為 5。底部導覽、操作列與右上角色狀態仍可見，倉庫固定顯示配裝摘要。 |
| 走道與單向入口 | 4 區 × 2 種子，共 8/8 組、16/16 層。核對走道與房間間的牆及實際走格。幾何測試涵蓋單一入口、沿房間邊緣開放、可斜走繞過及另一入口。8 處合格入口切換黃黑斜紋與紅色格柵，8 份已封鎖狀態可讀回。另驗證 4 份有替代入口的舊地圖配置可往返，仍會啟動首領遭遇。正式場景實看迷霧未揭開時的斜紋與提示、跨入後的格柵與戰鬥紀錄，並驗證步行、斜走、滑行和滑鼠路線。 |
| 迷宮補給員 | 阿列娜、艾妲共 2 張立繪、4 組角色與語言畫面。兩位各在兩層驗證繁中、英文，8/8 組皆可輪播三句並回到第一句，購買入口可用。另核對四區 7 個有效攤位沒有沿用據點立繪，4 份舊店員出勤讀回時改用正確的區域店員並保留庫存和券價。 |

## 遊戲畫面

| 項目 | 截圖 |
| --- | --- |
| 地面 | [單疊藥水](milestone-21-evidence/ground-single.png) · [同格多列的袋子](milestone-21-evidence/ground-bag.png) · [補給券](milestone-21-evidence/ground-voucher.png) |
| 據點角色狀態與倉庫 | 角色狀態 [繁中](milestone-21-evidence/status-zh-hant.png)／[英文](milestone-21-evidence/status-en.png) · 倉庫 [繁中](milestone-21-evidence/warehouse-zh-hant.png)／[英文](milestone-21-evidence/warehouse-en.png) |
| 澤恩 | 商店與餘額 [繁中](milestone-21-evidence/shop-zh-hant.png)／[英文](milestone-21-evidence/shop-en.png) · 結算 [繁中](milestone-21-evidence/settlement-zh-hant.png)／[英文](milestone-21-evidence/settlement-en.png) |
| 工作臺 | 消耗品 [繁中](milestone-21-evidence/supply-recipe-zh-hant.png)／[英文](milestone-21-evidence/supply-recipe-en.png) · 升級裝備 [繁中](milestone-21-evidence/upgrade-zh-hant.png)／[英文](milestone-21-evidence/upgrade-en.png) |
| 單向入口 | [跨入前的斜紋](milestone-21-evidence/gate-approach.png) · [跨入後的格柵](milestone-21-evidence/gate-closed.png) |
| 補給員 | 阿列娜 [繁中](milestone-21-evidence/alena-zh-hant.png)／[英文](milestone-21-evidence/alena-en.png) · 艾妲 [繁中](milestone-21-evidence/ada-zh-hant.png)／[英文](milestone-21-evidence/ada-en.png) |

## 回歸範圍

Unity EditMode 70 通過、0 失敗、0 跳過。異動的 16 個 C# 檔案通過專案 lint。畫面驗收使用 Unity Editor 的正式場景與上述解析度；其他解析度與獨立執行檔未驗證。生成規則抽查上述種子及幾何配置。
