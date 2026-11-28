# Project Dandelion 安全操作

使用 Python 3.12 以上、Git 2.36 以上與 PowerShell 7。Windows 使用 Git for Windows 提供的 shell。Git LFS 功能使用專案原有的 Git LFS。

## 執行檢查

從專案根目錄執行以下命令。

```powershell
pwsh -NoProfile -File Tools/Security/Check-Secrets.ps1 -Mode all
pwsh -NoProfile -File Tools/Security/Check-Secrets.ps1 -Mode staged
pwsh -NoProfile -File Tools/Security/Check-Secrets.ps1 -Mode message -MessageFile <message-file>
python -B Tools/Security/test_security.py
```

第三行的佔位符請換成實際待提交的訊息檔路徑。PowerShell 呼叫腳本會回傳程序退出碼。

| 模式 | 自動掃描範圍 |
| --- | --- |
| `all` | 工作目錄、完整索引、本機 refs 可達歷史與提交訊息、可取得的 LFS payload，以及限定的本機 Git 連線設定欄位 |
| `worktree` | 工作目錄與限定的本機 Git 連線設定欄位 |
| `history` | 本機 refs 可達的提交訊息、各樹內不同版本，以及可取得的 LFS payload |
| `staged` | 實際暫存變更的路徑與索引 blob，包括刪除的路徑 |
| `message` | 指定的提交訊息檔 |
| `push` | 由 Git hook 提供更新清單。掃描待推提交訊息、與遠端舊 OID 不同的檔案版本、期間新增後刪除的版本，以及可取得的 LFS payload |

更新現有 ref 時，推送檢查須能在本機驗證遠端舊提交。新 ref、淺層 clone、缺少基準及未涵蓋的非提交 ref 會阻擋。遠端 ref 刪除沒有待傳提交。掃描不抓取 Git 或 LFS 物件。

退出碼 `0` 與 `passed: true` 表示自動掃描通過。退出碼 `1` 表示有命中或阻擋缺口，`2` 表示掃描無法完成。缺失、大小或雜湊不符的 LFS 物件、超過 32 MiB 的檔案、無法讀取或無法處理的連結也會出現在缺口清單。Git 範圍仍檢查已追蹤的內容。工作目錄掃描略過 `.git`、`Library`、`Temp`、`obj`、`.vs` 目錄，其餘檔案按內容檢查，包含 Git 忽略的檔案。結果只適用於列出的本機範圍。

## 素材補審

文字按內容掃描，涵蓋 Shader Graph 等副檔名。二進位也會搜尋可讀字串，並列入 `manual_reviews`。在提交、推送或上傳前，依實際索引或待傳版本檢視圖片畫面、音訊／影片內容，或對照已審查的第三方素材來源與相同內容。LFS 素材使用經雜湊驗證的本機 payload。記錄安全路徑、內容 SHA-256、審查者或依據、方法、結果與限制。相同版本可沿用有證據的審查。

掃描器是離線啟發式工具，文字比對不涵蓋像素、音訊語意、壓縮中繼資料、全部編碼、加密內容或所有憑證與個資。待傳素材未補審、存在未解命中或必要檢查不完整時，停止對應操作。命中只記錄安全的位置、類型與數量。當日 `AUDIT-*.md` 留在本機。

## 啟用與復原

每次 clone 後先審查預設 hooks 目錄的現有檔案，再執行：

```powershell
pwsh -NoProfile -File Tools/Security/Enable-Hooks.ps1
git config --local --get core.hooksPath
```

`.githooks/` 存放可攜式入口，`Tools/Security/` 存放掃描器、共用 shell 腳本、啟用腳本、測試與文件。啟用腳本只設定專案本機的 `core.hooksPath`。在 Unix 也會設定 hook 的執行權限。自訂 hooksPath 或無法代理的預設 hooks 需先整合。既有預設 hooks 檔案保留原位。對應的專案 hooks 會傳遞原始參數與退出狀態，`pre-push` 先掃描，再把原始 stdin 重播給原本的 Git LFS hook。

要復原本次設定時，先確認 `core.hooksPath` 的本機值為 `.githooks`，再經明確授權執行 `git config --local --unset core.hooksPath`，讓 Git 回到原有預設 hooks。復原安全配置須另行確認，發現與尚未完成的檢查仍須處理。
