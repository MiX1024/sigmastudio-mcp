# ADAU1452（Sigma300）适配说明与使用指南

本文档记录 `sigmastudio-mcp` 对 **ADAU1452 + SigmaStudio 4.7（经典版）** 的适配结果、实测证据、使用方法和当前限制。

- 适配验证时间：2026-12-27
- 本机 SigmaStudio：`D:\APPS\SigmaStudio 4.7`（4.7.0.1831）
- 验证工程：`D:\AI\sigmastudio\hil\adau1452-test.hil.dspproj`（从你的 `adau1452 qcc3084 tas6424e 6CH.dspproj` 复制，原工程未改动）
- 硬件状态：USBi + ADAU1452 + 测试声卡 `usb uac` 已接入；离线与硬件两部分均已验证（下载、DSP 参数回读、UAC 音频回环）

## 一句话结论

原仓库已经可以把 **ADAU1452 工程** 作为 MCP 的 live 目标：能读完整 39 个 block / 52 条连线、按重复索引读写参数、改名、增删连线（pin 索引已修正）、编译和导出；无硬件时不依赖 USBi 也能完成上述工作，并且已在真实 USBi + ADAU1452 + `usb uac` 上验证 `sigma_download`、DSP 参数回读和音频回环。

## 本次适配做了什么

| 模块 | 改动 |
|---|---|
| `SigmaStudioExportReader` | 支持多 IC 的 `*_NetList.xml`；解析 4.7 的 `<Description>` 控件表，包括反引号子控件（`Gain`max`、`Frequency`lock`）和按 `;` 分组的重复控制（如 4 段 EQ）；控制项带 `algorithmIndex` / `repeatIndex`，重复项生成唯一 `controlId`（`ctrl_q_r0`、`ctrl_q_r1`…） |
| Pin 映射 | 导出图的 `P<n>` 保留在 `pin.index` 中；发给 SigmaStudioServer 的 `CONNECT_OBJECT` / `DISCONNECT_OBJECT` 使用“同方向、按 P 排序后的 0 基序号”（P1/P3 输入 → 0/1；P2/P4 输出 → 0/1）。原实现 `P<n>-1` 对单通道 ADAU1701 成立，对多通道 ADAU1452 会错位 |
| 控件读写 | 按导出的真实 GUI 名称读写；重复控件用 `controlId` 区分。读取失败（如枚举 `slewType`）标记 `updateMode=readback-unavailable`，拒绝写入，避免把 WCF 通道打挂后状态不确定 |
| WCF 稳定性 | 任意服务端调用异常后自动丢弃旧 proxy，下次重建；加载后调用 `SET_LOGGING_MODE(true)`，把 SigmaStudio 弹窗改为日志，避免模态对话框卡死 WCF 管道 |
| 导出流程 | SigmaStudio 4.7 只有 `COMPILE` 成功后导出才是权威数据（无需硬件）。适配器在“有未保存结构改动”或首次导出被拒绝时自动先 `COMPILE` 再导出，并在 graph warnings 中标记 `EXPORT_REQUIRED_COMPILE`；已确认改名后不编译直接导出会返回 true 但内容还是旧名字 |
| `project.open` | 对“已在 SigmaStudio 中打开的文件”做幂等处理（UI Automation 检测当前活动工程），避免弹出 “Selected File is currently Open” 并卡 30 秒超时 |
| 改名 | `block.rename` 已实现：`SET_OBJECT_PROPERTY("setName", 旧名, 新名)`，实测 `Inv1_9` ↔ `Inv1_9x` 在导出 NetList 中生效 |
| 输出块 | 4.7 导出 XML 不含 Output 的模块元数据；图解析器合成官方脚本里的 `SelectedChannel` 控件，可实时读取；**只读**（`write-unsupported`），因为写入非法通道值会触发 SigmaStudio 模态错误框 |
| 目录 | 新增 `data/catalog/adau1452/catalog.json`（17 个块，带来源），Host 自动合并 `data/catalog/*/catalog.json`；新增 `sigmastudio://catalog/adau1452` 资源 |
| UI 观察 | 缓存 SigmaStudio 窗口和状态栏 AutomationElement，快照从每次约 12 秒降到首次约 7 秒、之后毫秒级 |
| 测试 | 新增 ADAU1452 解析/引脚/目录/重复控件单测，以及可选 HIL 测试；HIL 测试串行执行，避免争抢单一 SigmaStudio 管道 |

