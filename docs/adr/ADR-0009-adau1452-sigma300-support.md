# ADR-0009: ADAU1452 (Sigma300) support

- Status: Accepted (2026-12-27)
- Supersedes: none
- Related: ADR-0002 (SigmaStudioServer + IScripted), ADR-0004 (no `.dspproj` reverse engineering), ADR-0007 (raw access policy)

## Context

The initial Phase 1-6 vertical slice targeted classic SigmaStudio 4.7 with an
ADAU1701. The local user runs an **ADAU1452** (Sigma300) design. Its SigmaStudio
4.7 export differs from the ADAU1701 fixture in several ways:

- a single `*_NetList.xml` may contain multiple `<IC>` elements, and the
  schematic XML contains `<Module>` entries only for parameterized blocks;
- pins are exported as interleaved `P<n>` labels across grown channels (a stereo
  Gain has inputs P1/P3 and outputs P2/P4);
- control descriptions include backtick sub-controls (`Gain`max`) and repeat
  groups separated by `;` (one group per EQ band);
- `EXPORT_SYSTEM_FILES` produces a stale NetList after a design edit unless
  `COMPILE` runs first, and requires a compiled (not merely saved) design;
- scalar enum controls (`slewType`) cannot be returned through the WCF property
  call: the enum value breaks DataContractSerializer and faults the channel;
- `OPEN_PROJECT` on the already active file opens a modal dialog that blocks the
  SigmaStudio WCF server.

No ADAU1452 hardware (USBi) was connected during this adaptation.

## Decisions

1. **Target-generic adapter, not a second backend.** ADAU1452 support is added to
   the same Host/Bridge/Runtime pipeline. Chip identity comes from the exported
   schematic (`PartNumber`) with the NetList `type` as fallback; unknown defaults
   are `Unknown` rather than `ADAU1701`.
2. **Exported pin indices remain `P<n>` in the public graph** so they can be
   correlated with SigmaStudio XML/header exports. `SigmaStudio.Bridge` converts
   them to zero-based direction-relative ordinals at the `CONNECT_OBJECT` /
   `DISCONNECT_OBJECT` boundary using `PinIndexMapping`. This was verified on
   ADAU1452 grown blocks; `P<n>-1` is retained only as historical context and is
   not used.
3. **Controls are repeat-aware.** `ControlDto` carries optional
   `algorithmIndex` and `repeatIndex`; repeated controls receive deterministic
   `controlId`s (`ctrl_<name>_r<repeat>`). Bare names remain accepted for unique
   controls; ambiguous names fail with `CONTROL_AMBIGUOUS` and candidate IDs.
4. **Readback is the write gate.** A control whose live read fails keeps its
   export metadata but is marked `readback-unavailable`; writes are rejected
   before touching SigmaStudio. The WCF proxy is rebuilt after any server-call
   exception. `SET_LOGGING_MODE(true)` is enabled after loading so rejected
   operations are logged rather than blocking the UI thread on modal dialogs.
5. **Export requires compile.** When the adapter knows about unsaved structural
   edits (`_dirty`) or the first export fails, it calls `COMPILE` (which includes
   link, no hardware needed) before `EXPORT_SYSTEM_FILES`; the graph carries an
   `EXPORT_REQUIRED_COMPILE` warning. `sigma_graph_get(refresh=compile)` now
   calls `COMPILE` only instead of `LINK` + `COMPILE`.
6. **Output `SelectedChannel` is synthesized read-only.** The 4.7 schematic
   export omits Output modules. The normalizer adds the documented
   `SelectedChannel` control so agents can observe routing, but marks it
   `write-unsupported`: an invalid write raised a modal "Error Setting Control
   Value" dialog and the valid channel set is not verified. Writing routing
   remains a GUI operation until a validated contract exists.
7. **Catalog per chip, loaded together.** `data/catalog/adau1452/catalog.json`
   (17 blocks, derived from the local 4.7 export plus official module pages) is
   shipped alongside the ADAU1701 catalog. `CatalogStore.LoadFromDirectory`
   merges every `data/catalog/*/catalog.json`; the Host serves chip-filtered
   resources. Catalog records carry `adau1452Compatibility`, `nativeType` and
   warnings where 4.7 metadata is empty or enumerated values are unknown.
8. **Idempotent project open and UI caching.** `project.open` detects an already
   active file through UI Automation and skips `OPEN_PROJECT`; the observer caches
   the status-bar elements to avoid multi-second descendant searches per
   snapshot. `"Compiled, Comms Failed"` (observed without hardware) normalizes to
   `ReadyCompiled`; `readyForMeasurement` still requires a successful
   `sigma_download` on the same design revision.

## Consequences

- ADAU1452 is usable offline (open, export, graph read, control read/write,
  rename, connection edit, compile, transaction rollback) without USBi hardware.
- Hardware download/deploy, `block.add`, `block.remove`, unconnected-pin
  connections, enum/array writes and a ready-made ADAU1452 project template
  remain unverified or unsupported. They are documented as gaps rather than
  guessed.
- SigmaStudio 4.7 behavior requires a compile before authoritative export; callers
  may see a compile-triggered state change (`ReadyCompiled`) and an
  `EXPORT_REQUIRED_COMPILE` graph warning after structural edits.
- `SET_LOGGING_MODE(true)` suppresses SigmaStudio error dialogs for the session.
  This is intentional for automation; restart SigmaStudio to restore interactive
  dialog behavior.
- Connection identity no longer includes the transient `LinkN` native id.
  SigmaStudio renumbers native links after disconnect/reconnect, so including it
  would break stable connection IDs and transaction fingerprints.
- `System.Text.Json` was raised to 10.0.16 to keep NuGet audit from failing the
  Release build (warnings are errors). The diagnostic catalog version string was
  bumped to 1.1.0.

## Update 2026-12-27 (hardware validation)

After the offline work, the user connected a USBi, an ADAU1452 and a `usb uac`
sound card (outputs 40/41 -> usb uac; outputs 32/33 -> headphones). Hardware
validation confirmed:

- `sigma_download` via MCP succeeds; `readyForMeasurement=true` with
  `designRevision == deployedDesignRevision`. A stale WCF proxy after a
  SigmaStudio restart is now retried once automatically (`IsStalePipeException`
  in the adapter); one `sigma_download` call reconnected, compiled and
  downloaded in 7.79 s.
- MCP `Single 1.Gain` writes changed DSP parameter address 122 from 0.7943282
  (-2 dB) to 0.2511886 (-12 dB) and back; this is direct proof that control
  writes reach the DSP.
- Audio loopback proved the full path: a 1 kHz tone played to `usb uac` was
  captured from `usb uac`; main gain -30 -> -2 dB raised the captured level by
  26.5 dB. Lowering `Single 1_7.Gain` by 20 dB reduced the captured level by
  ~18 dB while `Single 1_2` / `Single 1_5` did not, locating outputs 40/41 on
  the `Single 1_7` (low) branch. `Mid Filter1_4` band 1 (`ctrl_gain_r1`) at
  200 Hz gave +7.5 dB for a +6 dB setting.
- Output `SelectedChannel` reads 1, 6, 27, 28, 35, 36 on the configured project;
  the physical numbers reported by the user (32/33, 40/41) suggest a +5
  display/index offset, which remains an observation rather than a software
  contract. It stays read-only.
- All tested controls were restored; no explicit `sigma_project_save` was issued (the file timestamp changed at 14:28:44, possibly a user/SigmaStudio save).
  `sigma_deploy` and the headphone outputs 32/33 were not separately measured.

No architectural decision above changes; the hardware pass closes the download
gap and adds the stale-pipe retry and the corrected `SelectedChannel` metadata
(no max=15; observed values exceed it). Evidence:
[docs/research/adau1452-hardware-verification.md](../research/adau1452-hardware-verification.md).
