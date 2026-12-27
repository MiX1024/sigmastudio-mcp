# Troubleshooting

## `BRIDGE_NOT_RUNNING`

Indítsd a `SigmaStudio.Bridge` processzt ugyanazon Windows user alatt, majd ellenőrizd a pipe nevét.

## `SIGMASTUDIO_SERVER_DLL_NOT_FOUND`

Add meg a telepített `Analog.SigmaStudioServer.dll` abszolút útját. A DLL-t ne másold a repositoryba.

## `PROJECT_DIRTY`

A close művelet szándékosan nem dob el implicit módon mentetlen változást. Ments vagy készíts checkpointot.

## `STALE_REVISION`

Olvasd újra a `sigma_status` eredményét és küldd újra a mutationt az aktuális `designRevision` értékkel, új `mutationId`-val.

## ADAU1452 / SigmaStudio 4.7 additions

### `CONTROL_AMBIGUOUS`

The block has repeated controls (for example `Q` on each EQ band). Use the
`controlId` returned by `sigma_block_get(..., refreshControls=true)` (for example
`ctrl_q_r2`); the error details list the candidates.

### `CONTROL_READBACK_UNAVAILABLE`

The control has `updateMode=readback-unavailable` (for example the `slewType`
enum on a HW Gain block). It was read from the export, but live
`GET_OBJECT_PROPERTY` either returned no value or faulted the WCF channel
(`slewType` currently faults in SigmaStudio 4.7). The MCP refuses to write it
because success cannot be verified. The Bridge recreates the server proxy after
a fault; rerun the read on a fresh call.

### `CONTROL_WRITE_UNSUPPORTED`

The control is read-only through the MCP. `SelectedChannel` on Output blocks is
currently in this category: it reads live, but writing an invalid channel value
can raise SigmaStudio's modal "Error Setting Control Value" dialog, and the valid
value set is not verified. Change output routing in the GUI for now.

### `EXPORT_REQUIRES_COMPILE` / `EXPORT_REQUIRED_COMPILE` warning

SigmaStudio 4.7 only exports an authoritative `*_NetList.xml` after `COMPILE`
succeeds (no hardware needed). The adapter compiles automatically when the design
has unsaved structural edits or when export is refused. If compile fails, the
design is structurally invalid (often an enabled/unconnected input or mixer
input). Fix the graph in SigmaStudio and retry. A rename without compile can
otherwise return success with a stale cell name in the export.

### SigmaStudio stops answering WCF calls (pipe timeout)

A modal SigmaStudio dialog blocks its UI thread, which blocks the WCF server.
The Bridge calls `SET_LOGGING_MODE(true)` so most errors are logged instead of
shown. If a dialog is already open (for example "Selected File is currently
Open"), dismiss it or restart SigmaStudio, then retry. Do not call
`sigma_download` until a USBi/ADAU1452 is connected; without hardware the download
path can show communication UI.

### Status shows `Compiled, Comms Failed`

No hardware is connected/communicating, but the design compiled. The observer
normalizes this to `ReadyCompiled`; `readyForMeasurement` stays `false` unless a
`sigma_download` succeeded on the same design revision.

### Gain write reports `CONTROL_READBACK_MISMATCH`

The `Gain (HW slew)` control can quantize values (for example 0.5 once read back
as 0). The MCP restores the old value and fails; choose a target value that reads
back identically (for example -12), or read the current value and use steps that
the block accepts.
