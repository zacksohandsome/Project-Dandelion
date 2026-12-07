# Project Dandelion Unity 編輯與資料流程

Unity 編輯與資料流程第一版，整理自第 1 至第 5 輪。相關規則見 [Unity 專案製作規範](project-standards.md) 與 [單房原型製作文件](Single-Room-Prototype.md)。

## 房間編輯

- 單房直接在 Unity Scene 中配置。地板、牆及貨架用 Tilemap，出生點、出口、敵人、箱子與機關在 Scene 擺放。開關與落板的參照可在 Inspector 指定。
- 房間以每格 1×1 Unity 單位製作。後續有隨機組房需求時，可將可重用房間保存為 Prefab。
- 文字格子匯入可生成可編輯的 Tilemap 和對應的場景物件。機關關聯依範例座標在 Inspector 手動配置。匯入後可直接在 Scene 修改。
- 每次匯入都建立新的房間，已手動修改過的房間照原樣保留，供設計者比較與選用。
- 匯入前先驗證列寬、字元、入口與出口等必要內容。錯誤指出行列或缺少的項目。通過後才建立房間，手動接好機關後可再驗證場景配置。
- 以下以已定的單房草圖示範文字格式。

```text
#############
#...........#
#...HHHHH...#
#...HHHHH...#
#...HHHHH...#
#S..PCV...E.#
#.....H.....#
#..T..H.....#
#############
```

`#` 為牆、`H` 為貨架、`.` 為地板、`S` 為出生點、`E` 為出口、`P` 為地板開關、`C` 為矮箱、`V` 為搬運車、`T` 為可拾取陷阱。範例座標以左下角 `(0, 0)` 為原點，文字由上往下。開關在 `(4, 3)`，連動的落板打在 `(5, 3)`。落板可疊在箱子起始格上方。

在需要編輯的 Scene 開啟 `Dandelion > Import Text Room`。按 `Load single-room example` 載入 `Assets/Data/Prototype/SingleRoomLayout.txt`，也可直接貼文字。按 `Create room in active scene` 會建立新的 `Imported Room`，內含 `Floor`、`Walls and shelves` 和 `Markers`。設計者可以移動整個房間比較，並在 Scene 裡改 Tilemap 或標記座標。重匯會新增另一個房間，原房間的格子與標記照原樣保留。

匯入需要等寬的列、恰好一個 `S` 和一個 `E`。無效輸入會顯示列寬、問題行列或缺少的標記。匯入後可依場景用途配置落板、開關關聯與玩法元件。

## 優先製作的編輯工具

- 專用工具先做攻擊格繪製。可點格增減，分別編輯正向與斜向圖樣，並預覽八個方向。攻擊形狀保存為可重用的資產，武器與空手都可選用。
- 點格直接更新目前的設定資產及預覽，支援 Unity Undo。比較圖樣版本時可複製資產後分開編輯。
- 用單房的一格攻擊、直刺、橫掃及扇形確認工具支援不同範圍。牆與門的阻擋由實際試玩驗證。

## 共用設定

正式出勤使用 `Assets/Data/Prototype/Expedition Tuning.asset`。在 Inspector 的 **Field** 調整補給券拾取量、補給包成本與回復量、地板機關傷害及連鎖倍率。在 **Enemies** 調整敵人防禦、迴避率及行為順序。逐格巡邏路線在場景的 **Expedition Board → Enemy Placements → Patrol**。已預警的突進和恢復先結算，之後才依清單選擇第一個能執行的行為。

各樓層的 **Expedition Board** 可指定箱子、壓力開關、落板、真／假補給及陷阱圖層。正式出勤續玩會還原箱子位置、補給狀態、已布置的陷阱、敵人巡邏位置和生效中的裝備效果。

- 武器、道具、攻擊形狀及敵人行為使用共用設定資產。
- 同類敵人預設引用同一份設定。數值與行為不同的敵人另建變體設定，房間負責配置使用哪一種、出生點與巡邏路徑。

## 正式出勤樓層與色塊

