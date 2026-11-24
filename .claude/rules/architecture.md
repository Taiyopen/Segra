# Segra 架構

開始改程式前先對照這張圖，避免改錯層，或把 fork 功能當成上游。

Segra 是 OBS 遊戲錄影桌面 App：**C# Backend**（Photino + WebView2）內嵌 **React Frontend**。FE 經 `window.external.sendMessage` 送 `{ Method, Parameters }` JSON；BE 由 `MessageService.HandleMessage` 分派，再用 WebSocket 把狀態推回 FE。

**FE→BE 指令一律走 `sendMessageToBackend`。** WebSocket 44030 只負責 BE→FE 推送：入站只回 `ping`，其他訊息直接丟掉；而且只接受 localhost 來源（防外部網頁拿 token、送指令）。

## 本機 port

| Port | 用途 | 位置 |
|---|---|---|
| 44040（起，往上找空的） | 靜態檔 server，提供前端 | `Program.cs` |
| 2882 | Vite dev server（Debug 模式載這個） | `Frontend/vite.config.ts` |
| 44030 | WebSocket：BE→FE 狀態推送 | `MessageService.StartWebsocket` |
| 44031 | WebSocket：剪輯頁聲音從 Segra 播出 | `AudioStreamServer` |
| 2222 | HTTP：影片、縮圖、預覽、Discord 登入 callback | `Api/ContentServer.cs` |
| 5000 | 舊版前端相容：推 AppVersion 逼它重載後關閉 | `MessageService.StartLegacyPortFallback` |

本 repo 是 **fork**：upstream 錄影／剪輯／遊戲偵測之上，另有雙槽錄影、待剪輯、瀏覽影片、外部影片庫、獨立 PiP 監控窗、VRChat VVMW。現況與星等見 `SYNC.md`；`SYNC_v1.7.0.md` 只是 2026-08-06 那次合併紀錄。

## 資料流

```
遊戲偵測 GameDetectionService
  → OBSService（雙槽 RecordingSlots.Max=2）寫入影片資料夾
  → ContentService 掃描／metadata
  → ContentServer HTTP 提供影片
  → Frontend Pages + video.tsx 剪輯
  → ClipService / FFmpegService 輸出 Clips
```

內容資料夾（`Backend/Shared/FolderNames.cs` 為唯一來源）：`Full Sessions`、`Replay Buffers`、`Clips`、`Highlights`、`待剪輯`、`外部影片庫`。前兩者計入儲存上限。

## Backend（改行為先找這裡）

| 目錄 / 檔案 | 做什麼 |
|---|---|
| `Backend/App/Program.cs` | 進入點：Photino 主窗、靜態檔 server（port 44040）、單一實例、全螢幕 |
| `Backend/App/Program.MonitoringWindow.cs` | **fork**：PiP 監控窗（同一個 partial class；建立、定位、置頂、拖曳、記住位置） |
| `Backend/App/MessageService.cs` | FE→BE 全部 Method 的 switch；改 API 先改這裡 |
| `Backend/App/MigrationService.cs` | settings / 資料夾遷移 |
| `Backend/Recorder/OBSService.cs` | OBS 生命週期、停止錄影、replay buffer、雙槽（最大檔） |
| `Backend/Recorder/OBSService.StartRecording.cs` | 開始錄影（同一個 partial class）：`StartRecording` 依序呼叫 HDR、擷取來源、影像編碼器、音源、音軌、輸出、啟動各步驟 |
| `Backend/Recorder/OBSService.AlwaysOnBuffer.cs` | **fork**：常駐桌面重播緩衝（同一個 partial class）；沒有槽在錄時佔 slot 0，任何開錄前先停；PiP 開著才產生預覽 |
| `Backend/Recorder/AlwaysOnBufferPolicy.cs` | 常駐緩衝何時該跑、失敗要不要重試（純函式，有測試） |
| `Backend/Recorder/AudioTrackLayout.cs` | 多音軌遮罩與音軌名稱（純函式，有測試） |
| `Backend/Recorder/RecordingPreviewService.cs` | 錄影預覽 |
| `Backend/Recorder/RecoveryService.cs` | 當機未完成檔恢復 |
| `Backend/Media/ContentService.cs` | 掃描內容、待剪輯搬移、刪除 |
| `Backend/Media/ClipService.cs` | 剪輯輸出 |
| `Backend/Media/FFmpegService.cs` | ffmpeg 封裝 |
| `Backend/Media/CompressionService.cs` | 壓縮 |
| `Backend/Media/AiService.cs` / `HighlightService.cs` | AI / 遊戲高光 |
| `Backend/Media/UploadService.cs` / `ImportService.cs` | 上傳 Segra.tv、匯入 |
| `Backend/Games/GameDetectionService.cs` | 偵測進行中的遊戲 |
| `Backend/Games/GameSettingsService.cs` | 每款遊戲錄影覆寫（看 `Settings.Games`，不是舊 Whitelist） |
| `Backend/Games/GameIntegrationService.cs` | 掛載各遊戲 kill/death 整合 |
| `Backend/Games/<Game>/` | CS2、LoL、Dota2、PUBG 等 |
| `Backend/Games/VrChat/VrChatVvmwIntegration.cs` | **fork**：VVMW replay-tail clip |
| `Backend/Core/Models/Settings.cs` | 全部設定欄位 |
| `Backend/Core/SettingsService.cs` | 讀寫設定；`ApplySettingsPayload` 依 `JsonPropertyName` 自動套用 FE 送來的欄位，只有會擋更新或要觸發動作的欄位寫在 `CanApplySetting`／`OnSettingChanged` |
| `Backend/Core/Models/AppState.cs` | 執行期狀態（含雙槽 recording 陣列） |
| `Backend/Core/Models/RecordingSlots.cs` | **fork**：雙槽常數 |
| `Backend/Api/ContentServer.cs` | 本機 HTTP：影片、縮圖、waveform |
| `Backend/Services/BrowseService.cs` | **fork**：瀏覽任意資料夾影片（舊路徑，僅此檔） |
| `Backend/Auth/` | Discord / Segra.tv 登入 |
| `Backend/Platform/` | Windows / Linux 服務定位；Linux 僅部分合入。Linux TFM（`net10.0`）目前編不過，使用者說先不管 |
| `Backend/Windows/` | 音訊、顯示器、熱鍵、磁碟、Game Mode、HDR |
| `Backend/Shared/` | `FolderNames`、`PathUtils`、`IconUtils` |

