# Testing

Build gate:

```text
dotnet restore SigmaStudioMcp.sln
dotnet build SigmaStudioMcp.sln -c Release
dotnet test SigmaStudioMcp.sln -c Release
```

Hardware nélküli tesztek az in-memory backenddel, graph fixture-ral és catalog fixture-ral futnak. A `Category=HIL` tesztek nem indulnak automatikusan; valódi SigmaStudio 4.7 + USBi + ADAU1701 környezetben külön kell futtatni őket.

## Ellenőrzött SigmaStudio 4.7 HIL lépések

A SigmaStudio 4.7 `Analog.SigmaStudioServer.dll` .NET Framework WCF-függősége miatt a bridge live változata net48:

```powershell
dotnet build src/SigmaStudio.Bridge -c Release -f net48
& .\src\SigmaStudio.Bridge\bin\Release\net48\SigmaStudio.Bridge.exe --sigmaStudioServerPath="C:\Program Files\Analog Devices\SigmaStudio 4.7\Analog.SigmaStudioServer.dll"
```

A 2026-09-12-i helyi futtatási ellenőrzésen a bridge példányosította a 4.7.0.1827 szervert, a UI Automation megtalálta az aktív SigmaStudio ablakot, majd az MCP hoston keresztül a `sigma_compile`, `sigma_link` és `sigma_download` műveletek sikeresek voltak. A visszaolvasott állapot `ActiveDownloaded`, `readyForMeasurement=true` lett. A projektfájl mentése nem történt.

## Live graph acceptance

The opt-in HIL test `Live_graph_extraction_is_opt_in_and_returns_stable_topology` calls the running Bridge, requests `graph.refreshLive`, and verifies non-empty topology plus stable IDs across two exports. It does not save the project.

```powershell
$env:SIGMASTUDIO_MCP_HIL = "1"
dotnet test tests/SigmaStudio.IntegrationTests/SigmaStudio.IntegrationTests.csproj -c Release --filter "Category=HIL"
```

The live parser uses `EXPORT_SYSTEM_FILES`, `*_NetList.xml` for topology, and the schematic XML for module controls and parameters. If export parsing fails, the Bridge returns `GRAPH_EXTRACTION_FAILED` and does not fabricate a graph.

The non-HIL suite also covers deterministic export IDs, graph fingerprints, revision-guarded mutations, transaction diff/rollback, and the accessibility-based Capture observer. The installed Toolbox catalog is intentionally reported as unavailable unless a runtime enumeration is verified.

## Disposable control-write HIL

The opt-in mutation gate exercises the production `sigma_block_set_control` path end to end: it reads the original `Gain1.Gain`, writes `0.25` through `SET_OBJECT_PROPERTY`, verifies the live readback, and restores the original value. Capture is currently disabled and is not part of the success condition; a failed verification attempts an explicit restore. The project must already be open in SigmaStudio and the test does not save it.

```powershell
$env:SIGMASTUDIO_MCP_HIL = "1"
$env:SIGMASTUDIO_MCP_HIL_MUTATION = "1"
$env:SIGMASTUDIO_MCP_HIL_PROJECT = "C:\path\to\control-write-test.hil.dspproj"
$env:SIGMASTUDIO_MCP_HIL_NEW_VALUE = "0.25"
dotnet test tests/SigmaStudio.IntegrationTests/SigmaStudio.IntegrationTests.csproj -c Release --filter "FullyQualifiedName~MutationHilTests.Disposable_control_write_is_read_back_and_restored"
```

The adapter converts exported graph pin indices (`P1`, `P2`, ...) to the documented zero-based `CONNECT_OBJECT`/`DISCONNECT_OBJECT` server arguments. This mapping was verified on a disposable ADAU1701 stereo Input → Output fixture. Structural acceptance still requires a valid intermediate graph: on ADAU1701, disconnecting a mandatory output edge makes `COMPILE`/`EXPORT_SYSTEM_FILES` fail, so that case is not reported as a successful live structural mutation. The large two-IC design remains suitable for graph/control observation, but is not accepted as structural proof.

Structural tests are separately gated with `SIGMASTUDIO_MCP_HIL_STRUCTURAL=1`, so the control-write HIL command above cannot accidentally mutate a production-sized project.

## Capture clipboard HIL

