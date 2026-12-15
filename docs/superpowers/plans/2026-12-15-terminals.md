# 序列埠監看與文字主控台 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 新增「序列埠監看」與「文字主控台」兩個頁面，透過 Serial／TCP／UDP（主控台另有 SSH）收發資料，並在主頁統計卡片右方加入可直接跳轉的快速前往按鈕。

**Architecture:** `Core` 定義 `ITransport` 與純邏輯（斷行、HEX、過濾、ANSI、主機金鑰判斷、設定）；`Infrastructure` 實作四種傳輸與秘密／指紋儲存；`App` 的 `TransportSession` 管收發緩衝與統計，兩個 ViewModel 各自決定顯示方式。主頁跳轉沿用現有 `NavigateRequest` 訊息。

**Tech Stack:** .NET 10、WPF、CommunityToolkit.Mvvm、ModernWpfUI、xUnit + NSubstitute；新增 `System.IO.Ports`、`SSH.NET`（只放 `Infrastructure`）。

**Spec:** [docs/superpowers/specs/2026-12-15-terminals-design.md](../specs/2026-12-15-terminals-design.md)

## Global Constraints

- `Core` 不參考 WPF／EF／HTTP／序列埠／SSH 實作；錯誤只帶 key（`Terminal.Error.*`），不帶本地化字串。
- 程式碼 0 警告（`dotnet build` 輸出 `0 Warning(s)`）；協調類別要註解步驟與失敗行為；每個 App 類別只做一件事。
- UI 文字一律走 `Strings.zh-TW.xaml` 與 `Strings.en.xaml` 兩份、key 相同，不寫死。
- 路徑只從 `IAppPaths`；測試只用暫存資料夾，不碰真正的 `Documents\CatToolBox`。
- 設定即改即存，沒有儲存鈕；切換語言不清掉畫面資料。
- 密碼、密語、收發內容不進 log、`settings.json`、例外訊息；密碼用 DPAPI（`DataProtectionScope.CurrentUser`）存於 `secrets\ssh-*`；SSH 密碼預設不記住。
- 字型：兩個新頁的輸出區用 `Consolas, Microsoft JhengHei`（和紀錄頁相同作法），其餘文字微軟正黑體；圖示用 FontAwesome。
- 工作樹裡已有三個與本功能無關的未提交檔（`MatchesView.xaml`、`ClassificationView.xaml`、`TodoListView.xaml`）：每次 commit 都用 `git add -- <路徑>` 與 `git commit -m ... -- <路徑>` 指定檔案，不要 `git add -A`。
- commit 訊息結尾加：`Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`。
- 文件雙語（`docs/*.md` 與 `docs/*.en.md`）同一個變更內更新；`agent.md`、`VERIFY.md` 只有英文。

## Review Focus

1. 一個多位元組 UTF-8 字元、或 `\r\n` 被切在兩個封包之間：不可出現亂碼或多出一列空行（Task 1）。
2. 一個封包塞滿 1 MB 沒有換行：不可變成一列巨大文字拖垮介面（Task 1）。
3. 連線中被對方關閉、序列埠被拔掉、連到不存在的主機：進入 Failed／Disconnected 並帶 key，畫面資料保留，送出被停用，不丟例外（Task 3、4、6）。
4. SSH 主機金鑰與已信任的不同：拒絕連線，且 log 與例外訊息不含密碼（Task 2、5）。
5. HEX 送出欄輸入非法內容（`4G`、奇數位數）：顯示錯誤、不送出、不丟例外（Task 1、7）。

---

### Task 1: Core 傳輸模型與純文字工具

**Files:**
- Create: `src/CatToolBox.Core/Terminals/ITransport.cs`（`TransportKind`、`TransportState`、`TransportStateChange`、`ITransport`）
- Create: `src/CatToolBox.Core/Terminals/TransportOptions.cs`
- Create: `src/CatToolBox.Core/Terminals/LineBuffer.cs`、`HexFormatter.cs`、`LogFilter.cs`
- Test: `tests/CatToolBox.Core.Tests/Terminals/LineBufferTests.cs`、`HexFormatterTests.cs`、`LogFilterTests.cs`

**Interfaces:**
- Produces（其他任務直接使用，名稱與型別以此為準）：
  - `enum TransportKind { Serial, Tcp, Udp, Ssh }`；`enum TransportState { Disconnected, Connecting, Connected, Failed }`
  - `record TransportStateChange(TransportState State, string? ErrorKey)`
  - `interface ITransport : IAsyncDisposable { TransportState State {get;} Task ConnectAsync(CancellationToken ct); Task DisconnectAsync(); Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct); event Action<ReadOnlyMemory<byte>>? DataReceived; event Action<TransportStateChange>? StateChanged; }`
  - `abstract record TransportOptions(TransportKind Kind)` 與子類型：`SerialOptions(string PortName = "", int BaudRate = 115200, int DataBits = 8, SerialParity Parity = None, SerialStopBits StopBits = One, SerialFlow Flow = None)`、`TcpOptions(string Host = "", int Port = 23, int ConnectTimeoutSeconds = 10)`、`UdpOptions(int LocalPort = 0, string RemoteHost = "", int RemotePort = 0)`、`SshOptions(string Host = "", int Port = 22, string User = "", SshAuth Auth = Password, string KeyFilePath = "", int Columns = 120, int Rows = 30)`。Core 自訂 `SerialParity { None, Odd, Even, Mark, Space }`、`SerialStopBits { One, OnePointFive, Two }`、`SerialFlow { None, XOnXOff, RtsCts }`、`SshAuth { Password, KeyFile }`。
  - `record SshCredentials(string? Password, string? Passphrase)`
  - `record TextLine(string Text, byte[] Raw)`；`sealed class LineBuffer { LineBuffer(int maxLineLength = 4096); IReadOnlyList<TextLine> Append(ReadOnlySpan<byte> data); string Pending {get;}; TextLine? Flush(); }`
  - `static class HexFormatter { IEnumerable<string> Dump(ReadOnlySpan<byte> data); bool TryParse(string text, out byte[] bytes); }`
  - `static class LogFilter { bool Matches(string line, string? keyword); }`

