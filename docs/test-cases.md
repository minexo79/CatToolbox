# 測試案例規劃（M1–M3）

> English: [test-cases.en.md](test-cases.en.md)
>
> 本文件在實作**之前**撰寫（TDD）。測試方法名稱以案例編號開頭（例如 `TC_CORE_TODO_01_...`），方便從案例找到測試、從測試回溯需求。

## 約定

- 編號格式：`TC-<層>-<模組>-<序號>`。
- 層：`CORE`（CatToolBox.Core.Tests）、`INF`（CatToolBox.Infrastructure.Tests）、`APP`（CatToolBox.App.Tests）、`SMOKE`（`--smoke` 端到端）、`MAN`（手動）。
- 所有測試使用暫存目錄與 SQLite in-memory，**不得**碰使用者真實的 `Documents\CatToolBox`。
- 時間一律由 `TimeProvider`（`FakeTimeProvider`）注入。

---

## 1. Core — TodoService（M1）

| ID | 情境 | 預期 |
|---|---|---|
| TC-CORE-TODO-01 | 以有效標題建立待辦 | 儲存成功；預設 Priority=Normal、Status=Todo；CreatedAt=UpdatedAt=現在時間 |
| TC-CORE-TODO-02 | 標題為空或全空白 | 拋出 `CatToolBoxValidationException`，不寫入 |
| TC-CORE-TODO-03 | 標題前後空白／超過 200 字 | 前後空白被修剪；超過 200 字拒絕 |
| TC-CORE-TODO-04 | 更新待辦 | UpdatedAt 更新為現在；CreatedAt 不變 |
| TC-CORE-TODO-05 | 標記完成／重新開啟 | 完成時 Status=Done 且 CompletedAt=現在；重開後 CompletedAt 清空 |
| TC-CORE-TODO-06 | 刪除（軟刪除）與還原 | 刪除後預設清單看不到、垃圾桶看得到；還原後回到清單 |
| TC-CORE-TODO-07 | 手動輸入並帶訊息來源 LINE 與備註 | `MessageSourceId`、`Note` 原樣保存 |
| TC-CORE-TODO-08 | 對不存在的 Id 做更新／刪除／完成 | 拋出 `CatToolBoxNotFoundException` |

## 2. Core — CategoryService（M1）

| ID | 情境 | 預期 |
|---|---|---|
| TC-CORE-CAT-01 | 新增分類 | 儲存成功，SortOrder 接在最後 |
| TC-CORE-CAT-02 | 名稱空白或與既有分類重複（不分大小寫） | 拒絕 |
| TC-CORE-CAT-03 | 重新命名成與其他分類重複 | 拒絕；改成自己原名稱則允許 |
| TC-CORE-CAT-04 | 顏色不是 `#RRGGBB` | 拒絕 |

## 5. Infrastructure — 資料庫（M1–M2）