## 离线实测结果（无硬件）

- `sigma_graph_get({"refresh":"live"})`：`chip=ADAU1452`、`sampleRateHz=96000`、**39 blocks / 52 connections**；其中 9 个块（Input/Output/GPO/Logic/…）在 NetList 中存在但 schematic XML 无 Module，已正确保留，控件为空或合成。
- 控件：
  - `Single 1`（`adau1452.hw_gain`）：`Gain` -16 → -12 → -16 读写/回读成功；`Gain`max`、`Gain`min`、`Gain`res` 可读。
  - `Mid Filter1_2`：64 个控件 = 4 段 × 16 个；`ctrl_q_r2` 16 → 15 → 16 写入并回读成功；直接用 `Q` 会返回 `CONTROL_AMBIGUOUS` 并列出候选 `controlId`。
  - `Level1.Units` 字符串 `dB` ↔ `Linear` 成功；`Inv1_3.OnOff` 布尔 true/false 成功；`RMS Table1.Coefficients` 可读为 32 元素数组（数组写入未测）。
  - `slewType`（`ADICtrls.SlewType` 枚举，如 `Exponential2`）：`GET_OBJECT_PROPERTY` 会让 4.7 的 WCF 通道报错（管道结束），已标记只读/不可回读；写入未实现。
- 连接：`Mid Filter1_2` 输出 P4 → `Single 1_5` 输入 P3 的删除/恢复成功，pin 由图中的 P 索引映射为服务器序号 1/1；刷新后仍为 52 条连接，连接 ID 不变。事务内 remove+add 成功；带“不存在的 block”失败时回滚成功，前后 fingerprint 一致。
- 改名：`Inv1_9` → `Inv1_9x` → `Inv1_9`，刷新后导出 NetList 的 `cell` 属性随之变化。
- 离线编译/导出：`COMPILE` 成功；导出生成 `test_NetList.xml`、`test.xml`、`test.params`、头文件和 buffer。首次打开未编译时直接导出会被拒绝（适配器会自动编译后重试）。
- 状态栏：`Ready: Compiled` → `ReadyCompiled`；`Active: Downloaded` → `ActiveDownloaded`。无硬件时编译后可能显示 `Compiled, Comms Failed`，归一化为 `ReadyCompiled`；只有 `sigma_download` 在同一 designRevision 上成功后 `readyForMeasurement` 才会为 true。
- 安装发现：Bridge 不带参数启动时通过 Windows 卸载注册表自动找到 `D:\APPS\SigmaStudio 4.7\Analog.SigmaStudioServer.dll`。
- 测试：非 HIL 单测全部通过；HIL（`SIGMASTUDIO_MCP_HIL=1`、`SIGMASTUDIO_MCP_HIL_ADAU1452=1`、`SIGMASTUDIO_MCP_HIL_MUTATION=1`，写入值用 `-12`）9/9 通过。

## 硬件实测（2026-12-27，USBi + ADAU1452 + usb uac）

- `sigma_download` 通过 MCP 下载成功：`Active: Downloaded`，`readyForMeasurement=true`；SigmaStudio 重启后 Bridge 现在会自动重建 proxy 并重试一次，单次 `sigma_download` 在 7.79 秒内完成重连、编译、下载。
- 硬件参数回读：`Single 1` 的 HW-Gain 目标在 DSP 地址 122，原值 `0.7943282`（-2 dB）；MCP 写 -12 后读回 `0.2511886`；恢复 -2 后读回 `0.7943282`，证明控制写入确实到达 DSP。
- 端到端音频回环（PC 播放到 `usb uac` → ADAU1452 输入 → DSP → 输出 40/41 → `usb uac` 采集）：1 kHz 测试音只在播放时出现；主增益 -30 dB 时采集 1 kHz 幅度 0.000088（-81.2 dB），-2 dB 时 0.001851（-54.7 dB），提升 26.5 dB（增益变化 28 dB）。
- 分支定位（主增益固定在 -20 dB）：把 `Single 1_7.Gain` 降低 20 dB 后采集 1 kHz 从 -74.3 dB 降到 -92.3 dB；降低 `Single 1_2` / `Single 1_5` 则无变化。说明输出 40/41 在 `Single 1_7`（低音）分支上；这与输出块 `SelectedChannel` 读到的 左低音 35 / 右低音 36、左中低音 27 / 右中低音 28 结合“物理通道号=读数+5”相吻合（+5 偏移是观察，不是软件确认）。
- 重复控件硬件验证：`Mid Filter1_4` 第 2 段（`ctrl_gain_r1`）在 200 Hz 测试音下，把 Gain 从 0 调到 +6 后采集 200 Hz 从 0.001203 升到 0.002857（+7.5 dB）；`ctrl_boost_r1` 对该段/类型无影响。
- 所有被修改的控件均已恢复原值；测试没有显式调用 `sigma_project_save`（工程文件时间戳在 14:28:44 有更新，可能是你或 SigmaStudio 的保存，详见硬件实测记录）；`readyForMeasurement` 保持 true。`sigma_deploy` 未单独调用（已验证 `sigma_download`）；耳机 32/33 未在软件中采集。

## 尚未验证 / 已知限制

1. **硬件路径**：`sigma_download` 已在真实 USBi + ADAU1452 上验证；`sigma_deploy` 未单独调用（它会额外调用 LINK）。输出 40/41 已通过 `usb uac` 回环测量；耳机 32/33 未在软件中采集。
2. **`block.add`**：live 适配器仍返回 `AUTOMATION_UNVERIFIED`（尚未实现“插入 cell + addAlgorithm”的可靠路径）。`block.remove` 已接 `REMOVE_OBJECT`，但未在 ADAU1452 上验证。
3. **输出 `SelectedChannel`**：只能读，MCP 写入被拒绝；写入不合法通道会弹 SigmaStudio 错误框（Bridge 已开启日志模式抑制弹窗，但合法取值范围未验证），改输出路由请先在 GUI 里做或后续补校验。
4. **Input / Logic / GPO / Signal Mixer / Loudness Ext**：4.7 导出没有可用控件表，MCP 暂时不暴露其控件；可用 `sigma_property_probe_get_control_value` 在 GUI 已知名称时探测。
5. **连接新增的范围**：导出 NetList 只包含“已有连线”的 pin，所以 `connection.add` 目前只能在图中已出现的 pin 之间连；从未连过的 pin 需要额外的 pin 模板（尚未实现）。
6. **单段电平检测块输出**：`Level1` / `Level1_2` 作为源进行断开时，试了多个 pin 序号均失败（其它类型块均正常）；需要时可进一步逆向/绕过。
7. **HW Gain 量化**：`Gain (HW slew)` 有些值会被 SigmaStudio 内部量化（例如 0.5 在某种状态下回读为 0；-12 回读为 -12）。MCP 发现回读不一致会报错并尝试回滚；请用能回读一致的目标值，HIL 示例使用 `-12`（原默认 `0.25` 在 ADAU1452 上可能不成立）。
8. **数组写入与枚举写入**：`RMS Table1.Coefficients` 只验证了读取；`slewType` 只读展示。
9. **新建 ADAU1452 工程**：live 的 `sigma_project_create` 仍只是 `NEW_PROJECT`，仓库尚无 ADAU1452 模板；请准备一个模板 `.dspproj` 后用 `sigma_project_open` 打开。
10. **多 IC 混合工程**：解析器支持多个 `<IC>`，但当前工程只有 1 个已填充音频 IC；混合 IC 工程需另行验证。
11. **Host 诊断**：`sigma_diagnostics` 里的 `sigmaStudioServerPath` 来自配置，不反映 Bridge 的注册表发现结果（Bridge 自己可以自动发现）。
12. **`sigma_link`**：单纯 `LINK` 会弹出 Link 窗口且不代表编译成功；请用 `sigma_compile`，`refresh=compile` 已改为只调用 `COMPILE`。

## 本机运行步骤

### 0. 环境

- .NET 8 SDK：本机原来只有运行时，已安装到 `D:\AI\sigmastudio\.dotnet`（`dotnet-install.ps1` 安装的 8.0.428）。也可用你自己的 .NET 8 SDK。
- NuGet 源 `https://api.nuget.org/v3/index.json` 已添加；`System.Text.Json` 已在 `Directory.Packages.props` 升到 `10.0.16`（否则 NuGet 审计漏洞警告会被 `TreatWarningsAsErrors` 变成编译错误）。

