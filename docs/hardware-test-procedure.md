# Hardware test procedure

1. Telepítsd SigmaStudio 4.7 x64-et és indítsd azonos Windows user/integrity level alatt a Bridge-dzsel.
2. Ellenőrizd `sigmastudio-mcp doctor`-ral az SStudio processzt, a DLL-t és a pipe connectivityt.
3. A Capture jelenleg ki van kapcsolva. A control write engedélyezésének feltétele a verified opcode és a live readback.
4. Futtasd a Block control PoC-t Input → Gain → Output projekten.
5. Futtasd a Graph mutation PoC-t, majd save → close → reopen graph ellenőrzést.
6. HIL acceptance: 100 runtime control update és 20 deploy ciklus; a Capture/REW ellenőrzési kör jelenleg nincs a workflow-ban.

The live graph acceptance command is documented in `docs/testing.md`. It never saves the open project and requires `SIGMASTUDIO_MCP_HIL=1`.

## ADAU1452 hardware acceptance (state 2026-12-27)

Completed on 2026-12-27 with USBi + ADAU1452 + `usb uac`:

- `sigma_download` through MCP succeeded; `readyForMeasurement=true` with
  `designRevision == deployedDesignRevision`.
- DSP parameter readback at address 122 matched MCP `Single 1.Gain` writes
  (-2 -> -12 -> -2 dB) and was restored.
- `usb uac` loopback: a 1 kHz tone followed main gain (-30 -> -2 dB gave +26.5 dB
  captured 1 kHz level); lowering `Single 1_7.Gain` by 20 dB dropped captured
  1 kHz by ~18 dB while `Single 1_2` / `Single 1_5` changes did not, locating
  outputs 40/41 on the `Single 1_7` branch.
- Repeated EQ control `Mid Filter1_4.ctrl_gain_r1` at 200 Hz gave +7.5 dB
  captured increase for a +6 dB setting; restored.

Still open: `sigma_deploy` was not called separately; headphone outputs 32/33
were not captured in software; `block.add` / `block.remove`, array writes, and
`SelectedChannel` write validation remain to be tested. See
`docs/research/adau1452-hardware-verification.md`.
