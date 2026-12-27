# Changelog

## 0.1.0 - 2026-09-12

- létrejött a kétprocesszes host/bridge repository;
- elkészült a loopback Streamable HTTP MCP host és a Named Pipe wire protocol;
- elkészült az in-memory ADAU1701 graph, project, build/deploy és capture vertical slice;
- elkészült a tolerant graph parser, validator és offline catalog fixture;
- elkészültek a build gate unit/contract tesztjei és a szükséges üzemeltetési dokumentumok.

## 0.2.0 - 2026-12-27

- ADAU1452 (Sigma300) export/graph support: multi-IC NetList, backtick control names, repeat groups with algorithm/repeat indices and stable controlIds, synthetic read-only Output SelectedChannel;
- direction-relative ordinal pin mapping for CONNECT_OBJECT / DISCONNECT_OBJECT (fixes grown ADAU1452 blocks where P<n>-1 was wrong);
- repeat-aware control write path with CONTROL_AMBIGUOUS / CONTROL_READBACK_UNAVAILABLE / CONTROL_WRITE_UNSUPPORTED gates;
- WCF proxy recreation on faults and SET_LOGGING_MODE(true) to prevent modal dialogs from blocking the server;
- COMPILE-before-EXPORT handling (4.7 exports stale NetList after edits otherwise) and idempotent project.open for an already-open file;
- block.rename verified via SET_OBJECT_PROPERTY("setName", old, new);
- merged multi-chip catalogs with data/catalog/adau1452/catalog.json (17 blocks) and sigmastudio://catalog/adau1452 resource;
- cached UI Automation status elements (fast snapshots) and "Compiled, Comms Failed" normalization;
- ADAU1452 unit/HIL tests; mutation HIL helper now serializes BlockDto with web JSON options;
- System.Text.Json 10.0.16 to clear NuGet audit build failures.

- hardware validation (USBi + ADAU1452 + usb uac): MCP sigma_download and DSP parameter readback verified, audio loopback for main gain/branch gain/repeated EQ controls passed; stale-pipe proxy retry added; output SelectedChannel metadata corrected (no max=15; observed values up to 36); docs updated.