### 1. 构建与单测

```powershell
$dotnet = 'D:\AI\sigmastudio\.dotnet\dotnet.exe'
& $dotnet build D:\AI\sigmastudio\sigmastudio-mcp\SigmaStudioMcp.sln -c Release
& $dotnet test  D:\AI\sigmastudio\sigmastudio-mcp\SigmaStudioMcp.sln -c Release --no-build
```

### 2. 打开 SigmaStudio（可直接先打开你的工程）

```powershell
Start-Process 'D:\APPS\SigmaStudio 4.7\SStudio.exe' `
  -ArgumentList '"D:\AI\sigmastudio\adau1452 qcc3084 tas6424e 6CH.dspproj"'
```

或者保持 SigmaStudio 空着启动，再由 MCP 调 `sigma_project_open`。

### 3. 启动 Bridge（.NET Framework 4.8，必须与 SigmaStudio 同一用户/权限）

```powershell
& 'D:\AI\sigmastudio\sigmastudio-mcp\src\SigmaStudio.Bridge\bin\Release\net48\SigmaStudio.Bridge.exe'
```

不带参数时通过注册表自动发现 4.7 安装；也可显式指定：

```powershell
& '...\SigmaStudio.Bridge.exe' `
  --sigmaStudioServerPath="D:\APPS\SigmaStudio 4.7\Analog.SigmaStudioServer.dll" `
  --sigmaStudioInstallPath="D:\APPS\SigmaStudio 4.7"
