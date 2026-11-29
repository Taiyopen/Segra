# 上游與 Fork 功能追蹤

- **Fork HEAD 基準**：已合入 upstream `v1.7.0`（`d4f71ec`，2026-08-06）
- **現況目標**：穩定版 `upstream/v1.9.8`（`3f41627`，2026-11-07）。v1.9.0 穩定版已包含之前加看的 beta.1～beta.3
- **Tag 命名**：上游 tag 在本機一律抓成 `upstream/<tag>`（`remote.upstream.fetch` 加了 `+refs/tags/*:refs/tags/upstream/*`、`tagOpt --no-tags`）。沒有前綴的 `v1.9.x` 是 **fork 自己**的 release。本表寫的版本號（v1.7.1、v1.8.0…）都指上游
- **對齊方式**：挑功能移植，禁止整包 merge（見 `.claude/skills/upstream-sync/SKILL.md`）
- 2026-11-24 fetch：相對 `upstream/v1.9.8` 超前 844、落後 224 commit；`upstream/main` 停在 `v2.0.0-beta.13`（比 v1.9.8 多 70 commit，暫不追）。使用者電腦連不上 GitHub，這次在雲端抓上游

狀態：`已追上` / `未合` / `跳過` / `進行中`

星等（越多越建議合進來）：

| 星 | 意思 |
|---|---|
| ★★★ | 優先：使用者立刻有感，且多半可搬（或衝突可控） |
| ★★ | 值得要：實用，但要手移，或會碰到熱檔 |
| ★ | 低優先或預設跳過：跟 fork 核心纏太深、或本 fork 用不到 |

熱檔：`OBSService.cs`、`video.tsx`、`MessageService.cs`、`ContentService.cs`、`ContentCard.tsx`、`Program.cs`（fork 拆出去的部分對照見 `.claude/skills/upstream-sync/SKILL.md`）

**Release 欄**：對應 GitHub 穩定 Release 頁的描述（繁中，保留官方分類）。沒出現在穩定 Release 的寫 `Release 未列`，不要用 commit 主旨冒充。beta 段落用 beta Release 頁，並標（beta）。

**建議欄**：要不要改、怎麼改（對過 fork 現有程式後寫的）。「可直接 pick」＝fork 對應檔跟上游改之前一樣或只差幾行；「手移」＝要照 fork 結構重寫。

---

## Fork 獨立功能（不要當上游 diff 清掉）

這些是本 fork 有、上游沒有（或上游後來走向不同）的東西。對齊時必須保留。

| 功能 | 關鍵位置 | 備註 |
|---|---|---|
| 雙 slot 錄影 | `RecordingSlots`、`OBSService`、`AppState`、`RecordingCard` | 熱檔核心 |
| 待剪輯 | `FolderNames`（`待剪輯`）、`ContentService`、`pending-edit.tsx` | UI 在 ContentCard／ContentPage／video.tsx 有重複 |
| 瀏覽影片 | `BrowseService`、`browse-videos.tsx` | 仍放在 `Backend/Services/` |
| 外部影片庫 | `ContentType.External`、`FolderNames` | 不計入儲存上限 |
| 獨立 PiP 監控窗 | `Program.MonitoringWindow.cs`、`MonitoringApp.tsx` | 第二 Photino；上游已遷 PhotinoX，合時必須手移 |
| VRChat VVMW | `VrChatVvmwIntegration.cs` | replay-tail clip |
| 剪輯設定強化 | clip bitrate／rate control、clear segments、上傳後開瀏覽器、多音軌 | 與上游 clip 改進有重疊，合時要對過 |
| 監控／錄影 UX | 雙槽卡、preview meters、playlist | |

---

## 相依與前置（先看這段再挑）

幾組上游改動互相牽連，分開合會白做或做兩次：

| 組 | 內容 | 建議 |
|---|---|---|
| ObsKit.NET 升級 | 2026-11-25 已升到 `1.7.0`（`8a8ecfc`，`sync/v1.9.8-5-obs`），一次跳過上游中間的 1.5.7／1.6.0／1.6.1。對 fork 是純新增，只拿掉 fork 沒用到的 `MfAac` 音訊編碼器型別 | 顯卡重建（`d82d1fa`）現在可以做了（還要它的 `RecorderHealthService`）。2026-11-25 使用者要求直接併入 main，沒先 smoke 雙槽／PiP／VVMW；之後用到時有問題要回頭查這裡 |
| 「hook 失敗改 window capture」家族 | `d111c2a`（v1.8.0 ★★★）改掉遊戲音訊來源與語音靜音切換 | 做了它之後，`6773ffc`（語音 mute race）、`4277bf5`（遊戲音訊 setup race）就不用搬；beta 的「OBS Studio 讓出 hook」也要它才有意義 |
| OBS 內建包家族 | 上游已換到 **OBS 33.0.0**（`96766be`，模組改放 `core/<module>/`），`32.2.2-segra` 改名回 `32.2.2`；33.0.1 加了又拿掉（`e0851d7` `65866a3`）。依程式看，App 是照 `segra.tv/api/obs/versions` 的清單從上游 repo 下載 OBS 包（`OBSService.CheckIfExistsOrDownloadAsync`），**不讀 fork 的 `Obs/` 資料夾**，所以 zip 本身不用搬 | 2026-11-25 相容性改動都在 `sync/v1.9.8-5-obs`：`core/` 模組路徑（`8a8ecfc`）、新 NVENC id＋migration 0021（`a5ce4aa`）、FFmpeg 9 不認的 NVENC 剪輯 preset＋migration 0020（`e081ce9`）、QSV（`7644913`）。fork 的版本號是 1.10.x，比上游高，segra.tv 清單對它跟對上游 v1.9.8 一樣，所以新裝或換版時很可能直接拿到 OBS 33；2026-11-25 併入 main 後才載得到它的模組 |
| 前端舊設定蓋回後端 | fork `f4c7870` 起，前端送來的每個設定都會套用 | `lastWindowState` 要列為後端專屬（`e6bab8c`）、遊戲整合開關不要再送整份設定（v1.8.1 小修）。這兩個不先修，資料夾回退、編碼器回退這類「後端自己改設定」的功能都可能被前端舊值蓋回。**另外：** fork 的 `updateSettings`（`SettingsContext.tsx:70`～`:91`）每次都送**整份設定**，只要有一個視窗（例如 PiP 窗）手上的設定是舊的，改任何一項都可能把別的設定蓋回舊值。短期：PiP 上的操作一律走專用訊息，不用 `updateSettings`；長期：把 `updateSettings` 改成只送有變的欄位（可另開一項） |
| content id 專案 | `eeb6df1` `c15d3b0` | 上游之後很多媒體改動都建在它上面（例如 `260b538` 的自動高光）。fork 還用檔名，搬那些改動時要換回檔名寫法 |
| 熱鍵檔名對照 | 上游 `1137f29` 把 keybind 改名 hotkey（fork 未合）：上游 `HotkeyCaptureService.cs` = fork `KeybindCaptureService.cs`；上游 `HotkeysSection.tsx` = fork `KeybindingsSection.tsx` | 上游改到這兩個檔時，到 fork 的舊檔名找 |
| 介面中文化 | fork `cd35582` 起介面是繁中 | 上游新增的 UI 文字一律照 `.claude/rules/ui-language.md` 翻，不要照抄英文 |
| 「全部槽都停了」判斷 | 上游只有一條錄影管線，很多新功能用「`Recording == null`」判斷閒置 | fork 用 `OBSService.IsRecorderIdle`（`6a1f089`）：沒有任何槽在錄影、預錄、開錄或停錄，且常駐重播緩衝沒在跑。GPU 優先權還原、閒置 canvas、睡眠停錄、閒置自動更新都用同一個條件 |
| Embedded metadata | 上游 `06ec822` `b5383e3` 把遊戲、標題、書籤寫進影片檔本身，之後的修復（`53c1728`）、匯入都建在它上面 | fork 暫不做（會用 migration 改寫所有既有影片，待剪輯、外部庫要另外想）。搬那些修正時只抽需要的小函式（例如 `IsUnfinishedFragmented` 放進 `Mp4BoxReader`） |

---

## 已追上（合入 v1.7.0 那輪）

來源：`SYNC_v1.7.0.md`。星等是「當時值得合」的回顧，不是待辦。v1.7.1 起的項目以下方購物清單的 Release 欄為準。

| 功能 | 星 | 狀態 | 備註 |
|---|---|---|---|
| ObsKit.NET 1.5.4 | ★★★ | 已追上 | OBS 反斜線 path |
| Frontend port 8000→44040 | ★★★ | 已追上 | |
| Frontend URL version-stamp | ★★★ | 已追上 | |
| Discord 改預設瀏覽器登入 | ★★★ | 已追上 | |
| UI thread marshal（登入後置頂） | ★★★ | 已追上 | |
| OBS 32.2.0 bundle | ★★ | 已追上 | 上游已升到 32.2.2／32.2.2-segra，見下方未合 |
| 刪除前確認 | ★★★ | 已追上 | |
| 錄影磁碟空間顯示 | ★★★ | 已追上 | 上游後來改了 meter UI |
| Per-game recording overrides | ★★★ | 已追上 | `Settings.Games` |
| 關閉按鈕／啟動視窗模式 | ★★★ | 已追上 | |
| 停用 Windows Game Mode | ★★ | 已追上 | 上游 1.7.2 起刪除此設定；本 fork **保留** |
| 輸入降噪 RNNoise | ★★★ | 已追上 | |
| 服務路徑重整 | ★★ | 已追上 | Core／Games／Media／Recorder |
| Steam 庫／launcher→exe | ★★★ | 已追上 | |
| GTA／Rocket League 整合 | ★★★ | 已追上 | |
| Separate clips／clip export | ★★★ | 已追上 | |
| NotifyIcon／Migration／Diagnostics | ★★ | 已追上 | |
| Platform 抽象＋Linux／Flatpak | ★ | 已追上（部分） | 檔案在樹裡；Windows 為準，執行時未驗證 Linux |
| 右鍵選單＋篩選清空＋框選 | ★★★ | 已追上 | 2026-09-03；待剪輯選單保留 |
| 關閉自動錄影遊戲 | ★★★ | 已追上 | 2026-09-03；`autoRecordGames` |
| 播放路徑外／庫內檔 | ★★★ | 已追上 | 2026-09-03；Browse 授權仍在 |
| 停錄後場景和音訊來源沒釋放（`9cc4598`，v1.6.3） | ★★★ | 已追上 | 2026-11-29 補上：雙槽版 `DisposeSources` 原本沒有 `Remove()`，主畫布的場景和音訊來源越積越多，最後把一顆 CPU 吃滿 |

---

## 未合：v1.7.0 → v1.7.4

建議順序：先 ★★★，再 ★★；★ 預設不動。同一列的 commit 要當**一組**合，不要拆開。

### ★★★ 優先