- 開啟 `Assets/Scenes/ExpeditionTrial.unity`。在 Hierarchy 找到區域與樓層，例如 `Live holding / Floor 1`。名稱帶有 `Alternate` 的是另一套配置。名稱為 `Configuration A / Floor 1` 等的配置供獨立出勤試玩使用。
- 每個樓層根物件上的 `Expedition Board` 元件引用 `Floor` 和 `Walls and shelves` Tilemap。用 Tile Palette 改地板、牆和貨架，移動場景標記改出生點、出口、補給和機關。`Rooms`、`Room Signs`、`Refuge`、`Boss Area` 設定探索區域、門牌、安全區與首領區。在 `Enemy Placements` 調整敵人與巡邏路徑。
- 場景中 `Expedition Controller` 的 `Boards`、`District Boards`、`District Variants` 欄位指定各組樓層。正式出勤依出勤種子及區域選用樓層變體。出勤數值用 `Expedition Tuning.asset`，道具及裝備用 `Expedition Item Catalog.asset`。
- 教學在 `Assets/Scenes/EntryTest.unity`。在 `Receiving | Entry test` 調整地磚、搬運車、貨箱、開關、側壓夾及出口。將搬運車、貨箱及開關依序排在同一列，側壓夾對準搬運車起始格。推箱壓下開關時，共用的 `Drop Plate` 會打到當下的搬運車。調整動線時，在 `Entry test field` 同步設定 `Orientation Receiving Cell`、`Orientation Combat Cell`、`Orientation Bypass Entrance` 和 `Orientation Bypass End`。直接播放場景可試玩，透過標題或據點進入才會使用角色進度。

| 關卡內看到的顏色／形狀 | 含義 |
| --- | --- |
| 深青灰地面 | 可走地板。不同樓層的整片地面可能略偏藍或偏綠。 |
| 藍灰牆、棕灰貨架 | 固定障礙。 |
| 深灰遮罩 | 尚未探索的房間。 |
| 有綠色箭頭的貨梯、綠框撤離門 | 分別前往下一層與離開出勤。 |
| 淡青色地坪和貼地外框 | 安全區。外框依 Refuge 範圍更新，任何可通行的一側都能進入。 |
| 青色空心格 | 瞄準時的攻擊或投放範圍。 |
| 白色圓點 | 滑鼠選定的移動路線。 |
| 橘色四角格 | 重型壓板的影響範圍。站到拉桿格後預覽，按 E 或點「啟動壓板」引發一次。 |
| 青色地板開關、青色補給站櫃台 | 可在樓層 `Expedition Board` 的 `Crate Switch` 與 `Shop` 參照中核對。 |
| 橘紅色半透明格 | 敵人突進等動作即將影響的格子。 |
| 橘黑色地面壓板 | `Exposed floor press`，踩上去會觸發的地板機關。游標移到已露出的機關或走到相鄰格可看說明和受影響格。 |
| 青色戰利品袋 | 地上可拾取物，包括補給、怪物掉落與玩家丟棄的物品。 |
| 夾型陷阱圖片 | 已布置的陷阱。可拾取物佔用的格子無法布置。 |

安全區的 `Refuge Floor` 引用場景裡的地面 SpriteRenderer。修改 `Refuge` 的格子座標及尺寸即可移動地坪與外框。選擇加盾牌時，用 `SafeAreaShield` Sprite 設定 `Refuge Shield`，並把 `Refuge Shield Cell` 指到一格空地。小於 2×2 格、被障礙占用或與補給站及研究員重疊時會隱藏盾牌。

出勤中按 `M` 看的地圖有另一套配色。金色是玩家，綠色是貨梯／出口，藍綠是安全區，灰藍是通道，暗色顯示障礙或未探索區域。已探索區域另有紅框敵人、淺藍角標拾取物、紫色菱形陷阱，以及橘色危害及機關標記。

## 道具、裝備與翻譯