- [ ] **Step 1: 寫失敗的測試**（`LineBufferTests`，名稱即規格）
  - `Splits_on_lf_crlf_and_cr`：餵 `"a\nb\r\nc\rd"`，回傳 `a`、`b`、`c`，`Pending == "d"`。
  - `Crlf_split_across_packets_gives_one_line`：先餵 `"a\r"` 再餵 `"\nb\n"`，總共兩列 `a`、`b`，沒有空列。
  - `Multibyte_character_split_across_packets_is_not_garbled`：「貓」的三個位元組分兩次餵，結果 `"貓"` 且沒有 `�`。
  - `Long_line_without_newline_is_cut_at_max_length`：餵 10,000 個 `x`、`maxLineLength: 4096`，回傳列的長度都 ≤ 4096，字元總數不遺失。
  - `Raw_holds_the_bytes_of_the_line_including_terminator`：`"hi\r\n"` 的 `Raw` 為 `68 69 0D 0A`。
  - `Flush_returns_the_pending_text_and_clears_it`。
  - `HexFormatterTests`：`Dump` 對 20 位元組給兩列，第一列 `"41 42 43 ... 00000000"` 之類固定格式——格式定為 `{offset:X8}  {16 個 "XX " 補空白}  {ASCII，不可見字元以 . 表示}`，測試用 `"AB"` 驗證含 `41 42` 與 `AB`；`TryParse("41 42 0D")` 得 `[0x41,0x42,0x0D]`；`TryParse("4G")`、`TryParse("414")` 為 false；`TryParse("")` 為 false。
  - `LogFilterTests`：空關鍵字全部符合；忽略大小寫；不含關鍵字為 false。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.Core.Tests --filter "FullyQualifiedName~Terminals"`，預期編譯失敗（型別不存在）。
- [ ] **Step 3: 實作上述型別。** `LineBuffer` 內用 `System.Text.Decoder`（UTF-8，保留跨封包狀態），並記住「上一個封包以 `\r` 結尾」以吞掉下一個封包開頭的 `\n`；超過 `maxLineLength` 就強制切列。`ITransport` 的錯誤 key 慣例：`Terminal.Error.<Reason>`。
- [ ] **Step 4: 執行同一指令**，預期全部 PASS。
- [ ] **Step 5: Commit**：`feat(core): transport interface, line buffer, hex and filter helpers`

---

### Task 2: Core 設定、ANSI 解析與主機金鑰判斷

**Files:**
- Create: `src/CatToolBox.Core/Terminals/TerminalSettings.cs`、`AnsiParser.cs`、`HostKeyPolicy.cs`、`TerminalAbstractions.cs`
- Modify: `src/CatToolBox.Core/Abstractions/Abstractions.cs`（`AppSettings` 加 `Terminals` 屬性並在 `Normalize()` 裡呼叫其 `Normalize()`）
- Test: `tests/CatToolBox.Core.Tests/Terminals/AnsiParserTests.cs`、`HostKeyPolicyTests.cs`、`TerminalSettingsTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `*Options`。
- Produces：
  - `enum NewLineMode { None, Cr, Lf, CrLf }`；`static byte[] NewLineMode.Bytes()`（擴充方法 `NewLineExtensions.Bytes(this NewLineMode)`）。
  - `record TerminalSettings`：`SerialOptions Serial`、`TcpOptions Tcp`、`UdpOptions Udp`、`SshOptions Ssh`、`TransportKind MonitorKind = Serial`、`TransportKind ConsoleKind = Serial`、`bool ShowTimestamp = true`、`bool AutoScroll = true`、`bool HexView = false`、`NewLineMode NewLine = CrLf`、`int BufferLines = 10_000`、`bool RememberSshPassword = false`、`Normalize()`（`BufferLines` 夾在 1,000–100,000；各埠號夾在 0–65535，`SshOptions.Port`／`TcpOptions.Port` 至少 1；`Columns` 20–500、`Rows` 5–200；列舉值不合法者回預設）。`AppSettings.Terminals` 預設 `new()`。
  - `record AnsiStyle(int? Foreground, int? Background, bool Bold)`（顏色為 0–15 的索引）；`record AnsiRun(string Text, AnsiStyle Style)`；`sealed class AnsiParser { IReadOnlyList<AnsiRun> Feed(string text); }`（有狀態：目前樣式與被切斷的逃逸序列都跨 `Feed` 保留）。
  - `enum HostKeyDecision { Accept, Reject, AskUser }`；`static class HostKeyPolicy { HostKeyDecision Decide(string? knownFingerprint, string presentedFingerprint); }`
  - `interface IKnownHostsStore { string? Find(string host, int port); void Trust(string host, int port, string fingerprint); }`
  - `interface ISshSecretStore { string? Get(string host, int port, string user); void Set(string host, int port, string user, string secret); void Remove(string host, int port, string user); }`
  - `interface IHostKeyPrompt { Task<bool> ConfirmAsync(string host, int port, string fingerprint); }`
  - `interface ITransportFactory { ITransport Create(TransportOptions options, SshCredentials? credentials); }`
  - `interface ISerialPortCatalog { IReadOnlyList<string> ListPorts(); }`