| 功能 | 上游 | 狀態 | Release | 為什麼推薦 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 右鍵選單 | `0813546` `b17056f` `#194` | 已追上 | v1.7.1：**UI**：影片卡新增右鍵選單。 | 2026-09-03 手移；保留待剪輯／外部庫選項 | — | `ContentCard` |
| 篩選刪光後清空 | `a1e166a` `#198` | 已追上 | v1.7.1：**UI**：篩選某遊戲的最後一支影片刪掉後，遊戲篩選不再顯示空清單。 | 2026-09-03 手移 | — | `ContentPage` |
| 框選多個內容卡 | `623d43f` | 已追上 | v1.7.1：**UI**：影片庫可拖曳框選；並修 Ctrl+Click 無反應。 | 2026-09-03 手移；選取鍵仍用 fileName | — | `ContentPage`／`ContentCard` |
| 關閉自動錄影的遊戲 | `db66f94` | 已追上 | v1.7.3：**Settings**：偵測到遊戲時可關閉自動錄影（#219）。 | 2026-09-03 手移 | — | GameDetection UI |
| 播放錄影路徑外的檔 | `b1c22a9` | 已追上 | v1.7.1：**Playback**：可播放存放在「目前錄影資料夾」之外的錄影。 | 2026-09-03 手移；保留 BrowseService 授權 | — | `ContentServer` |
| 快取／錄影資料夾打不開則回退 | `370924a` `2e1f813` | 未合 | v1.7.3：**Startup**：設定的錄影或快取資料夾無法使用（例如磁碟未掛載）時，改回預設資料夾並通知，避免啟動失敗。 | 兩 commit 當一組 | **要，手移。** fork `Program.cs:334` 只有 `CreateDirectory`，外接碟沒插會直接啟動失敗；快取資料夾完全沒檢查。兩段照抄到那裡。先修「前端舊設定蓋回後端」（見相依），不然回退後的新路徑可能被前端舊值蓋回去 | `Program.cs` |
| Copy 壓縮到 Discord 上限 | `ba359a6` `496718e` | 未合 | v1.7.2：**Sharing**：Copy as 10/50/100/500 MB，先壓到選定大小再複製（#140）。v1.7.3：**Upload**：預設「copy as compressed」從 10 MB 改 20 MB，對齊 Discord 新上傳上限。 | 兩條 Release 當一組 | **要，但工作量偏大（實際像 ★★）。** 後端 `CopyCompressedToClipboard` 是新方法，可幾乎照抄進 fork `CompressionService`。前端 fork 有三個 Copy 按鈕（`video.tsx:2312`、`:2398`、`ContentCard.tsx:407`），上游只改 video.tsx，要決定卡片上的要不要一起有下拉。先合「壓縮保留所有音軌」；Discord 只播第一軌，要確認壓出來的第 1 軌是總混音。`496718e` 的 migration 編號別跟 fork 的撞 | `video.tsx`、Compression |
| Discord Canary／PTB | `08a3041` `ab39547` `#211` | 已追上 | v1.7.3：**Recording**：可偵測 Discord Canary、Discord PTB 為語音軟體。 | 2026-09-28 直接 cherry-pick（`a6491f0` `df1dc70`），無衝突 | — | `OBSService` |
| 記住視窗大小＋托盤重設 | `1ef10de` | 未合 | v1.7.2：**Window**：記住視窗大小與最大化，重開回復原狀（#182）。**Tray**：新增 Reset window size 恢復預設大小；Exit 改名 Quit，視窗已顯示時隱藏 Open。 | 跟現有 `LastWindowState` 同方向；與 `e6bab8c` 當一組 | **要，和 `e6bab8c` 一起手移。** fork 的 `WindowState` 只有 X／Y，要加寬、高、是否最大化；`Program.cs:831`／`:853` 的讀寫照上游擴充，不要碰 PiP 窗自己的位置記憶。托盤選單在 `WindowsPlatform.cs:35` 加「Reset window size」；Exit 改 Quit 可有可無 | `Program.cs` |
| 設定裡 Discord／docs 連結 | `d4d2db3` | 未合 | v1.7.2：**Settings**：新增 Discord 與文件連結。 | 純 UI、幾乎無衝突 | **可以不做（建議降 ★）。** 檔案跟上游一樣，可直接 pick，但連結指向上游 Discord 和文件，對 fork 使用者可能誤導；要做就改成 fork 的 GitHub | AdvancedSection |

### ★★ 值得手移

| 功能 | 上游 | 狀態 | Release | 為什麼 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 時間軸：區段縮放／playhead／無區段提示 | `beedd5c` `9173f6f` `bb80cd4` `28a2ba5` | 已追上 | v1.7.2：**Clip Editor**：拉區段時 playhead 不動、影片預覽被拉的那一端；拉區段時暫停播放、放開從正確位置續播；拉起點後 playhead 移到新起點。**Timeline**：最大縮放 500x→1000x；新區段最短 6 秒→1 秒；playhead 在區段邊緣時仍可拉；修 1px「移動」游標其實在縮放。**UI**：沒選區段就按 Add Segment 會閃黃。 | 2026-09-03 手移；保留待剪輯／playlist／多音軌 | — | `video.tsx` |
| 波形繪製 | `550783d` | 已追上 | v1.7.2：**Timeline**：改善音訊波形繪製。 | 2026-09-03 手移；duration 用 metadata，換片鍵用 filePath | — | `video.tsx` |
| 音訊 in／out 軌圖示 | `c49f592` `#206` | 未合 | v1.7.2：**Audio Tracks**：用麥克風／耳機圖示區分輸入與輸出軌。 | fork 已有多軌 | **可做，但不能照抄（建議降 ★）。** fork 的多軌是「每個裝置自己勾進哪幾軌」，一軌可能同時有麥克風和喇叭，上游的輸入／輸出二分法套不上。做法：在 `AudioTrackLayout` 加一個函式，依每軌收到的裝置判斷 input／output／mix，寫進 metadata `audioTrackTypes`；前端 `AudioTrackIcon.tsx` 照抄 | OBSService＋video.tsx |
| 剪輯／上傳背景封面 | `d36320c` | 未合 | v1.7.2：**UI**：剪輯與上傳卡片用原始錄影縮圖當背景封面。 | 上傳外觀 | **可做，不急（建議降 ★）。** 純 UI；`FileUtils` 新函式照抄，`ClippingCard`／`UploadCard` 手移。要確認待剪輯、外部庫影片拿得到縮圖 | video.tsx、Upload |
| 卡片虛擬化／placeholder | `b2f3e31` `2e4f084` | 未合 | v1.7.1：**Performance**：影片庫略過畫面外卡片的繪製以提升 FPS。 | 列表效能 | **要。** 只搬第二個 commit 的做法（IntersectionObserver 佔位）；第一個的 `content-visibility` 上游自己已經放棄。`ContentCard` 是熱檔，fork 卡片有待剪輯按鈕與框選，手移；`ContentPage` 只加 2 行 | `ContentCard` |
| 儲存空間 meter UI | `49a500f` | 未合 | v1.7.1：**Storage**：更新儲存用量 meter。 | 你們已有 GB 數字，這是 UI | **可做（建議降 ★）。** `StorageUsageMeter.tsx` 新檔照抄；fork 的 `StorageSettingsSection` 多了自己的欄位，要手接。跟 v1.8.1 的「資料夾輸入框」修正是同一檔，一起做 | StorageSettings |
| OBS 32.2.1→32.2.2（含 ffmpeg 9） | `c21af58` `b2ec7e1` `d82a694` `ae5ead8` | 跳過 | Release 未列（Windows bundle）。Linux 那條在 v1.7.5。v1.8.0 另有 `32.2.2-segra` 改版 zip。 | 最終只要 **32.2.2**，別逐版合 zip；合 OBS 時對 v1.8.0 那一列 | **要，但跳過這幾個 commit，直接用 v1.8.1 的 `OBS 32.2.2-segra.zip`**（見相依「OBS 內建包家族」）。要確認 fork 的 OBS 版本挑選（`SelectedOBSVersion`）認得 `-segra` 後綴。2026-11-25 跳過：App 從 segra.tv 清單下載 OBS，不用合 zip（見相依「OBS 內建包家族」）。 | bundle＋OBS 路徑 |
| 錄影前先 hook game capture | `39541b4` | 未合 | v1.7.1：**Recording**：改為錄影開始前先 hook game capture。 | 少黑屏；必須手移進雙槽 `StartRecording` | **要。** fork 的 ObsKit 1.5.4 已經有 `SetHookRate`，不用等升級。手移到 `OBSService.StartRecording.cs` 的 `AddCaptureSources` 之後；要用該槽自己的 `Pipeline(slot).GameCapture`，不要用全域。順便帶 beta `2aa9c75` 的小修：背景恢復 hook 速度時要確認還是同一個來源 | `OBSService` |
| 語音 mute race | `6773ffc` | 未合 | v1.7.4：**Voice Chat**：修 race，遊戲在錄影 setup 期間 hook 時語音軟體可能一直靜音。 | 穩定性；手移進雙槽 | **看 `d111c2a` 做不做。** 要做 window capture 那個大項 → 這列跳過（上游之後整個拿掉靜音切換）。短期不做 → 值得先搬，小改：`OBSService.cs:2022` 附近改成「建立時先靜音，再依目前是否已 hook 決定」 | `OBSService` |
| 高光自動建立／音訊重複 | `260b538` | 未合 | v1.7.4：**Highlights**：修錄影結束後高光沒自動建立。**Highlights**：修高光裡遊戲與語音音訊重複。 | 修高光 | **只要一半。**「沒自動建立」是上游改用 content id 之後才出的 bug，fork 還用檔名（`AiService.CreateHighlight(fileName)`），不需要。「音訊重複」要：`HighlightService` 加 `-map 0`（跟 `8165cf5` 一起做）；desktop 音源若遊戲已經 hook 就一開始靜音（fork 還有同樣的靜音切換） | HighlightService＋OBSService |
| Clip 硬解加速 | `d805c08` | 未合 | v1.7.2：**Clips**：剪輯改 GPU 解碼加速，不支援的硬體自動退回軟解。 | 大檔剪輯 | **可做，小心手移。** fork 的 `ClipService.cs` 已經跟上游差 400 多行（剪輯 bitrate／rate control），不能 pick。`FFmpegService` 新增的硬解偵測照抄，再到 fork 組剪輯 ffmpeg 參數的地方加 `-hwaccel`；「失敗自動退軟解」那段一定要帶 | ClipService／FFmpegService |
| 啟動變快／啟動體驗 | `0b07165` `4078e26` | 未合 | v1.7.3：**Performance**：改善啟動時間。 | Program 有 PiP 窗 | **要後端那半。** 沒設 proxy 時加 `--no-proxy-server`（省約 1 秒），`Program.cs:781` 和 `Program.MonitoringWindow.cs:17` 兩個視窗都要加。前端開場畫面（`index.html`／`main.tsx`）可選；PiP 窗也吃 `main.tsx`，要確認不影響 `MonitoringApp` | `Program.cs`、`main.tsx` |
| 壓縮改 metadata flag＋保留所有音軌 | `c695647` `c331c54` | 未合 | v1.7.1：**Compression**：拿掉檔名 `_compressed` 後綴，壓縮檔維持原名。**Compression**：修壓縮只留第一條音軌。 | 兩 commit 當一組 | **拆開看，保留音軌那半建議升 ★★★。** fork 壓縮（`CompressionService.cs:16`）沒有 `-map`，多音軌錄影壓完只剩第一軌。`c331c54` 跟 fork 只差約 20 行，照改。拿掉 `_compressed` 檔名要 migration 改舊檔，而且要把待剪輯、外部庫資料夾算進去 → ★，可晚點 | ContentService、CompressionService |
| 上傳 metadata 帶 exe 檔名 | `5f4966f` | 未合 | v1.7.3：**Upload**：上傳 metadata 帶上遊戲 exe 檔名。 | 小欄位 | **可做，不急（建議降 ★）。** 欄位小，但要改 OBSService 存 metadata 的呼叫（雙槽兩處），跟「Copy 壓縮」一起做比較順 | 多個 Media 檔 |
| content id 鍵 metadata／縮圖／波形＋FE 只傳 id | `eeb6df1` `c15d3b0` | 未合 | v1.7.1：**Performance**：前端到後端改傳 content id，請求少帶重複資料。 | 兩 commit 當一組、改很廣，**當專案**不要拆 | **暫緩（建議降 ★）。** 改動面最大，fork 的待剪輯、外部庫、瀏覽影片都用檔名或路徑當鍵，改成 id 要全部重想。等到要大量搬上游媒體功能時再做；做的話開獨立 branch，先寫 migration 測試 | MessageService、video.tsx、ContentCard、ContentService |

### ★ 低優先或跳過

| 功能 | 上游 | 狀態 | Release | 原因 | 建議（要不要改／怎麼改） |
|---|---|---|---|---|---|
| OBSService 改用 ObsKit built-ins | `c0476c4` | 跳過 | Release 未列 | 雙槽就長在 `OBSService`；再合等於重寫錄影 | 同意跳過 |
| 刪除 Windows Game Mode 設定 | `18e0938` | 跳過 | v1.7.1：**Settings**：移除 Windows Game Mode 設定。 | 本 fork 要留這個設定 | 同意跳過 |
| 只保留 beta、拿掉 RC 文案 | `f1d33f2` | 未合 | Release 未列 | 發版流程，與功能無關 | **建議改成跳過。** fork 自己的發版 workflow 自己決定版本規則，沒必要跟 |
| 依賴與雜項 cleanup | `0c8cb51` `2fbfae9` | 跳過 | Release 未列 | 不要為清理而合；容易誤傷 fork | 同意跳過 |

