# Unity 2D 角色動畫方案

第一批角色動作用靜態 Sprite 搭配 Unity 關鍵影格即可試做。專案目前使用 Unity `6000.3.27f2`，`com.unity.2d.animation` `13.0.6` 已列在 manifest、鎖檔及本機套件快取。Unity 官方將這個套件版本列為 Unity 6.3 的發行版本。 [專案套件清單](../Packages/manifest.json) · [Unity 6.3 2D Animation](https://docs.unity.com/en-us/engine/6000.3/manual/packages-list/packages-all/pack-safe/com-unity-2d-animation)

## 第一批做法

1. 為玩家、搬運車與巨大沙威瑪各準備一張輪廓清楚的透明靜態圖。把 Sprite Renderer 放在角色 Prefab 的視覺子物件，並讓 Sprite 的基準點對準腳底或輪子接地處。Unity 的 Sprite Renderer 可設定顯示圖與色調，Animation 視窗也支援對子物件的可動畫屬性記錄關鍵影格。 [Sprite Renderer](https://docs.unity.com/en-us/engine/6000.3/manual/unity2d/sprite/sprite-renderer-reference) · [Animation 視窗](https://docs.unity.com/en-us/engine/6000.3/manual/animation-section/animation-mecanim/animation-clips/animation-editor-guide/animeditor-animating-agame-object)
2. 用位置、旋轉、縮放與色調做小幅度動作。搬運車先做蓄勢、逐格突進與撞停。玩家先做移動、攻擊與受傷。巨大沙威瑪先做蓄勢與收招。格子占位、傷害及回合事件由戰鬥系統決定，視覺子物件依已結算的事件播放。
3. 特定姿勢若用同一張圖仍難以辨識，再補少量替換圖。Unity 支援用多張獨立影像逐格播放。需要共用姿勢或替換部件時可評估現有套件的 Sprite Swap。需要彎曲肢體時可評估 Sprite Skin，但這需要建立骨架與權重。 [Unity 2D 動畫方式](https://docs.unity.com/en-us/engine/6000.3/manual/unity2d/2d-game-development/2d-game-creation-wokflow) · [Sprite Swap](https://docs.unity3d.com/Packages/com.unity.2d.animation@13.0/manual/SpriteSwapIntro.html) · [Sprite Skin](https://docs.unity3d.com/Packages/com.unity.2d.animation@13.0/manual/SpriteSkin.html)

靜態主圖可沿用現有 `generate2dsprite` 技能規劃與檢視。所選的 Unity 關鍵影格流程使用靜態圖，可沿用現有技能與套件。

## Unity 試玩驗收

- 先用單房搬運車驗證遊戲尺寸下能分清蓄勢、突進與撞停，且危險線仍清楚。
- 比對正常與快速演出，確認撞箱、開關、落板和傷害的順序一致。確認角色的視覺偏移與外觀尺寸不影響占格、命中格或存檔狀態。
- 本次確認的範圍為官方文件、專案鎖定版本與本機套件快取。實際觀感、時間長短及戰鬥整合待 Unity Play Mode 驗證。