- [ ] **Step 1: 寫失敗的測試**
  - `AnsiParserTests`：`"\e[31mred\e[0m plain"` → 兩個 run，第一個前景 1、第二個預設樣式；`"\e[1;32mok"` → `Bold` 且前景 2；逃逸序列被切成 `"\e[3"` 與 `"1mX"` 兩次 `Feed`，結果仍是前景 1 的 `X`；`"\e[2J\e[Hhi"`（清螢幕、移游標）→ 只輸出 `hi`；孤立的 `\e` 結尾不丟例外。
  - `HostKeyPolicyTests`：沒有已知指紋 → `AskUser`；相同 → `Accept`；不同 → `Reject`。
  - `TerminalSettingsTests`：`BufferLines = 5` 正規化為 1,000；`Tcp.Port = 0` 正規化為 1；預設值符合規格；`AppSettings` 序列化往返後 `Terminals` 內容相同（沿用既有設定測試的作法）。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.Core.Tests --filter "FullyQualifiedName~Terminals"`。
- [ ] **Step 3: 實作。** ANSI 只處理 SGR（`m`）：0 重設、1 粗體、30–37／90–97 前景、40–47／100–107 背景、39／49 預設色；其他 CSI 序列整段吞掉。
- [ ] **Step 4: 執行同一指令加 `dotnet test tests/CatToolBox.Core.Tests`**，全部 PASS（既有設定測試不能壞）。
- [ ] **Step 5: Commit**：`feat(core): terminal settings, ANSI parser and host key policy`

---

### Task 3: TCP 與 UDP 傳輸

**Files:**
- Create: `src/CatToolBox.Infrastructure/Terminals/TcpTransport.cs`、`UdpTransport.cs`
- Test: `tests/CatToolBox.Infrastructure.Tests/Terminals/TcpTransportTests.cs`、`UdpTransportTests.cs`

**Interfaces:**
- Consumes: `ITransport`、`TcpOptions`、`UdpOptions`、`TransportStateChange`。
- Produces: `TcpTransport(TcpOptions options)`、`UdpTransport(UdpOptions options)`（皆實作 `ITransport`）。錯誤 key：`Terminal.Error.ConnectFailed`、`Terminal.Error.Timeout`、`Terminal.Error.Closed`（對方關閉，狀態轉 `Disconnected`，不是 Failed）、`Terminal.Error.PortInUse`（UDP 綁埠失敗）、`Terminal.Error.InvalidAddress`。

- [ ] **Step 1: 寫失敗的測試**（用 `127.0.0.1` 的 `TcpListener`／`UdpClient`，埠號用 0 取得空閒埠）
  - `Tcp_connects_sends_and_receives`：伺服器收到 `"ping"` 後回 `"pong"`，`DataReceived` 收到 `pong`，狀態依序 Connecting → Connected。
  - `Tcp_server_closing_moves_to_Disconnected_with_Closed_key`。
  - `Tcp_connect_to_closed_port_fails_with_ConnectFailed`。
  - `Tcp_connect_can_be_cancelled_while_connecting`：對不可路由位址（`10.255.255.1`）連線並在 200 ms 後取消，狀態回 `Disconnected`，不丟未處理例外。
  - `Send_when_not_connected_throws_InvalidOperationException`。
  - `Udp_receives_datagrams_from_any_sender_including_empty_ones`：空資料報不會讓接收迴圈結束。
  - `Udp_sends_to_the_remote_endpoint`。
  - `Udp_bind_to_a_port_in_use_fails_with_PortInUse`。
  - `Disposing_while_connected_stops_the_receive_loop`（`DisposeAsync` 後不再觸發事件）。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.Infrastructure.Tests --filter "FullyQualifiedName~Terminals"`。
- [ ] **Step 3: 實作。** 各傳輸一個背景接收迴圈；事件在迴圈執行緒觸發；所有 `SocketException`／`IOException`／`ObjectDisposedException` 轉成狀態變更，不外拋；UDP 的「連線」＝綁本機埠。
- [ ] **Step 4: 執行同一指令**，PASS。
- [ ] **Step 5: Commit**：`feat(infra): TCP and UDP transports`

---

### Task 4: Serial 傳輸與 COM 埠清單

**Files:**
- Modify: `src/CatToolBox.Infrastructure/CatToolBox.Infrastructure.csproj`（`dotnet add src/CatToolBox.Infrastructure package System.IO.Ports --version 10.0.14`）
- Create: `src/CatToolBox.Infrastructure/Terminals/SerialTransport.cs`、`SerialPortCatalog.cs`
- Test: `tests/CatToolBox.Infrastructure.Tests/Terminals/SerialTransportTests.cs`