---

## 未合：v1.7.4 → v1.8.0

2026-09-20 fetch 後納入。含穩定 `v1.7.5` 與 `v1.8.0`。建議順序：先 ★★★，再 ★★；★ 預設不動。同一列的 commit 要當**一組**合，不要拆開。

### ★★★ 優先

| 功能 | 上游 | 狀態 | Release | 為什麼推薦 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 錄影卡切螢幕＋顯示器列舉 | `7b073dc` `9785b4e` | 已追上 | v1.7.5：**Recording**：錄影卡新增螢幕切換下拉，可改擷取顯示器。**Displays**：修顯示器名稱錯誤或重複，比較好挑對的螢幕。 | 2026-09-20 手移；雙槽／停止／PiP 保留；顯示擷取時切螢幕仍走全域 `selectedDisplay` | — | `RecordingCard`、`OBSService` |
| Discord 分享聽得到 App 音訊 | `0e53ec5` | 已追上 | v1.7.5：**Audio**：修在 Discord 分享 Segra 時沒聲音。 | 2026-09-20 手移；單軌走 video element、多軌走 useAudioTracks；PiP 未接 | — | `video.tsx`、`Program.cs` |
| 過期 FE 設定覆寫視窗位置 | `e6bab8c` | 未合 | v1.7.5：**Window State**：修過期的前端設定在啟動時覆寫已存的視窗大小與位置。 | 跟 `1ef10de`（記住視窗大小）當一組 | **要，而且 fork 比上游更需要。** fork 從 `f4c7870` 起會自動套用前端送來的每個設定，`lastWindowState` 不在 `SettingsService.cs:214` 的 `BackendOwnedSettings` 裡，前端舊值會蓋掉後端剛存的位置。最小改法：`BackendOwnedSettings` 加 `nameof(Settings.LastWindowState)`（一行），並在 `Segra.Tests/SettingsUpdateTests.cs` 補一個測試。防抖存檔那半跟 `1ef10de` 一起做 | `Program.cs`、SettingsService |
| Idle 記憶體 -24% | `797582e` | 已追上 | v1.8.0：**Performance**：閒置記憶體降低 24%。 | 2026-09-20 手移；波形仍先 ffmpeg mix 多軌再串流 PCM | — | `ContentService`、UploadService |
| 播放記憶體 -28% | `2d5fa6e` | 已追上 | v1.8.0：**Performance**：影片播放記憶體降低 28%。 | 2026-09-20 手移；保留 Discord native tap | — | `useAudioTracks.ts` |
| 縮到托盤降低記憶體 | `7dad99e` | 已追上 | v1.8.0：**Performance**：縮到托盤後降低記憶體用量。 | 2026-09-20 Photino.NET 近似：關主窗卸 WebView，先 detach PiP；不引入 PhotinoX | — | `Program.cs` |
| 錄影預覽 full-fps | `2ce536b`（預覽） | 未合 | v1.7.5：**Recording Preview**：改善錄影中的預覽幀率。 | 同 commit 的設定排版見下方 ★★ | **要。** 只拿 `RecordingPreviewService.cs` 那 10 行手移；fork 有雙槽 preview 和 PiP 預覽，兩個槽都要套 | RecordingPreviewService |
| 管理員遊戲熱鍵仍可用 | `56e947e` `970b3de` `18bd693` `66de0df` `456ee27` | 未合 | v1.8.0：**Hotkeys**：以系統管理員執行的遊戲裡熱鍵仍可用。 | 含 broker 關機／更新／deadlock | **要，但算專案。** 新的 `HotkeyBroker/` 專案、安裝要 UAC，發佈 workflow 和 `.signpath` 也要改（fork 自己發 Setup.exe，要把 broker 一起打包）。連同 v1.8.1 的 `HotkeyBrokerSetup` 修正、beta 的 keybind→hotkey 改名一起看。你常玩「以系統管理員執行」的遊戲才值得先做 | 新 `HotkeyBroker` 專案＋`Program.cs` |
| hook 失敗改 window capture | `d111c2a` | 未合 | v1.8.0：**Recording**：遊戲 hook 失敗時改用 window capture。**Audio**：遊戲音訊改從遊戲行程擷取，不再靠 hook。**Audio**：Discord／TeamSpeak 擷取改與錄影同時開始，不再等 hook。**Recording**：顯示擷取改跟隨遊戲所在螢幕，螢幕設定只影響手動錄影。**Settings**：重新命名音訊模式。**Settings**：移除顯示擷取方式選項。 | 一 commit 對多條 Release，不要拆 | **要，但這是整份清單最大的一塊，當專案做。** 全部要改寫進雙槽的 `SessionPipeline`（每槽一份 window capture、一份行程音訊），`AudioTrackLayout` 的遊戲音軌遮罩要重接。「螢幕設定只影響手動錄影」跟 fork 已合的錄影卡切螢幕行為要對過。做完它，`6773ffc`、`4277bf5` 標跳過；beta 的 OBS Studio 讓出 hook 也要它。建議先升 ObsKit、先做完 v1.8.1 的小修再開 | **熱檔** `OBSService`、`RecordingCard` |
| 顯示卡重設後重建 GPU | `d82d1fa` | 未合 | v1.8.0：**Stability**：顯示卡／驅動重設後，自動從遺失的 graphics device 恢復。 | | **可做（建議降 ★★）。** 需要 ObsKit 1.6.1 和新的 `RecorderHealthService`；`Program.cs` 的改動要避開 PiP 窗。好處是驅動重設後不必重開 Segra。跟 ObsKit 升級一起做 | `OBSService`、`Program.cs` |
| 遊戲重開 PID 立刻停錄 | `7f1c024` `d06b3b1` | 未合 | Release 未列（穩定 v1.8.0 頁沒寫；beta 有「錄影開始後幾秒就停」與「process watcher 被堵住」）。 | 重開遊戲不再秒停；watcher 不堵 | **要。** fork 用 `StopRecordingSlot(slot)`，要把「預期 PID 已經換了就不要停」的檢查放進每槽的停止路徑，開錄時用 PreRecording 修正過的 PID。`d06b3b1` 的 `WindowUtils` 改動可照抄 | `OBSService`、`GameDetectionService` |
| Rainbow Six 整合 | `492a24a` `1cdf993` `0b92915` `3470d2c` `aa981e6` `36f42ad` | 未合 | v1.8.0：**Game Integration**：新增 Rainbow Six Siege 遊戲整合。 | 後段改內建 parser、修書籤時間；穩定 Release 只寫到「有整合」 | **看你玩不玩 R6（不玩就降 ★）。** 大多是新檔，直接取 v1.8.0 的最終版複製；Settings、`GameIntegrationService`、前端整合開關各加幾行 | 新檔為主 |

### ★★ 值得手移

| 功能 | 上游 | 狀態 | Release | 為什麼 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| Photino.NET → PhotinoX | `ed614ac` `12d98ac` | 未合 | v1.7.5：**Window**：桌面視窗宿主從 Photino.NET 遷到 PhotinoX。**UI**：拿掉「Starting OBS」轉圈，OBS 載入時不再禁用錄影按鈕。 | 本 fork 有獨立 PiP 第二窗；spinner 在 `12d98ac` 的 `menu.tsx` | **暫緩（建議降 ★）。** PiP 第二窗、縮到托盤卸 WebView 都綁 Photino.NET，換掉要重測所有視窗行為，好處主要是之後好搬依賴 PhotinoX 的功能。拿掉轉圈那半（`menu.tsx`）可以單獨先做 | **熱檔** `Program.cs`；必須手移，不要整檔 |
| 設定 UI polish | `2ce536b`（設定） `ee8fc31` | 未合 | v1.7.5：**Settings**：整理設定 UI，並改善 video settings 版面。 | 預覽幀率那半已拆到 ★★★ | **可做（建議降 ★）。** 純前端，但 fork 設定頁加了很多自己的欄位。建議跟 beta 的「keybind 改名、說明文字」一次做完，不要改兩次 | Settings、VideoSettingsSection |
| 高光音軌名稱／進度 | `8165cf5` `883ab25` | 未合 | v1.7.5：**Highlights**：修高光在外部編輯器／播放器裡丟失獨立音軌與名稱。 | 進度列恢復那半 Release 未列 | **要。** fork 的 `HighlightService` 跟上游只差約 20 行，可以先試 cherry-pick；跟 `260b538` 的 `-map 0` 一起做 | HighlightService |
| 更新卡可關閉 | `d4fe43a` `57ba294` | 未合 | v1.7.5：**UI**：更新卡可關閉。 | | **要，可直接 pick。** fork 這兩個檔跟上游改之前一模一樣 | UpdateCard |
| 閒置自動安裝更新 | `6c966b6` | 已追上 | v1.8.0：**Updates**：下載完的更新在閒置時自動靜默安裝；預設開啟，進階設定可關。 | | **可做。** fork 自己發 release（`Taiyopen/Segra`），對你的使用者有用。「閒置」判斷要加上 fork 狀態：任一槽在錄、VVMW 正在剪、PiP 開著都不算閒置。2026-11-25 已追上（`6a1f089`，連同 v1.9.8 的 `6fbc146`，拿掉開關）：閒置＝`IsRecorderIdle`、主窗與 PiP 窗都關著、沒有剪輯／高光／上傳／匯入／壓縮／修復／migration、VVMW 沒在等檔。常駐重播緩衝開著時仍要按手動安裝。 | `Program.cs`、UpdateService |
| 拿掉 6 軌上限（改版 OBS zip） | `3e48919` `0c95ab6` | 未合 | v1.8.0：**Audio Tracks**：拿掉六軌音訊上限。 | 改 `32.2.2-segra` bundle；fork 已有多軌 | **6 軌夠用就跳過。** 要做：換 OBS 包（見相依），`AudioTrackLayout.MaxTracks = 6` 和遮罩 `0x3F` 寫死，要改成讀 `ObsAudioTrackLimit.Value`（新檔照抄），前端軌道勾選 UI 也寫死 6 | `OBSService`；與 OBS 32.2.2 列對過 |
| CS2／Dota 開錄不補舊擊殺書籤 | `dabccc8` | 未合 | v1.8.0：**Counter-Strike 2 & Dota 2**：修錄影開始前就已發生的擊殺／死亡仍被打成書籤。 | | **要，可試 cherry-pick。** fork 兩個檔只差 15 行 | 遊戲整合 |
| 熱鍵可帶額外修飾鍵 | `5f0e897` `8462d3f` | 未合 | v1.8.0：**Hotkeys**：綁定組合之外多按其他鍵仍會觸發。 | | **不用搬程式。** 上游先加 `ObsStrictModifiers.cs` 又刪掉，實際效果做進了改版的 `OBS 32.2.2-segra` 包，換 OBS 包就有 → 併入「OBS 內建包家族」 | `OBSService` |
| 視窗關閉時 FE send 卡住 | `59c0a7d` | 未合 | Release 未列 | 關主窗後訊息不再 stall | **大多不需要（建議降 ★）。** fork 的 `SendFrontendMessage`（`MessageService.cs:817`）沒連線就略過，不會卡住。上游另外做了「視窗關著時跳的提示先排隊、開窗再顯示」，fork 目前這些提示會直接丟掉；想要再做 | `MessageService` |
| 遊戲音訊 setup race | `4277bf5` | 未合 | v1.7.4：**Recording**：遊戲在音訊 setup 完成前就 hook 時，桌面音不再漏進 full mix。（v1.8.0 後續修） | 與 ★★★ window capture／音訊改行程擷取對過 | **看 `d111c2a` 做不做**（同 `6773ffc`）。不做的話這是一行修正，可以先搬 | `OBSService` |

### ★ 低優先或跳過

