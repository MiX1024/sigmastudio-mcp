# ADAU1452 / SigmaStudio 4.7 runtime findings

Local observation on 2026-12-27. Environment:

- Windows, SigmaStudio 4.7.0.1831 installed at `D:\APPS\SigmaStudio 4.7`
  (`Analog.SigmaStudioServer.dll` 4.7.0.1827 + `Analog.SigmaStudioServer.tlb`).
- Project: `adau1452 qcc3084 tas6424e 6CH.dspproj` opened through a disposable
  copy `hil\adau1452-test.hil.dspproj`.
- No USBi/ADAU1452 hardware was connected in the first offline pass; a hardware pass followed on the same day (see [adau1452-hardware-verification.md](adau1452-hardware-verification.md)).
- Bridge: `src\SigmaStudio.Bridge\bin\Release\net48\SigmaStudio.Bridge.exe`;
  Host: `SigmaStudio.Mcp.Host` in `Bridge` mode on `127.0.0.1:8766`.
- SigmaStudioServer is reachable only after `SStudio.exe` is running; it exposes
  a WCF named pipe `net.pipe://localhost/SigmaServerPipe`.

## Export shape

`EXPORT_SYSTEM_FILES(basePathWithoutExtension)` produced
`test_NetList.xml`, `test.xml`, `test.params`, `test_IC_1*.h`, `TxBuffer_IC_1.dat`,
`NumBytes_IC_1.dat`, `defines.h` (plus empty IC 2 files).

- `test_NetList.xml`: one populated `<IC name=" IC 1 " type="ADAU1452">` with
  **39** `<Algorithm>` elements, 39 distinct cells, 44 link ids and 52 normalized
  connections. `FS="96000"` appears on the input/DC algorithms only.
- `test.xml`: two `<IC>` elements, only IC 1 has modules; **30** `<Module>`
  entries (126 `<ModuleParameter>` entries) and 74 `<Register>` entries.
  Nine NetList cells have no module: `Input1`, `Logic1`, `GPO1` and six renamed
  Output cells (`左中高音`, `右中高音`, `左中低音`, `右中低音`, `左低音`,
  `右低音`). Their configuration is in the register/header export.
- Attributes: `name` (algorithm instance, unique), `friendlyname` (display
  type), `cell` (GUI object name, may be Chinese), `location`, `Growth`,
  `GrowthB`, `FS`. Schematic `<Module>` joins by `<CellName>` and
  `<Algorithm><DetailedName>`.
- Pin names use `I_/O_..._P<n>_in/out` and are **interleaved** on grown blocks:
  stereo Gain inputs P1/P3, outputs P2/P4; stereo Delay the same;
  Loudness Ext inputs P1/P2/P4, outputs P3/P5; Mid Filter1_2 has 2 inputs/2
  outputs (4 bands × 2 channels).
- Controls come from the `<Description>` text:
  - single group: `Gain (HW slew)( 1 ) : Gain`max[ 50 ],Gain`min[ -50 ],Gain`res[ 50 ],Gain[ -16 ],slewType[ Exponential2 ];`
  - repeated groups: `Multi-Channel... : ... ; ... ;` — Mid Filter1_2 has 4
    groups (16 controls each => 64); Mid Filter1_3 2 groups (32 controls);
    Mid Filter1_4 3 groups (48 controls).
  - arrays: `RMS Table1` prints `Coefficients[ 1 $ 1 $ ... ]` (32 values).
  - strings: `Units[ dB ]`, `slewType[ Exponential2 ]`.
  - booleans: `FilterEnable[ True ]`, `IsLinear[ False ]`, `OnOff[ True ]`.

## Control contract probes (live)

- `GET_OBJECT_PROPERTY("getCurrentGrowth", "Mid Filter1_2", 0)` -> `[4, 1]`;
  `Mid Filter1_3` -> `[2, 1]`; `Single 1` -> `[2, 0]`; `Delay1` -> `[1, 0]`.
  The second value is not the repeat count of the UI groups; the number of valid
  repeat indices came from the exported `<Description>` group count.
- `getControlValue("Single 1", 0, 0, "Gain")` -> `-16` (Double);
  `Gain`max` -> 50; `Gain`min` -> -50; `Gain`res` -> 50 (Int32); bare `max` -> false.
- `Mid Filter1_2`: `Q` repeat 0..3 -> 1.4, 13.59, 16, 1.41; repeat 4 -> false.
  `Single 1` repeat 1 -> false (one shared slider even though Growth=2).
- `RMS Table1.Coefficients` -> `double[32]`; `Level1.Units` -> `String` `dB`;
  `Inv1_9.OnOff` -> Boolean; `DC1` scalar controls -> Double/Boolean;
  `Level1` MaxRange/MinRange -> Int32.
