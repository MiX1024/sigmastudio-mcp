# ADAU1452 hardware verification (2026-12-27)

First hardware-in-the-loop run with the USBi/ADAU1452, the user's test sound card
(`usb uac`) and the user's `adau1452 qcc3084 tas6424e 6CH.dspproj` open in
SigmaStudio 4.7.

## Setup

- SigmaStudio 4.7.0.1831, `D:\APPS\SigmaStudio 4.7`.
- USBi present (`USB\VID_0456&PID_7031`); audio endpoints `usb uac` (2 in / 2 out)
  and `QCC3084` present; project open at 48 kHz (user changed it from the
  earlier 96 kHz state).
- Bridge net48 (`SigmaStudio.Bridge.exe`) with no explicit server path; Host
  `SigmaStudio.Mcp.Host` in `Bridge` mode on `http://127.0.0.1:8766/mcp`.
- Per the user: ADAU1452 outputs **40/41** feed the `usb uac` sound card;
  outputs **32/33** feed the headphones they are listening to.
- Capture was performed with Python `sounddevice` from `麦克风 (usb uac)`;
  playback of a 1 kHz tone was sent to `扬声器 (usb uac)`. The loopback path is
  therefore: PC → usb uac playback → ADAU1452 input → DSP processing → ADAU1452
  outputs 40/41 → usb uac capture → PC.

## 1. MCP download / ready state

- `sigma_download` via MCP returned `ok=true`; status became
  `Active: Downloaded`, `designRevision=1`, `deployedDesignRevision=1`,
  `readyForMeasurement=true`.
- After a user-side SigmaStudio restart, the Bridge's old WCF proxy failed on the
  first download with `pipe is being closed (232)`; a second call succeeded.
  The adapter was then changed to recreate the proxy and retry once on this
  stale-pipe condition. After another SigmaStudio restart, a **single**
  `sigma_download` call completed the reconnect + link/compile/download in
  7.79 s and returned `readyForMeasurement=true`; this was verified again after
  the final Bridge restart.
- `READ_VERSION_SHARC` / `READ_MIPS_SHARC` returned 0 for `IC 1` (not useful for
  the Sigma300 target); not used as evidence.

## 2. Hardware parameter readback (proves control writes reach the DSP)

Export of the live project (`D:\AI\sigmastudio\logs\hw-export\current.*`)
identified `Single 1`'s HW-gain target at DSP parameter address **122**
(`HWGainADAU145XAlg1target`, 8.24). Direct SigmaStudioServer
`PARAMETER_READ("IC 1", 122, 8, 24)` was sampled around MCP control writes:

| Step | MCP action | Hardware readback at address 122 |
|---|---|---|
| Before | — | `0.7943282` (10^(-2/20), Gain = -2 dB) |
| After | `sigma_block_set_control` `Single 1.Gain` -> -12 | `0.2511886` (10^(-12/20)) |
| Restored | `Single 1.Gain` -> -2 | `0.7943282` |

The MCP control-write path, including live readback verification, therefore
changes the actual DSP parameter memory, not only the SigmaStudio GUI model.
`PARAMETER_READ_FLOAT` and `PARAMETER_READ_FLOAT_USING_NAME` returned
near-denormal values for this parameter; the 8.24 `PARAMETER_READ` overload was
the reliable readback.

## 3. End-to-end audio loopback

With a 1 kHz tone played from the PC to `usb uac` and captured from `usb uac`,
the captured level follows the DSP controls. (Tone amplitude 0.03; values are
captured 1 kHz FFT amplitude, not calibrated dBFS.)

| Main `Single 1.Gain` | Captured 1 kHz amplitude | Change |
|---|---|---|
| -30 dB | 0.000088 (-81.2 dB) | — |
| -2 dB | 0.001851 (-54.7 dB) | **+26.5 dB** for a 28 dB gain step |