**Interfaces:**
- Consumes: `SerialOptions`、`ITransport`、`ISerialPortCatalog`。
- Produces: `SerialTransport(SerialOptions options)`；`SerialPortCatalog : ISerialPortCatalog`（`SerialPort.GetPortNames()` 排序後回傳，自然排序使 `COM3` 在 `COM10` 之前）。錯誤 key：`Terminal.Error.PortUnavailable`（不存在、被占用、無權限）、`Terminal.Error.DeviceLost`（執行中被拔掉）。

- [ ] **Step 1: 寫失敗的測試**
  - `Opening_a_port_that_does_not_exist_fails_with_PortUnavailable`：`PortName = "COM_DOES_NOT_EXIST"`，狀態 Failed、key 正確、沒有例外外拋。
  - `Empty_port_name_fails_without_touching_the_driver`。
  - `Send_when_not_connected_throws_InvalidOperationException`。
  - `Catalog_sorts_ports_naturally`：把排序邏輯做成 `internal static IEnumerable<string> NaturalSort(IEnumerable<string>)`，餵 `["COM10","COM2","COM1"]` 得 `COM1, COM2, COM10`。
- [ ] **Step 2: 執行確認失敗**。
- [ ] **Step 3: 實作。** 選項對應：`Parity`／`StopBits`／`Flow`（`RtsCts` → `Handshake.RequestToSend`，`XOnXOff` → `XOnXOff`）。接收用 `DataReceived` 事件讀 `BytesToRead`；`ErrorReceived`、`IOException`、`UnauthorizedAccessException` 轉 `DeviceLost`／`PortUnavailable`。真實硬體測試不放進單元測試（`VERIFY.md` 手動項目，見 Task 10）。
- [ ] **Step 4: 執行 `dotnet test tests/CatToolBox.Infrastructure.Tests --filter "FullyQualifiedName~Terminals"`**，PASS。
- [ ] **Step 5: Commit**：`feat(infra): serial transport and port catalog`

---

### Task 5: SSH 傳輸、秘密與指紋儲存、工廠

**Files:**
- Modify: `src/CatToolBox.Infrastructure/CatToolBox.Infrastructure.csproj`（`dotnet add src/CatToolBox.Infrastructure package SSH.NET`，取目前穩定版）
- Modify: `src/CatToolBox.Core/Abstractions/IAppPaths.cs`、`src/CatToolBox.Infrastructure/AppPaths.cs`（加 `TerminalsDirectory` = `Root\terminals`，`EnsureCreated()` 一併建立；同步修改實作 `IAppPaths` 的測試替身若有）
- Create: `src/CatToolBox.Infrastructure/Terminals/SshTransport.cs`、`SshSecretStore.cs`、`KnownHostsStore.cs`、`TransportFactory.cs`
- Modify: `src/CatToolBox.Infrastructure/DependencyInjection.cs`（註冊 `ITransportFactory`、`IKnownHostsStore`、`ISshSecretStore`、`ISerialPortCatalog`；`IHostKeyPrompt` 由 App 註冊）
- Test: `tests/CatToolBox.Infrastructure.Tests/Terminals/SshSecretStoreTests.cs`、`KnownHostsStoreTests.cs`、`TransportFactoryTests.cs`、`AppPathsTests.cs`（補一項）

**Interfaces:**
- Consumes: Task 2 的介面與 `HostKeyPolicy`；沿用 `Apify/JsonFile`（本任務把它從 `internal` 保持 `internal`，同一組件內直接使用）。
- Produces: `SshTransport(SshOptions, SshCredentials?, IKnownHostsStore, IHostKeyPrompt, ILogger<SshTransport>)`；`SshSecretStore(IAppPaths, ILogger<SshSecretStore>)`（檔名 `secrets\ssh-<SHA256(host:port:user) 前 16 碼 hex>`，DPAPI＋Base64）；`KnownHostsStore(IAppPaths, TimeProvider, ILogger<KnownHostsStore>)`（`terminals\known-hosts.json`，格式 `{"host:port": "SHA256:..."}`）；`TransportFactory(IKnownHostsStore, IHostKeyPrompt, ILoggerFactory) : ITransportFactory`。錯誤 key：`Terminal.Error.AuthFailed`、`Terminal.Error.HostKeyChanged`、`Terminal.Error.HostKeyRejected`、`Terminal.Error.KeyFileInvalid`、`Terminal.Error.ConnectFailed`。

- [ ] **Step 1: 寫失敗的測試**
  - `SshSecretStoreTests`：`Set` 後 `Get` 取回原值；磁碟檔內容不含明文密碼；不同 host／user 互不影響；`Remove` 後 `Get` 為 null；檔案內容損毀時 `Get` 回 null 且不丟例外、檔案保留。
  - `KnownHostsStoreTests`：`Trust` 後 `Find` 取回；重新建立 store 仍在；JSON 損毀時 `Find` 回 null，並留下 `.corrupt-*` 副本；寫入失敗（唯讀資料夾）不丟例外。
  - `TransportFactoryTests`：四種 `TransportOptions` 各得到對應的傳輸型別；`SshOptions` 且 `credentials` 為 null、`Auth = Password` 時仍可建立（連線時才報 `AuthFailed`）。
  - `AppPathsTests`：`TerminalsDirectory` 在 `EnsureCreated()` 後存在。
  - SSH 連線流程本身無真伺服器可測：把主機金鑰回呼抽成 `internal static async Task<string?> CheckHostKeyAsync(string host, int port, string fingerprint, IKnownHostsStore store, IHostKeyPrompt prompt)`（回傳錯誤 key 或 null），測試涵蓋：已知且相同 → null；已知不同 → `HostKeyChanged` 且**不呼叫** prompt；未知且使用者同意 → null 並呼叫 `Trust`；未知且使用者拒絕 → `HostKeyRejected` 且不呼叫 `Trust`。
  - `Log_never_contains_the_password`：用記憶體 `ILogger` 收集，對 `SshTransport` 以錯誤密碼連到 `127.0.0.1` 關閉的埠（失敗），所有紀錄訊息都不含密碼字串。
