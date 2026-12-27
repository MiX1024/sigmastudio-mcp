# Architecture

Az alkalmazás két processz:

```text
MCP client → SigmaStudio.Mcp.Host (.NET) → Windows Named Pipe → SigmaStudio.Bridge (STA) → SigmaStudioServer/UIA → SigmaStudio 4.7
```

Az MCP host tartja a design/runtime/deployed revisioneket, a global operation lockot, a path policyt és a magas szintű tool contractokat. A Bridge egyetlen dedicated STA threaden futtat minden COM/reflection/UI Automation műveletet. A Bridge összeomlása ezért nem állítja le a hostot.

Az ADI assemblyt a `SigmaStudioServerAdapter` reflectionnel tölti be a helyi installból. Exact object- és algorithm-nevek runtime discovery nélkül nincsenek hardcode-olva.

## ADAU1452 additions

The Bridge is target-agnostic. It discovers the installed SigmaStudio 4.7 server
DLL through the uninstall registry (with explicit override and Program Files
fallbacks), proxies every SigmaStudioServer call on one STA thread, and recreates
the WCF proxy after any server-call failure. The graph normalizer handles
multi-IC ADAU1452 exports; pin translation (exported `P<n>` -> zero-based
direction-relative ordinal) lives at the adapter boundary (`PinIndexMapping`).
Catalogs for both chips are merged from `data/catalog/*/catalog.json`. The UI
observer caches SigmaStudio window/status-bar elements and reads only their
current text after the first discovery. `SET_LOGGING_MODE(true)` is enabled after
loading to keep modal SigmaStudio dialogs from blocking the WCF server.
