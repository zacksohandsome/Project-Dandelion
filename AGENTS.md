# Project Dandelion
撰寫、修改或審查專案程式碼時，先讀取 [程式碼規範](docs/coding-standards.md)。

管理 Unity 資產與授權、處理場景／Prefab／UI，或規劃測試與交付驗收時，先讀取 [專案製作規範](docs/project-standards.md)。

撰寫 Git commit 訊息時，遵守 [Git 提交規範](docs/git-commit-standards.md)。

首次接手此專案的 Git 工作、啟用 hooks、提交、推送或上傳前，先讀取 [安全操作文件](Tools/Security/README.md)。新 clone 依文件啟用本機 hooks，並保留既有 hooks。

- 提交前用 `Tools/Security/Check-Secrets.ps1` 檢查實際暫存變更、路徑與提交訊息。推送前依 Git 回報且可在本機驗證的遠端基準檢查所有待推提交及可取得的 LFS 內容。完整稽核仍檢查整個索引及本機可達歷史。
- 文字依內容掃描。二進位搜尋可讀字串，並核對待傳版本的素材補審證據。`passed: true` 僅代表自動掃描通過。
- 命中只回報安全的位置、類型及數量。有未解命中、掃描缺口或待傳素材補審未完成時，停止受影響的提交、推送或上傳。保留掃描規則、檢查範圍和 hooks。
