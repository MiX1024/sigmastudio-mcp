# Graph model

Az alkalmazás szemantikai graphot ad vissza, nem pixelpontos GUI reprodukciót. Az elsődleges production adatforrás a SigmaStudio `LINK → COMPILE → EXPORT_SYSTEM_FILES` kimenete. A parser tolerant reader: ismeretlen XML node-ot nem tekint hibának, nem támaszkodik sibling sorrendre, és unknown mezőket jelzi.

Live export esetén a `Schematic` XML adja a modulokat, algoritmusokat, vezérlőleírásokat és paramétercímeket, a `*_NetList.xml` pedig a blokkok közti `LinkN` topológiát. A normalizáló vizuális cellánként csoportosítja az algoritmusokat. A blokk `id` és a kapcsolat `id` determinisztikus SHA-256 alapú azonosító; a `catalogId` külön típusazonosító.

A graph válasz `observedAt` és `graphFingerprint` mezői az utolsó observationt jelzik. A `PinRefDto.Block` kompatibilitás miatt objectName-et is tartalmaz, a `BlockId` pedig a stabil blokkazonosítót.

A `.dspproj` közvetlen módosítása és reverse engineeringje tiltott. A fixture parser a schema-változások regressziótesztjeinek alapja.

## ADAU1452 export details (2026-12-27)

- `*_NetList.xml` may contain several `<IC>` elements. Topology comes from the NetList; the schematic XML only supplies parameterized `<Module>` entries (the local ADAU1452 project has 39 NetList algorithms but 30 modules). Missing-module blocks keep their pins and get empty controls/parameters plus a warning.
- `PinDto.Index` is the exported `P<n>` number (for example P1, P3, P2, P4 on a stereo block). `connection.*` inputs use this number. SigmaStudioServer pin arguments are zero-based ordinals per direction; `PinIndexMapping` in `SigmaStudio.Graph` performs that translation at the Bridge boundary.
- Controls parsed from `<Description>`: `Gain`max[ 50 ]` -> name `Gain`max`; `;` separates repeat groups (one per EQ band), producing `repeatIndex` and unique `controlId`s (`ctrl_q_r0`, ...). `algorithmIndex` comes from `<AlgoName>` (ALG0 -> 0). Arrays (`1 $ 1 $ ...`) become JSON arrays; booleans/strings keep typed JSON values.
- Connection IDs are derived from source/target block IDs and pin names, not from `LinkN` (SigmaStudio renumbers links after disconnect/reconnect). The latest native link id is preserved in `NativeLinkId`.
- Output blocks (ICOutADAU145X) have no schematic module; the reader synthesizes the documented `SelectedChannel` control, marked `write-unsupported` for the MCP. Live readback returns the current channel integer.