`.merge-frontend/`、`.merge-tmp/` 是合併殘留，**不是**執行路徑。`.merge-frontend/` 已列入 `.gitignore`，但仍被 git 追蹤（要移除得 `git rm -r --cached`）。

## Frontend（`Frontend/src`）

| 目錄 / 檔案 | 做什麼 |
|---|---|
| `main.tsx` / `App.tsx` | 主 UI 進入點與頁面路由（selectedMenu） |
| `monitoring-main.tsx` / `MonitoringApp.tsx` | **fork**：PiP 監控窗獨立入口 |
| `menu.tsx` | 側欄 |
| `Pages/sessions.tsx` `clips.tsx` `replay-buffer.tsx` `highlights.tsx` | 各內容列表 |
| `Pages/pending-edit.tsx` | **fork**：待剪輯 |
| `Pages/browse-videos.tsx` | **fork**：瀏覽影片 |
| `Pages/video.tsx` | 剪輯時間軸（最大 FE 檔；待剪輯／playlist 也在這） |
| `Components/VideoTopInfoBar.tsx` | 剪輯頁標題列：返回、上下部、移動、重新命名、刪除、檔案資訊 |
| `Hooks/useSegmentUndo.ts` `useVideoZoomPan.ts` `useTimelineWaveform.ts` `useBookmarkFilter.ts` | 從 `video.tsx` 拆出的片段復原、影片放大平移、時間軸波形、書籤篩選 |
| `Utils/VideoEditorUtils.ts` / `BookmarkIcons.tsx` | 剪輯頁的純函式（時間換算、倍速、縮圖、波形網址）與書籤圖示 |
| `Pages/settings.tsx` | 設定頁，組 `Components/Settings/*` |
| `Components/ContentCard.tsx` / `ContentPage.tsx` | 內容卡片／列表頁殼 |
| `Components/RecordingCard.tsx` | **fork**：雙槽錄影卡 |
| `Components/MonitoringCompactShell.tsx` | PiP 監控 UI |
| `Context/*` | 一關注點一 Provider；`WebSocketContext` 收 BE 推送 |
| `Utils/MessageUtils.ts` | `sendMessageToBackend` |
| `Models/types.ts` | 與 BE 對齊的 TS 型別 |

## 改動時對應

- 新設定 → `Settings.cs` 加屬性（要有 `JsonPropertyName`）+ `types.ts` + UI。改了會觸發動作或需要擋下的，才在 `SettingsService.CanApplySetting`／`OnSettingChanged` 加 case。只有後端能寫的欄位加進 `BackendOwnedSettings`
- 錄影開始/停止/雙槽 → `OBSService` + `RecordingCard` + `AppState`
- 新 FE Method → `MessageUtils` 呼叫 + `MessageService` case + 必要時 Settings
- 新內容類型／資料夾名 → `FolderNames` + `ContentService` + FE pages
- 遊戲偵測／封鎖 → `GameSettingsService` / `Settings.Games`（不要寫舊 `Whitelist`/`Blacklist`）
- 剪輯時間軸 → `video.tsx`（加上上面拆出的 hooks）+ `ClipService`
- 監控窗 → `Program.MonitoringWindow.cs`（第二 Photino）+ `MonitoringApp.tsx`
