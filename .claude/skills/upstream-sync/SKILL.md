---
name: upstream-sync
description: 把上游 Segergren/Segra 的功能挑進這個 fork：對穩定 tag、一個功能一條 branch、保住 fork 功能、改完更新 SYNC.md。使用者說要對齊上游、看上游新版有什麼、合上游某個功能、或更新 SYNC.md 時使用。
---

# 對齊上游

本 fork 的歷史已經分岔（相對上游多幾百個 commit）。禁止 `merge upstream/main`，也不要 rebase 整條 fork。只挑功能移植。

現況目標、星等、已追上的項目、fork 獨立功能：都只看也只寫 `SYNC.md`。`SYNC_v1.7.0.md` 只是 2026-08-06 那次合併紀錄，不要當現況表。

## Tag 命名

- 上游 tag 會自動抓到 `upstream/` 底下（`remote.upstream.fetch` 有 `+refs/tags/*:refs/tags/upstream/*`、`tagOpt --no-tags`）。`git fetch upstream` 就好，不要加 `--tags`，否則會跟 fork 自己的 tag 撞名。
- 沒有前綴的 `v*`（例如 `v1.10.10`）是 fork 自己的 release，不是上游。

## 步驟

1. `git fetch upstream`。對穩定 tag（目前目標寫在 `SYNC.md` 開頭），不要追 `upstream/main`。使用者指定時才加看 beta。
2. 讀該 tag 的 GitHub Release 頁，不要只看 `git log`。寫入或更新 `SYNC.md` 時：
   - 每個功能列都要有 **Release** 欄：官方 bullet 的繁中，保留分類詞（Performance、Recording 等）。同一個 bullet 對一列；一列對多條就全寫。
   - 穩定 Release 沒寫到的才標 `Release 未列`，不要拿 commit 主旨冒充。不要把 Release 收成內部簡稱而把數字藏起來（例如只寫「記憶體」卻漏了 -24%／-28%／托盤）。
   - beta 項目用 beta Release 頁，並標（beta）。
   - 每個「未合」列也要填 **建議** 欄：要不要改、怎麼改（fork 對應檔與行號、能不能直接 pick、跟哪些列要一起做）。先對過 fork 現有程式再寫，不要只看上游 diff 下結論。
3. 從 `SYNC.md` 只挑 ★★★／★★ 而且狀態是「未合」的項目，先跟使用者確認這輪要做哪幾項。
4. 一個功能一條 branch（可以開 worktree）。能 cherry-pick 就 pick，衝突就改成照 fork 的檔案手移。改檔前照 `CLAUDE.md` 的「改檔前先確認」。
5. 合完跑 `.\build-local.ps1`（有可測邏輯再加 `dotnet test`），然後 smoke fork 功能：雙槽錄影、待剪輯、瀏覽影片、外部影片庫、PiP 監控窗、VRChat VVMW。
6. 立刻改 `SYNC.md`：該列改成「已追上」，並追加當日 changelog。

## 熱檔（預設手移，不要整檔吃上游）

`OBSService.cs`、`video.tsx`、`MessageService.cs`、`ContentService.cs`、`ContentCard.tsx`、`Program.cs`

fork 已把部分熱檔拆開。上游改到下列位置時，要到 fork 的新檔找對應的方法：

- 上游 `OBSService.cs` 的 `StartRecording` → `OBSService.StartRecording.cs`（拆成 `DecideHdrForGlobalCanvas`、`AddCaptureSources`、`ConfigureVideoEncoderSettings`、`AddAudioSources`、`CreateAudioEncoders`、`CreateOutputs`、`StartOutputs`）；多音軌遮罩／名稱在 `AudioTrackLayout.cs`
- 上游 `video.tsx`：`TopInfoBar` → `Components/VideoTopInfoBar.tsx`；片段 undo → `Hooks/useSegmentUndo.ts`；影片放大平移 → `Hooks/useVideoZoomPan.ts`；波形 → `Hooks/useTimelineWaveform.ts`；書籤篩選 → `Hooks/useBookmarkFilter.ts`；檔頭的輔助函式與常數 → `Utils/VideoEditorUtils.ts`、`Utils/BookmarkIcons.tsx`
- 上游 `Program.cs` 裡監控窗相關的方法 → `Program.MonitoringWindow.cs`（上游沒有 PiP 窗，通常只會碰到共用的 Win32 宣告與主窗邏輯，那些仍在 `Program.cs`）

## 預設跳過

- `OBSService` 改用 ObsKit built-ins（雙槽長在這份檔）
- 刪 Windows Game Mode 設定（fork 仍要用）
- Linux / Flatpak / Wayland（本 fork 以 Windows 為準）
- 純 chore、dependency bump（除非該功能需要）