| ID | 情境 | 預期 |
|---|---|---|
| TC-INF-DB-01 | 從空資料庫 Migrate | 建立所有資料表 |
| TC-INF-DB-02 | 既有資料庫檔且有待套用的 Migration | 先在 `backups\` 產生備份再 Migrate |
| TC-INF-DB-03 | 初始化種子 | 空庫時只建立預設分類；重複初始化不重複建立 |
| TC-INF-DB-04 | `DateTimeOffset` 存取 | 往返一致（UTC）；可正確依時間排序 |
| TC-INF-DB-05 | Enum 儲存 | 以字串存放（以原始 SQL 驗證）；**例外：`Priority` 存整數**，才能依「緊急 > 高 > 一般 > 低」排序 |
| TC-INF-DB-06 | 軟刪除 Query Filter | 預設查詢看不到；垃圾桶視圖看得到 |
| TC-INF-DB-12 | 0.1.1 的資料庫（三筆舊 Migration id）；更舊的資料庫 | 0.1.1：備份後可開啟、資料保留、無待套用 Migration；更舊：不補記，history 不變 |
| TC-APP-START-01~03 | 啟動成功；啟動丟出例外；連錯誤訊息都顯示不了 | 成功不顯示任何訊息；失敗顯示錯誤與 log 路徑並以代碼 1 結束；無法顯示時仍會結束 |
| TC-INF-DB-08 | 分類名稱唯一；刪除分類 | 刪除後相關待辦的 `CategoryId` 變 null，待辦保留 |

## 6. Infrastructure — 查詢（M1）

| ID | 情境 | 預期 |
|---|---|---|
| TC-INF-QRY-01 | 視圖：未完成／已完成／全部／垃圾桶 | 各自只回傳對應待辦 |
| TC-INF-QRY-02 | 依優先權、分類篩選 | 結果正確；分類可篩選「未分類」 |
| TC-INF-QRY-03 | 關鍵字搜尋 | 比對標題、描述、備註（不分大小寫） |
| TC-INF-QRY-04 | 預設排序 | 未完成在前 → 優先權高到低 → 截止日近到遠（無截止日最後）→ 建立時間新到舊 |
| TC-INF-QRY-05 | 組合篩選 | 多條件同時成立才回傳 |

## 7. Infrastructure — 設定與路徑（M0–M3）

| ID | 情境 | 預期 |
|---|---|---|
| TC-INF-SET-01 | 設定檔不存在 | 回傳預設值，**並立即建立 `settings.json`（內容為預設值）**，使用者一開始就能在 `Documents\CatToolBox` 看到它 |
| TC-INF-SET-02 | 儲存後重新載入 | 值一致 |
| TC-INF-SET-03 | 設定檔損毀 | 回退預設值，並把壞檔另存為 `settings.json.corrupt-*` |
| TC-INF-SET-04 | 數值越界 | Toast 秒數限制在 2–60 |
| TC-INF-SET-05 | 更新設定 | 觸發 `Changed` 事件 |
| TC-INF-SET-07 | 儲存設定 | 寫入暫存檔後原子取代，檔案內含所有欄位；目錄無法寫入時不拋例外（記錄警告、沿用記憶體中的設定） |
| TC-INF-PATH-01 | `CATTOOLBOX_ROOT` 環境變數 | 存在時覆寫根目錄（供 smoke／測試隔離） |

## 8. App — ViewModel（M1–M3）

### 8.1 TodoListViewModel

| ID | 情境 | 預期 |
|---|---|---|
| TC-APP-TODO-01 | 快速新增標題為空 | `AddCommand` 不可執行 |
| TC-APP-TODO-02 | 快速新增成功 | 清單出現新項目、輸入框清空 |
| TC-APP-TODO-03 | 搜尋／視圖／優先權／分類篩選變更 | 清單依條件重新載入 |
| TC-APP-TODO-04 | 切換完成 | 狀態更新，「未完成」視圖中該項消失 |
| TC-APP-TODO-05 | 刪除 | 從清單移除，並可「復原刪除」 |
| TC-APP-TODO-06 | 選取項目進入編輯、儲存 | 變更寫入並反映在清單 |
| TC-APP-TODO-07 | 編輯時取消 | 不寫入，編輯欄位還原 |
| TC-APP-TODO-08 | 編輯標題清空後儲存 | 不寫入，顯示錯誤訊息 |
| TC-APP-TODO-09 | 收到 `TodoChanged` 訊息 | 自動重新載入 |
| TC-APP-TODO-10 | 垃圾桶視圖還原項目 | 項目回到清單 |

### 8.3 CategoriesViewModel / SettingsViewModel / MainViewModel

| ID | 情境 | 預期 |
|---|---|---|
| TC-APP-CAT-01 | 新增、重新命名、刪除分類 | 清單與服務結果一致；重名顯示錯誤 |
| TC-APP-MAIN-01 | 導覽 | 切換頁面時 `CurrentViewModel` 對應改變 |
| TC-APP-MAIN-02 | 收到 `NavigateRequest` | 切到指定的頁面 |

## 9.1 追加：語系、設定、側邊欄、圖示（M3 後續）

實作**前**規劃。語系以 WPF 內建的 XAML `ResourceDictionary`（`Strings.zh-TW.xaml`、`Strings.en.xaml`）實作，XAML 以 `{l:Tr Key}` 取字串，切換語言即時生效。

| ID | 層 | 情境 | 預期 |
|---|---|---|---|
| TC-CORE-ERR-01 | CORE | 驗證／找不到例外 | 例外帶有穩定的 `Key`（如 `Err.TitleBlank`）與參數，`Message` 為英文備援 |
| TC-CORE-SET-01 | CORE | `AppSettings.Language` 為 `fr` 等未支援值 | `Normalize()` 後回到預設語言；`zh-TW`、`en` 原樣保留 |
| TC-INF-SET-06 | INF | 語言設定存檔後重新載入；舊設定檔沒有 Language 欄位 | 值一致；舊檔載入得到預設語言 |
| TC-INF-DB-11 | INF | 以英文語系初始化資料庫 | 預設分類名稱為英文；中文為中文；重複初始化不重複建立也不改名 |
| TC-APP-LOC-01 | APP | 兩個語系字典的 key 集合 | 完全相同（缺任何一邊都失敗），且沒有空字串 |
| TC-APP-LOC-02 | APP | 所有 XAML 的 `{l:Tr Key}`、程式中的字串 key | 都存在於兩個字典（掃描原始碼） |
| TC-APP-LOC-03 | APP | `Translator` 取字串 | 缺 key 時回傳 key 本身（有參數時附在後面，方便除錯）；某語言缺字時退回英文；帶參數時格式化；切換語言後索引子與 `Option.Name` 都送出變更通知 |
| TC-APP-LOC-04 | APP | ViewModel 遇到驗證錯誤 | `ErrorMessage` 是依目前語言翻譯後的文字；找不到翻譯時退回例外的英文訊息 |
| TC-APP-LOC-05 | APP | 切換語言時，Todos 頁正開著編輯面板並已輸入內容 | 面板維持開啟、已輸入的內容與選取項目都不被清掉（回歸：曾因語言切換觸發清單重載而丟失編輯） |

## 9.2 追加：改用 ModernWpf、設定自動儲存、色輪（M3 後續 2）

實作**前**規劃。UI 框架由 WPFDarkTheme 換成 **ModernWpf 0.9.6**（NuGet `ModernWpfUI`）；先前客製的側邊欄與設定頁改用函式庫內建控制項：`NavigationView`（含內建「設定」項目）、`CommandBar`、`ToggleSwitch`、`NumberBox`、`ControlHelper.Header`。ModernWpf 0.9.6 **沒有** ColorPicker，因此分類顏色用自製的 `ColorWheel`（色輪 + 明度滑桿）。

| ID | 層 | 情境 | 預期 |
|---|---|---|---|
| TC-APP-SET-01 | APP | 變更任何設定 | **即時**寫入 `settings.json`，不需按鈕；越界值被修正並反映在畫面 |
| TC-APP-SET-04 | APP | 切換語言／變更其他設定 | 語言立即套用並存檔；之後變更其他設定不會洗掉語言，反之亦然 |
| TC-APP-SET-06 | APP | 載入設定畫面時 | 不會因為載入而寫檔或觸發語言切換；只有使用者實際變更才存檔 |
| TC-APP-COLOR-01 | APP | `ColorMath`：HSV ↔ RGB | 往返誤差 ≤ 1／255；純紅／綠／藍／白／黑等已知值正確 |
| TC-APP-COLOR-02 | APP | `ColorMath`：色輪座標 ↔ 色相／飽和度 | 圓心 = 飽和度 0；邊緣 = 飽和度 1；角度對應色相；超出圓外被限制在圓周；往返一致 |
| TC-APP-COLOR-03 | APP | `#RRGGBB` 解析與格式化 | 大小寫皆可、輸出一律大寫；無效字串（`red`、`#12345`）解析失敗並退回原色，不拋例外 |