- 在 Project 視窗選取 `Assets/Data/Resources/Expedition Item Catalog.asset`。用 Inspector 編輯 **Gear**、**Cargo**、**Formulas** 和 **Economy**。圖檔集中於 `Assets/Art/Items/`，各品項用 **Icon** 指定圖示。
- **Gear → Balance** 可調整攻擊、防禦、生命、直接／機關減傷、價值和升級上限。**Gear → Recipe** 的 **Available** 控制工坊是否顯示該藍圖，並可設定零件數與強化製作需要的標本數。
- **Gear → Attack Pattern** 指定武器的攻擊格。展開或點選參照資產，在其 Inspector 調整正向與斜向圖樣。出勤的瞄準預覽和實際攻擊使用同一份圖樣。徒手及獨立試玩的基本圖樣由場景的 `Expedition Controller → Attack` 指定。
- **Gear → Effects** 可加入多筆效果，每筆設定觸發、血量條件、基礎強度、稀有度／等級增量、回合數、刷新與疊加上限。觸發包括裝備、等待、直接命中和開關啟動。持續回合為 0 時，下一擊加成在攻擊時消耗，連鎖增量保留到卸下裝備。
- **Cargo** 可調整單一堆疊上限、一次拾取量與效果。夾型陷阱的觸發用 `Trap Triggered`，降迴避粉末與研究試用品用 `Use`。`Damage Tile` 作用於觸發格，`Reduce Enemy Evasion` 需要該格有敵人，`Heal Player` 與 `Slide` 作用於玩家。
- `Recovery Potion` 和 `Counterfeit Recovery Potion` 各有自己的圖示與使用效果，拾取時都會進背包。兩者共用正常回復藥水的顯示名稱與說明。用樓層的 `Recovery Supply`、`Decoy Supply` 指定擺放位置。正式出勤已布置的陷阱引用 `Placed Clip Trap.asset`。
- 據點補給商店讀取道具的 **Shop Price**。設為 0 表示不販售。購買與倉庫取放共用出勤背包的堆疊與容量規則。調度櫃台右側的區域圖在 `Depot.unity` 的 `Campaign Panel → District Art` 設定。
- **Formulas → Effects** 可組合效果。例如滑行藥劑有 `Heal Player` 和 `Slide` 兩筆，分別把 **Amount** 設成 3 HP 與 2 次移動。預覽與實際使用都讀取這張清單。
- **Economy** 調整工坊稀有度機率、強化機率、升級及拆解、保費、訓練與口袋費用，以及補給券結算比率。設定普通與精良機率後，剩下的百分比為稀有。
- 在 Unity 選 `Window > Asset Management > Localization Tables`，開啟 `Dandelion` 字串表。裝備用 `gear.<Kind>.name` 和 `gear.<Kind>.description`，一般道具用 `cargo.<Kind>.name` 和 `cargo.<Kind>.description`，試用品用 `formula.<Kind>.name` 和 `formula.<Kind>.description`。例如 `gear.BasicTool.description` 是物理學聖劍的風味文字。保留 **Kind** 作為存檔識別碼，並在字串表修改顯示名稱。
- 從 Title 切換 `繁體中文 / English`，再到收貨站的倉庫、保險櫃台或工作台查看圖示與說明。正式出勤按 `Tab` 開背包，用方向鍵查看裝備、物品、口袋與已取得的研究試用品。
- Unity Package Manager 在此專案安裝官方 `com.unity.localization` `1.5.9`，直接相依記錄於 `Packages/manifest.json`。`Packages/packages-lock.json` 鎖定實際解析的 Addressables `2.10.3`、Scriptable Build Pipeline `2.6.2` 與 Profiling Core `1.0.3`。若要停用本地化功能，先移除遊戲的套件參照與設定，再從 Package Manager 移除 Localization 套件。

## 續玩

- 正式版支援離開後接續同一趟。需要記錄關卡、樓層、當局房間配置及會變動的狀態，例如角色位置與生命值、敵人已鎖定的預警、箱子、機關、落地物、背包、補給券與已探索房間。固定地形依房間配置還原。單房原型先做重試同一配置。
- 每個完整回合結束後存檔。玩家行動、敵人行動及連鎖都結算後，再保存下一步可行動時的狀態。正常離開時等該回合存妥，意外關閉時回到最近一次完整存點。
- 跨層、撤離、死亡各有存點。撤離時戰利品入庫與本局結束一起結算，避免重複領取。
- 續玩保留當局的隨機進度。開局種子可識別本局，回合存點還需保存當下的遊戲隨機狀態。從同一存點以同一順序採取相同行動，命中及迴避結果應一致。
- 每份玩家進度只保留一趟未完成的探索。放棄確認會逐件列出遺失、保險理賠與保留欄的物品，並依同一規則結算。
- 存檔失敗時停在目前的結算點，提示玩家重試。已有的完整存點保留。玩家若直接離開，下次讀取最後一次成功的存點。撤離、入庫等結算在保存成功後顯示完成。
- 存檔記錄格式版本。內容與格式調整優先採用相容作法，例如使用穩定的品項識別碼，使顯示名稱可更新。可轉換的舊檔先轉換再讀取。若無法相容，提示原因並保留舊檔。
- 最新存點無法讀取而有上一份完整存點時，保留最新檔並告知可復原的回合，由玩家確認後才復原。

