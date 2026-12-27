# Source register

- Analog Devices SigmaStudio/SigmaDSP Wiki — Toolbox and SigmaStudioServer documentation; source-of-truth for block/control semantics.
- Microsoft Windows UI Automation documentation — selector/accessibility behavior.
- Model Context Protocol C# SDK — ASP.NET Core Streamable HTTP and attribute-based tools/resources: https://github.com/modelcontextprotocol/csharp-sdk
- MCP specification — Streamable HTTP and loopback transport requirements: https://modelcontextprotocol.io/specification

A repository nem tartalmaz Analog Devices proprietary DLL-t, teljes Wiki-másolatot vagy `.dspproj` reverse-engineered modellt.

## ADAU1452 sources added 2026-12-27

- Analog Devices Wiki: SigmaStudioServer, scripting from Python, IScripted, sample scripts, Export System Files specification (SigmaStudio+ mirrors the 4.7 NetList schema), and module pages for Gain, Single Control Mixer, Delay, Loudness, AVC, ADIsurround, Super Bass, RMS Table, Signal Detection, Single Band Level Detector, Logic Gate and GPIO.
- Analog Devices EngineerZone: export without hardware (583363), ADAU1452 scripting / addAlgorithm / control values (598657, 598692), Python COM array arguments (534341), parameter-by-name read limitations (552484).
- GitHub references: `MiX1024/adau1452-esp32-controller`, `mzulus/ESP32_ADAU1452_RAM_Loader`, `blus-audio/sigmadsp`, `hifiberry/hifiberry-dsp`, `aventuri/sigma_tcp`, `The1TrueJoe/sigmastudio-plus-action`.
- Local evidence: `docs/research/adau1452-runtime-findings.md` (SigmaStudio 4.7.0.1831, local export `live-export`, project `adau1452 qcc3084 tas6424e 6CH.dspproj`).