| 功能 | 上游 | 狀態 | Release | 原因 | 建議（要不要改／怎麼改） |
|---|---|---|---|---|---|
| Wayland 無 X 時 recorder init | `2cf4d04` | 跳過 | v1.7.5：**Linux**：Wayland 且無 X 顯示時（例如 KDE／GNOME 的 Flatpak）recorder 初始化失敗。 | Linux | 同意跳過（但它順便把 ObsKit 升到 1.5.7，見相依） |
| Linux OBS 32.2.2 | `4b97458` | 跳過 | v1.7.5：**Linux**：bundled OBS runtime 更新到 32.2.2。 | Linux | 同意跳過 |
| OBS log 整理 | `afa8c3a` | 跳過 | v1.8.0：**Diagnostics**：整理 OBS log 等級，隱藏吵雜的內部警告。 | chore；容易跟雙槽 log 纏在一起 | 同意跳過 |

---

## 未合：v1.8.0 → v1.8.1

2026-09-27 fetch 後納入。穩定 `v1.8.1`。

| 功能 | 上游 | 星 | 狀態 | Release | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 編碼器消失時自動換一個 | `0dce1c4` `3436526`＋`3dd1b85` 的 PresetsService 段 | ★★★ | 進行中 | v1.8.1：**Recording**：已存的編碼器不存在時（例如換了顯卡）不再錄不起來，改用可用的編碼器並跳提示。 | **要，手移。** fork `OBSService.cs:2926` 只在設定是空的時候選預設值，換顯卡後會錄不起來。改成「是空的，或不在 `AppState.Instance.Codecs` 裡」都重選，然後跳提示、存檔、`SendSettingsToFrontend`。fork 的 `SettingsService` 寫法不同，要在 `CanApplySetting` 的 `case nameof(Settings.Codec)` 加「不在清單就拒絕」，並確認被拒後前端下拉會跳回原值。`PresetsService.cs:110` 換編碼器時要一起重選 codec。2026-11-25 大半已做（`a5ce4aa`）：編碼器清單載好、migration 跑完後，存的編碼器不在 `AppState.Instance.Codecs` 就改用預設並存檔、送前端；真的換了編碼器才跳提示（只是 NVENC 改 id 不跳）。還沒做：`CanApplySetting` 拒絕不在清單的 codec、`PresetsService` 換編碼器時一起重選。 | `OBSService`、SettingsService、PresetsService |
| 縮圖不再全黑 | `c60d472` | ★★★ | 已追上 | v1.8.1：**Thumbnails**：遊戲切到背景時縮圖不再全黑；第一張是黑的就改挑別的時間點。 | **要，可直接 pick。** fork 的 `CreateThumbnailFile` 跟上游改之前一樣，`RunAndCaptureOutput` 也在，不是熱檔。瀏覽影片、外部庫一起受惠。2026-11-25 已追上（`9baf2ca`，跟 v1.9.x 的縮圖修正一起）。 | FFmpegService |
| 安裝時一併裝 VC++ runtime | `05ece84` | ★★★ | 已追上 | v1.8.1：**Installer**：安裝時一併安裝 Visual C++ runtime，修正全新 Windows 上錄影元件默默載入失敗。 | **要，可直接 pick。** fork 自己用 CI 發 `Segra-win-Setup.exe`，這條直接影響新裝的使用者；只改兩個 workflow 的 `--framework webview2` → `webview2,vcredist143-x64`。2026-09-27 已追上：cherry-pick 並同步改 `pack-local.md`（fork 實際用本機打包） | `.github/workflows` |
| OBS 包升到 FFmpeg 9.0.2 | `9597aff` | ★★ | 跳過 | v1.8.1：**OBS**：OBS 32.2.2 build 更新到 FFmpeg 9.0.2，修 #214（剪輯建立問題）。 | **要，但不單獨合。** 併入「OBS 內建包家族」，直接用這一版的 `OBS 32.2.2-segra.zip`。2026-11-25 跳過：zip 不用合（見相依「OBS 內建包家族」）；FFmpeg 9 的剪輯相容性在 `e081ce9`。 | bundle |
| 各處小 bug 修正 | `3dd1b85` `1679d3d` | ★★★ | 未合 | v1.8.1：**Stability**：修正設定、上傳、影片播放器、遊戲偵測裡幾個少見情況的 bug。 | **不要整包 pick。** Release 頁只寫一條，但裡面有二十幾個小修正，兩個 commit 都碰熱檔（`MessageService`、`video.tsx`），fork 的設定頁也拆成不同檔。拆項見下表 | 見下表 |

### 「Stability」拆項

| 小項 | 星 | 建議（要不要改／怎麼改） |
|---|---|---|
| 儲存設定的資料夾輸入框改成離開欄位才送出 | ★★★ | **要。** fork `StorageSettingsSection.tsx:187`／`:212` 每打一個字就送一次 `ContentFolder`，每次都跑搬資料夾檢查（`StorageWarningService`）。照上游改成先存本地、離開欄位或按 Enter 才送（2026-11-25：上游之後的 `6a5093a` 手打路徑驗證與快取搬移已做，`047e515`；離開欄位才送出還沒做） |
| 遊戲整合開關改用 `updateSettings` | ★★★ | **要。** fork `GameIntegrationsSection.tsx:186` 還把整份舊設定送出去；`f4c7870` 之後後端會照單全收，等於把其他設定蓋回舊值 |
| 高光優先用 `content.FilePath` 找原始檔 | ★★★ | **要，對 fork 更重要。** 待剪輯、外部庫的檔不在「內容資料夾／類型／遊戲」底下，`HighlightService.cs:63` 會找不到來源。順便看 `ClipService.cs:113`／`:931` 有沒有同樣問題 |
| 本機檔案伺服器只對本機網頁開放讀取（CORS），且只收完整路徑 | ★★★ | **要（安全性）。** WebSocket 那邊 fork 已做。`ContentServer.cs` 還有 4 處 `Access-Control-Allow-Origin: *`（上游只有 2 處），全換掉，沿用 fork 現有的 `MessageService.IsLocalOrigin`，不要再寫一份。`ValidateUserPath` 加「必須完整路徑」前，先確認瀏覽影片、外部庫送的都是完整路徑 |
| 設定檔先寫暫存再改名、加鎖；讀檔容許註解與尾逗號 | ★★★ | **要，照抄。** `SettingsService.cs:44`／`:76`。雙槽時寫設定更頻繁，寫到一半斷電整份設定就壞（2026-11-25 已做，`8e3d8f4`：連同上游之後的 `c6286f2` 壞檔備份還原、`cc20a3f` 沒變就不寫） |
| 偵測音訊裝置／螢幕的計時器加 try/catch | ★★★ | **要，照抄。** `AppState.cs:554`／`:565`；計時器裡的錯誤沒人接，會讓整個程式閃退 |
| 複製到剪貼簿的執行緒加 try/catch | ★★ | **要，照抄。** `WindowsPlatform.cs:165`，理由同上 |
| 上傳不再 10 分鐘逾時 | ★★ | **要，一行。** `UploadService.cs:19`；大檔傳超過 10 分鐘會被中斷 |
| 算資料夾大小時跳過沒權限的子資料夾 | ★★ | **要。** `StorageService.cs:267`（同檔 `:226` 一起）；碰到沒權限的資料夾會整個出錯 |
| 遊戲記錄檔讀到半行時等讀完整才處理 | ★★ | **要，照抄。** Minecraft、Rust、Dragonwilds 用這個。VRChat VVMW 讀記錄檔是自己寫的（`VrChatVvmwIntegration.cs:204`），可能有同樣問題，另外處理（2026-11-25 已做，`61df9ab`，`sync/v1.9.8-6-hdr`：LogTail 只處理到最後一個換行；VVMW 那份還沒看） |
| 數字輸入加上下限（新增 `NumberUtils.clampInt`） | ★★ | **要，手移。** fork 拆成 `CaptureModeSection`、`ClipSettingsSection`（含 fork 自己的 `:397`）、`VideoSettingsSection`、`GameDetectionSection`、`StorageSettingsSection`，逐一換 |
| 容量警告視窗被關掉時也回覆後端（`ModalContext` 加 `onDismiss`） | ★★ | **要。** 現在按 Esc 關掉，後端會一直等回應 |
| video.tsx：方向鍵音量讀 state；目前區段只找同一支影片；新區段沿用同影片上一段的靜音軌 | ★★ | **要，手移（熱檔）。** fork 有播放清單與多檔區段，比上游更容易碰到。`skipTime` 更新時間那條 fork 已自己修（`video.tsx:1005`），不用動 |
| 登入 token 更新遇伺服器錯誤時重試、不登出（`useAuth`、`api.ts`） | ★★ | **要。** 上游伺服器掛掉時不會把你登出 |
| 一行小修：換篩選清選取、沒登入不能按上傳、壓縮進度舊計時器、復原視窗、錄影卡封面、選 exe 取消時回覆前端 | ★ | **順手做。** 錄影卡那條要確認雙槽兩張卡都改到 |
| 預設換編碼器時同步換 codec（PresetsService） | — | 併入上面「編碼器消失時自動換一個」 |
| WebSocket 只收本機來源 | — | **fork 已有**（`MessageService.cs:655`、`AudioStreamServer.cs:49`） |
| War Thunder 一直重試找暱稱 | ★ | 可合，照抄 |
| HotkeyBroker 安裝改到背景執行 | — | 等「管理員遊戲熱鍵」那列一起帶；fork 目前沒有 HotkeyBroker |
| Steam/Proton 安裝路徑、Linux 磁碟根目錄 | — | 跳過（Linux） |

---

## 未合：v1.9.0-beta（已併入穩定 v1.9.0）

2026-09-27 納入。**beta，上游之後可能還會改**；Release 欄用 beta Release 頁。

| 功能 | 上游 | 星 | 狀態 | Release | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 常駐回放暫存 | `2aa9c75` | ★★★ | 已追上 | v1.9.0-beta.1（beta）：**Replay Buffer**：新增可選的常駐回放暫存，沒有遊戲或手動錄影時持續錄顯示器。 | **值得，但要為雙槽重新設計。** 上游只有一條錄影管線：開錄前先停常駐暫存、錄完再開回來，設定一改就重啟。fork 建議：沿用「有錄影就停」，但條件改成「任一槽在錄」；常駐暫存固定用 slot 0，存檔熱鍵在沒有槽錄影時存它（`SaveReplayBuffer(slot)` 要認得）；呼叫點（設定存檔、螢幕變化、停錄後）照上游 `SyncAlwaysOnBuffer`。要確認：跟 VVMW 的 replay-tail 會不會搶同一個 buffer。已決定：不顯示錄影卡；PiP 手動開時顯示「桌面重播緩衝中」。它不走磁碟空間檢查（暫存在記憶體），這點照上游。**使用者指定要做，見下方實作計畫 B**。2026-09-27 已追上（`b3cd1c5`，fork v1.10.0）；上游的 OBS Studio 讓出 hook 沒做 | **熱檔** `OBSService`、SettingsService、`menu.tsx` |
| 錄影中可改設定、下次生效 | `d44f902` | ★★★ | 已追上 | v1.9.0-beta.1（beta）：**Settings**：錄影中不再鎖住錄影設定，改動從下一次錄影開始生效。 | **要，fork 比上游更需要**：雙槽常常有一槽在錄，設定幾乎一直鎖著。前端拿掉 `disabled={isRecording}`（CaptureMode／Video／GameIntegrations／AudioDevices），加 `PendingRecordingSettingsBanner`＋`usePendingRecordingSettings`（照抄）。後端每槽開錄時存 `StartSettings`；上游用全域 `_recordingAudioOutputMode`，fork 放進 `SessionPipeline`。要先確認 fork 錄影中改音訊裝置會不會即時動到正在錄的槽。**使用者指定要做，見下方實作計畫 A**。2026-09-27 已追上（`e8b5285`，fork v1.10.0）；快照多了 fork 自己的音軌與擷取方式欄位 | `OBSService`、`MessageService`、設定頁 |
| OBS Studio 直播／錄影時讓出遊戲 hook | `e6d1a32` `1f85493` `fc3f8a0` `72d89c0` | ★★ | 未合 | v1.9.0-beta.1（beta）：**Game Capture**：OBS Studio 在直播或錄影時略過 hook，兩邊不再衝突。**Recording**：修開錄時短暫顯示 window capture 而不是顯示器擷取。v1.9.0-beta.2（beta）：**Game Capture**：切回遊戲時也檢查 OBS Studio，遊戲中開始直播會把 hook 交給 OBS Studio。**Game Capture**：切回遊戲時若 Segra 沒 hook 就重試（OBS Studio 在直播或 hook 被別的程式佔住時除外）。**Game Capture**：修 hook 已被別的程式（例如 OBS Studio 預覽）佔住時 Segra 一直重試。v1.9.0：**Game Capture**：OBS Studio 直播或錄影時，Segra 把遊戲 hook 讓給它。**Recording**：修開錄時短暫顯示 window capture 而不是顯示器擷取。v1.9.8：**Game Capture**：修 Segra 已在擷取的遊戲，OBS Studio 抓不到。 | **你會同時開 OBS Studio 直播才有用。** 依賴 `d111c2a`（讓出 hook 後要靠 window capture 撐畫面），沒做那個就只剩顯示器擷取。`ObsStudioOutput.cs` 新檔可照抄；`OBSService` 部分手移進雙槽（每槽各自讓出／重試）。`fc3f8a0` 只在 `d111c2a` 之後有意義 | **熱檔** `OBSService`、`GameDetectionService` |
| 被刪掉的版本自動降回最新版 | `f9fa064` | ★★ | 未合 | v1.9.0-beta.1（beta）：**Updates**：使用者裝的版本被刪掉時，改回最新發佈的版本。v1.9.0：**Updates**：使用者裝的版本被刪掉時，改回最新發佈的版本。 | **要，小改。** fork 自己發 release，刪掉有問題的版本後，裝到壞版的人能自動回到最新版。`UpdateService.cs` 照抄（fork 行號不同，手移） | UpdateService |
| keybind 改名 hotkey＋設定說明 | `1137f29` | ★ | 未合 | v1.9.0-beta.1（beta）：**Settings**：Keybindings 改名為 Hotkeys，並讓幾個設定說明更清楚。 | **等 HotkeyBroker 或設定 UI polish 一起做。** 大量改名，碰到 fork 沒有的 HotkeyBroker；設定檔欄位名沒變，不用 migration | 設定頁、Settings |