手動新增：

## Apify（貼文提醒）

測試名稱即情境描述：

- `Apify_a_blank_token_does_not_clear_the_stored_one`
- `Apify_a_change_is_saved_at_once_and_shows_the_corrected_value`
- `Apify_a_check_already_running_is_reported_as_busy`
- `Apify_a_second_run_while_checking_is_ignored`
- `Apify_alerts_and_the_log_have_their_own_pages`
- `Apify_an_unreadable_store_is_never_overwritten`
- `Apify_blank_template_uses_the_fallback_and_long_text_is_cut`
- `Apify_cancellation_is_not_swallowed`
- `Apify_changing_the_interval_reschedules`
- `Apify_clearing_the_list_empties_and_saves_it_but_keeps_seen_posts`
- `Apify_client_error_status_throws_with_the_api_message`
- `Apify_client_reads_dataset_items`
- `Apify_client_sends_bearer_and_filters_runs`
- `Apify_corrupt_store_is_copied_aside`
- `Apify_default_templates_follow_the_language_and_custom_ones_stay`
- `Apify_errors_become_outcomes`
- `Apify_failure_on_second_dataset_marks_nothing_seen`
- `Apify_failures_show_a_status`
- `Apify_first_check_is_flagged_and_records_everything`
- `Apify_first_sync_shows_one_summary_that_opens_the_page`
- `Apify_https_address_is_opened`
- `Apify_keyword_match`
- `Apify_launch_starts_the_schedule_and_checks_once_when_configured`
- `Apify_launch_without_auto_start_or_settings_does_not_check`
- `Apify_settings_are_saved_in_the_app_settings_file`
- `Apify_settings_survive_a_change_to_a_general_setting`
- `Apify_legacy_store_loads`
- `Apify_loading_the_screen_writes_nothing`
- `Apify_log_holds_neither_token_nor_post_text`
- `Apify_many_new_posts_list_up_to_five_accounts_and_open_the_page`
- `Apify_missing_field_stops_before_any_request`
- `Apify_missing_setting_is_named_in_the_status`
- `Apify_new_matches_appear_in_the_list`
- `Apify_newest_post_ends_up_on_top`
- `Apify_no_runs`
- `Apify_no_toast_when_off_or_nothing_new_but_the_test_toast_still_works`
- `Apify_one_new_post_uses_the_template_and_opens_the_post`
- `Apify_only_web_addresses_are_opened`
- `Apify_open_folder_opens_the_apify_folder`
- `Apify_scheduler_does_not_start_while_a_setting_is_missing`
- `Apify_scheduler_runs_every_interval_and_stops`
- `Apify_second_check_of_the_same_data_finds_nothing_new`
- `Apify_set_token_never_writes_plain_text`
- `Apify_settings_are_kept_inside_their_limits`
- `Apify_settings_are_part_of_the_settings_page`
- `Apify_short_code_is_the_id_and_builds_the_url`
- `Apify_store_saves_and_keeps_at_most_500_matches`
- `Apify_success_statuses`
- `Apify_switching_language_relabels_without_rebuilding_the_list`
- `Apify_template_placeholders_in_both_languages`
- `Apify_the_polling_button_starts_and_stops_the_schedule`
- `Apify_timestamp_formats`
- `Apify_undecryptable_token_reads_as_empty_and_file_is_kept`
- `Apify_unusable_items_are_skipped`
- `Apify_update_normalizes_persists_and_raises_changed`
- `Apify_wrong_field_types_do_not_throw`
- `Log_folder_button_opens_the_log_folder`
- `Log_keeps_500_lines`
- `Log_marks_errors_and_names_the_exception`
- `Log_page_shows_earlier_and_new_lines_of_the_whole_app_newest_first`

