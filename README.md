# SigmaStudio MCP Server — ADAU1452 / Sigma300 fork

A local, Windows-only **MCP control plane for classic SigmaStudio 4.7**, focused on **ADAU1452 (Sigma300)** while keeping the original ADAU1701 support.

This repository is a fork of [kolosmile/sigmastudio-mcp](https://github.com/kolosmile/sigmastudio-mcp), maintained by [@MiX1024](https://github.com/MiX1024). The upstream project is a local SigmaStudio ADAU1701 MCP server and Windows Bridge; this fork adds ADAU1452 support, repeat-aware control handling, pin-ordinal mapping, Bridge resilience, a 17-block ADAU1452 catalog, hardware validation and additional tests.

> **Scope:** MCP tools control an already-open SigmaStudio project through the official `Analog.SigmaStudioServer.dll`; they do not edit `.dspproj` files directly. The proprietary ADI DLL is **not** included in this repository.

---

## Why this fork?

- **ADAU1452 live graph support** — multi-IC `*_NetList.xml` parsing, schematic/description controls, deterministic block/connection IDs.
- **Repeat-aware controls** — unique `controlId`s such as `ctrl_q_r2` for per-band/per-repeat EQ values, with live readback and safety gates.
- **Correct pin mapping** — exported `P<n>` pins are translated to SigmaStudioServer's direction-relative pin ordinals for connection edits.
- **Hardware-validated Bridge** — auto-discovery of the SigmaStudio 4.7 installation, stale-WCF-pipe retry after a SigmaStudio restart, dialog suppression, idempotent project open, cached UI observation.
- **ADAU1452 catalog and tests** — 17 documented blocks plus export, control, catalog and HIL tests.
- **Field-tested** — live export, rename, connection editing, transactions/rollback, compile/export, download to a USBi + ADAU1452 and UAC audio loopback were verified on 2026-12-27.

---

## Architecture

```
MCP client ──Streamable HTTP──> SigmaStudio.Mcp.Host (net8.0, 127.0.0.1:8766)
                                      │
                                      ├─ InMemory backend (safe demo, no SigmaStudio)
                                      └─ Named pipe ─> SigmaStudio.Bridge (net48)
                                                            │
                                                            └─ Analog.SigmaStudioServer.dll
                                                                 (WCF) ─> SigmaStudio 4.7 GUI
```

| Project | Responsibility |
|---|---|
| `SigmaStudio.Mcp.Host` | Streamable HTTP MCP server; 36 tools and catalog resources; loopback-only binding; Host/Origin validation |
| `SigmaStudio.Bridge` | Windows `net48` bridge: named-pipe IPC, STA dispatcher, UI Automation observation, `SigmaStudioServer` WCF loading |
| `SigmaStudio.Core` | Revisions, mutation guard, locking, path policy, in-memory backend, control/transaction semantics |
| `SigmaStudio.Graph` | Tolerant export parser; ADAU1452 NetList/schematic normalization; pin mapping |
| `SigmaStudio.Catalog` | Provenance-bearing offline catalogs for ADAU1701 and ADAU1452 |
| `SigmaStudio.Cli` | Diagnostic helpers (`doctor`, `ui-dump`) |
| `SigmaStudio.Contracts` | Shared DTOs and tool contracts |

---

## Requirements

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (the solution builds on `net8.0`; `.NET 10` is not required)
- .NET Framework 4.8 for the `net48` Bridge (Windows normally has it; build tools may be needed)
- **SigmaStudio 4.7** installed locally (validated with 4.7.0.1831 / server DLL 4.7.0.1827)
- Optional: USBi + ADAU1452 target for download/measurement; `usb uac` or another loopback for audio checks
- Optional: PowerShell 7 for convenience

---

## Build and test

```powershell
dotnet restore SigmaStudioMcp.sln
dotnet build SigmaStudioMcp.sln -c Release
dotnet test SigmaStudioMcp.sln -c Release
```

At the time of writing the non-HIL suite is **44/44 passing**. Hardware-in-the-loop (HIL) tests are opt-in and were run **9/9** against a USBi + ADAU1452; see [docs/testing.md](docs/testing.md). Structural and Capture HIL tests are separately gated with `SIGMASTUDIO_MCP_HIL_STRUCTURAL` / `SIGMASTUDIO_MCP_HIL_CAPTURE`.

---

## Quick start

### 1. In-memory demo (no SigmaStudio, no hardware)

```powershell
dotnet run --project src/SigmaStudio.Mcp.Host -c Release
```

The Host defaults to the `InMemory` backend and listens only on loopback:

- Health: `http://127.0.0.1:8766/health`
- MCP (Streamable HTTP, stateless): `http://127.0.0.1:8766/mcp`

Point any Streamable HTTP MCP client at the `/mcp` URL. With the default configuration the allowed project root is the Host's current working directory; set `SigmaStudio__AllowedProjectRoots__0` to choose another root.

### 2. Live SigmaStudio 4.7 + ADAU1452

**Start the Bridge** (separate terminal). It finds SigmaStudio through the Windows uninstall registry or the default install location; explicit paths are optional:

```powershell
dotnet build src/SigmaStudio.Bridge -c Release -f net48
& .\src\SigmaStudio.Bridge\bin\Release\net48\SigmaStudio.Bridge.exe
# Optional explicit paths:
#   --sigmaStudioInstallPath="C:\Program Files\Analog Devices\SigmaStudio 4.7"
#   --sigmaStudioServerPath="C:\Program Files\Analog Devices\SigmaStudio 4.7\Analog.SigmaStudioServer.dll"
#   --pipe="SigmaStudioMcp.<your-user-hash>"
```

**Start the Host in Bridge mode** (second terminal):

```powershell
$env:SigmaStudio__Backend = 'Bridge'
$env:SigmaStudio__AllowedProjectRoots__0 = 'C:\path\to\your\projects'
$env:SigmaStudio__SigmaStudioInstallPath = 'C:\Program Files\Analog Devices\SigmaStudio 4.7'
dotnet run --project src/SigmaStudio.Mcp.Host -c Release
```

If you override `--pipe` on the Bridge, set the same value in `SigmaStudio__BridgePipeName` for the Host.

**Then:**

1. Open the `.dspproj` in SigmaStudio 4.7 (or use `sigma_project_open`).
2. Call `sigma_graph_get` with `refresh: live` to read the graph and controls.
3. Make control changes with `sigma_block_set_control`; success requires live readback.
4. After structural edits (rename, connection add/remove, transaction), call `sigma_download` — it runs **Link → Compile → Download** — or compile/download from the SigmaStudio GUI. Control writes apply live when the UI is in `Active: Downloaded`.
5. `sigma_ready_for_measurement` reports whether the deployed revision matches the design and the UI is active.

> **SigmaStudio restart:** the Bridge automatically recreates its WCF proxy and retries once when it sees a stale named pipe, so the first operation after restarting SigmaStudio usually succeeds without restarting the Bridge.

---

## ADAU1452 support

### Graph and export

- Multi-IC `*_NetList.xml` support with per-IC algorithm lookup.
- Controls from the 4.7 export, including backtick names (`Gain`max`, `Frequency`lock`), `$` arrays, booleans/strings, and `;`-separated repeat groups.
- Unique `controlId`s per repeat (`ctrl_gain`, `ctrl_gain_r1`, …) plus `algorithmIndex` / `repeatIndex`.
- Synthetic Output `SelectedChannel` control (read-only) and missing-module warnings.
- Connection IDs are content-based (transient `LinkN` values are excluded), so IDs stay stable across exports.
- Export is gated on a successful compile; the adapter compiles automatically when required and records `EXPORT_REQUIRED_COMPILE`.

### Controls

- Repeat-aware selection: bare names resolve when unambiguous; ambiguous names return `CONTROL_AMBIGUOUS` with candidates.
- Read-only/unreadable controls are rejected with `CONTROL_WRITE_UNSUPPORTED` / `CONTROL_READBACK_UNAVAILABLE` instead of guessing.
- Writes require a live readback match; mismatches are reported and restoration is attempted.
- Hardware parameter readback can be checked independently with SigmaStudioServer (see the hardware verification report).

### Structural edits

- **Rename** via `SET_OBJECT_PROPERTY("setName", …)` — verified on ADAU1452.
- **Connection add/remove** using pin ordinals — verified manually, including transaction rollback.
- **Graph transactions** with checkpoint/validation/rollback — verified.
- **Block add** is still guarded (`AUTOMATION_UNVERIFIED`); **block remove** is wired but not verified on ADAU1452. Adding new block types currently requires the SigmaStudio GUI or a direct server script.

### Catalog

`data/catalog/adau1452/catalog.json` contains 17 blocks with provenance, controls, update modes and warnings. The Host merges `data/catalog/*/catalog.json`; the catalog is also exposed through MCP resources such as `sigmastudio://catalog/adau1452`.

### Hardware validation (2026-12-27)

With a USBi + ADAU1452 and `usb uac` loopback connected:

- `sigma_download` succeeded; state became `Active: Downloaded` with `readyForMeasurement=true`.
- DSP parameter readback: `Single 1` HW-gain target at address 122 read `0.7943282` (Gain −2 dB), changed to `0.2511886` after an MCP −12 dB write, and returned to `0.7943282` after restore.
- UAC audio loopback: a 1 kHz tone played into the sound card was captured after processing; changing main gain from −30 dB to −2 dB raised the captured 1 kHz level by 26.5 dB.
- Repeated EQ control: `Mid Filter1_4` band 1 (`ctrl_gain_r1`) at 200 Hz gave +7.5 dB captured increase for a +6 dB setting.
- All tested controls were restored; no explicit project save was issued by the verification.

Full measurements and remaining gaps: [docs/research/adau1452-hardware-verification.md](docs/research/adau1452-hardware-verification.md).

---

## MCP tools

The server exposes 36 tools. Most commonly used:

| Area | Tools |
|---|---|
| State / readiness | `sigma_status`, `sigma_ready_for_measurement`, `sigma_diagnostics` |
| Project | `sigma_project_create`, `sigma_project_open`, `sigma_project_save`, `sigma_project_save_as`, `sigma_project_close`, `sigma_project_checkpoint`, `sigma_project_undo`, `sigma_project_redo` |
| Graph | `sigma_graph_get`, `sigma_project_export`, `sigma_graph_validate`, `sigma_graph_transaction` |
| Blocks | `sigma_block_get`, `sigma_block_get_controls`, `sigma_block_search`, `sigma_block_docs`, `sigma_block_rename`, `sigma_block_set_control`, `sigma_block_set_controls`, `sigma_block_add`*, `sigma_block_remove`* |
| Connections | `sigma_connection_add`, `sigma_connection_remove` |
| Deployment | `sigma_link`, `sigma_compile`, `sigma_download`, `sigma_deploy` |
| Catalog / diagnostics | `sigma_catalog_discovery`, `sigma_property_probe_get_control_value`, `sigma_property_probe_set_control_value` |
| Capture | `sigma_capture_get`, `sigma_capture_cursor`, `sigma_capture_wait` (currently disabled) |

\* `sigma_block_add` is guarded; `sigma_block_remove` is not verified on ADAU1452. See [docs/mcp-tools.md](docs/mcp-tools.md) for the full reference.

---

## Known limitations

- **ADAU1452:** `block.add` remains guarded; `block.remove` is unverified; array writes and enum readback (for example `slewType`) are not verified; `SelectedChannel` is read-only.
- **Pin scope:** connection editing works for pins that already appear in the exported graph; never-connected pins need a pin template.
- **New projects:** live `sigma_project_create` issues `NEW_PROJECT` (blank); use a prepared ADAU1452 template or an existing project. There is no ready-made ADAU1452 template in this repository.
- **Hardware paths:** `sigma_download` was verified with hardware; `sigma_deploy` was not separately measured. Headphone outputs 32/33 were not captured in the software loopback.
- **ADAU1701:** the original in-memory/offline ADAU1701 support remains, but the old ADAU1701 hardware fixture was not revalidated in this fork.
- **Capture:** disabled; the three Capture tools return `CAPTURE_UNAVAILABLE`.
- **Project-specific DSP design:** virtual bass, dynamic bass boost, crossover and EQ tuning are SigmaStudio project content, not MCP features. This repository provides the control plane used to inspect and tune such projects.

Additional constraints and troubleshooting are in [docs/troubleshooting.md](docs/troubleshooting.md) and [docs/adau1452.md](docs/adau1452.md).

---

## Safety and security

- Host binds loopback only and rejects non-loopback `Host` / `Origin` headers.
- Bridge named pipe is ACL-scoped to the current Windows user.
- Project file access is restricted by allowed roots unless explicitly relaxed.
- No direct `.dspproj` modification in the code; all live changes go through SigmaStudio's server API or UI observation.
- Raw parameter/register tools are disabled by default and only registered when explicitly enabled (`SigmaStudio__EnableRawParameterAccess` / `EnableRawRegisterAccess`).
- The proprietary ADI DLL is loaded by reflection from the local SigmaStudio installation and is never copied into the repository.

---

## Repository layout

```
src/        Host, Bridge, Core, Graph, Catalog, Cli, Contracts
tests/      unit, contract and opt-in HIL tests (incl. hil-projects/)
data/       catalog.json files for ADAU1701 and ADAU1452
docs/       architecture, tools, testing, troubleshooting, ADRs and research notes
templates/  ADAU1701 template project
tools/      catalog builder and UI probe utilities
ui-profiles/ SigmaStudio 4.7 UI profile data
```

---

## Documentation

- **ADAU1452 (English):** [docs/adau1452.md](docs/adau1452.md)
- **ADAU1452 (中文):** [docs/adau1452-zh.md](docs/adau1452-zh.md)
- **Hardware verification:** [docs/research/adau1452-hardware-verification.md](docs/research/adau1452-hardware-verification.md)
- **Runtime findings:** [docs/research/adau1452-runtime-findings.md](docs/research/adau1452-runtime-findings.md)
- **Decision record:** [ADR-0009 — ADAU1452/Sigma300 support](docs/adr/ADR-0009-adau1452-sigma300-support.md)
- **Tools:** [docs/mcp-tools.md](docs/mcp-tools.md)
- **Testing and HIL:** [docs/testing.md](docs/testing.md)
- **Troubleshooting:** [docs/troubleshooting.md](docs/troubleshooting.md)
- **Upstream design specification (Hungarian):** [SigmaStudio ADAU1701 MCP Server – fejlesztési terv és műszaki specifikáció](SigmaStudio%20ADAU1701%20MCP%20Server%20%E2%80%93%20fejleszt%C3%A9si%20terv%20%C3%A9s%20m%C5%B1szaki%20specifik%C3%A1ci%C3%B3.md)

---

## 中文快速说明

本仓库是 [kolosmile/sigmastudio-mcp](https://github.com/kolosmile/sigmastudio-mcp) 的 fork，重点增加了 **ADAU1452（Sigma300）+ SigmaStudio 4.7** 支持：

- 读取实时图/控件，支持重复控件（如 `ctrl_q_r2`）读写与回读校验、改名、连线编辑、事务/回滚。
- Bridge 支持自动发现 SigmaStudio 4.7 安装、SigmaStudio 重启后的 WCF 重连、抑制模态弹窗、导出前自动编译等。
- 新增 17 个 ADAU1452 块目录与测试；非 HIL 测试 44/44 通过，实机 HIL 9/9 通过（USBi + ADAU1452 + UAC 回环）。
- 详细中文说明：[docs/adau1452-zh.md](docs/adau1452-zh.md)；硬件实测记录：[docs/research/adau1452-hardware-verification.md](docs/research/adau1452-hardware-verification.md)。
- 注意：`block.add` 仍受保护；`block.remove`、数组写入、枚举回读和 `SelectedChannel` 写入尚未在 ADAU1452 上验证；Capture 当前关闭。
- 快速启动：先运行 `SigmaStudio.Bridge`，再以 `SigmaStudio__Backend=Bridge` 启动 Host，MCP 地址为 `http://127.0.0.1:8766/mcp`。修改模块或连线后需要重新 Link/Compile/Download 才会在硬件上生效。

---

## License and credits

MIT License — see [LICENSE](LICENSE).

Based on [kolosmile/sigmastudio-mcp](https://github.com/kolosmile/sigmastudio-mcp). SigmaStudio and the SigmaStudioServer DLL are proprietary products of Analog Devices, Inc.; they are not distributed with this repository.