### 實作計畫（使用者指定：A、B 兩項）

**順序：先 A 再 B。** A 比較小，而且 B 需要 A 先把「錄影中還在讀全域設定」的地方改掉（B 會在設定改變時自己重啟，設定一改就要生效）。開工前建議先做完 v1.8.1 小修裡的「計時器 try/catch」和「設定檔原子寫入」，因為 B 會從螢幕變化和設定存檔觸發。兩項各開一條 branch。

#### A. 錄影中可改設定、下次生效（`d44f902`）

1. **後端：開錄時把設定存進槽裡。** `SessionPipeline` 已經有 `EffectiveSettings`（`GameSettingsService.Resolve` 在開錄時算好的快照），畫質、編碼那些不用動。但 fork 有幾處在錄影中還會讀全域設定，要改成讀開錄時存的值：
   - `OBSService.cs:1728`、`:1731`（遊戲 hook 上時，決定靜不靜音 desktop 音源：`AudioOutputMode`、`EnableSeparateAudioTracks`）
   - `OBSService.cs:1793`（遊戲 unhook 時）
   - `OBSService.cs:2045`（錄影中才開的語音軟體，上游只修了這一處）
   做法：`SessionPipeline` 加 `AudioOutputMode`、`EnableSeparateAudioTracks` 兩個欄位，在 `OBSService.StartRecording.cs` 建管線時填入。
2. **存回放熱鍵改看該槽的模式。** `RecordingHotkeyActions.cs:41` 和 `KeybindCaptureService.cs:179` 用全域 `Settings.Instance.RecordingMode` 判斷能不能存。錄影中把模式改成 Session 後，正在跑的 buffer 就存不了了。改成讀 `Pipeline(slot).EffectiveSettings.RecordingMode`。
3. **把開錄時的設定交給前端比對。** `MessageService` 加 `GetRecordingStartSettings()`（照抄上游），欄位清單除了上游那些，還要加上 fork 自己的錄影設定：錄影音軌遮罩、音軌名稱、錄影音訊 bitrate（`f4c7870` 補上的那幾個）。每槽開錄時存進該槽 `Recording.StartSettings`。
4. **前端：**
   - 拿掉 `disabled={isRecording}`：`CaptureModeSection.tsx:148`／`:173`、`VideoSettingsSection.tsx`（`:142`～`:374` 共 9 處）、`GameIntegrationsSection.tsx:170`。
   - `usePendingRecordingSettings.ts` 照抄，但改成比對「所有進行中的槽」，任一槽的開錄設定和目前不同就算有待生效的變更。
   - `PendingRecordingSettingsBanner.tsx` 照抄，放進 `Pages/settings.tsx`。
5. **刻意保留的即時行為：** 錄影中改 `SelectedDisplay` 會立刻換螢幕擷取（`SettingsService.cs:350`），這是 fork 已合的「錄影卡切螢幕」要的行為，不要改成下次生效；提示條的比對清單也不要放它。
6. **驗證：**
   - 錄影中改解析度／位元率 → 目前這支不變、下一支套用、提示條出現；停錄後提示消失。
   - 錄影中把音訊模式改掉，再切出切回遊戲（觸發 hook／unhook）→ 正在錄的這支聲音不受影響。
   - 雙槽各用自己開錄時的設定。
   - 錄影中改成 Session 模式 → 正在跑的 buffer 還能存。
   - `Segra.Tests` 補 `GetRecordingStartSettings` 欄位清單的測試。

#### B. 常駐回放暫存（`2aa9c75`）

**設計（跟上游不同的地方）：**
- **固定用 slot 0。** 它不進 `AppState.Recordings`：沒有錄影卡、不算錄影。PiP 不會自己跳出來，但手動打開時會顯示常駐暫存（見步驟 9）。另外用 `AppState.AlwaysOnBufferActive` 通知前端。
- **有任何開錄就先停它。** 在 `OBSService.StartRecording`（`OBSService.StartRecording.cs:23`）選槽之前停掉常駐暫存。遊戲偵測用 `AppState.GetFreeSlot()` 選槽（`GameDetectionService.cs:405` 附近），常駐暫存不佔 AppState，所以遊戲會拿到 slot 0；停掉後管線空出來，就能正常開錄。停止時要拿 `_slotLifecycleLocks[0]`，不要只靠 `_stopRecordingSemaphore`。
- **所有槽都停了才重開。** 條件是「沒有任何槽在錄影或預錄」。在 `StopRecordingSlot` 結束後、開錄失敗後呼叫 `SyncAlwaysOnBuffer()`。

**步驟：**
1. **設定：** `Settings.AlwaysOnReplayBuffer`（預設關）。fork 的 `SettingsService` 會自動套用前端送來的欄位，不用像上游那樣手寫比對。`AppState.AlwaysOnBufferActive` 照抄。
2. **開啟方式：** `StartRecording` 加 `alwaysOn` 參數，用 `startManually: true, reservedSlot: 0` 走進來。常駐模式下：
   - 強制 Buffer 模式
   - 略過磁碟空間檢查（暫存在記憶體）
   - 不播開始音效；失敗不跳視窗
   - 不建 `Recording`
   - `AddMonitorCapture` 不跳「找不到螢幕」的視窗
3. **同步函式：** `SyncAlwaysOnBuffer()`、`StopAlwaysOnBufferCore()`、`DisposeAlwaysOnBuffer()`、`StopFailedAlwaysOnBuffer()` 照上游邏輯改寫成操作 `Pipeline(0)`。
   - 設定變了就重開：上游用設定組一把 key 來比對；fork 的 key 要另外加錄影音軌遮罩／名稱、錄影音訊 bitrate。
   - 呼叫點：`SettingsService.SaveSettings` 結尾、`AppState.UpdateDisplays` 偵測到變化時、OBS 初始化完成時、停錄後。
4. **失敗處理照上游：** 跑超過 5 分鐘才失敗（多半是顯卡重設這類暫時問題）→ 30 秒後重試一次。剛開就失敗 → 等設定改變或下一次錄影結束後再試。
5. **存檔：** `RecordingHotkeyActions.TrySaveReplayBuffer`、`KeybindCaptureService.cs:179`、`MessageService.cs:124` 在「沒有錄影、但常駐暫存在跑」時存 slot 0。`SaveReplayBuffer(slot)` 裡從 `AppState.GetRecording(slot)` 取遊戲名、音軌名的地方，改成常駐時讀常駐暫存自己的資訊；遊戲名照上游用 "Manual Recording"。
6. **VVMW：** `TrySaveReplayBufferTailAsClipAsync(slot)` 只看 `buffer.IsActive`，要加「常駐暫存不算」，不然 VRChat 被偵測前的那段可能誤剪到常駐的 buffer。
7. **關閉程式：** `Shutdown`／`TryStopRecording` 設 `_isExiting`，避免關閉途中又被 Sync 開回來；`Shutdown` 等 `_stopRecordingSemaphore` 最多 5 秒（照上游）。
8. **前端：**
   - `CaptureModeSection.tsx` 加開關（文案照上游）
   - `menu.tsx` 顯示「桌面重播緩衝中」小標
   - `AppStateContext`／`types.ts` 加 `alwaysOnBufferActive`、`alwaysOnReplayBuffer`
9. **PiP 介面（`MonitoringCompactShell.tsx`，使用者指定）：** 排版跟錄影時一樣，差別如下：
   - **出現方式：** 常駐暫存啟動時**不**自動開 PiP；使用者從主視窗或托盤手動打開時，才顯示常駐暫存的面板。遊戲開錄時照舊自動開 PiP（`OBSService.StartRecording.cs:186`），這時改成顯示錄影。
   - **標題列：** 顯示「桌面重播緩衝中」，跟錄影的紅點做出區別。
   - **畫面預覽：** 只有「常駐暫存在跑，而且 PiP 開著」時，才讓 `RecordingPreviewService` 產生 slot 0 的預覽圖；PiP 關掉就停，閒置時不會一直在背後壓 JPEG。接點：`Program.MonitoringWindow.cs` 的開窗、關窗，以及常駐暫存的啟動、停止。`useRecordingPreview` 要能在沒有 `Recording` 物件時也顯示預覽。
   - **音量表：** 目前是直接讀 Windows 裝置的音量（`/api/recording-audio-levels`，`ContentServer.cs:205`），跟 OBS 無關；前端在常駐時也去讀就好，後端不用改。
   - **存回放按鈕：** 沿用 `SaveReplayBufferFromUi`（`MessageService.cs:123`），要先做完步驟 5 才能用。
   - **開始錄影按鈕：** 常駐暫存不算錄影，照樣顯示「開始錄影」；按下去就停掉常駐暫存、改成手動錄影（slot 0）。
   - **暫停／恢復常駐的開關：** 新增後端訊息 `SetAlwaysOnReplayBuffer`（`{ enabled }`），後端改設定、存檔，再送設定給前端。**不要**走 `updateSettings`（原因見「相依與前置」的「前端舊設定蓋回後端」）。
10. **風險：** 一直開著會持續佔用 GPU 編碼器和記憶體（上限是 `ReplayBufferMaxSize`），筆電較耗電，所以預設關閉。上游還在 beta，合之前再對一次上游最新版。
11. **驗證：**
    - 打開開關 → 閒置時 menu 顯示「桌面重播緩衝中」；按存檔熱鍵得到一支影片。
    - 開啟常駐後 PiP 不會自己跳出來；手動打開 PiP，看得到「桌面重播緩衝中」、預覽、音量表、存回放按鈕；按存回放得到一支影片；關掉 PiP 後預覽停止（log 裡看得到）。
    - 從 PiP 暫停常駐 → 設定頁的開關跟著變；再恢復 → 常駐暫存回來。
    - 開遊戲 → 常駐暫存停止、遊戲在 slot 0 正常錄、PiP 切成錄影畫面；再開第二個遊戲進 slot 1。
    - 兩槽都停 → 常駐暫存自動回來，PiP（若開著）切回「桌面重播緩衝中」。
    - 改解析度或換螢幕 → 常駐暫存重開。
    - VRChat VVMW 剪輯正常；關閉程式不卡住。