- [ ] **Step 2: 執行確認失敗**。
- [ ] **Step 3: 實作。** `SshTransport.ConnectAsync`：建立 `SshClient`（密碼或 `PrivateKeyFile`＋密語）→ `HostKeyReceived` 事件裡同步等待 `CheckHostKeyAsync`，非 null 則 `e.CanTrust = false` 並記錄 key → `Connect` → `CreateShellStream("xterm", Columns, Rows, 0, 0, 4096)` → 背景讀取；`ErrorOccurred`、串流結束轉狀態。指紋格式為 `SHA256:` + Base64（不含結尾 `=`）。
- [ ] **Step 4: 執行 `dotnet test tests/CatToolBox.Infrastructure.Tests`**，全部 PASS。
- [ ] **Step 5: Commit**：`feat(infra): SSH transport, secret and host key stores, transport factory`

---

### Task 6: TransportSession（兩頁共用的收發緩衝）

**Files:**
- Create: `src/CatToolBox.App/Terminals/TransportSession.cs`、`TerminalRow.cs`
- Test: `tests/CatToolBox.App.Tests/Terminals/FakeTransport.cs`、`TransportSessionTests.cs`

**Interfaces:**
- Consumes: `ITransport`、`ITransportFactory`、`LineBuffer`、`IUiDispatcher`（`Post(Action)`，見 `Services/UiDispatcher.cs`）、`TimeProvider`。
- Produces:
  - `enum RowDirection { Rx, Tx, Info }`；`sealed class TerminalRow(DateTime Time, RowDirection Direction, string Text, byte[] Raw)`（唯讀屬性）。
  - `sealed class TransportSession : ObservableObject, IAsyncDisposable`：`TransportSession(ITransportFactory factory, IUiDispatcher ui, TimeProvider clock, ILogger<TransportSession> logger)`；屬性 `TransportState State`、`string? ErrorKey`、`long RxBytes`、`long TxBytes`、`bool IsConnected`、`ObservableCollection<TerminalRow> Rows`、`int MaxRows`（預設 10,000，可設）、`IReadOnlyList<TerminalRow> History`（完整資料流，上限 1,000,000 列，超過丟最舊）；方法 `Task ConnectAsync(TransportOptions options, SshCredentials? credentials)`、`Task DisconnectAsync()`、`Task SendAsync(byte[] data)`、`void Flush()`（把背景收到的資料整批搬進 `Rows`）、`void Clear()`（只清 `Rows` 與統計，不清 `History`）、`Task SaveAsync(string path, Func<TerminalRow,string> format)`；事件 `Chunk`（`event Action<TerminalRow>?`，每個新列觸發，主控台用它餵 ANSI）。
  - `FakeTransport : ITransport`（測試用）：`Raise(byte[])`、`Raise(TransportState, string?)`、`Sent` 清單。