Baseline with no playback was about -96 dB RMS (noise floor); a tone was
clearly present in the capture only while played. These readings confirm the
full chain: MCP → SigmaStudioServer → USBi → ADAU1452 processing → outputs
40/41 → usb uac capture.

### Branch identification (main gain fixed at -20 dB, 1 kHz tone 0.03)

| Branch control lowered by 20 dB | Captured 1 kHz amplitude | Result |
|---|---|---|
| `Single 1_7.Gain` (2 -> -18) | -74.3 dB -> **-92.3 dB** | UAC audio passes through this branch (low/woofer branch) |
| `Single 1_2.Gain` (0 -> -20) | -74.3 dB -> -74.5 dB | no effect on UAC |
| `Single 1_5.Gain` (2 -> -18) | -74.3 dB -> -71.2 dB | no effect on UAC |
| `Single 1_9.Gain` (4 -> -16) | -74.3 dB -> -77.3 dB | small effect |

So outputs 40/41 are on the `Single 1_7` (low-frequency) branch, consistent with
the `SelectedChannel` readings (左低音 35, 右低音 36, 左中低音 27, 右中低音 28,
左中高音 6, 右中高音 1) if the GUI's physical output numbering is offset by
+5 (35/36 -> 40/41, 27/28 -> 32/33). The +5 mapping is an observation, not
independently verified in software. The user's headphone outputs 32/33 were not
captured separately.

## 4. Repeated-control EQ test (hardware)

`Mid Filter1_4` is in the UAC branch. Its three repeat groups had:
repeat 0 = 75 Hz, repeat 1 = 200 Hz (Boost -20), repeat 2 = 1500 Hz.
With main gain at -20 dB and a **200 Hz** tone (amplitude 0.03):

| Control change | Captured 200 Hz amplitude | Change vs baseline |
|---|---|---|
| baseline (`ctrl_gain_r1` = 0, `ctrl_boost_r1` = -20) | 0.001203 (-58.4 dB) | — |
| `ctrl_boost_r1` -20 -> 0 | 0.001235 (-58.2 dB) | no significant change (Boost not active for this band/type) |
| `ctrl_gain_r1` 0 -> +6 | 0.002857 (-50.9 dB) | **+7.5 dB** |

This confirms the repeat-aware `controlId` route (`ctrl_gain_r1` addressed the
second EQ band, not the first) reaches the DSP and changes the audio response.
All controls were restored afterwards.

## 5. Final state

- All tested controls were restored to their pre-test values:
  `Single 1.Gain=-2`, `Single 1_7.Gain=2`, `Single 1_2.Gain=0`,
  `Single 1_5.Gain=2`, `Single 1_9.Gain=4`,
  `Mid Filter1_4` band 1 Gain=0/Boost=-20, band 2 Frequency=1500/Gain=0.
- `sigma_status`: `ActiveDownloaded`, `readyForMeasurement=true`, design
  revision matched the deployed revision at download time.
- No explicit `sigma_project_save` was issued by these tests. The `.dspproj` on disk changed at 14:28:44 (size 133173) during the session, which may be a user or SigmaStudio save; all control changes were restored.
- `sigma_deploy` was not called separately; `sigma_download` (which performs
  link + compile + download) was verified. The user's hardware outputs 32/33
  were not captured in software; only the 40/41 -> `usb uac` path was measured.

## Reproduce (local scripts used)

- `D:\AI\sigmastudio\workbench\scripts\hw-param-test.py`, `probe-hw-param.ps1` — hardware parameter
  readback around an MCP control write.
- `D:\AI\sigmastudio\workbench\scripts\play-tone.py`, `test-uac-loop3.py`,
  `test-uac-gain-check.py`, `hw-route-test.py`, `hw-eq-test2.py` — tone playback
  to `usb uac`, capture from `usb uac`, and MCP control changes.
- `D:\AI\sigmastudio\logs\hw-export\current.*` — export used to find parameter
  addresses; `D:\AI\sigmastudio\logs\uac-*.wav` — captured audio.