## UI Library 控制項

- `TC_APP_NUMBER_BOX_01_Commit_takes_clamps_or_restores_the_typed_text`
- `TC_APP_NUMBER_BOX_02_Arrows_start_from_the_typed_text_and_stop_at_the_limits`


## 終端機（TC-TERM）

| ID | 檢查 | 測試 |
|---|---|---|
| TC-TERM-01 | 斷行：LF／CRLF／CR、CRLF 或多位元組字元被封包切開、1 MB 沒有換行 | `LineBufferTests`, `TransportSessionTests.Large_burst_without_newline_arrives_as_bounded_rows` |
| TC-TERM-02 | HEX 傾印與 HEX 輸入解析（不合法的輸入會被拒絕） | `HexFormatterTests`, `SerialMonitorViewModelTests.Send_as_hex_*` |
| TC-TERM-03 | 關鍵字過濾隱藏列，歷史仍保留 | `LogFilterTests`, `SerialMonitorViewModelTests.Filter_hides_*` |
| TC-TERM-04 | ANSI 分詞：顏色、被切開的序列、控制與視窗標題序列 | `AnsiParserTests` |
| TC-TERM-05 | 主控台畫面：CR／LF／BS／TAB、清除、游標移動、換行、緩衝上限、游標 | `ConsoleDocumentTests` |
| TC-TERM-18 | 多行進度列：游標往上重畫、往下、前／後一行、清除游標以下、不超出最後一個畫面 | `ConsoleDocumentTests.Cursor_up_*`, `Cursor_down_*`, `Erase_below_*` |
| TC-TERM-06 | 按鍵轉成終端機代碼；SSH 的 Enter 是 CR；文字鍵交給文字輸入 | `KeyEncoderTests`, `TextConsoleViewModelTests` |
| TC-TERM-07 | 貼上時換行變成 Enter；未連線時什麼都不送 | `TextConsoleViewModelTests.Paste_*`, `Nothing_is_sent_*` |
| TC-TERM-08 | Session：Flush 後才有列、修剪、歷史、失敗、重新連線、釋放、儲存 | `TransportSessionTests` |
| TC-TERM-09 | TCP／UDP：收發、伺服器關閉、被拒、逾時、取消、埠被占用 | `TcpTransportTests`, `UdpTransportTests` |
| TC-TERM-10 | 序列埠：不存在的埠乾淨地失敗、埠依自然順序排列 | `SerialTransportTests` |
| TC-TERM-11 | SSH 主機金鑰：已信任則接受、不同則警告後詢問（同意就一併信任）、未知則詢問 | `SshHostKeyTests`, `HostKeyPolicyTests`, `KnownHostsStoreTests` |
| TC-TERM-12 | SSH 密碼：每次連線都詢問、取消就不連線、不在設定檔也不在紀錄 | `SshLogTests`, `TextConsoleViewModelTests.Ssh_*` |
| TC-TERM-13 | 設定：各視窗互不影響、按儲存設定才寫入且監看與終端機分開存、文字大小跟隨設定檔 | `TransientSettingsTests`, `TransportSettingsViewModelTests`, `TerminalSettingsTests`, TC-SMOKE-17 |
| TC-TERM-14 | 主頁快速前往開啟對應頁面 | `HomeViewModelTests`, TC-SMOKE-11 |
| TC-TERM-15 | 全螢幕模式：替代螢幕、絕對定位、捲動區域、插入／刪除行、清除、儲存／還原游標、反白、隱藏游標、線條字元集、調整大小 | `ConsoleDocumentTests`（全螢幕）、`AnsiParserTests`、`TextConsoleViewModelTests.Resizing_*` |
| TC-TERM-16 | 組合鍵：帶修飾鍵的方向鍵／F 鍵、Alt+字元、Ctrl+標點、應用程式游標鍵模式 | `KeyEncoderTests`、`TextConsoleViewModelTests.Arrow_keys_*` |
| TC-TERM-17 | 常用封包：固定 10 頁、編輯與 HEX 驗證、功能鍵對應、存 `predefine_commands.json`；右鍵複製與終端機選取 | `PredefinedCommandStoreTests`, `PredefinedCommandsViewModelTests`, `ConsoleDocumentTests`, TC-SMOKE-17 |

