# MCP tools

A toolok `sigma_` prefixet használnak. A host a következő csoportokat adja:

- állapot és diagnosztika: `sigma_status`, `sigma_ready_for_measurement`, `sigma_diagnostics`;
- projekt: create/open/save/save-as/close/checkpoint/undo/redo/export;
- graph: get/validate/transaction;
- katalógus: block search/docs;
- blokk és kapcsolat: get/add/remove/rename/control/connection; `sigma_block_get` stable block ID-t és opcionális `refreshControls` flaget fogad; `sigma_property_probe_get_control_value` read-only fejlesztői probe a helyi `getControlValue` szerződéshez; `sigma_property_probe_set_control_value` kizárólag explicit disposable HIL projektben használható contract-probe;
- catalog: offline docs és `sigma_catalog_discovery` (a telepített Toolbox enumerációjának bizonyíték-státusza);
- build: link/compile/download/deploy;
- capture: get/cursor/wait — jelenleg kikapcsolva; a toolok megmaradtak, de `CAPTURE_UNAVAILABLE` hibát adnak.

Minden eredmény `ok`, `operationId`, revision, SigmaStudio state, `readyForMeasurement`, warning és `data` mezőket tartalmaz. A Bridge snapshotban külön `commandState`, nyers `observedUiState` és normalizált `normalizedState` jelenik meg; az utóbbi az `Active: Downloaded`, `Ready: Compiled`, `Ready - Download` és `Design Mode` szövegeket kezeli, ismeretlen szövegnél `Unknown`. Strict módban `readyForMeasurement` csak megfigyelt `ActiveDownloaded` UI-állapot, azonos deploy/design revision és befejezett művelet mellett igaz. Design mutációk `expectedDesignRevision` + `mutationId` contractot használnak. A graph válaszok `observedAt` és `graphFingerprint` adatot is adnak; tranzakció hiba esetén `rollbackAttempted` és `rollbackSucceeded` jelzi a bizonyosságot. A control wire value JSON-érték: number, boolean, string és array egyaránt reprezentálható. A production `block.setControl` és `block.setControls` csak bizonyított `SET_OBJECT_PROPERTY` szerződéssel és live GET readbackkal jelez sikert; sikertelen vagy nem bizonyított útvonal explicit hibát ad. A Capture jelenleg nem része ennek az ellenőrzésnek.

A Capture-válasz szerializációs kódja megmarad későbbi használatra, de a Capture integration jelenleg kikapcsolt állapotú, ezért a Capture toolok explicit `CAPTURE_UNAVAILABLE` hibát adnak.

## ADAU1452 / Sigma300 notes (2026-12-27)

- Control names are the exact GUI names from the 4.7 export `<Description>`; backtick sub-controls such as `Gain`max` and `Frequency`lock` are preserved.
- A block may contain repeated control groups (for example 4 EQ bands). Each control carries `algorithmIndex` and `repeatIndex`; repeated controls get unique `controlId`s (`ctrl_q_r0`, `ctrl_q_r1`, ...). `sigma_block_get` returns them. `sigma_block_set_control` accepts `controlId` in place of a bare name; a bare name matching more than one repeat fails with `CONTROL_AMBIGUOUS` and lists candidates.
- Controls that cannot be read live keep their export value and have `updateMode=readback-unavailable` (observed for `slewType`); writes to them fail with `CONTROL_READBACK_UNAVAILABLE` before calling SigmaStudio.
- The synthetic Output block control `SelectedChannel` is readable live but has `updateMode=write-unsupported`; writes fail with `CONTROL_WRITE_UNSUPPORTED`.
- `sigma_connection_add/remove` take graph pin indices (`pin.index`, the exported `P<n>` number). The Bridge converts them to direction-relative zero-based ordinals internally; use the pin data returned by `sigma_graph_get` (do not subtract 1).
- `sigma_graph_get({"refresh":"live"})` may compile the design in SigmaStudio 4.7 to make `EXPORT_SYSTEM_FILES` authoritative. The graph warnings include `EXPORT_REQUIRED_COMPILE` when this happened. Use `refresh=compile` to request compilation explicitly.
- New error codes: `CONTROL_AMBIGUOUS`, `CONTROL_WRITE_UNSUPPORTED`, `EXPORT_REQUIRES_COMPILE`, `PIN_NOT_FOUND`, `BLOCK_NOT_FOUND`.
