# macOS 移植試作（Avalonia）結果報告

日期：2026-12-18　分支：`spike/macos-avalonia`（從 0.3.0 `6a4f2a2` 開出）　狀態：試作完成，等待決定是否採用

前情：2026-12-17 的平行審查結論是「保留 .NET 非 UI 層，只換 WPF 外殼與 Windows 整合；Avalonia（路線 B）暫定，先做一個垂直切片 spike 再決定」，並把 B 與「SwiftUI 外殼 + .NET sidecar」（路線 C）的取捨交給 spike 的實測結果。本報告就是那個結果。

## 1. 結論

- **建議採用路線 B**（Avalonia 12 外殼 + 共用 .NET 層）。審查時擔心 B 做不到的兩件事，這次都在實機上做出來了：選單列圖示（工作列縮成圖示）與終端機（含全螢幕程式）。所以不需要路線 C。
- **還不能發給別人用**：目前是 ad-hoc 簽章，別台 Mac 會擋。要先有 Developer ID 簽章與公證，而且圖片通知要在那之後再驗一次（見第 4 節）。
- **RiserBot 的遠端按鍵與電源指令在 macOS 維持停用**，等人工審查（連線是未驗證的 `ws://`）。
- 公司的 Mac：照審查結論，IT 核准前不裝。

## 2. 驗收結果

驗收項目是審查時定的（選單列、生命週期、帶圖片的通知、終端機）。「實機」表示在這台 Mac 上執行打包好的 `CatToolBox.app`，用輔助使用 API 與合成的滑鼠、鍵盤事件操作，並截圖確認；資料放在暫存資料夾（`CATTOOLBOX_ROOT`）。

| 項目 | 結果 | 證據 |
|---|---|---|
| 選單列圖示與選單（等於系統匣） | 通過 | 實機：讀到「開啟 CatToolBox／新增序列埠監看視窗／新增終端機連線視窗／立即檢查貼文／結束 CatToolBox」；按「新增終端機連線視窗」開出新視窗；按「結束」1 秒內結束 |
| Dock 選單（等於 Jump List） | 通過 | 實機：三個命令，加上系統自己的項目 |
| App 選單 | 修好後通過 | 一開始顯示 Avalonia 的「About Avalonia」與英文的 Hide／Quit；修正後是「關於 CatToolBox、設定…（⌘,）、隱藏、隱藏其他、顯示全部、結束」，「設定…」會開設定頁，「隱藏」會隱藏 App |
| 關閉視窗留在選單列、點 Dock 重新顯示、⌘Q 結束 | 通過 | 實機：關閉後畫面上 0 個視窗、程序還在；點 Dock 視窗回來；⌘Q 1 秒內結束，log 沒有例外。2026-12-18 補驗：選項開啟時紅色按鈕隱藏視窗、程序仍在，選單列的「開啟」把視窗叫回；選項關閉時紅色按鈕 1 秒內結束程序 |
| 語言切換 | 通過 | 實機：設定頁改成 English，視窗、選單列選單、Dock 選單、App 選單同時換字 |
| 第一次開啟的語言 | 修好後通過 | 中文的 Mac 原本第一次開啟是英文；修正後是繁體中文（見 3.1） |
| 淺色／深色 | 通過 | 實機：切換系統外觀，視窗不必重開就跟著換 |
| 文字通知與點擊 | 通過 | 實機：「測試通知」跳出橫幅（App 圖示、標題、內文）；點橫幅後預設瀏覽器跳到前景（測試通知的連結是 Apify Console） |
| 帶圖片的通知 | **未通過（環境限制，待驗）** | 通知送出成功、附件類型正確（`public.jpeg`），但橫幅右側只顯示一般檔案圖示。用一支純 Swift 的測試 App（同一個 bundle id、JPEG、PNG、加 type hint 三種）結果一樣，所以不是 .NET／Avalonia 或我們的程式造成；推測與 ad-hoc 簽章有關，要用 Developer ID 簽章再驗 |
| 終端機：TCP | 通過 | 實機：連到本機 echo 伺服器，送出 `hello mac`、收到 `echo:hello mac`，時間與方向著色；連不上時顯示紅字錯誤與紅色狀態列 |
| 終端機：SSH 與全螢幕程式 | 通過 | 實機：連到本機臨時 sshd（金鑰登入）；主機金鑰對話框顯示的指紋與 `ssh-keygen -l` 相同，信任後寫入 `known-hosts.json`；密語對話框；登入後的 zsh 有顏色與游標；`top` 以全螢幕格線顯示（反白欄位、右上時間），按 `q` 回到原本畫面；輸入中文 `echo 中文 ok` 正確顯示 |
| 收到 SIGTERM | 修好後通過 | 原本程序不會結束、視窗還在；修正後 1 秒內結束 |
| 打包與簽章 | ad-hoc 通過 | `build-app.sh` 產生 `.app`，`codesign --verify --deep --strict` 通過；Developer ID 沒有憑證，未驗 |