## RiserBot 日曆與天氣

自動測試：`WireJsonTests`（跳脫）、`CalendarTests`（Core 規則與同步）、`CalendarPushTests`（frame 與推送，含重連與心跳穿插）、`CalendarInfrastructureTests`（對應、DPAPI、快取）、`WeatherClientTests` 與 `CalendarWeatherViewModelTests`（狀態與送出內容）。

手動（需要真帳號與 Pi，自動測試涵蓋不到）：

- [ ] Google 登入，今天的行程筆數正確（含一個重複行程、一個全天行程）
- [ ] Outlook 同上
- [ ] 關掉 App 再開，不用重新登入
- [ ] `settings.json` 與 `logs\` 裡找不到 token、secret、行程標題
- [ ] 快速啟動加一個中文名稱的項目，Pi 上看得到
- [ ] 搜尋「臺中」選一筆，Pi 設定 > 天氣的城市與經緯度跟著變

## RiserBot 韌體更新（TC-SWU）

自動測試：`SwUpdateMessagesTests`（訊息解析；`DONE` 不是結果、百分比字串與數字、垃圾輸入）、`SwUpdateClientTests`（用假的 swupdate 伺服器：multipart 欄位與檔名、不帶 Authorization、事件順序、SUCCESS 後斷線仍成功、FAILURE、HTTP 400／401／500、連不上、缺檔、沒有結果就斷線＝連線中斷、只有 200 不算成功、取消、96 MB 串流不吃記憶體、進度不倒退、中文路徑）、`SwUpdateViewModelTests`（驗檔、確認視窗、各種結果的訊息、取消只在上傳階段、連按開始只上傳一次、紀錄最多 200 行）、`RiserbotViewModelTests`（更新服務埠不會被其他設定覆蓋）。

手動（需要真的裝置）：

- [ ] 選 `.swu` → 確認視窗顯示主機、檔名、大小，按「否」什麼都不會送
- [ ] 按「是」：上傳條走到 100%，接著安裝條跟著裝置回報前進，紀錄出現 swupdate 的訊息，最後顯示「更新完成，裝置正在重新啟動」
- [ ] 上傳到一半按「取消上傳」：顯示已取消，可以再按開始；安裝階段取消鈕是灰的
- [ ] 上傳到一半拔掉裝置的網路：顯示無法連線或連線中斷，按鈕恢復可用
- [ ] 設定頁把更新服務埠改錯：顯示無法連線；改回 8080 恢復
- [ ] 切換語言：狀態文字立即換語言

## 新版本通知（TC-UPD）

自動測試：`UpdateCheckTests`（版本解析與比較、`Available／UpToDate／Failed`、不是版本號的標籤算失敗）、`GitHubReleaseSourceTests`（解析、404、錯誤狀態、不是 Release 的回應、非 https／非 github.com 的網址改用 Releases 頁、不帶 Authorization）、`UpdateNotifierTests`（同一版只通知一次且重啟後仍是、更新版本再通知、開關關閉不送請求、查不到不通知且下次重試）、`UpdateSchedulerTests`（15 秒後、之後每 24 小時）、`AboutUpdateTests`、`SettingsViewModelTests`（開關儲存且不洗掉已通知的版本）。

手動（需要網路與一個比目前版本新的 Release）：

- [ ] 啟動後約 15 秒跳出「有新版本」通知，點擊用預設瀏覽器開啟該 Release 頁面
- [ ] 重新啟動：同一版本不再通知
- [ ] 設定關掉「自動檢查新版本」後重新啟動：不通知；關於頁的「檢查更新」仍可用
- [ ] 關於頁「檢查更新」：有新版本時顯示版本並出現「前往下載」；已是最新時顯示「目前已是最新版本」；斷網時顯示無法檢查

## 懸浮按鈕（TC-FLOAT）

自動：`FloatingPlacementTests`（吸附、定位、拖曳門檻、全螢幕、儲存值）、`AppContextMenuTests`、`SettingsViewModelTests`（預設關閉、位置保留）。

手動：

- [ ] 拖到四邊各放開一次：會貼齊且不會開選單；重新啟動後位置相同
- [ ] 左鍵、右鍵點擊都開選單；每個項目可用；點別處選單關閉
- [ ] 工作列與 Alt+Tab 沒有它；同一螢幕有全螢幕程式時隱藏，離開後出現
- [ ] 拖到第二螢幕後拔掉該螢幕：按鈕移到主螢幕

## 會議紀錄（TC-MEET）

自動：`MeetingDocumentTests`、`MeetingSummarizerTests`、`MeetingSessionTests`、`LlmClientTests`、`SpeechModelStoreTests`、`SherpaRecognizerTests`、`Meeting*ViewModelTests`、`MeetingCommandTests`。

手動：

- [ ] 在設定頁下載模型；中途取消後可再下載
- [ ] 真實會議：麥克風與系統聲音都有字，中英夾雜可讀
- [ ] 連續 30 分鐘以上：記憶體與文字延遲沒有持續增加
- [ ] 用至少一個真實 LLM 服務：測試連線、定時摘要、停止後檔案含摘要
- [ ] 錄製中拔掉耳機／麥克風：提示並繼續錄另一邊
- [ ] 系統匣與懸浮按鈕選單開始／停止；紅點與提示文字；錄製中選「結束」會先存檔

## 照片整理（TC-PHOTO）

自動測試在 `tests/**/Photos/`；端到端是 TC-SMOKE-22。

## Smoke（`--smoke`）

| ID | 檢查 |
|---|---|
| TC-SMOKE-01 | 隔離根目錄啟動、Migrate、種子 |
| TC-SMOKE-02 | 待辦建立 → 完成 → 刪除 → 還原 |
| TC-SMOKE-03 | 填入測試 Token／ID／關鍵字後檢查：清單 1 筆、通知 1 則 |
| TC-SMOKE-04 | 再檢查一次：沒有新符合、沒有新通知 |
| TC-SMOKE-05 | Token 檔存在且 `apify\*.json` 不含 Token 原文 |
| TC-SMOKE-06 | 每一頁（設定頁逐分頁分段、卡片展開）暗色與亮色各輸出 PNG |
| TC-SMOKE-07 | log 不含 Token 與貼文內容 |
| TC-SMOKE-08 | 字型皆為微軟正黑體，圖示字元用圖示字型 |
| TC-SMOKE-09 | 繁中、簡中、英文切換，沒有未翻譯的 key |
| TC-SMOKE-10 | 標題列與側邊欄沒有圖示 |
| TC-SMOKE-11 | 側邊欄 11 項與頁面雙向同步，取消選取會自動選回目前頁面；首頁四個入口按鈕能開啟對應頁面 |
| TC-SMOKE-12 | 設定變更立即寫入 `settings.json` |
| TC-SMOKE-13 | 色輪算繪與取色 |
| TC-SMOKE-14 | 整個過程沒有任何錯誤紀錄 |
| TC-SMOKE-15 | 主視窗收在系統匣或最小化時，通知仍在畫面上；App 隨主視窗結束 |
| TC-SMOKE-16 | 全螢幕程式（whiptail 樣式的方框）畫滿符合視窗的格線，方框正確 |
| TC-SMOKE-17 | 序列埠監看／終端機連線獨立視窗：可開啟、連線設定互不影響且不儲存、文字大小會儲存、文字放大會減少欄數、關主視窗不會帶走它們 |
| TC-SMOKE-18 | 設定頁分頁：共七個、視窗窄時維持一行、輸入後點另一個分頁會儲存 |
| TC-SMOKE-19 | 首頁 Up Next 的項目點下去，待辦頁開啟該筆的詳細資訊 |
| TC-SMOKE-20 | 首頁右半邊列出抓到的貼文 |
| TC-SMOKE-21 | 假麥克風的會議：開始、一句話、停止，檔案含該句；懸浮按鈕紅點輸出 PNG |
| TC-SMOKE-22 | 照片整理端到端：兩組連拍（五張產生的 JPG）與一個 RAW 依日期歸檔、清單列出並虛擬化、大圖原尺寸與拖曳、勾選保留一張、另一張移到 `_待刪除`、兩個步驟都復原 |

## 手動

- [ ] 右上角通知出現、數秒後消失、點擊開貼文或貼文提醒頁
- [ ] 關閉視窗縮到系統匣；系統匣「開啟／立即檢查貼文／結束」可用
- [ ] 切換語言：側邊欄、各頁、系統匣選單立即換語言
- [ ] 多螢幕與 125/150/200% 縮放
- [ ] 主視窗與對話框：拖曳上緣、雙擊最大化、貼齊邊緣、最大化時不蓋住工作列
- [ ] 分類新增／修改視窗：Enter 儲存、Esc 取消、名稱重複時視窗不關並顯示錯誤
- [ ] 數字框：輸入超出範圍、非數字、上下箭頭
- [ ] 真實 Apify「立即檢查」

- [ ] 照片整理：暫存在隨身碟、輸出在本機，歸檔中途強制結束程式，重開後檔案齊全、沒有 `.partial`
- [ ] 照片整理：用自己的照片複本試歸檔、連拍分組、清晰度標記與移除、兩種復原
- [ ] 照片整理：拖檔案與資料夾進頁面；點縮圖放大、再點看原尺寸
