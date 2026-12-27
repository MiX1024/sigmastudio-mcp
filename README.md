# SigmaStudio ADAU1701 / ADAU1452 MCP Server

Helyi, Windows-only MCP control plane klasszikus SigmaStudio 4.7 + ADAU1701 / ADAU1452 (Sigma300) környezethez. A repository egy buildelhető Phase 1–6 vertical slice-t tartalmaz:

- `SigmaStudio.Mcp.Host`: Streamable HTTP MCP szerver `127.0.0.1:8766/mcp` címen;
- `SigmaStudio.Bridge`: külön Windows Bridge Named Pipe IPC-vel, STA dispatcherrel, UI Automation megfigyelővel és késői SigmaStudioServer DLL betöltéssel; a SigmaStudio 4.7 interophoz net48 buildet használ;
- `SigmaStudio.Core`: revision protection, idempotent mutation, lock, path policy és in-memory backend;
- `SigmaStudio.Graph`: tolerant generic parser plus a real SigmaStudio `Schematic` + `*_NetList.xml` export normalizer with deterministic block/connection IDs;
- `SigmaStudio.Catalog`: offline, provenance-bearing ADAU1701 és ADAU1452 katalógus;
- `SigmaStudio.Cli`: `doctor` és `ui-dump` diagnosztikai parancsok.

## ADAU1452 (Sigma300)

The repository also targets classic SigmaStudio 4.7 + ADAU1452. Locally validated
on 2026-12-27 against `adau1452 qcc3084 tas6424e 6CH.dspproj`: live export/graph
(39 blocks / 52 connections), repeat-aware control read/write with live readback,
direction-relative pin mapping, rename, connection edit, offline compile/export,
and transaction rollback. A hardware pass with a connected USBi + ADAU1452 and a
`usb uac` loopback followed on 2026-12-27: MCP download, DSP parameter readback and
audio loopback (gain and repeated EQ controls) all passed. See
[docs/adau1452.md](docs/adau1452.md) (English),
[docs/adau1452-zh.md](docs/adau1452-zh.md) (中文),
[docs/research/adau1452-runtime-findings.md](docs/research/adau1452-runtime-findings.md),
[docs/research/adau1452-hardware-verification.md](docs/research/adau1452-hardware-verification.md),
and [ADR-0009](docs/adr/ADR-0009-adau1452-sigma300-support.md).

## Gyors indítás

Előfeltétel: Windows és .NET 8 SDK. A specifikáció .NET 10-et céloz; a jelenlegi gépen csak a .NET 8 SDK állt rendelkezésre, ezért a kód net8.0-kompatibilis és .NET 10-re közvetlenül targetálható.

```powershell
dotnet restore SigmaStudioMcp.sln
dotnet build SigmaStudioMcp.sln -c Release
dotnet test SigmaStudioMcp.sln -c Release
dotnet run --project src/SigmaStudio.Mcp.Host
```

Health check: `http://127.0.0.1:8766/health`. MCP endpoint: `http://127.0.0.1:8766/mcp`.

Alapértelmezésben az alkalmazás biztonságos in-memory backenddel indul, így SigmaStudio és USBi nélkül is kipróbálható. Valós Bridge használatához (a SigmaStudio 4.7 szerver DLL-je .NET Framework WCF-t használ, ezért a live bridge net48):

```powershell
dotnet build src/SigmaStudio.Bridge -c Release -f net48
& .\src\SigmaStudio.Bridge\bin\Release\net48\SigmaStudio.Bridge.exe --sigmaStudioServerPath="C:\Program Files\Analog Devices\SigmaStudio 4.7\Analog.SigmaStudioServer.dll"
```

Az MCP host konfigurációjában állítsd a `SigmaStudio:Backend` értékét `Bridge`-re. A proprietary ADI DLL-t tilos a repositoryba másolni; az adapter csak helyi telepítésből tölti be reflectionnel.

## Biztonsági alapok

Az MCP host kizárólag loopbackre bindol, a Host/Origin értékeket validálja, a Bridge pipe aktuális Windows userre ACL-ezett, a raw parameter/register API pedig alapértelmezésben nem jelenik meg. `.dspproj` fájl közvetlen módosítása nincs a kódban.

## Állapot

Az in-memory backend és a protokoll/graph/catalog tesztek működnek. A SigmaStudio 4.7 interopot a helyi környezetben ellenőriztük: a szerver DLL példányosítása, UI Automation ablakfelderítés, `LINK`, `COMPILE`, `DOWNLOAD`, valamint a valós `EXPORT_SYSTEM_FILES` alapú live graph extraction sikeres volt. A jelenlegi projekt exportja 28 normalizált vizuális blokkot és 53 kapcsolatot adott vissza; két egymást követő export azonos blokk- és kapcsolat-ID-kat eredményezett. A graph transaction, export-alapú checkpoint/undo rollback és UI status bekerült. A production `block.setControl` útvonal a dokumentált `SET_OBJECT_PROPERTY` szerződésen keresztül működik, és élő GET readback után jelez sikert; sikertelen ellenőrzésnél visszaállítást kísérel meg. A Capture kódja megmaradt későbbi opcionális bizonyítéknak, de jelenleg kikapcsolt állapotú, nem része a snapshotoknak vagy a control-write ellenőrzésének, és a Capture toolok `CAPTURE_UNAVAILABLE` hibát adnak. A tiszta újraindítás utáni production HIL acceptance az ADAU1452 projektön 2026-12-27-én lefutott (9/9); a régi ADAU1701 fixture megnyitása még nyitott kérdés. A blokk-hozzáadás továbbra is explicit védelmi kapu mögött marad; az átnevezés ADAU1452-n ellenőrzött. A strukturális adapter az exportált `P<n>` indexeket a szerver 0-alapú, irányonkénti pin-sorszámaira fordítja (nem `P<n>-1`); a strukturális HIL tesztek (SIGMASTUDIO_MCP_HIL_STRUCTURAL) még nem futottak automatikusan; a kézi ADAU1452 connection remove/add és tranzakciós rollback tesztek sikeresek voltak.

Részletes terv: [SigmaStudio ADAU1701 MCP Server – fejlesztési terv és műszaki specifikáció](SigmaStudio%20ADAU1701%20MCP%20Server%20%E2%80%93%20fejleszt%C3%A9si%20terv%20%C3%A9s%20m%C5%B1szaki%20specifik%C3%A1ci%C3%B3.md).

## ADAU1452 állapot (2026-12-27)

A helyi ADAU1452 projekten a live export 39 blokkot és 52 kapcsolatot adott vissza.
A repeat-aware kontrollok írása/readbackje, az átnevezés, a pin-ordinal alapú
connection edit, az offline `COMPILE`/`EXPORT_SYSTEM_FILES` és a tranzakciós
rollback sikeres volt. **Hardware update (2026-12-27):** a USBi + ADAU1452 and the `usb uac` loopback were connected; `sigma_download` (with stale-pipe retry), DSP parameter readback (address 122), and audio loopback checks for main gain, branch gain and repeated EQ controls passed. All tested controls were restored; no explicit `sigma_project_save` was issued (the file timestamp changed at 14:28:44, which may be a user/SigmaStudio save; see the hardware notes). `block.add` remains guarded, `SelectedChannel` remains read-only, and `sigma_deploy` / headphone outputs 32/33 were not separately measured. Details: [docs/research/adau1452-hardware-verification.md](docs/research/adau1452-hardware-verification.md). Részletek: [docs/adau1452.md](docs/adau1452.md) és
[docs/adau1452-zh.md](docs/adau1452-zh.md).