- [ ] **Step 1: 寫失敗的測試**
  - `Received_bytes_become_rows_only_after_Flush`：背景執行緒呼叫 `Raise` 後 `Rows` 仍空，`Flush()` 後才有列，`RxBytes` 正確。
  - `Rows_are_trimmed_to_MaxRows_but_History_keeps_everything`：`MaxRows = 3`，收 5 列，`Rows.Count == 3` 且是最後三列，`History.Count == 5`。
  - `Send_records_a_Tx_row_and_counts_TxBytes`；`Send_when_not_connected_does_nothing_and_does_not_throw`。
  - `Transport_failure_keeps_rows_and_adds_an_Info_row_with_the_key`：`Raise(Failed, "Terminal.Error.DeviceLost")` 後 `State == Failed`、`ErrorKey` 正確、`IsConnected == false`、舊列還在。
  - `Reconnect_disposes_the_previous_transport`。
  - `Clear_empties_Rows_and_counters_but_not_History`。
  - `SaveAsync_writes_the_whole_history_with_the_given_formatter`（暫存檔）。
  - `Dispose_disconnects_and_ignores_later_events`。
  - `Large_burst_without_newline_arrives_as_bounded_rows`：餵 1 MB 的 `x`，每列長度 ≤ 4096。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.App.Tests --filter "FullyQualifiedName~Terminals"`。
- [ ] **Step 3: 實作。** 背景事件只做兩件事：進 `ConcurrentQueue`、累加位元組統計（`Interlocked`）；`Flush()` 在 UI 執行緒執行：取出佇列 → `LineBuffer` 斷行 → 建立 `TerminalRow` → 進 `History` 與 `Rows`。狀態變更透過 `IUiDispatcher.Post` 轉到 UI 執行緒。測試用的 `IUiDispatcher` 沿用 `AppFixture` 現有的同步版本。
- [ ] **Step 4: 執行同一指令**，PASS。
- [ ] **Step 5: Commit**：`feat(app): transport session shared by the terminal pages`

---

### Task 7: 序列埠監看頁（含頁面註冊與字串）

**Files:**
- Create: `src/CatToolBox.App/ViewModels/Terminals/SerialMonitorViewModel.cs`、`TransportSettingsViewModel.cs`（兩頁共用的「選傳輸＋填設定」，負責讀寫 `TerminalSettings`、COM 埠重新整理）
- Create: `src/CatToolBox.App/Views/Terminals/SerialMonitorView.xaml`（＋`.xaml.cs`）
- Modify: `src/CatToolBox.App/Messages/AppMessages.cs`（`AppPage` 加 `SerialMonitor`、`TextConsole`，放在 `Apify` 之後、`Log` 之前）
- Modify: `MainWindow.xaml`（兩個 `NavigationViewItem`、兩個 `DataTemplate`；圖示 `Microchip` 與 `Terminal`）、`ViewModels/MainViewModel.cs`（建構子加 `SerialMonitorViewModel`、`TextConsoleViewModel`；`CurrentViewModel` 加對應分支）、`Startup/AppHost.cs`（註冊 `TransportSession` 為每頁各一個、兩個 ViewModel、`IHostKeyPrompt`）
- Modify: `Localization/Strings.zh-TW.xaml`、`Strings.en.xaml`
- Test: `tests/CatToolBox.App.Tests/Terminals/SerialMonitorViewModelTests.cs`、`TransportSettingsViewModelTests.cs`；修改 `SettingsAndMainTests.cs` 內以 `MainViewModel` 建構子為基礎的測試輔助

**Interfaces:**
- Consumes: Task 1–6 的所有型別、`ISettingsService`、`ISerialPortCatalog`、`Option<T>` 與 `Choices`（`AppMessages.cs`，為 Serial／TCP／UDP 與換行模式各加一組 `Choices` 清單並納入 `AllKeys()`）。
- Produces: `TransportSettingsViewModel(ISettingsService, ISerialPortCatalog, bool allowSsh, TransportKind initial, Action<TransportKind> kindChanged)`：`Kind`、`Options`（目前表單組出的 `TransportOptions`）、`Ports`、`RefreshPortsCommand`、各欄位屬性；欄位改變即寫回 `TerminalSettings`。`SerialMonitorViewModel(TransportSession session, ISettingsService, ISerialPortCatalog, TimeProvider, IUiDispatcher)`：`Settings`（`TransportSettingsViewModel`）、`VisibleRows`（已套用過濾的 `ICollectionView`）、`FilterText`、`HexView`、`ShowTimestamp`、`AutoScroll`、`SendText`、`SendAsHex`、`SendError`（key 或 null）、`ConnectCommand`、`DisconnectCommand`、`SendCommand`、`ClearCommand`、`SaveCommand`、`Format(TerminalRow) : string`、狀態列文字屬性 `StatusText`。

- [ ] **Step 1: 寫失敗的測試**
  - `Connect_uses_the_options_from_the_form`：用 `FakeTransport` 工廠，填 COM 與鮑率後 `ConnectCommand`，工廠收到的 `SerialOptions` 相符。
  - `Changing_a_field_saves_it_to_settings_at_once`：`ISettingsService.Current.Terminals.Serial.BaudRate` 立即更新。
  - `Monitor_offers_only_serial_tcp_udp`（`Kinds` 不含 `Ssh`）。
  - `Filter_hides_non_matching_rows_but_History_keeps_them`。
  - `Format_switches_between_text_and_hex_and_prefixes_time_and_direction`：`Format` 輸出含 `RX`／`TX`；`ShowTimestamp = false` 時不含時間；`HexView = true` 時含 `41 42`。
  - `Send_as_hex_with_invalid_text_sets_SendError_and_sends_nothing`（`"4G"`、`"414"`）。
  - `Send_appends_the_selected_newline`：`NewLine = CrLf`，送 `"AT"` 得 `41 54 0D 0A`；`HexView` 送出不附換行。
  - `Send_is_disabled_when_not_connected`（`SendCommand.CanExecute == false`）。
  - `Disconnected_after_failure_shows_the_error_text_in_the_current_language`：切換語言後 `StatusText` 跟著變。
  - `Every_new_key_exists_in_both_languages`：沿用 `LocalizationTests` 既有的兩份字典對照測試，不需新寫，只要它通過。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.App.Tests --filter "FullyQualifiedName~Terminals|FullyQualifiedName~Localization"`。
- [ ] **Step 3: 實作 ViewModel 與 View。** 版面照規格的文字草圖；輸出區用 `ListBox`（虛擬化開啟）、`FontFamily="Consolas, Microsoft JhengHei"`；`DispatcherTimer`（50 ms）在頁面載入時啟動、卸載時停止並呼叫 `session.Flush()`；`AutoScroll` 時滾到最後一列；`SaveCommand` 用 `Microsoft.Win32.SaveFileDialog`，檔案寫入走 `session.SaveAsync`。字串 key 前綴：`Nav.SerialMonitor`、`Nav.TextConsole`、`Terminal.*`、`Terminal.Error.*`（每個傳輸錯誤 key 都要有中英文）。`IHostKeyPrompt` 實作 `MessageBoxHostKeyPrompt`（顯示主機、埠、`SHA256:` 指紋，是／否），放 `App/Terminals/`。
- [ ] **Step 4: 執行同一指令加 `dotnet build CatToolBox.slnx`**，PASS 且 `0 Warning(s)`。
- [ ] **Step 5: Commit**：`feat(app): serial monitor page and navigation`

