# Git 提交規範

## 必要格式

手寫的 commit 標題使用 `<type>: <摘要>`。前綴採小寫英文，冒號後加一個空格。

| 前綴 | 用途 |
| --- | --- |
| `feat:` | 新增功能 |
| `fix:` | 修正錯誤 |
| `refactor:` | 整理程式結構，維持既有行為 |
| `docs:` | 修改文件 |
| `test:` | 新增或調整測試 |
| `perf:` | 改善效能 |
| `build:` | 調整建置流程或相依套件 |
| `chore:` | 其他專案維護 |

```text
feat: Add a fullscreen toggle
fix: Restore saved volume on startup
docs: Add Git commit guidelines
```

## 撰寫建議

- 標題優先用英文，用一句話說明具體改動，讓人只看 Git 歷史也能理解。
- 一筆 commit 聚焦一個可獨立審查的目的。功能與其必要的測試、Prefab 和 Unity `.meta` 可以一起提交。無關的整理可分成另一筆。
- 標題足以交代時，一行即可。需要補充時，空一行再寫內文，語言以能清楚交代修改原因、重要取捨或相容性影響為準。

提交前依目標專案的安全規則，檢查實際暫存內容、檔案路徑與提交訊息，並使用該專案既有的掃描工具與 hooks。