自動測試（全部在這台 Mac 執行，警告視為錯誤）：

| 專案 | 通過 | 略過 |
|---|---|---|
| CatToolBox.Core.Tests | 156 | 0 |
| CatToolBox.Infrastructure.Tests | 133 | 2（只在 Windows 跑的 DPAPI 與路徑） |
| CatToolBox.Riserbot.Tests | 115 | 0 |
| CatToolBox.Riserbot.Mac.Tests | 29 | 0 |
| CatToolBox.App.Shared.Tests | 309 | 0 |
| CatToolBox.Mac.Tests（headless UI，每一頁） | 27 | 0 |

兩個外殼都以 0 警告建置（WPF 在 macOS 用 `-p:EnableWindowsTargeting=true` 交叉建置）。WPF 的測試與 `--smoke` 需要 Windows，這次沒有跑；CI 的 macOS job 已寫好，但分支還沒推上去，所以也還沒在 GitHub 上跑過。

## 3. 試作中找到並修好的問題

1. **第一次開啟的語言**：macOS 只會給 App「使用者偏好語言中，套件有宣告的第一個」語系；套件只宣告 `en` 時，.NET 拿到的 UI 語系就是英文。加上 `CFBundleLocalizations`（en、zh-Hant）後，同一台 Mac 第一次開啟就是繁體中文（實測前後對照）。
2. **App 選單**：Avalonia 只在啟動時讀一次 Application 的選單，之後換掉不會生效，所以一直是預設的「About Avalonia」；它內建的隱藏／結束等項目也只有英文。改成在 `App.axaml` 宣告空選單、由 `MacMenus` 填入並跟著語言換字；隱藏、隱藏其他、顯示全部直接呼叫 NSApplication。沒有「服務」子選單，因為 Avalonia 把標示它的旗標設成 internal。
3. **SIGTERM**：.NET Host 的 console lifetime 接住 SIGTERM，停掉背景服務，但 Avalonia 的畫面不知道，App 變成只剩視窗的空殼。改成 Host 停止時一併結束 App。
4. **終端機在背景執行緒改 UI（Windows 也有）**：`TransportSession` 送出與重新連線後用了 `ConfigureAwait(false)`，TCP／UDP 寫入要等緩衝區、或舊連線關得比較久時，列表與錯誤狀態會在背景執行緒被修改。新的測試在舊程式上失敗、修正後通過。
5. **測試互相干擾**：組合根註冊的是整個程序共用的 `WeakReferenceMessenger.Default`，一個測試送的訊息會跑到另一個測試的 view model。改成每個容器一個 messenger（App 執行時只有一個容器，行為不變）。
6. **連接埠欄位太窄**：五位數的連接埠（47123）只看得到 4712，加寬後完整顯示（實機截圖確認）。
7. **UI 測試寫進使用者的鑰匙圈**：headless UI 測試用的是真正的組合根，存 Token 的測試因此在登入鑰匙圈建立了 `CatToolBox`／`secrets-key` 項目（項目的存取清單寫著建立者是測試執行檔）。改成測試 harness 換用測試金鑰；刪掉那個項目後重跑全部 UI 測試，沒有再建立。
8. 先前步驟已修：RiserBot 在 Pi 不回 ping 時停止重試卻仍顯示連線中（Windows 也有，`bd64865`）；所有螢幕睡眠時啟動會當掉（改成等螢幕醒來）。
9. **macOS 仍顯示 Windows 的存放說明**：設定頁 Token 寫「以 Windows DPAPI 加密存放」，關於頁寫「放在 Windows 系統匣」。macOS 改用自己的字串（鑰匙圈、選單列）；Windows 的原文不變。

