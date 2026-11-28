# Project Dandelion

## Git 與機敏資料檢查

- 首次接手 Git 工作、提交、推送或上傳前，讀取 [專案安全操作文件](Tools/Security/README.md)，依其介面執行 `Tools/Security/Check-Secrets.ps1`。新 clone 依文件啟用本機 hooks。
- 提交前檢查實際暫存 blob、路徑與訊息。推送前以 Git 回報且可在本機驗證的遠端舊 OID 為基準，檢查所有待推提交、途中刪除的版本及可用的本機 LFS payload。完整稽核涵蓋整個索引與本機可達歷史。
- 文字不分副檔名掃描。二進位搜尋可讀字串並補審素材，`passed: true` 僅表示自動檢查通過。命中只回報安全的位置、類型與數量。必要檢查失敗、未解命中、阻擋缺口或待傳素材補審未完成時停止相關提交、推送或上傳，保留現有 hooks 與掃描範圍。
