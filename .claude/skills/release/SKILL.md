---
name: release
description: 發布這個 fork 的新版：build-local、vpk 打包、Stream Deck 插件、push、建 GitHub Release。只在使用者打 /release 時使用。
disable-model-invocation: true
argument-hint: "<版本，例如 1.10.11>"
---

# 發布 v$ARGUMENTS

完整指令和原因寫在 `pack-local.md`，照它的順序做，指令直接用那份檔裡的。這裡只列每次都要對的點。

使用者打 `/release` 就代表同意整個流程（改插件版本、commit、push、建 Release），不用每一步再問。只有 Release 說明要先給使用者看過。

## 開始前

1. 版本號 `$ARGUMENTS` 是三碼、不加 `v`。沒給版本就停下來問。
2. 跑 `git tag --sort=-creatordate` 看 fork 最新的 release（沒有 `upstream/` 前綴的 `v*`）。新版本必須比它高。
3. 跑 `git status`。有別的 session 未 commit 的改動，先問使用者這版要不要包含；不要自己 commit 別人的檔。

## 步驟（對照 `pack-local.md`）

1. `.\build-local.ps1`，看到 `=== Done ===` 才往下。
2. 清掉 `output\`，用 `vpk pack` 打包（vpk 要是 1.2.0，`--framework webview2,vcredist143-x64` 不能少）。
3. 打包 Stream Deck 插件：`npm run pack '--' --version <版本>` 的 `'--'` 引號不能省。這一步會改 `StreamDeck/com.taiyopen.segra.sdPlugin/manifest.json` 的版本。
4. 草擬 Release 說明（台灣繁中，會顯示在 App 的「更新內容」）。內容從上一個 tag 之後的 changelog 和 commit 整理；插件有改的版本要寫「請重新安裝 Stream Deck 插件」。貼給使用者確認。
5. 追加當日 changelog（標題「發布 v<版本>」，列出 manifest 和 changelog 本身），然後只 `git add` 這兩個檔，commit `chore: set the Stream Deck plugin version to <版本>` 和 `docs: log the v<版本> release`（或合成一筆），再 `git push origin main`。一定要在建 Release 之前推。
6. `gh release create`，`--target (git rev-parse HEAD)` 用完整 commit 編號，不要勾 Pre-release，附上 `pack-local.md` 列的六個檔。

## 完成

回覆 Release 網址，並說明這版有沒有要使用者重新安裝 Stream Deck 插件。