---

## 未合：v1.9.0-beta.3 → v1.9.8

2026-11-24 fetch 後納入。含穩定 `v1.9.0`～`v1.9.8`。建議順序：先 ★★★，再 ★★；★ 預設不動。同一列的 commit 要當**一組**合，不要拆開。

2026-11-25：使用者要求「★★★、★★ 全做，加指定的幾項 ★」。標 `已追上` 的列都在疊在一起的分支上（`sync/v1.9.8-1-core` → `sync/v1.9.8-2-features` → `sync/v1.9.8-3-integrations` → `sync/v1.9.8-4-ui` → `sync/v1.9.8-5-obs` → `sync/v1.9.8-6-hdr`，依序以前一條為底）。2026-11-25 22:20 依使用者要求直接 fast-forward 併入 `main`：Windows 上 `build-local.ps1` 與 `dotnet test`（55 個）通過，但沒先實機 smoke。

### ★★★ 優先

| 功能 | 上游 | 狀態 | Release | 為什麼推薦 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 多音軌播放開頭沒聲音／seek 後爆音 | `fff2e60` | 已追上 | v1.9.1：**Audio Playback**：修多音軌播放時開頭幾秒沒聲音，並減少 seek 後的爆音。 | fork 的語音一直錄在分軌（`be71af5`），幾乎每支都是多音軌 | **要，可直接 pick。** `useAudioTracks.ts` 跟上游改之前只差 1 行（`:726` 預設靜音哪幾軌，是 fork `3720b80` 刻意改的），衝突時保留 fork 那行。`WindowsPlatform.cs` 只加 3 行 silence cushion。2026-11-25 已追上（`f2d2e05`）：保留 fork 預設靜音分軌那行。 | `useAudioTracks.ts` |
| 睡眠時停錄存檔；醒來不再 GPU 100% | `7a311ad` | 已追上 | v1.9.5：**Recording**：電腦睡眠時停止並存好錄影。**Replay Buffer**：修睡醒後 GPU 卡在 100%。 | fork 有常駐暫存和雙槽，睡眠中途的錄影現在沒人處理 | **要，手移。** `PowerModeMonitor.cs` 跟上游改之前一模一樣，整檔照抄。`OBSService` 的 `OnSystemSuspend`／`OnSystemResume`／`StopForSleepAsync` 改成逐槽：每槽 `ForceStop` 自己的 buffer／output，再 `StopRecordingSlot(slot)`；`StartRecording`（`OBSService.StartRecording.cs:25`）開頭加 `IsHeldForSleep` 檢查；`SyncAlwaysOnBuffer`（`OBSService.AlwaysOnBuffer.cs:40`）條件加 `!IsHeldForSleep`。2026-11-25 已追上（`0fa77be`）：每槽與常駐重播緩衝都強制停止並存檔，醒來一分鐘內不開錄。 | **熱檔** `OBSService` |
| 閒置 CPU：不再用 WMI 偵測行程 | `07c9a89` | 已追上 | v1.9.7：**Performance**：降低背景 CPU 用量。 | 一直開著的程式，閒置 CPU 每個使用者都有感 | **要，手移。** fork `GameDetectionService.cs:117` 還用 WMI `ManagementEventWatcher`（讓 WMI 服務每秒列舉所有行程）。照上游改成 `EnumProcesses` 每秒輪詢、比對 PID；fork `516505d` 剛改過 process check（反作弊 launcher、process check 不中斷），要保留。2026-11-25 已追上（`8b781d9`）：改用 `EnumProcesses` 輪詢；10 秒 process check 留著當保險。 | `GameDetectionService` |
| 閒置 GPU：沒錄影時 canvas 縮到 64×36、2 fps | `8617473` `88788fe` | 已追上 | v1.9.7：**Performance**：沒在錄影時降低 GPU 用量。**Recording**：修部分遊戲 Stretch 4:3 to 16:9 沒套用。 | 同上，閒置時 libobs 照樣用 1080p60 在算圖 | **要，手移（小心）。** fork `OBSService.cs:1327` 初始化還是 1920×1080@60。「回閒置 canvas」只能在「全部槽都停了」時做（見相依）；fork 有 slot 0 獨立 canvas（`82f068f`）、PiP 預覽、常駐暫存，三者都要測。4:3 重檢那半放進 `OBSService.StartRecording.cs` hook 之後，用該槽自己的 GameCapture。2026-11-25 已追上（`7d1477c`）：只在 `IsRecorderIdle` 時縮。4:3 重檢沒做：fork 還沒有錄影前先 hook（`39541b4`）。 | **熱檔** `OBSService` |
| GPU 重的遊戲錄影卡頓＋GPU Priority 選項 | `04c1a80` | 已追上 | v1.9.3：**Recording**：改善 GPU 重的遊戲裡的錄影幀率。**Settings**：自訂畫質預設新增 GPU Priority 選項。 | 錄影掉幀是最傷的問題 | **要，手移。** fork 完全沒有（`grep` 不到 `D3DKMT`／`multipass`）。GPU 排程優先權那段照抄；NVENC 關 `multipass`／`psycho_aq` 放進 fork 的 `ConfigureVideoEncoderSettings`；拉高的時機在 `OBSService.StartRecording.cs:264`（`SetProcessPriority(High)` 旁），還原要等「全部槽都停了」。設定 UI 文案翻中文。2026-11-25 已追上（`0adbee7`）：批次 5 的 `a5ce4aa` 再把 NVENC 關掉的項目換成新 encoder 的名稱（`adaptive_quantization`、`lookahead`）。 | `OBSService`、Settings、VideoSettingsSection |
| Windows 縮放超過 100% 時錄錯大小 | `4bd29f7` | 已追上 | v1.9.6：**Recording**：Windows 顯示縮放超過 100% 時降低 GPU 用量。 | 縮放 125%／150% 的筆電、2K 螢幕很常見 | **要，手移。** fork 兩處都還在：`Program.cs:141` 的 `SetProcessDPIAware()`、`WindowUtils.cs:572` 用 `GetDpiForWindow` 再乘一次縮放。刪掉這兩段（manifest 已是 PerMonitorV2）；`Program.TitleBar.cs` 的 `GetDpiForWindow` 是畫標題列用的，**不要動**。驗證：150% 縮放下錄視窗化遊戲，看錄影解析度。2026-11-25 已追上（`7092a70`）。 | `Program.cs`、WindowUtils |
| 遊戲帶主控台視窗時錄錯解析度 | `ed8a294` | 已追上 | v1.9.7：**Recording**：修有主控台視窗的遊戲錄影解析度錯誤。 | 9 行 | **要，照抄。** 加到 `WindowUtils.cs:383` `IsValidGameWindow`；fork 已有 `GetClassName` 宣告。2026-11-25 已追上（`1ea63ed`）。 | WindowUtils |
| 啟動時黑名單還沒載完就開錄 | `3ba4966` | 已追上 | v1.9.2：**Game Detection**：修 Segra 剛啟動、黑名單還沒載入前，有時會錄到被封鎖的 app。 | 小修 | **要，大多可直接 pick。** `GameUtils.cs` 跟上游一樣；`GameDetectionService.cs:46` 包 try/catch，並把 `ForegroundHook.Start()` 從 `OBSService.cs:1355` 移進來。2026-11-25 已追上（`fa1333c`）。 | `GameDetectionService`、`OBSService` |
| 顯示器錄影用了主螢幕解析度 | `64922fd` | 已追上 | Release 未列 | fork 的錄影卡可切螢幕，錄非主螢幕比上游常見 | **要，手移。** fork 兩個 `ResetVideoSettings` 呼叫（`OBSService.StartRecording.cs:191`、`:418`）都沒帶所選螢幕的大小。照上游加 `GetSelectedDisplaySize()`，只在手動／顯示擷取時傳；雙槽各用自己的螢幕。2026-11-25 已追上（`8dab672`）：slot 1 的獨立 canvas 一起修。 | `OBSService` |
| 遊戲改解析度後顯示擷取黑畫面 | `fdaefc8` | 已追上 | v1.9.1：**Recording**：修遊戲改了螢幕解析度或更新率後，顯示擷取錄成黑畫面。 | 5 行 | **要，照抄。** 加在 `OBSService.cs:1405` `ResetVideoSettings` 裡、`SetVideo` 之前；ObsKit 1.5.4 已有需要的 API。2026-11-25 已追上（`7d1477c`）：跟閒置 canvas 同一個 commit。 | `OBSService` |
| 分軌錄影剪出來 Full Mix 沒聲音 | `f948da8` | 已追上 | v1.9.5：**Clips**：修分軌錄影剪出來的影片沒聲音或太小聲。 | 「太小聲」fork 已修（`ClipService.cs:723` `normalize=0`） | **要「沒聲音」那半，手移。** `ClipService.cs:689` 前加「沒勾任何分軌、但 Full Mix 沒被靜音 → 用 `[0:a:0]` 套音量」；合成一軌的那個分支（`:811` 附近）沒勾任何分軌時，也照上游改成輸出 Full Mix 並套音量。2026-11-25 已追上（`af979e2`）。 | ClipService |
| 縮圖：短片沒縮圖、提高解析度、HDR 不泛白 | `948edc5`（FFmpeg 段） `11a5b22` `d796abf`（縮圖段） | 已追上 | v1.9.0：**Thumbnails**：修短於幾秒的剪輯沒有縮圖。v1.9.3：**Thumbnails**：修 HDR 錄影縮圖泛白。v1.9.7：**Library**：提高影片庫縮圖解析度與畫質。 | 跟 v1.8.1「縮圖不再全黑」（`c60d472`）同一個函式 | **要，一組做。** 先 pick `c60d472`，再拿 `948edc5` 的 FFmpegService 3 行、`11a5b22` 一行（`FFmpegService.cs:649` 預設 720／9 → 960／6）、`d796abf` 的 `BuildThumbnailVideoFilter`（`:492`）HDR 曲線。舊縮圖不會自己重產，要不要加「重產縮圖」另議。2026-11-25 已追上（`9baf2ca`）：含 v1.8.1 的 `c60d472`。舊縮圖不會自己重產。 | FFmpegService |

### ★★ 值得手移