## 4. 還沒驗證、已知限制

| 項目 | 狀態 | 要怎麼驗 |
|---|---|---|
| 圖片通知 | ad-hoc 簽章下只顯示一般檔案圖示 | 用 Developer ID 簽章（加公證）的版本再測；若仍然一樣，改成不附圖片 |
| Developer ID 簽章、公證、Gatekeeper | 沒有憑證 | `build-app.sh --sign "Developer ID Application: …" --dmg`，再 `xcrun notarytool` |
| 鑰匙圈 | **通過**（2026-12-18 實機，暫存資料根） | 在設定頁輸入 Apify Token 並離開欄位後，登入鑰匙圈只有一筆 `CatToolBox`／`secrets-key`；資料根與 `secrets/` 都是 0700；`secrets/apify-token` 為 54 bytes 密文（nonce 12＋tag 16＋明文 26），明文不在檔案與 log。結束後再開，設定頁顯示「已設定；輸入新的 Token 才會取代」。測完已刪除該項目與暫存資料。簽章身分改變後會不會再詢問仍未驗 |
| 第一次詢問通知權限 | 這個 bundle id 之前已允許，這次沒看到詢問 | 新使用者帳號或重設通知設定後開啟 |
| 輸入法組字（注音）進終端機 | 只用合成的 Unicode 輸入測過中文，沒有真正的組字 | 手動用注音輸入 |
| 實體 USB 序列埠 | 沒有硬體 | VERIFY.md V3b |
| 真正的 Pi、Google／Outlook 登入 | 沒有在 macOS 測 | VERIFY.md 與 test-cases 的手動清單 |
| 「服務」子選單、首頁天氣圖案 | 「服務」子選單沒有；首頁雲雨圖案用橢圓畫，跟 WPF 的不完全一樣 | 外觀問題，不影響功能 |
| Windows 端的回歸 | WPF 測試與 smoke 沒有在 Windows 跑 | 推上去後看 CI（windows-latest） |

## 5. 程式碼分布

行數含空行與註解，不含 Migration（2026-12-18 的工作目錄）：

| 部分 | 專案 | 行數 |
|---|---|---|
| 共用 | Core、Infrastructure、Riserbot、App.Shared | 11,626 |
| 只有 Windows | App（WPF）、Riserbot.Windows | 5,997 |
| 只有 macOS | Mac（C# 2,045、AXAML 1,730、Swift 158）、Riserbot.Mac | 4,596 |

macOS 版本約 72% 的程式碼與 Windows 共用；新增的 macOS 專屬部分約 4.6K 行，加上測試 1.4K 行（Mac 1,233、Riserbot.Mac 201）。

## 6. 審查時的候選事項（更新）

| ID | 候選 | 狀態 | 證據 |
|---|---|---|---|
| L1 | 可重用的程式碼約 70% | 已確認（72%） | 第 5 節 |
| L2 | AgentClient 的 keep-alive bug | 已修 | `bd64865`，測試在舊程式上失敗 |
| L3 | MSAL 加 `WithMacKeyChain` | 已做 | step 1 |
| L4 | 序列埠只列 `/dev/cu.*`，停用 Mark／Space／1.5 | 已做 | step 1 |
| L5 | 只需要 `allow-jit` | 部分：ad-hoc 下可執行；Developer ID 未驗 | 第 2 節 |
| L6 | `ISecretProtector` 或每個秘密直接放鑰匙圈 | 已決定：`ISecretProtector`（AES-GCM，金鑰放鑰匙圈），Windows 檔案格式不變 | step 1 |
| L7 | RiserBot 在 Mac 上停用按鍵與電源 | 已做，待人工審查 | `MacPcControl`、`PcControlTests` |
| L8 | 資料放 Application Support | 已做 | `AppPathsTests` |
| L9 | 刪掉死碼 `SshSecretStore` | 未處理（作者決定） | — |
| L10 | B 或 C 由 spike 決定 | 已決定：B | 第 1、2 節 |

## 7. 如果採用

- 分支照 step 1–5 的提交合併；共用層的改動（`TransportSession`、messenger、RiserBot 修正）對 Windows 也生效，合併前看一次 windows-latest 的 CI。
- 取得 Developer ID 後補驗第 4 節前三項，再決定是否把 DMG 加進 Release。