```

### 4. 启动 MCP Host（Bridge 后端）

```powershell
$env:SigmaStudio__Backend = 'Bridge'
$env:SigmaStudio__AllowedProjectRoots__0 = 'D:\AI\sigmastudio'
$env:SigmaStudio__SigmaStudioInstallPath = 'D:\APPS\SigmaStudio 4.7'
$env:SigmaStudio__SigmaStudioServerPath = 'D:\APPS\SigmaStudio 4.7\Analog.SigmaStudioServer.dll'
& 'D:\AI\sigmastudio\.dotnet\dotnet.exe' run `
  --project D:\AI\sigmastudio\sigmastudio-mcp\src\SigmaStudio.Mcp.Host -c Release
```

- Health：`http://127.0.0.1:8766/health`
- MCP：`http://127.0.0.1:8766/mcp`（Streamable HTTP，无状态；仅回环）
- 不设置 `SigmaStudio__Backend=Bridge` 时默认 `InMemory`，不需要 SigmaStudio。

### 5. MCP 调用顺序（推荐）

1. `sigma_status`
2. `sigma_project_open`（如果 SigmaStudio 已经打开了该文件，会幂等返回 `alreadyOpen: true`，不会弹已打开警告框）
3. `sigma_graph_get({"refresh":"live"})`；需要确保最新可导出状态时可用 `{"refresh":"compile"}`
4. `sigma_block_get(block="Single 1", refreshControls=true)`；重复控件用 `controlId`（如 `ctrl_q_r2`）
5. `sigma_block_set_control` / `sigma_block_set_controls`（带当前 `designRevision` 和新 `mutationId`；成功以实时回读为准）
6. 结构修改/改名/连线后重新 `sigma_graph_get({"refresh":"live"})`，必要时 `sigma_graph_validate`
7. 硬件已接入时调用 `sigma_download`（已验证）或 `sigma_deploy`；本次硬件测试使用 `sigma_download`