| 功能 | 上游 | 狀態 | Release | 為什麼 | 建議（要不要改／怎麼改） | 碰撞 |
|---|---|---|---|---|---|---|
| 回放暫存加書籤 | `81599f8` | 已追上 | v1.9.4：**Replay Buffer**：回放暫存支援書籤。 | 存下來的回放看得到擊殺／死亡 | **要，手移。** 上游用 content id，fork 用檔名；在 `SaveReplayBuffer(slot)` 存完後，把該槽 `Recording` 的書籤平移進新檔。上游同時讓 Buffer 模式也啟動 `GameIntegrationService`，fork 要確認常駐暫存（沒有遊戲）不會啟動整合。2026-11-25 已追上（`6a1a5b4`）：用類型＋檔名對應；常駐的桌面重播緩衝仍不啟動遊戲整合。 | `OBSService`、ContentService |
| 合併多支影片 | `9a4da63` | 已追上 | v1.9.4：**Editing**：可把多支選取的影片合併成一支。 | 新功能，使用者有感 | **可做，手移。** fork `ClipService` 已跟上游差 700 多行，不能 pick；`Mp4BoxReader.cs` 跟上游一樣可 pick；`MergeModal.tsx` 新檔照抄（中文化）；框選後的右鍵選單加「合併」。要決定待剪輯、外部庫的影片能不能一起合。2026-11-25 已追上（`e746be1`）：全選完整錄影時直接串接成新的完整錄影；其他合成剪輯片段，編碼一樣就不重編。待剪輯、外部庫、準備刪除不提供合併。 | ClipService、ContentPage、`MessageService` |
| 停止更快、Stop 可取消等待中的錄影、停掉的遊戲不再自己重開 | `ddd385d` `4acb40d` `4c3a3d1` `83ed671` | 已追上 | v1.9.2：**Performance**：停止錄影更快。**Recording**：按 Stop 後可以馬上開新錄影，不用等上一段處理完。**Recording**：修遊戲錄影等待開始時按 Stop 沒反應。**Recording**：修停掉的遊戲又自己開始錄。**App**：修遊戲錄影等待開始時結束 Segra 要等 20 秒。**Replay Buffer**：修按 Stop 後錄影卡還停留一下。v1.9.3：**Game Detection**：手動停止後的冷卻只套用在被停的遊戲。v1.9.4：**Recording**：拿掉手動停止後重新開錄前的延遲。（`83ed671` 開錄失敗每 10 秒重試：Release 未列） | 行為面的修正，fork 雙槽也有類似問題 | **只挑行為，不搬程式。** `ddd385d` 改了上游 `OBSService` 近 500 行，fork 的雙槽停止路徑完全不同。逐條對 fork：(1) 槽在 PreRecording 時按 Stop 能取消；(2) 手動停的遊戲，在它關掉前不自動重錄（只鎖那個遊戲，不要全域冷卻）；(3) 開錄失敗不要每 10 秒重試；(4) 結束程式時不卡在等待開錄。先開 issue 列 fork 現況再決定。2026-11-25 已追上（`a6d7488` `92e8247`）：只挑行為：(1) 預錄中按停止會取消；(2) 手動停的遊戲在它關掉前不重錄（只鎖那個遊戲）；(3) 開錄失敗不再每輪重試；(4) 結束程式不再等開錄。上游的 15 秒冷卻上游自己拿掉了（`4c3a3d1`），fork 沒做。 | **熱檔** `OBSService`、`GameDetectionService` |
| 錄影結束更快（波形改背景產生） | `3c7c21c` `cc20a3f` | 已追上 | v1.9.5：**Recording**：停止後錄影更快完成。 | 雙槽常常連續停錄 | **可做，手移。** fork 波形是先 ffmpeg mix 多軌再串流 PCM（見 v1.8.0「Idle 記憶體」備註），改成背景產生時前端要能在波形還沒好時先顯示影片。2026-11-25 已追上（`2c00a30` `7c5409a`）：fork 本來就在背景產生完整錄影的波形；這次加「有 Full Mix 就只解那一軌」與波形好了自動刷新時間軸。 | ContentService、`OBSService`、`video.tsx` |
| 換 OBS 版本會中斷錄影 | `28f1219` | 已追上 | v1.9.5：**Recording**：修更換 OBS 版本時正在錄的影片會遺失。 | 會掉錄影 | **要，小改。** fork `UpdateService.cs:338` 強制重裝前直接 `ApplyUpdatesAndRestart`，沒停錄影也沒關 OBS。照上游抽一個「停所有槽＋關 OBS」的函式，在 `:338` 前呼叫。2026-11-25 已追上（`ec71c27`）。 | UpdateService |
| 播放器全螢幕蓋滿螢幕＋YouTube 快捷鍵 | `7d04cc6` `76002ba` | 已追上 | v1.9.5：**Video Player**：全螢幕改成蓋滿整個螢幕，不再只是最大化視窗。**Video Player**：新增 YouTube 式快捷鍵（快轉、逐格、播放速度）。**Video Player**：改善控制列與游標的隱藏。 | 看片體驗 | **可做，手移。** `Program.cs` 15 行：fork 有自訂標題列（`Program.TitleBar.cs`），全螢幕時要藏起來；`video.tsx` 69 行（熱檔），快捷鍵要避開 fork 已有的（片段、播放清單）。2026-11-25 已追上（`3e1739c`）：只搬快捷鍵；fork 本來就是真全螢幕（`Program.SetFullscreen`）。`76002ba` 的游標抖動處理沒搬。 | `Program.cs`、`video.tsx` |
| 托盤選單重新設計 | `4fcfcde` | 進行中 | v1.9.6：**Tray Menu**：選單改版，有圖示、深色模式，並可控制錄影、回放與自動錄影遊戲。**UI**：改善結束時關窗速度。 | 常用入口 | **可做，手移。** 上游新檔 `WindowsTrayMenu.cs`（441 行）可參考；錄影控制要改成雙槽（停哪一槽）＋常駐暫存開關，文字中文；fork 托盤在 `WindowsPlatform.cs`／`NotifyIconService.cs`，「Reset window size」那列（v1.7.2 未合）可一起做。2026-11-25 交給 UI 討論串做雙槽版（每個在錄的槽一列停止、存下重播、自動錄影遊戲、始終開啟重播緩衝）。 | `Program.cs`、WindowsPlatform |
| 三鍵熱鍵 | `4d235c6` | 已追上 | v1.9.6：**Hotkeys**：支援 Ctrl+Alt+Q 這類三鍵組合。 | 熱鍵不夠用時有感 | **可做，手移。** 上游只改前端，對應 fork `KeybindingsSection.tsx`；後端 `KeybindCaptureService` 要確認本來就吃得下多個修飾鍵。2026-11-25 已追上（`b8b67d9`）。 | KeybindingsSection |
| 手動輸入位元率 | `cdd1c65` | 已追上 | v1.9.6：**Settings**：可手動輸入位元率。 | | **可做。** `BitrateInput.tsx` 新檔照抄；接到 fork 的 `VideoSettingsSection` 和每遊戲覆寫（`GameDetectionSection`），數字上下限跟 v1.8.1「數字輸入加上下限」一起做。2026-11-25 已追上（`978e7ff`）。 | 設定頁 |
| 儲存上限「不限」 | `114ab4a` | 已追上 | v1.9.6：**Settings**：儲存上限新增「不限」選項。 | | **可做。** fork 超過上限是搬進「準備刪除」（`StorageService.cs:285`），不限＝整段跳過；`StorageUsageMeter` fork 還沒有（v1.7.1 未合），UI 跟它一起做。2026-11-25 已追上（`58f44f1`）：`StorageUsageMeter` 那半沒做（v1.7.1 那列）。 | StorageService、StorageSettings |
| HDR：沒有 10-bit 編碼的 GPU 錄 HDR 失敗 | `363bf74` | 已追上 | v1.9.5：**HDR**：修沒有 10-bit 編碼的 GPU 上 HDR 錄影失敗。 | 有 HDR 螢幕才有感 | 2026-11-25 已追上（`657bc83`）：HDR 編碼器開不起來時，該槽清掉後用 SDR 重試一次，之後這個編碼器不再拿來錄 HDR（SDR 也失敗則不記）。 | **熱檔** `OBSService` |
| HDR：沒開 HDR 錄影時遊戲泛白、10-bit SDR 顏色錯 | `d796abf`（錄影段） | 已追上 | v1.9.3：**HDR**：修沒開 HDR 錄影時，HDR 遊戲錄起來泛白。**HDR**：修輸出 10-bit SDR 的遊戲顏色錯誤。 | 有 HDR 螢幕才有感 | **你有 HDR 螢幕就做（沒有就降 ★）。** `d796abf` 在上游 `OBSService` 加了近 300 行，要拆進 fork 的 `DecideHdrForGlobalCanvas`（`OBSService.StartRecording.cs`），雙槽共用 canvas 時要對過 `82f068f`。2026-11-25 已追上（`93b8a78`，`sync/v1.9.8-6-hdr`）：使用者沒有 HDR 螢幕，但要先做好。HDR 螢幕上的遊戲即使沒開 HDR 錄影也用 Rec.2100 PQ 讀，交給 OBS 轉成 SDR；每槽各自看遊戲所在的螢幕。fork 沒有 window capture 來源，比對 10-bit SDR 用的 window capture 改成暫時加在畫布外，比完就拿掉。沒在 HDR 螢幕上實測過。 | **熱檔** `OBSService` |
| Hybrid MP4 崩潰錄影修復＋進度 | `53c1728` | 已追上 | v1.9.4：**Recovery**：改善崩潰的 hybrid 錄影修復。**Recovery**：修復錄影時顯示進度。 | fork 也用 `mp4_output`（`OBSService.StartRecording.cs:758`），當機留下的分段 MP4 沒有長度、不能拖 | **可做，手移。** 上游判斷函式 `IsUnfinishedFragmented` 在 fork 沒有的 `EmbeddedMetadataService`，只抽那一個函式；`RecoveryService` 差 69 行，`RemuxUnfinished` 照抄。2026-11-25 已追上（`620ca82`）：`IsUnfinishedFragmented` 放在 `Mp4BoxReader`。 | RecoveryService |
| 剪輯失敗顯示 ffmpeg 真正的錯誤 | `4bbfc60` | 已追上 | v1.9.4：**Clips**：剪輯、合併、高光建立失敗時，錯誤訊息改顯示實際原因。 | 好除錯 | **可做。** FFmpegService 新增的錯誤擷取照抄；ClipService／HighlightService 各一兩行手移。2026-11-25 已追上（`8a74bae`）。 | FFmpegService |
| AMD 剪輯 Quality preset 一律失敗 | `c08e751` | 已追上 | Release 未列 | AMD 顯卡才會碰到 | **AMD 才做，照改 4 行。** fork `ClipService.cs:575` 寫法跟上游改之前一樣。2026-11-25 已追上（`23ff632`）。 | ClipService |
| Rust 擊殺書籤 | `7136649` | 已追上 | v1.9.2：**Game Integration**：Rust 新增擊殺書籤。 | fork 已有 Rust 整合 | **玩 Rust 就做，可直接 pick。** `RustIntegration.cs` 跟上游改之前一模一樣。2026-11-25 已追上（`47bd7e3`）。 | — |
| GTA V 死亡、War Thunder 擊殺判斷 | `6cbfabb` `4a4cd97` | 已追上 | v1.9.5：**Games**：改善 GTA V 死亡偵測與 War Thunder 擊殺偵測。 | fork 已有兩個整合 | **玩才做。** `GtaIntegration.cs` 一樣可 pick，但 `OcrIntegration.cs` 被上游 `e13d79a` 重構過（差 264 行），GTA 那半要手移；War Thunder 差 21 行可試 pick。2026-11-25 已追上（`d24ece4`，`sync/v1.9.8-3-integrations`）：先換成上游 `OcrIntegration` 基底。 | 遊戲整合 |
| 偵測到的遊戲用 IGDB 官方名稱 | `bebb7a6` | 已追上 | v1.9.8：**Game Detection**：修偵測到的遊戲沒有用官方名稱。 | 小 | **可做，手移 9 行。** `GameUtils.cs` 差 25 行。2026-11-25 已追上（`09f4c08`）。 | GameUtils |
| 改名可用特殊字元 | `20534a4`（ContentCard 段） | 已追上 | v1.9.3：**Library**：修含特殊字元的錄影與剪輯無法改名。 | 小 | **可做。** fork `ContentCard.tsx:323` 還擋 `<>:"/\|?*`；拿掉前先確認後端改名會走 `StorageService.SanitizeFileName`。2026-11-25 已追上（`472e64d`）。 | `ContentCard` |
| 批次刪除變快、小 bug 修正 | `948edc5`（刪除段） `9eb65e0` | 已追上 | v1.9.0：**Performance**：一次刪除多支剪輯更快。（`9eb65e0`：Release 未列） | 小修集合 | **可做，逐條手移。** `9eb65e0` 裡：壓縮失敗刪暫存檔、診斷 log 遮使用者名稱、改名沒變不送出、單軌影片 native 音訊判斷；Linux 那條跳過。2026-11-25 已追上（`af28f6e`）：`9eb65e0` 的 Linux 路徑、診斷遮使用者名稱、上限 clamp 沒搬。 | 多檔 |
| 釋放 hook 逾時的 game capture | `90ac656` | 已追上 | Release 未列 | 1 行 | **可做。** fork `OBSService.cs:2460`（`DisposeGameCaptureSource(slot)`）`Remove()` 後加 `Dispose()`；fork 下一行就設成 null，不會再用到。2026-11-25 已追上（`468b616`）。 | `OBSService` |
| 上傳連結修正、刪掉的影片清連結 | `88901cb` `283a3df` | 已追上 | v1.9.0：**Upload**：啟動時清掉已從 segra.tv 刪除的影片連結。**Upload**：修上傳剪輯的連結與開啟按鈕用錯連結。 | 有用 segra.tv 上傳才有感 | **有用上傳就做。** `88901cb` 改存完整 URL，Settings 欄位型別變了，要寫 migration；`UploadService` 差 72～113 行，手移。2026-11-25 已追上（`49bb4ba`）：保留舊的 `UploadId` 當備援，不用 migration。 | UploadService、`ContentCard` |
| HEVC 擴充安裝按鈕 | `7e50ac6` | 已追上 | v1.9.3：**Playback**：H.265 不能播時，提供 HEVC Video Extension 安裝按鈕。 | 錄 H.265 才需要 | **錄 H.265 才做。** 兩個新檔照抄（中文化）；`video.tsx` 13 行。2026-11-25 已追上（`51acd2a`）：安裝包從上游的 cdn.segra.tv 下載；沒有「重新啟動」按鈕，裝完請使用者重開 Segra。 | `video.tsx` |
| App 在 Windows 顯示名稱 Segra.exe → Segra | `2311df2` | 已追上 | v1.9.7：**App**：Windows 裡顯示的 App 名稱從 Segra.exe 改成 Segra。 | 音量混合器、工作管理員看得到 | **可做，csproj 4 行。**2026-11-25 已追上（`abceb03`）。 | `Segra.csproj` |
| 縮圖圓角黑邊 | `14d59ef` | 已追上 | v1.9.7：**Library**：修影片卡縮圖圓角的黑邊。 | 小 UI | **可做，手移 7 行。** fork `ContentCard` 有待剪輯按鈕，套 class 時對一下。2026-11-25 已追上（`59456cb`）。 | `ContentCard` |
| 啟動快 30% | `21ae481` `2da97fd` | 未合 | v1.9.4：**Performance**：啟動時間改善約 30%。 | | **暫緩（建議降 ★）。** 主要是拿掉 ASP.NET Core 改自寫 `FrontendServer`，fork 用 `Photino.NET.Server`，而且 PiP 窗也吃同一個前端，兩個視窗都要重測。ReadyToRun（csproj）可單獨先試。2026-11-25 只做了 ReadyToRun（`7373bbe`）；`FrontendServer` 與平行初始化沒做（PiP 窗共用同一個前端伺服器）。 | `Program.cs`、`Segra.csproj` |

