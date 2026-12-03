# Roguelike 與 Roguelite 類型研究

## 網路上的定義

### 傳統 Roguelike

2008 年國際 Roguelike 開發者會議提出的《柏林詮釋》用一組高、低權重特徵衡量遊戲與《Rogue》等經典作品的相似程度。原文指出，缺少部分特徵仍可能屬於這個類型，具備部分特徵也不足以單獨判定。 [《柏林詮釋》原文](https://roguebasin.com/index.php?title=Berlin_Interpretation)

- **高權重特徵**包括隨機環境、永久死亡、回合制、格子制、移動與戰鬥共用操作模式、能用不同方法解決同一問題、有限資源管理、以戰鬥為重心，以及每次重開都要重新探索與發現。格子制的原文描述更嚴格，將角色與怪物都視為單格占位。 [《柏林詮釋》高權重特徵](https://roguebasin.com/index.php?title=Berlin_Interpretation)
- **永久死亡**指死亡後從第一關開始新一局。《柏林詮釋》允許暫停存檔後續玩，其原文描述會在讀檔時刪除存檔。判斷時應區分「離開遊戲後接續同一局」和「死亡後回到先前的進度」。 [《柏林詮釋》永久死亡條目](https://roguebasin.com/index.php?title=Berlin_Interpretation)
- **低權重特徵**包括單一玩家角色、怪物與玩家遵守相近規則、戰術挑戰、ASCII 畫面、地城與數值顯示。 [《柏林詮釋》低權重特徵](https://roguebasin.com/index.php?title=Berlin_Interpretation)

### Roguelite 與廣義 Roguelike

Valve 在 2022 年的 Steam 活動指南指出，Roguelite 較彈性地採用《Rogue》的設計，常見做法包括死亡後保留點數、升級或物品。該文也指出，Roguelike 經常被用作更廣的統稱。Supergiant Games 以死亡、重開與隨機變化描述《Hades》的循環，並指出 Roguelite 一詞也可泛指借用傳統元素、採不同玩法形式的作品。依這兩個來源，跨局成長是常見特徵，分類也要看重開和隨機變化是否構成主要玩法。 [Steam 類型指南](https://steamcommunity.com/games/593110/announcements/detail/3175610095143798951) · [Supergiant Games 的《Hades》FAQ](https://www.supergiantgames.com/blog/hades-faq/)

兩家開發商的說法也反映用語重疊。《Rogue Legacy》的開發商自稱 Roguelite，舉出的設計包括程序生成的城堡、死亡後由後代上場，以及用金錢為後代改善莊園。《Hades》的開發商則自稱 Roguelike，並在 FAQ 說明它有即時動作和永久成長。 [Cellar Door Games 的《Rogue Legacy》官方資料](https://press.cellardoorgames.com/sheet.php?p=rogue_legacy) · [Supergiant Games 的《Hades》FAQ](https://www.supergiantgames.com/blog/hades-faq/)

## Project Dandelion 目前的玩法

正式出勤符合現代用法中的 **Roguelite**。採用廣義的 Roguelike 也說得通。依《柏林詮釋》，它與傳統 Roguelike 在探索與戰鬥上相近，主要差異是死亡只終結當趟出勤、跨局可累積實力，以及樓層的隨機變化幅度有限。對外可描述為「回合制撤離 Roguelite」。

| 檢查項目 | 正式出勤的實作 |
| --- | --- |
| 回合制、格子探索與多種解法 | 走位、等待、攻擊和布置陷阱沿用同一套回合規則。玩家可以直接交戰、推箱或利用陷阱與機關，也可繞行。部分大型敵人占多格，與《柏林詮釋》的單格描述有差異。 [回合結算](../Assets/Scripts/Expedition/ExpeditionTurns.cs#L193) · [機關規則](../Assets/Scripts/Expedition/ExpeditionTurns.Mechanisms.cs#L90) · [貨區配置](Levels-and-Rooms.md#v05-正式出勤) |
| 局間差異與探索 | 新出勤以當時的計時值作為種子，依貨區與樓層從兩套手工配置中選一套。通道與敵人起始位置會變，大型地標、必要出口與主要機關維持固定。未進入的房間有遮蔽。同一貨區兩層的樓層配置最多四種組合，其他隨機事件另計。 [出勤入口](../Assets/Scripts/Campaign/CampaignFlow.cs#L30) · [樓層選擇](../Assets/Scripts/Expedition/ExpeditionTurns.cs#L182) · [場景配置](../Assets/Scenes/ExpeditionTrial.unity#L96068) · [關卡與房間](Levels-and-Rooms.md#貨區重組與解鎖) |
| 死亡與續玩 | 生命歸零會結束當趟出勤並結算。一般未受保的攜入裝備及未受保護的戰利品會失去，保留格與受保裝備依規則返還。中途續玩接回同一趟尚未結算的出勤，死亡結算後會清除當趟存點。 [死亡判定](../Assets/Scripts/Expedition/ExpeditionTurns.cs#L259) · [存檔與結算](../Assets/Scripts/Campaign/CampaignDispatchSave.cs#L75) · [撤離與死亡結算](../Assets/Scripts/Campaign/CampaignRules.cs#L279) |
| 局外成長與撤離 | 成功撤離才能把一般戰利品入庫。死亡後仍保留所得經驗、據點倉庫與既有解鎖。玩家可用經驗提高攻擊或生命，用資源擴包、製作和升級裝備，再選擇已開放的貨區出勤。活體暫存可避開首領撤離。是否繼續搜刮或交戰，會影響這趟帶回的資源與承擔的損失。 [據點成長](../Assets/Scripts/Campaign/CampaignRules.cs#L176) · [死亡與撤離結算](../Assets/Scripts/Campaign/CampaignRules.cs#L279) · [關卡與房間](Levels-and-Rooms.md#樓層動線) |

2026-12-03 檢視正式出勤的場景配置、程式與既有驗收紀錄。類型判定聚焦據點出勤流程，入職測驗和單房原型屬於不同入口。本次採靜態核對，未另外啟動 Unity 重跑。 [v1.0 驗收](v1.0-Acceptance.md)