## 內容總表

從 `Dandelion > Content Catalog` 開啟。裝備、道具與素材、敵人可搜尋並在清單直接比較與修改常用數值。點選品項可編輯圖示、配方、效果或敵人行為與掉落，也能編輯繁中和英文名稱與說明。試用品分頁可調整既有品項的圖示、效果和文字。

新增裝備時先選武器、盔甲或飾品。新增道具時先選消耗道具或素材，之後在詳細欄位設定效果、投擲距離、價格或配方。新增敵人後設定外觀、數值與行為，再從貨區的出怪清單或指定房間選取該敵人。新品項使用編輯器分配的固定數字 ID，改名或調整數值時沿用原 ID；既有裝備與敵人的專屬行為仍由程式定義。

舊存檔的品項編號和圖鑑位元欄位繼續可讀。新增品項的圖鑑紀錄使用可擴充的 ID 清單，快捷欄會記住道具 ID 對應的動作。已有存檔的品項應保留其資料列，停止出現時移除配方、商店或掉落來源。

## 編輯器測試進度

- Unity Editor 使用獨立且可重置的測試進度。備妥一個「搬運車已蓄勢，輪到玩家」的存點，以測試危險線、敵人狀態及下一步結果是否一致還原。
- 測試進度和一般玩家進度分開保存。

`ExpeditionTrial` 的測試存點寫在 `Application.persistentDataPath` 下的 `editor-qa` 目錄，獨立建置使用 `player` 目錄。在試玩中按 `Q` 回到選單，按 `C` 繼續最後一個完整回合。存檔暫時失敗時可按 `R` 重試同一回合，或回到選單讀取上一次成功的存點。最新檔無法讀取時，畫面會顯示可復原的回合。按 `P` 確認後復原並保留原檔。

獨立試玩存點目前為第 3 版，仍可讀取第 1、2 版存點，並保留原回合與隨機狀態。新版本會在下一次正常寫入時保存。Unity 測試以隔離的存點重現跨層、已鎖定預警、下一次隨機取值、寫入失敗、重試與保留不可讀原檔。

Windows x64 開發建置已用無圖形模式實際啟動，寫入隔離測試進度的第 1 回合，並從同一份檔案續玩到相同狀態。

從 Title 進入的正式進度使用同目錄下的 `campaign.json`，一份檔案同時保存倉庫、局外成長、正在出勤的回合存點及最近完成的結算。撤離入庫、死亡理賠與出勤結束一起寫入。最新正式進度損壞時，可在 Title 確認復原上一份有效檔案，受損原檔會另行保留。

## 階段交付

1. 將攻擊格工具接到單房原型。用工具繪製基本攻擊，驗證編輯、預覽、Undo 與遊戲受擊格一致。
2. 用同一份格子配置實作文字匯入範例。驗證匯入結果可手動修改，重匯會另建房間，無效輸入會指出問題。
3. 在兩層試玩圖驗證跨層及回合續玩，包括敵人預警與隨機進度。驗證舊檔轉換、讀取失敗時的復原提示，以及獨立測試進度。
4. 接上撤離入庫、死亡及保險理賠。驗證失敗重試時結算只生效一次。

以上納入後續的製作里程碑，依序執行並驗收。

## NPC 服務畫面

據點服務及迷宮 NPC 共用 `Service Portrait` Prefab。半身圖、職務、性格和英文備援台詞維護在 `Expedition Service Roster`。台詞依 `npc.<職務>.line1` 到 `line3` 從 Dandelion 的英文和繁中 String Tables 讀取。點擊立繪依序循環，進入第二層隱藏立繪，返回時保留目前句子。出勤櫃台的「調整裝備」直接開啟完整倉庫，返回出勤櫃台。