- `getControlValue` for `slewType` faults the WCF channel ("error reading from
  the pipe: pipe ended"); the `SigmaStudioServer` wrapper remains broken until a
  new client instance is created. Code analysis: `slewType` is
  `ADICtrls.SlewType` (Linear/Exponential1/Exponential2/ConstantTime); the
  SStudio method returns the scalar enum value and the default
  DataContractSerializer cannot serialize it in the `object[]` result. The server
  wrapper's `"server"` flag only BinaryFormats **array** UIData, not scalar
  enums. A fresh proxy recovers; the SStudio process stays alive.
- `SET_OBJECT_PROPERTY("setControlValue", obj, alg, repeat, control, value)`
  works for numbers, booleans, and strings:
  - `Single 1.Gain`: -16 -> -12 -> -16 verified live.
  - `Mid Filter1_2.Q` repeat 2: 16 -> 15 -> 16 verified live.
  - `Level1.Units`: dB -> Linear -> dB verified live.
  - `Inv1_3.OnOff`: false -> true -> false verified live.
  - `Single 1.Gain` quantization observed: 0.5 once read back 0 (depending on the
    previous value), 0.25 read back 0 in one sequence and 0.25 in another,
    -12 read back -12, 12.5 -> 12, -12.5 -> -14, -0.25 -> -2. The MCP readback
    comparison rejects mismatches and rolls back; use values that read back
    identically (the HIL test uses -12).
- Output blocks: the schematic export has no module; `SelectedChannel` is
  readable live and returned Int32 0 for all six outputs in the fresh project.
  Writing 1 to `左低音.SelectedChannel` raised a modal "Error Setting Control
  Value" dialog (`InvalidArgument=1 ... SelectedIndex`) and blocked the WCF
  server; with `SET_LOGGING_MODE(true)` the write returned quickly and the value
  became 1, but validity of arbitrary values is unverified. The MCP therefore
  exposes it read-only (`write-unsupported`).
- Unverified/empty descriptions: `Signal MixerC` (SingleCtrlMixerS300N),
  `L&H Loudness w/Ext Vol Ctrl`, `LOGICst`, `GPO`, Input channel enables.
  Probes: `Mg1.Gain` false, `Mg1.Gain`max` false; Loudness candidates
  (`Volume`, `Level`, `LowLevel`, `HighLevel`, `LowFrequency`, `HighFrequency`,
  `Step`, `FilterType`, `OnOff`) false; `Input1.Ch1`/`Ch2` return true with null
  values (unusable via property API); `Logic1.Mode` returns true with null.

## Pin index mapping

`CONNECT_OBJECT` / `DISCONNECT_OBJECT` take zero-based ordinals among pins of
the same direction (verified empirically and from `GetPortIndex` semantics).
The exported `P<n>` numbers must not be passed directly.

Empirical disconnect/reconnect results on the ADAU1452 project:

| Edge | Exported pins | Server args that worked |
|---|---|---|
| `Inv1_9` -> `左低音` | out P2 -> in P1 | 0 -> 0 |
| `Single 1` -> `Level1` | out P2 -> in P1 | 0 -> 0 |
| `Mid Filter1_2` -> `Single 1_5` | out P2 -> in P1 | 0 -> 0 |
| `Mid Filter1_2` -> `Single 1_5` | out P4 -> in P3 | 1 -> 1 |
| `Mid Filter1_3` -> `Single 1_2` | out P2 -> in P1 / out P4 -> in P3 | 0 -> 0 / 1 -> 1 |
| `SuperBass1` -> `Single 1_9` | out P2 -> in P1 | 0 -> 0 |
| `Mg1` -> `Single 1_7` | out P1 -> in P1 | 0 -> 0 |
| `Inv1_10` -> `右低音` | out P2 -> in P1 | 0 -> 0 |

Not working through the ordinal API: disconnecting the output of
`Level1` / `Level1_2` (single-band level detector) to any target, for any pin
index tried (0..80 source × 0..3 target). All tested indices returned false.
This is recorded as a limitation of the 4.7 server for that block type.

The old `P<n>-1` rule worked for the simple tested edges only because their
pins happened to be contiguous; it fails for P4 -> server index 3 on a stereo
block (the actual server index is 1).

Reconnecting an edge caused SigmaStudio to allocate a new `LinkN` id and
renumber other link ids (e.g., old `Link9` re-created as `Link38`, other links
shifted down). Connection identity therefore uses source/target block+pin
names only; the latest native link id is kept in `NativeLinkId`.

## Export / compile / rename

- On a freshly opened project in Design state, `EXPORT_SYSTEM_FILES` returns
  false. `COMPILE` succeeds without hardware (~0.2 s); export then succeeds
  (~0.1 s) and returns true on a second call (~0.07 s).
- `LINK` alone returns true but does not compile and is not sufficient; it also
  opened a `LinkWnd` window. `COMPILE` is link+compile.
- After `SET_OBJECT_PROPERTY("setName", ...)` (rename) an immediate
  `EXPORT_SYSTEM_FILES` returns **true** but the NetList still contains the old
  `cell` value until `COMPILE` runs. Same hazard after structural edits, so the
  adapter compiles before export whenever it knows about unsaved edits and adds
  `EXPORT_REQUIRED_COMPILE` to graph warnings.
- Control writes are reflected in the exported `<Description>` without a
  recompile (tested `Gain` -12 in the next export).
- Rename with `SET_OBJECT_PROPERTY("setName", oldName, newName)` worked:
  `Inv1_9` -> `Inv1_9x`, live `GET_OBJECT_PROPERTY` on the new name succeeded and
  the old name failed, and a compiled export showed `cell="Inv1_9x"`. Rename
  back to `Inv1_9` restored it.
- `INSERT_OBJECT_POINT("Output", x, y)` returned true but left the design
  uncompilable until connected; `INSERT_OBJECT_POINT("Gain (HW slew)", ...)` and
  `("Adjustable Gain.Clickless HW Slew", ...)` returned false. Static analysis
  indicates cell insertion uses `[Description]` names: `Single Volume` followed
  by `addAlgorithm("IC 1", "Gain (HW slew)")`; not implemented/tested in MCP.
- `SET_LOGGING_MODE(true)` suppressed the modal "Error Setting Control Value"
  dialog and made the invalid SelectedChannel write return quickly. Without it,
  the dialog blocks the SStudio UI thread and every WCF call times out at 30 s.

## Project open

Calling `OPEN_PROJECT` for the file already active in SigmaStudio produced a
modal "Selected File is currently Open" dialog, blocking the WCF call until the
30 s timeout. The adapter now checks the active project path via UI Automation
and treats the open as idempotent (`alreadyOpen: true`), preserving an already
loaded graph/chip.

## UI status

- Observed status text and normalization:
  - `"Design Mode"` -> `DesignMode`
  - `"Ready: Compiled"` -> `ReadyCompiled`
  - `"Compiled, Comms Failed"` (no hardware, after compile) -> add rule; maps to
    `ReadyCompiled` while `readyForMeasurement` stays false.
  - `"Active: Downloaded"` -> `ActiveDownloaded` (after a control write on a
    compiled design SigmaStudio may show this even without hardware; the adapter
    does not set `deployedDesignRevision`, so `readyForMeasurement` remains
    false until `sigma_download` succeeds).
- First UI Automation discovery took ~7 s (and snapshots ~12 s before caching);
  after caching the window/status-bar elements, status calls take ~0.1 s and
  graph refresh ~0.5 s.
- `Get-Process SStudio` sometimes reports `MainWindowTitle` `LinkWnd` or a
  dialog title; the UIA observer iterates all top-level SStudio windows, so this
  does not break status detection.

## Tcp/pipe/assembly notes

- `SigmaStudioServer` uses a WCF `NetNamedPipeBinding` to
  `net.pipe://localhost/SigmaServerPipe`; the server DLL is loaded via
  reflection from the local SigmaStudio install. The SStudio process must be
  running; the Bridge net48 build is required for the .NET Framework WCF types.
- Install discovery via registry uninstall entries (`DisplayName` contains
  `SigmaStudio`, excluding `SigmaStudio+`, `InstallLocation`) plus Program Files
  fallbacks found `D:\APPS\SigmaStudio 4.7` with no explicit path.
- `sigma_download`/`sigma_deploy` were not called in the offline pass. The later
  hardware pass (2026-12-27) verified `sigma_download` with a connected
  USBi/ADAU1452, including a stale-WCF-pipe retry after a SigmaStudio restart;
  `sigma_deploy` was not called separately. See
  [adau1452-hardware-verification.md](adau1452-hardware-verification.md).

## Test results at the end of the session

- Unit/non-HIL tests: all project test assemblies green.
- HIL (`SIGMASTUDIO_MCP_HIL=1`, `_ADAU1452=1`, `_MUTATION=1`, value `-12`,
  project = disposable copy): 9/9 passed in the serialized integration suite.
- Manual MCP coverage: status, project open (idempotent), graph live/compile,
  block get (live controls + readback-unavailable), control set/restore,
  ambiguous control rejection, string/boolean controls, connection remove/add,
  rename/restore, transaction remove+add, failed-transaction rollback,
  catalog search/docs, diagnostics, resource catalogs.

See `docs/adau1452.md`, `docs/adau1452-zh.md` and
`docs/adr/ADR-0009-adau1452-sigma300-support.md` for the normative summary.

## Hardware follow-up (2026-12-27)

With USBi + ADAU1452 + `usb uac` connected: `sigma_download` succeeded and
`readyForMeasurement` became true; DSP parameter address 122 (Single 1 HW gain)
read `0.7943282` (-2 dB), changed to `0.2511886` after an MCP -12 dB write and
returned to `0.7943282` after restore. A 1 kHz tone played into `usb uac`
playback was captured on `usb uac` capture; changing main gain from -30 to -2 dB
raised captured 1 kHz amplitude by 26.5 dB. Lowering the low-branch
`Single 1_7.Gain` by 20 dB dropped the captured 1 kHz level by ~18 dB, while
`Single 1_2` / `Single 1_5` had no effect, locating outputs 40/41 on the
`Single 1_7` branch. `Mid Filter1_4` band 1 (`ctrl_gain_r1`) at 200 Hz changed
the captured 200 Hz level by +7.5 dB for a +6 dB setting. All controls were
restored; no explicit save was issued (the file timestamp changed at 14:28:44, possibly a user/SigmaStudio save). Full measurements:
[adau1452-hardware-verification.md](adau1452-hardware-verification.md).