---

### Task 8: 文字主控台頁

**Files:**
- Create: `src/CatToolBox.App/ViewModels/Terminals/TextConsoleViewModel.cs`
- Create: `src/CatToolBox.App/Views/Terminals/TextConsoleView.xaml`（＋`.xaml.cs`）、`src/CatToolBox.App/Terminals/ConsoleDocument.cs`
- Modify: `Strings.*.xaml`（`Terminal.Console.*`、`Terminal.Ssh.*`、`Terminal.HostKey.*`）
- Test: `tests/CatToolBox.App.Tests/Terminals/TextConsoleViewModelTests.cs`、`ConsoleDocumentTests.cs`

**Interfaces:**
- Consumes: `TransportSession`、`AnsiParser`、`TransportSettingsViewModel`（`allowSsh: true`）、`ISshSecretStore`、`SshCredentials`。
- Produces: `ConsoleDocument`：`Append(RowDirection direction, string text)` 把文字經 `AnsiParser` 轉成 `ObservableCollection<ConsoleLine>`（每列含 `IReadOnlyList<AnsiRun>`），遵守 `MaxLines`；`ConsoleViewModel` 之外的邏輯都在此類。`TextConsoleViewModel(TransportSession, ISettingsService, ISerialPortCatalog, ISshSecretStore, IUiDispatcher)`：`Settings`、`Document`、`InputText`、`HistoryUpCommand`／`HistoryDownCommand`、`SubmitCommand`、`SendCtrlCCommand`、`Password`、`Passphrase`、`RememberPassword`、`ConnectCommand`、`DisconnectCommand`、`Kinds`（含 `Ssh`）。

- [ ] **Step 1: 寫失敗的測試**
  - `ConsoleDocumentTests`：`"\e[31mred\e[0m x"` 產生兩個帶樣式的 run；超過 `MaxLines` 丟掉最舊列；未結尾的列（提示字元 `$ `）會顯示在最後一列並在後續資料到來時接續；Tx 回顯不重複加入（主控台不自己回顯，只顯示遠端回傳，除非設定「本地回顯」——此版不提供，測試只確認 Tx 列不進文件）。
  - `Submit_sends_text_plus_newline_and_clears_input`；`Submit_with_empty_input_still_sends_the_newline`。
  - `History_up_down_walks_previous_commands_and_stops_at_the_ends`；`History_keeps_at_most_200_entries`。
  - `Ctrl_c_sends_0x03`。
  - `Ssh_connect_passes_the_password_to_the_factory_and_does_not_store_it_by_default`：`RememberPassword = false` 時 `ISshSecretStore.Set` 未被呼叫、設定檔內容不含密碼。
  - `Ssh_connect_with_remember_stores_the_password_in_the_secret_store_and_prefills_next_time`。
  - `Console_offers_all_four_kinds`。
- [ ] **Step 2: 執行確認失敗**。
- [ ] **Step 3: 實作。** 輸入列 `KeyBinding`：Enter→`SubmitCommand`、Up／Down→歷史、Ctrl+C（輸入框無選取文字時）→`SendCtrlCCommand`。SSH 設定區只在 `Kind == Ssh` 時顯示；密碼欄用 `PasswordBox`，`PasswordBox` 不支援綁定，於 code-behind 把值寫入 ViewModel 的 `Password`（不寫進任何持久化欄位）。輸出區同樣 `Consolas, Microsoft JhengHei`。
- [ ] **Step 4: 執行 `dotnet test tests/CatToolBox.App.Tests` 與 `dotnet build CatToolBox.slnx`**，PASS 且 0 警告。
- [ ] **Step 5: Commit**：`feat(app): text console page with ANSI colours and SSH login`

---

### Task 9: 主頁快速前往（統計卡片右方）

**Files:**
- Modify: `src/CatToolBox.App/ViewModels/HomeViewModel.cs`、`src/CatToolBox.App/Views/HomeView.xaml`、`Strings.*.xaml`
- Test: `tests/CatToolBox.App.Tests/HomeViewModelTests.cs`

**Interfaces:**
- Consumes: `NavigateRequest(AppPage)`、`IMessenger`（`HomeViewModel` 已持有；不改建構子，所以 `ApifyHarness.CreateHome` 不用動）。
- Produces: `HomeViewModel.OpenPageCommand`（`[RelayCommand] void OpenPage(AppPage page)`，送出 `NavigateRequest(page)`）。字串 key：`Home.Go.Todos`、`Home.Go.TodosHint`、`Home.Go.Apify`、`Home.Go.ApifyHint`、`Home.Go.SerialMonitor`、`Home.Go.SerialMonitorHint`、`Home.Go.TextConsole`、`Home.Go.TextConsoleHint`。

