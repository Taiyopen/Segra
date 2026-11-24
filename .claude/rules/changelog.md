# 當日 changelog

每次完成使用者要求的檔案修改後，立刻追加當日日誌。問答、只讀探索、沒寫檔的回合不記。

## 檔案

路徑：`changelogs/YYYY-MM-DD.md`，日期和時間用台灣時間（UTC+8）。

- 當日檔已存在：追加一筆，不要覆寫稍早的條目。可能有別的 session 剛寫進去，追加前先重讀檔尾。
- 當日檔不存在：新建，開頭一行 `# YYYY-MM-DD`。
- 不要為「寫 changelog」再開一筆；changelog 本身列在該筆的「檔案」裡就好。

## 格式

每筆一個 `##`，標題是 `HH:MM — 一句話摘要`（24 小時制），後面固定三段：

```markdown
## 14:02 — 封鎖遊戲改走 Settings.Games

### 總體
2～4 句：做了什麼、為什麼、使用者看得到的結果。不要貼 diff。

### 檔案
- `Frontend/src/Components/RecordingCard.tsx`：改送更新 Games 的 Method
- `Backend/App/MessageService.cs`：接新 Method，不再寫 Blacklist
- `changelogs/2026-11-24.md`：記錄這次改動

### 更動
- 封鎖後該遊戲不再被自動錄影
- 刻意沒改：舊 handler 先留著，下一輪再清
```

## 規則

- 每個新增、修改、刪除的檔都要列在「檔案」，含設定和規則檔。刪除寫「刪除：原因」。
- 「為什麼」寫動機（修 bug、接 API、補規則），不要寫「更新程式碼」。
- 同一回合的多個小改動合成一筆，不要每存一次檔就一筆。
- changelog 跟該回合最後一個 commit 一起提交，或單獨一個 `docs:` commit。

## 不要這樣

- 每天覆寫同一個檔，或把不同天寫進同一個檔
- 只寫「修改了後端」卻不列路徑
- 為格式化、讀檔、對話本身開一筆空日誌
