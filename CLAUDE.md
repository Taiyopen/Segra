# Segra（Taiyopen fork）

OBS 遊戲錄影桌面 App：C# Backend（.NET 10、Photino + WebView2）內嵌 React Frontend（Vite、TypeScript、Tailwind、DaisyUI）。本 repo 是 `Segergren/Segra` 的 fork，fork 自己的功能和上游對齊進度記在 `SYNC.md`。開發與發布都在 Windows 上。

其他規則放在 `.claude/`：

- `.claude/rules/architecture.md`：架構與檔案地圖（每次自動載入）
- `.claude/rules/changelog.md`：當日日誌格式（每次自動載入）
- `.claude/rules/ui-language.md`：介面文字用語（讀到 `Frontend/src`、`Backend` 的檔才載入）
- `/upstream-sync`：對齊上游的做法
- `/release <版本>`：發布新版

## 溝通

- 跟使用者對話、changelog、`SYNC.md` 用台灣繁體中文。
- commit message 用英文 conventional commits（`fix:`、`feat:`、`docs:`、`chore:`），跟現有 git log 一致。

## 改檔前先確認

會新增、修改或刪除檔案之前，先說明要改什麼，等使用者同意再動手。讀檔、搜尋、建置、跑測試、問答不用問。這樣使用者在動手前就能縮小範圍或換做法。

```markdown
預計改動（還沒動手）

範圍：一句話
不會動到：……

### `path/to/File.cs`
現在：目前的行為或關鍵片段
改完：會變成怎樣、為什麼這樣改
```

- 只說明會變的部分，不貼整份檔案，不夾帶「順便重構／順便整理」。
- 最後問一句：同意就回「照做」；想縮小範圍或換做法直接說。
- 使用者回「照做」「可以」「OK」「好」這類明確同意才開始寫。已同意的檔案和當日 changelog 同一回合一起寫，不用為 changelog 另外問。
- 使用者改了範圍，就更新說明再等一次同意。
- 使用者在同一則訊息裡已經講明要改哪個檔、改成什麼，可以直接做，回覆時列出改了什麼。

## 寫程式

- 只做被要求的事：不加沒被要求的功能、設定選項或抽象層；只用一次的程式不抽共用；不替不可能發生的情況寫錯誤處理。寫完回頭看，一半的程式做得到就改短。
- 只動該動的：每一行改動都要能對應到要求。不順手改旁邊的程式、註解或格式，跟著既有風格寫。看到無關的死碼或問題就提出來，不要自己改。自己這次造成沒用到的 import、變數、函式要清掉。
- 要求有多種解讀、或有更簡單的做法，先說出來讓使用者選，不要默默挑一個。卡住就說卡在哪裡再問，不要用猜的往下做。

## 搭配 superpowers skill

| 情況 | 用哪個 skill | 在這個專案的調整 |
|---|---|---|
| 新功能、改行為、跨多檔的改動 | `superpowers:brainstorming` → `superpowers:writing-plans` | 設計得到使用者同意後才寫 spec／plan（放 `docs/superpowers/`）；之後每次改程式仍照「改檔前先確認」 |
| 修 bug、測試失敗、行為怪 | `superpowers:systematic-debugging` | 找到根因再提改法 |
| 改到可測的純邏輯 | `superpowers:test-driven-development` | 測試放 `Segra.Tests/`（xUnit）；只測不碰 OBS／登錄檔／真實設定檔的邏輯，用 `new Settings()`，不要動 `Settings.Instance` |
| 說「做好了」之前 | `superpowers:verification-before-completion` | 跑下面「建置與驗證」的指令，回覆附上結果 |
| 想在 commit 前再檢查一次 | `/code-review`、`/simplify` | 只回報問題；要修仍照「改檔前先確認」 |

- 單檔、範圍明確的小修不用走 brainstorming，直接用「改檔前先確認」的格式。
- 每完成一步就 commit，只 `git add` 這一步改的檔。push 要使用者要求才做（`/release` 例外）。
- 較大的工作可以用 `superpowers:using-git-worktrees` 開 worktree，跟其他 session 分開做。worktree 是全新的 checkout（沒有 `node_modules`、`publish\`），第一次建置會比較久；使用者實際在用的是主目錄的 `publish\Segra.exe`，合回 main 後要在主目錄再跑一次 `build-local.ps1`。

## 建置與驗證

改了 `Frontend/`、`Backend/`、`wwwroot/`、`Segra.csproj`，該回合的工作做完就在 repo 根目錄跑：

```powershell
.\build-local.ps1
```

- 腳本流程：Vite → `wwwroot` → `dotnet publish` win-x64 到 `publish\Segra.exe`。不要自己拼 `npm run build` + `dotnet build` 當完成標準。
- `publish` 可能要好幾分鐘，工具的 timeout 給 ≥ 180000。
- exit code 0 而且輸出有 `=== Done ===` 才算編好。失敗就讀輸出修好再編一次。回覆裡寫成功或失敗原因。
- 腳本會先 `Stop-Process` 掉正在跑的 Segra（會關掉使用者開著的 App，這是預期行為）。還是報 file lock，就再停一次 `Segra` 和殘留的 WebView2 子行程後重跑；先確認不是另一個 session 正在編。不要叫使用者自己關了卻不編。
- 動到可測邏輯時，另外跑 `dotnet test Segra.Tests/Segra.Tests.csproj`。CI（`.github/workflows/ci.yml`）在 push main 和開 PR 時也跑這個。
- 只改 `.claude/`、`CLAUDE.md`、`changelogs/`、`SYNC.md` 這類文件：不用編。
- Linux TFM（`net10.0`）目前編不過，使用者說先不管。

## 多個 session 同時開

使用者可能同時開好幾個 Claude Code session（終端機、桌面 App、雲端）在這個目錄做事。看到的未 commit 改動，可能是別的 session 做到一半的工作。

- 開工先跑 `git status`。不是這次自己改的檔，一律不改、不 format、不 revert。
- 要改的檔已經有別人未 commit 的改動：停下來問使用者，不要疊上去改。
- 不用 `git stash`、`git checkout -- <檔>`、`git reset --hard`、`git clean`（會連別人的改動一起收掉或刪掉）。
- commit 只 `git add <明確路徑>`，不用 `git add -A`、`git add .`、`git commit -a`。commit 後再跑一次 `git status`，確認別人的改動還在、沒被帶進去。
- 上面這些 git 指令已在 `.claude/settings.json` 設成擋下或要確認。
- `build-local.ps1` 同時只能有一個 session 在跑。