- [ ] **Step 1: 寫失敗的測試**（加在 `HomeViewModelTests`）
  - `OpenPage_sends_a_NavigateRequest_for_that_page`：對 `Todos`、`Apify`、`SerialMonitor`、`TextConsole` 各執行 `OpenPageCommand`，`_f.Messenger` 的接收者收到對應 `Page`。
  - `Navigate_request_changes_the_current_page`（`SettingsAndMainTests` 已有 `MainViewModel` 範例的就沿用，補上 `SerialMonitor`、`TextConsole` 兩頁，且 `CurrentViewModel` 回對應 ViewModel）。
- [ ] **Step 2: 執行確認失敗**：`dotnet test tests/CatToolBox.App.Tests --filter "FullyQualifiedName~Home|FullyQualifiedName~SettingsAndMain"`。
- [ ] **Step 3: 實作。** `HomeView.xaml` 把現有統計卡片的 `UniformGrid` 包進一個兩欄 `Grid`（左 `3*` 放兩張統計卡片，右 `2*` 放快速前往，兩欄間距 16）；右欄是 `UniformGrid Columns="2" Rows="2"`，每格是 `Button`（圓角底色沿用 `StatCard` 的 `SystemControlBackgroundListLowBrush`、`HorizontalContentAlignment="Stretch"`、`Margin="4"`、`Command="{Binding OpenPageCommand}"`、`CommandParameter="{x:Static msg:AppPage.X}"`、`ToolTip="{l:Tr Home.Go.XHint}"`），內容為圖示（`c:FaIcon`）加名稱（`Home.Go.X`）；補 `xmlns:msg`。不另加標題，所以 `Home.Go.Title` 不需要。Tab 可聚焦、Enter 觸發為 `Button` 預設行為。視窗最小寬 820 時文字用 `TextTrimming="CharacterEllipsis"`，不可擠壞版面（冒煙截圖確認）。
- [ ] **Step 4: 執行同一指令加 `dotnet build CatToolBox.slnx`**，PASS 且 0 警告。
- [ ] **Step 5: Commit**：`feat(app): quick-launch cards on the home page`

---

### Task 10: 冒煙測試、文件與驗收

**Files:**
- Modify: `src/CatToolBox.App/Diagnostics/SmokeRunner.cs`
- Modify: `docs/architecture.md`／`.en.md`、`docs/test-cases.md`／`.en.md`、`docs/changelog.md`／`.en.md`、`docs/README.md`／`.en.md`、`README.md`／`README.en.md`、`agent.md`、`VERIFY.md`

**Interfaces:**
- Consumes: 前九項任務完成後的整個 App。
- Produces: 冒煙與文件，無新介面。

- [ ] **Step 1: 改冒煙測試。** `CheckLanguageSwitchAsync` 的 `expectations` 側邊欄清單加入「Serial monitor／Text console」與「序列埠監看／文字主控台」（順序＝側邊欄順序：Home、Todos、Categories & sources、Post alerts、Serial monitor、Text console、Log、Settings）；導覽同步檢查（TC-SMOKE-11）項目數由 4 改 6；新增一段：在主頁依序點四顆快速前往按鈕，每次斷言 `MainViewModel.CurrentPage` 為對應頁並把側邊欄選取同步，最後回到 Home。
- [ ] **Step 2: 執行冒煙**：`dotnet run --project src/CatToolBox.App -- --smoke`（沿用 `VERIFY.md` 的指令與輸出資料夾），預期結束碼 0，所有 TC-SMOKE 項目通過，截圖含兩個新頁；TC-SMOKE-08（字型）通過代表輸出區的 `Consolas, Microsoft JhengHei` 沒被誤判。
- [ ] **Step 3: 更新文件（中英同步）。**
  - `architecture`：新類別表（`ITransport`、四個傳輸、`TransportSession`、兩個 ViewModel、儲存類別）、資料位置表加 `terminals\known-hosts.json`、`secrets\ssh-*`、`settings.json` 的 `Terminals` 區段，並加一張傳輸層的 mermaid 圖。
  - `test-cases`：新增 TC-TERM 系列（行緩衝、HEX、過濾、ANSI、各傳輸、主機金鑰、密碼不外洩、主頁跳轉）與對應 TC-SMOKE 新項目，編號與測試名稱對應。
  - `changelog`：新增本次功能條目；**不改版本號**（`Directory.Build.props` 由擁有者決定何時升版）。
  - `README`／`docs/README`：功能列表加兩頁與四種傳輸、主頁快速前往。
  - `agent.md`：字型規則改為「紀錄、序列埠監看、文字主控台頁的輸出區用 Consolas（中文回退微軟正黑體）」，並在 Where to change things 的「Screen」之後補一行「Transport → `ITransport` 實作、`TransportFactory`、`Choices`、字串 key」。
  - `VERIFY.md`：加手動項目——接真實序列埠（或 USB 序列轉接器的迴路線）收發、拔掉裝置、連真實 SSH 主機（首次指紋確認、指紋改變被拒絕、密碼不在 log 與 `settings.json`）。
- [ ] **Step 4: 全面驗證。** `dotnet build CatToolBox.slnx -c Release`（預期 `0 Warning(s)`、`0 Error(s)`）與 `dotnet test CatToolBox.slnx`（預期全部通過），再次執行冒煙；`git status` 確認只有本功能的檔案，以及原本就有的三個未提交檔。
- [ ] **Step 5: Commit**：`docs: terminals in architecture, test cases, changelog and verification`
