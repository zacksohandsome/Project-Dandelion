# 素材來源與授權

## 場景背景音樂

以下曲目取自 OpenGameArt。依各作品頁標示的 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)，可再散布音檔及商用，無須署名。匯入版移除音檔的附加標籤並保留音訊內容。

| 專案內路徑 | 用途 | 作者 | 來源與原始檔 |
| --- | --- | --- | --- |
| `Assets/Audio/OpenGameArt/Happy Adventure.mp3` | Title | TinyWorlds | [Happy Adventure (Loop)](https://opengameart.org/content/happy-adventure-loop) 的 `happy_adveture.mp3` |
| `Assets/Audio/OpenGameArt/Magic Town.mp3` | 據點 | controllerhead | [Magic Town](https://opengameart.org/content/magic-town) 的 `Magic Town_0.mp3` |
| `Assets/Audio/OpenGameArt/Catch Me If You Can.mp3` | 活體暫存區 | poinl | [Catch me if you can!](https://opengameart.org/content/catch-me-if-you-can) 的 `dominoespizzaakacatchme_0.mp3` |
| `Assets/Audio/OpenGameArt/Fantasy.wav` | 故障設備區 | Boogey999 | [Fantasy](https://opengameart.org/content/fantasy-0) 的 `FantasyWav.wav` |
| `Assets/Audio/OpenGameArt/Goodbye to Friends.wav` | 冷鏈退貨倉 | Écrivain | 將 [Goodbye to Friends](https://opengameart.org/content/goodbye-to-friends) 的 `TS3.mp3` 解碼為 PCM WAV |
| `Assets/Audio/OpenGameArt/Observing the Star.ogg` | 異常退貨封存庫 | yd | [Another space background track](https://opengameart.org/content/another-space-background-track) 的 `ObservingTheStar.zip` 內 `ObservingTheStar.ogg` |

## 里程碑 24

使用 Codex 內建 OpenAI ImageGen，將圖表分格並縮放為 128 × 128 透明 PNG。兩批素材依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/) 使用。

- `Assets/Art/Expedition/DispatchExpansion/` 的 `CounterfeitLifelineTea`、`CounterfeitLikeNewSpray`、`CounterfeitComplaintTape`、`CounterfeitExitLamp`、`BloatedHerringDomed`、`SofteningPowderWhite` 與 `CounterfeitSofteningPowder` 共用於地面、背包及圖鑑。以既有道具為參考，採異色茶液、破損封條、異色標籤、鼓起罐蓋及白灰兩款透明夾鏈袋。
- 同目錄的 `ShawarmaOilSparks`、`SortingReversal`、`FreezerBreath`、`CabinetReturnSlips`、`JokeVendorPaper` 與 `ReverseExitBeam` 用於敵人招式。以油星、輸送箭頭、霜氣、退貨紙條、笑話紙團及掃描光表示實際作用格。
- `Assets/Audio/Prototype/` 的 `ShawarmaImpact.wav`、`SortingRelay.wav`、`FreezerWind.wav` 與 `CabinetRestock.wav` 是首領攻擊音效。使用正弦波和固定種子雜訊離線合成，輸出為 22,050 Hz、16-bit 單聲道 WAV，無外部採樣。
- 仿冒錄音帶沿用 `Assets/Audio/Prototype/Switch.wav`，並在落地時顯示當前語言的巡邏指令字幕。Windows Speech Synthesis 的測試語音保留在本機，待確認輸出音訊的散布授權。[Microsoft 系統語音清單](https://support.microsoft.com/en-us/accessibility/windows/narrator/appendix-a-supported-languages-and-voices)

## 既有素材

| 專案內路徑 | 用途 | 作者或工具 | 來源 | 授權依據與狀態 |
| --- | --- | --- | --- | --- |
| `Assets/Art/Prototype/{PalletTug,LowBox,FloorSwitch,DropPlate}.png` | 單房搬運車、矮箱、開關及落板 | OpenAI ImageGen，經 Pillow 分割、裁切及縮放 | 2026-12-01 依統一粗線條卡通風格重製的敵人與教學物件圖表 | 專案內原型試用。依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Prototype/{Floor,Wall,Shelf,Danger,Aim,Worker,Trap,Exit}.png` | 遊戲用格子、標記及暫用角色 | Project Dandelion，Unity Editor 產生 | Unity `6000.3.27f2` 內產生的簡單圖形 | 專案原型素材，無外部輸入。 |
| `Assets/Audio/Prototype/*.wav` | 腳步、攻擊、預警、突進、撞箱、開關、落板、陷阱、受擊、拾取及撤離 | Project Dandelion，Python 離線合成 | 正弦波、頻率掃描及固定種子雜訊，22,050 Hz、16-bit、單聲道 | 專案原型素材，無外部採樣。 |
| `Assets/Art/Expedition/{FourLeggedChicken,FreightRobot}.png` | 正式出勤的敵人圖像 | OpenAI ImageGen，經 Pillow 分割及縮放 | 2026-12-01 依統一粗線條卡通風格重製的敵人與教學物件圖表 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/{LiveShawarma,GiantShawarma}.png` | 以整串沙威瑪肉柱為造型的正式出勤敵人圖像 | OpenAI ImageGen，經 Pillow 裁切及縮放 | 2026-12-01 依統一粗線條卡通風格重製的敵人與教學物件圖表。使用者附圖用於描述整串肉柱造型。2026-12-02 依使用者確認的造型，移除管子，將腿改為從肉塊左右側長出。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Items/*.png` | 裝備、一般道具、材料與研究試用品的圖示 | OpenAI ImageGen，經 Pillow 分割、裁切及縮放 | 2026-12-01 的 18 格物品圖表，以及參照原有藥瓶製作的真假回復藥水圖。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Fonts/NotoSansCJK/NotoSansTC-Regular.ttf` | 遊戲介面的英文與繁體中文字型 | Noto CJK 專案，使用 FontTools 4.69.1 建立靜態版本 | [Noto Sans TC TrueType，Sans2.004](https://github.com/notofonts/noto-cjk/blob/Sans2.004/Sans/Variable/TTF/Subset/NotoSansTC-VF.ttf)。將 `wght` 固定為 400，使用 TrueType 速度優先編碼，保留來源字型的字元覆蓋。 | SIL Open Font License 1.1。保留內嵌版權資訊，`Assets/StreamingAssets/ThirdPartyNotices/NotoSansCJK-LICENSE.txt` 隨建置提供授權。 |
| `Assets/Art/ExpeditionCharacters/*.png` | 五張 NPC 立繪和正式出勤清運員 Sprite | OpenAI ImageGen，經 Pillow 分割及縮放 | 2026-12-01 依統一粗線條卡通風格重製的六格人物圖，另移除背景。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/ExpeditionCharacters/SupplyShopkeeper.png` | 補給商店女店員「綾」的肖像 | OpenAI ImageGen 內建工具，透明 PNG 縮放至 512 px | 2026-12-02 以專案的保險櫃員和倉管員肖像為風格參考。粗描邊、青色工業制服、補給徽章及裝有藥水的托盤。 | 同上。 |
| `Assets/Art/Expedition/{Route,HeavyPressArea}.png` | 滑鼠路線及重型壓板作用範圍 | Project Dandelion | 專案原生幾何圖形。 | 專案介面素材，無外部輸入。 |
| `Assets/Art/ExpeditionCharacters/Depot*.png` | 據點六位 NPC 的現代動畫立繪 | OpenAI ImageGen，經分圖及縮放 | 2026-12-02 採用風格 3，使用使用者挑選的角色造型。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/SafeAreaGate.png`、`Assets/Art/Expedition/SafeAreaBoundary.png` | 舊版安全區盾牌門框和地面線 | OpenAI ImageGen、Project Dandelion | 2026-12-02 依迷宮原有風格產生開放式門框，地面線為原生幾何圖形。 | 生成門框依帳戶適用的 OpenAI 條款，地面線無外部輸入。 |
| `Assets/Art/ExpeditionCharacters/FieldAnimalHandler.png`、`FieldMaintenanceTechnician.png` | 活體暫存區與故障設備區的補給 NPC 立繪 | OpenAI ImageGen，經 Pillow 裁切選稿 | 2026-12-02 按據點立繪風格生成，維修技師使用修改動作後的版本。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/ExpeditionCharacters/FieldReceivingClerk.png`、`FieldNightInspector.png` | 收貨站撤離後的訪客立繪 | OpenAI ImageGen，經 Pillow 裁切選稿 | 2026-12-02 按據點立繪風格生成，巡檢員使用修改動作後的版本。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/ExpeditionCharacters/FieldResearcherPortrait.png` | 活體暫存研究員小祈的對話立繪 | OpenAI ImageGen | 2026-12-02 依使用者選定的圓框眼鏡、白大褂、雙手持試管與燒杯版本。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/SafeAreaFloor.png`、`SafeAreaShield.png` | 安全區地坪、外框與選用盾牌圖示 | Project Dandelion | 專案原生幾何圖形。 | 無外部輸入。 |
| `Assets/Art/Expedition/GroundLootBag.png` | 場上補給與戰利品袋 | OpenAI ImageGen，經 Pillow 裁切及縮放 | 2026-12-01 參考專案原有的道具袋和矮箱圖示，沿用粗描邊與兩階色塊陰影。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/District{LiveHolding,Equipment}.png` | 調度櫃台的活體暫存區與故障設備區預覽 | OpenAI ImageGen，經 Pillow 分割、裁切及縮放 | 2026-12-02 以專案的四腿雞、活體沙威瑪和搬運機器人作為風格與造型參考。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/{MaintenancePlaque,CargoPlaque,FreightElevator,EvacuationGate,HeavyPressLever,ExposedPress,SupplyKiosk,ResearchBench}.png` | 門牌、貨梯、撤離門、重型拉桿、機關、補給站與研究桌 | OpenAI ImageGen，經 Pillow 分割及縮放 | 2026-12-01 參考專案的青色開關及矮箱，使用同一套粗描邊、色盤和兩階陰影。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/District{ColdChain,AnomalyArchive}.png` | 調度櫃台的冷鏈退貨倉及異常退貨封存庫介紹圖 | Codex 內建 OpenAI ImageGen，經 generate2dmap 裁切及縮放 | 2026-12-04 參考既有調度櫃台的現代動畫插畫及兩區角色 Sprite，輸出與既有介紹圖相同的 1254 × 621 尺寸。 | 同上。 |
| `Assets/Art/Expedition/DispatchExpansion/` | 四區的地板、通道、擋牆及門檻，新增敵人及冰箱門大王的靜態招式圖，裝備、消耗品、素材與試用品圖示 | Codex 內建 OpenAI ImageGen，經 generate2dsprite、generate2dmap 與 Unity Editor 匯入 | 2026-12-04 依本專案的貨區、敵人和品項設計生成。冰箱門大王右側招式沿用左側圖的水平鏡像。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/DispatchExpansion/` 的物品與敵人 PNG | 38 件擴充物品、素材及試用品圖示，以及 9 種新增敵人的外觀與冰箱門大王的招式圖 | Codex 內建 OpenAI ImageGen，經 generate2dsprite 分格、縮放並保留透明背景 | 2026-12-04 以既有回復藥水、降迴避粉末、四腿雞和貨運機器人為參考，統一成粗描邊和兩階色塊的卡通畫法。兔子草採黃色帶表情造型，果凍封膜使用紅色拳擊手套，海豹改穿橘色救生衣，冰箱門大王採不透明焦糖布丁。地板是岩漿鞋套及回聲定位糖各有專用圖示。 | 同上。 |
| `Assets/Art/Expedition/SidePress.png` | 正式出勤雙側壓板的待機和合攏狀態 | Codex 內建 OpenAI ImageGen，經 Unity Sprite Editor 切片 | 2026-12-04 以 Milestone 19 概念圖為參考，生成透明背景、正俯視且座標對齊的兩格圖表。橘色夾板沿鋼軌移動，待機青燈，啟動黃燈。 | 同上。雙側壓板沿用 `Assets/Audio/Prototype/Plate.wav` 的離線合成音效。 |
| `Assets/Art/Expedition/SupplyVoucher.png` | 迷宮補給商店的計價圖示 | Codex 內建 OpenAI ImageGen | 2026-12-04 參考既有補給券匣露出的米色票券，生成透明背景、紅色虛線與深色外框的單張票券。 | 同上。 |
| `Assets/Art/Expedition/DispatchExpansion/*Terrain.png` 及對應 Tile 資產 | 四區的地板與磨損、通道各接法、與牆外緣對齊的牆片、雙柱門檻 | 既有四區美術，使用 Unity Editor 取樣與組合 | 2026-12-04 沿用各區的地板、牆壁及門檻圖。地板磨損變體沿用主地板的四邊像素。 | 沿用原四區來源的授權。 |
| `Assets/Art/Expedition/Milestone20/` 的 18 張狀態圖示與 `{RobotControlRelay,PalletDrivePin}.png` | 戰鬥狀態、暫時效果、裝備效果及兩項材料 | Codex 內建 OpenAI ImageGen，經 Pillow 分格、裁切及縮放 | 2026-12-04 依專案效果與材料名稱生成帶透明背景的圖表。每個效果和材料輸出成獨立 Sprite。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/Milestone20/*Ground.png`、`FloorDecals.png` 及對應 Tile 資產 | 四區大面積地坪、牆腳磨損及單向入口地面警示線 | Codex 內建 OpenAI ImageGen，經 Pillow 裁切、取樣及組合，再由 Unity Sprite Editor 切片 | 2026-12-04 生成四區的低對比地坪。四區使用同一套地面警示線，牆腳貼花取樣自地坪紋理。 | 同上。 |
| `Assets/Art/ExpeditionCharacters/{FieldColdChainShopkeeper,FieldAnomalyShopkeeper}.png` | 冷鏈補給員阿列娜與封存庫補給員艾妲的對話立繪 | Codex 內建 OpenAI ImageGen | 2026-12-04 以先前的角色立繪為風格參考重新構圖。阿列娜身穿白俄羅斯細節的冬季工作服，正面叉腰，身後有企鵝。艾妲側身取貨，兩組浮游機械手協助貼標籤及整理包裹。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/Zenn.png` | 澤恩黃銅幣 | Codex 內建 OpenAI ImageGen | 採用玩家確認的斜角黃銅幣，保留切角 Z 壓印與短刻痕，匯入為 256 × 256 UI 圖示。 | 依帳戶適用的 [OpenAI 服務條款](https://openai.com/policies/terms-of-use/) 或 [商務條款](https://openai.com/policies/business-terms/)。 |
| `Assets/Art/Expedition/ClosedGate.png` 與 `ClosedGate.asset` | 單向入口關閉時的紅色格柵 | 專案內製 | 128 × 128 透明底機械格柵，依入口朝向旋轉。關閉圖示和既有黃黑入口斜紋共用同一格，切換狀態時取代斜紋。 | 專案素材。 |
| `Assets/Art/Expedition/Collection Unknown.png` | 圖鑑未登錄品項與敵人的共用問號 | Project Dandelion | 96 × 96 透明底圓形標記，問號以 Windows Segoe UI 點陣繪製，PNG 不附字型檔。 | 專案內製標記，沿用作業系統字型的畫面輸出。 |