The Capture implementation is retained but currently disabled. The opt-in test verifies that the bridge reports `CAPTURE_UNAVAILABLE` rather than attempting UI/clipboard automation.

The Capture response serializer is retained for later re-enablement, but Capture tool calls currently return `CAPTURE_UNAVAILABLE`.

```powershell
$env:SIGMASTUDIO_MCP_HIL_CAPTURE = "1"
dotnet test tests/SigmaStudio.IntegrationTests/SigmaStudio.IntegrationTests.csproj -c Release --filter "FullyQualifiedName~CaptureHilTests.Capture_is_explicitly_unavailable_until_reenabled"
```

## ADAU1452 HIL (validated 2026-12-27, no hardware)

Start SigmaStudio 4.7 with the disposable copy open and the Bridge running, then:

```powershell
$env:SIGMASTUDIO_MCP_HIL = "1"
$env:SIGMASTUDIO_MCP_HIL_ADAU1452 = "1"
$env:SIGMASTUDIO_MCP_HIL_MUTATION = "1"
$env:SIGMASTUDIO_MCP_HIL_PROJECT = "D:\AI\sigmastudio\hil\adau1452-test.hil.dspproj"
$env:SIGMASTUDIO_MCP_HIL_OBJECT = "Single 1"
$env:SIGMASTUDIO_MCP_HIL_CONTROL = "Gain"
$env:SIGMASTUDIO_MCP_HIL_NEW_VALUE = "-12"
dotnet test tests/SigmaStudio.IntegrationTests/SigmaStudio.IntegrationTests.csproj -c Release --no-build --filter "Category=HIL"
```

The local run passed 9/9 tests: `LiveObservationTests`, `IntegrationTests.Live_graph_extraction...`, `Adau1452HilTests.Live_adau1452_graph...`, `MutationHilTests.Disposable_control_write...`, the early-return structural/capture gates. The integration test collections are serialized through `tests/SigmaStudio.IntegrationTests/xunit.runner.json` because SigmaStudio exposes one named pipe at a time.

For ADAU1452, use `-12` (or a value verified by live readback), not the legacy `0.25`: the `Gain (HW slew)` control may quantize written values, and the verified control-write path correctly rejects a readback mismatch and attempts restoration. `Gain (HW slew)` `slewType` is an enum that faults the WCF channel on read; the graph marks it `readback-unavailable` and refuses writes.

Download/deploy HIL is intentionally not part of this command set until a USBi + ADAU1452 is connected. See `docs/adau1452.md` for the manual verification matrix and known gaps.

## Hardware loopback acceptance (ADAU1452, 2026-12-27)

Run manually with SigmaStudio 4.7 open, USBi + ADAU1452 attached, and `usb uac`
wired as the measurement loopback (PC playback -> ADAU1452 input; ADAU1452
outputs 40/41 -> usb uac capture):

1. `sigma_ready_for_measurement` before download is `false`; run `sigma_download`
   via MCP (or `sigma_deploy`), then verify `readyForMeasurement=true`.
2. Play a 1 kHz tone to `扬声器 (usb uac)` and capture `麦克风 (usb uac)` while
   calling `sigma_block_set_control` for `Single 1.Gain`. With tone amplitude
   0.03, main gain -30 dB captured about -81.2 dB at 1 kHz; -2 dB captured about
   -54.7 dB (+26.5 dB for 28 dB).
3. Verify a repeat control on hardware: `Mid Filter1_4` band 1 (`ctrl_gain_r1`)
   0 -> +6 dB with a 200 Hz tone changed captured 200 Hz amplitude from 0.001203
   to 0.002857 (+7.5 dB). Restore the value.
4. Restore all changed controls and verify `readyForMeasurement` stays true.

The controller-side hardware parameter can be checked with a direct
SigmaStudioServer call: `PARAMETER_READ("IC 1", 122, 8, 24)` (Single 1 HW gain
target) returned 0.7943282 for -2 dB, 0.2511886 after -12 dB, and 0.7943282 after
restore. Details and branch identification are in
`docs/research/adau1452-hardware-verification.md`. The automated HIL tests above
remain the repeatable, hardware-light checks; the loopback check was performed
with local scripts under `D:\AI\sigmastudio` and is not committed to the repo.