### ★ 低優先或跳過

| 功能 | 上游 | 狀態 | Release | 原因 | 建議（要不要改／怎麼改） |
|---|---|---|---|---|---|
| 新遊戲整合：Valorant、Battlefield 6、Deadlock、WARDOGS、Fortnite、Overwatch（Beta）、THE FINALS、CoD MW4 | `4250063` `bd566b2` `bb1fbd3` `e13d79a` `78bb564` `4222a03` `7aef07e` `832d2a7` `d6340cc` `312ba45` | 已追上 | v1.9.0：**Game Integrations**：新增 Valorant、Battlefield 6、Deadlock、WARDOGS 遊戲整合。v1.9.1：**Game Integration**：新增 Fortnite、Overwatch（Beta）。v1.9.7：**THE FINALS**：新增擊殺與死亡書籤。v1.9.8：**Call of Duty**：新增 Modern Warfare 4 擊殺與死亡書籤。**Deadlock**：修 City Never Sleeps 更新後的擊殺與助攻偵測。 | 玩才需要 | **你玩哪個就挑哪個。** 多為新檔；Settings、SettingsService、`GameIntegrationService`、`types.ts`、整合開關各加幾行。Deadlock／BF6／Valorant 依賴上游 `OcrIntegration` 重構（`e13d79a`），要先合那個。2026-11-25 已追上（`50981b4`，`sync/v1.9.8-3-integrations`）：8 款全做；Overwatch 標 Beta（色盲模式要關）。 |
| 遊戲整合卡改 logo、依名稱排序 | `832d2a7` `d6340cc` | 已追上 | v1.9.1：**Settings**：遊戲整合卡改用遊戲 logo。v1.9.7：**Settings**：遊戲整合依名稱排序。 | 純 UI | 跟上面新整合一起做才有意義。2026-11-25 已追上（`50981b4`）。 |
| 每遊戲高光前後秒數 | `a16e2a0` | 已追上 | v1.9.1：**Settings**：每遊戲覆寫可設定高光前後保留秒數。 | 有用 AI 高光才需要 | 想要再做；fork `GameSettingsService` 只差 1 行，好搬。2026-11-25 已追上（`e7cf3d4`，`sync/v1.9.8-3-integrations`）：每遊戲覆寫裡的「精華前後秒數」，1～60 秒。 |
| 設定頁重新設計、區段選單 | `7af0aa2` `c5a712f` `8a61c38` `c116b45` | 跳過 | v1.9.0：**Settings**：設定頁重新設計與整理。**Segments**：Auto-Clear Segments 與 Combined／Separate 移到清除按鈕旁的選單。 | fork 設定頁已中文化、欄位不同；區段功能 fork 有自己的版本 | 同意跳過 |
| 側欄卡片 +N 收合、動畫圖示、卡片移除動畫 | `db85b3e` `dd894ec` `033206d` `e52694c` `c7f5f0d` | 跳過 | v1.9.0：**UI**：側欄多出的剪輯與上傳卡收成 +N。**UI**：圖示變形動畫、狀態卡移除更順、剪輯進度環更清楚。 | fork 側欄有雙槽錄影卡 | 同意跳過 |
| 壓縮檔排在原檔前 | `94a93e2` | 未合 | v1.9.0：**Clips**：壓縮的副本排在原檔前面。 | 依賴 metadata 的 `compressed` 欄位（`c695647`，v1.7.1 未合） | 跟 `c695647` 一起做 |
| 書籤寫進影片檔（給 DaVinci 等軟體看）、匯入 Segra 剪輯 | `d14c25c` `06ec822` `b5383e3` `bd4553b` | 暫緩 | v1.9.3：**Bookmarks**：書籤可在 DaVinci Resolve 等外部軟體顯示。**Import**：改善匯入 Segra 錄的剪輯。 | 會用 migration 改寫所有既有影片；fork 的待剪輯、外部庫要另外想 | 見相依「Embedded metadata」 |
| 遊戲篩選改單選下拉、編碼器 GPU 圖示、螢幕品牌 logo | `c44bec3` `4c5851c` `6b7d6c7` `20534a4` `1e7b87b` | 已追上 | v1.9.3：**Library**：遊戲篩選改成單選下拉。**Settings**：編碼器下拉加 GPU 品牌圖示。v1.9.4：**UI**：螢幕選單加品牌 logo。**UI**：修遊戲篩選字重。 | 純 UI | 想要再做。2026-11-25 已追上（`887a7e2` `1908596` `5b02951`，`sync/v1.9.8-4-ui`）：內建／第二張 GPU 會標出來；篩選記住上次選的遊戲，舊的多選設定自動轉換。 |
| 播放器重新設計、拖曳時間軸、Ctrl+←／→ 跳書籤、預設視窗變大 | `b49998e` `850447a` `c1a7fdb` | 跳過 | v1.9.6：**UI**：播放器改版（全螢幕書籤、滾輪縮放、時間軸拖曳）。**UI**：Ctrl+Left／Ctrl+Right 跳到上一個／下一個書籤。**UI**：預設視窗變大。 | `video.tsx` +376／-260，跟 fork 播放清單、待剪輯衝突太大 | 跳過；Ctrl+←／→ 跳書籤想要可單獨小做 |
| 改用 OBS 33／ObsKit 1.7.0／新 NVENC id／FFmpeg 9 preset | `66759d8` `96766be` `56f5f9a` `24d9b8c` | 已追上 | v1.9.6：**Recording**：OBS 更新到 33.0.0。v1.9.4：**Clips**：修部分 NVIDIA 編碼 preset 剪輯失敗。v1.9.6：**Recording**：修部分 Intel GPU 的 QSV 錄影無法開始（`d5eabed`）。 | 見相依「OBS 內建包家族」 | 當獨立專案；`d5eabed`（QSV 5 行）Intel 才需要，可順便。2026-11-25 已追上（`8a8ecfc` `a5ce4aa` `e081ce9` `7644913`，`sync/v1.9.8-5-obs`）：ObsKit 1.7.0、`core/` 模組路徑、新 NVENC id＋migration 0021、FFmpeg 9 preset＋migration 0020、QSV。OBS 包（`96766be`）不用搬，見相依「OBS 內建包家族」。 |
| 硬體 H.264 寬度上限 4096 | `5998535` | 已追上 | v1.9.3：**Recording**：修寬度超過 4096 的螢幕無法用硬體 H.264 錄影。 | 超寬螢幕（例如 5120×1440）才會碰到 | 有超寬螢幕再做，手移 16 行。2026-11-25 已追上（`403752c`，`sync/v1.9.8-4-ui`）：slot 1 的獨立 canvas 也套用。 |
| 低空間時刪最舊的錄影繼續錄 | `3f41627` `79e8ffe` | 跳過 | v1.9.8：**Storage**：磁碟快滿時刪掉最舊的 session 與回放，讓錄影繼續。（`79e8ffe` 99% 改成剩 2 GB：Release 未列） | **跟 fork 的設計衝突**：fork 超過上限只搬進「準備刪除」（`StorageService.cs:285`），從不自動刪；搬檔在同一顆碟上不會空出空間 | **要先由使用者決定**：低空間時能不能直接刪「準備刪除」裡的檔。不刪就跳過；`79e8ffe` 可單獨做（fork 還是 `DriveFullThresholdPercent = 99.0`）2026-11-25 使用者決定：不自動刪「準備刪除」裡的檔，`3f41627` 跳過。`79e8ffe` 還是可以單獨做。 |
| 儲存上限排除剪輯與高光 | `cdffa8f` | 跳過 | v1.9.8：**Storage**：新增「剪輯與高光不計入儲存上限」選項。 | **fork 已有**：上限本來就只算 session／回放（`FolderNames.GetStorageLimitedVideoFolderNames`） | 同意跳過 |
| 磁碟監控不再每分鐘送整份 state | `4626b53` | 未合 | Release 未列 | 1 行，但 fork 這段在 `StorageService.cs:166` 另外寫過 | 順手看一下 fork 監控傳的 `sendToFrontend` |
| What's New 有時沒開 | `1f72343` | 未合 | Release 未列 | fork 的更新流程自己改過（`dbc8774`） | 有遇到再做 |
| 登入錯誤訊息改善 | （v1.9.0 設定頁改版內） | 跳過 | v1.9.0：**Account**：改善登入錯誤訊息，Login／Register 分頁改成表單下方的連結。 | 混在設定頁改版裡 | 同意跳過 |
| Linux／Wayland／Flatpak | `3abe982` `9d5c2d0` `8cdc619` `8d4d052` `a4063fe` `1468fe5` | 跳過 | v1.9.1：**Linux**：（十多條 Wayland／Flatpak 修正，見 Release 頁） | Linux | 同意跳過 |
| HotkeyBroker、CI、依賴升級、log 整理 | `3dc417c` `72208d4` `5fd34ed` `31a82b8` `3950186` `b0a7078` `4c5851c` `def13cb` `962eef2` `1e41120` `12dac3b` `e8a508e` `bc4e647` | 跳過 | v1.9.3：**Audio**：更新音效、播放與裝置偵測用的音訊函式庫。（其餘 Release 未列） | fork 沒有 HotkeyBroker；chore | 同意跳過（NAudio 3 等哪個功能需要再升） |

---

## 暫不追：v2.0.0-beta

`upstream/main` 目前是 `v2.0.0-beta.13`（2026-11-23，比 v1.9.8 多 70 commit）。主要新東西：錄影中就能看與剪 session、webcam 錄影（beta）、各 app 分開收音、回放存檔後保留暫存、剪輯可再剪、依場次切 session、自動刪除舊影片、每遊戲卡片式設定。等 v2.0.0 穩定版或使用者指定再追。

---

## 維護

對齊完一個功能後：把該列狀態改成 `已追上`，必要時加一行備註（哪個 commit／哪天）。不要另開第三份追蹤表。

寫入新 tag 的購物清單時：每個功能列都要填 **Release** 欄（穩定 Release 頁原文的繁中）。同一 Release 一條 bullet 對一列；一列對多條就全寫。穩定頁沒有的寫 `Release 未列`。不要把 Release 收成內部簡稱而把數字／分類藏起來。每個未合列也要填 **建議** 欄（要不要改、怎麼改），要先對過 fork 程式再寫。