### 6. HIL 测试

```powershell
$env:SIGMASTUDIO_MCP_HIL = '1'
$env:SIGMASTUDIO_MCP_HIL_ADAU1452 = '1'
$env:SIGMASTUDIO_MCP_HIL_MUTATION = '1'
$env:SIGMASTUDIO_MCP_HIL_PROJECT = 'D:\AI\sigmastudio\hil\adau1452-test.hil.dspproj'
$env:SIGMASTUDIO_MCP_HIL_OBJECT = 'Single 1'
$env:SIGMASTUDIO_MCP_HIL_CONTROL = 'Gain'
$env:SIGMASTUDIO_MCP_HIL_NEW_VALUE = '-12'
& 'D:\AI\sigmastudio\.dotnet\dotnet.exe' test `
  D:\AI\sigmastudio\sigmastudio-mcp\tests\SigmaStudio.IntegrationTests `
  -c Release --no-build --filter "Category=HIL"
```

注意：测试前 SigmaStudio 已打开 `adau1452-test.hil.dspproj`，Bridge 已启动；测试不保存工程。`0.25` 是仓库原有默认值，在 ADAU1452 的 HW Gain 上可能回读不一致导致测试失败；用 `-12` 已验证通过。

## 需要你确认 / 后续可做

- 目前已验证：下载、DSP 参数回读、`usb uac` 回环下的主增益/分支增益/EQ 重复控件；所有控件已恢复原值，`readyForMeasurement=true`。
- 请实际听一下 32/33 耳机输出：测试期间曾短暂降低/恢复 `Single 1` 和分支增益，若你听到相应变化，说明耳机分支也受控（我只直接采集了 40/41 → usb uac）。
- 可选后续：验证 `block.add` / `block.remove`（需要可丢弃模板工程）；确认 `SelectedChannel` 的合法取值规则后把它从只读升级为可写；对 32/33 耳机分支做独立测量。
- 当前输出 `SelectedChannel` 读到 1/6/27/28/35/36，物理 32/33、40/41 与读数可能存在 +5 偏移；这一点需要你确认硬件通道表。


## 参考

- 硬件实测记录：[docs/research/adau1452-hardware-verification.md](research/adau1452-hardware-verification.md)

- 详细英文技术说明：[docs/adau1452.md](adau1452.md)
- ADR：[docs/adr/ADR-0009-adau1452-sigma300-support.md](adr/ADR-0009-adau1452-sigma300-support.md)
- 本机实测记录：[docs/research/adau1452-runtime-findings.md](research/adau1452-runtime-findings.md)
- ADI Wiki: [SigmaStudioServer](https://wiki.analog.com/resources/tools-software/sigmastudio/usingsigmastudio/scripting/server)、[Export System Files](https://wiki.analog.com/resources/tools-software/sigmastudiov2/specifications/systemfiles)、[IScripted](https://wiki.analog.com/resources/tools-software/sigmastudio/usingsigmastudio/scripting/iscripted)
- GitHub 参考：`MiX1024/adau1452-esp32-controller`、`mzulus/ESP32_ADAU1452_RAM_Loader`、`blus-audio/sigmadsp`
