# Block catalog

A katalógus az Analog Devices hivatalos Toolbox Wiki szemantikai metadata-rétegét reprezentálja. Teljes Wiki-mirror nem kerül a repositoryba. Minden rekord tartalmaz kompatibilitást, control/pin metadata-t, automation mezőket és source provenance-t.

`unknown` kompatibilitás nem emelhető automatikusan `supported` értékre. Az installed SigmaStudio runtime capability source-of-truth a konkrét automation névre és elérhetőségre; az `automation.insert=runtime-discovery-required` rekordok csak probe után tekinthetők verifiednek.

The `SigmaStudio.CatalogBuilder` can import ADI DokuWiki plain-text pages with `--wiki-file` or `--wiki-url`. The importer preserves provenance and marks insertion as `runtime-discovery-required`; documentation compatibility is not treated as proof that the installed SigmaStudio exposes a matching insertion automation.

## ADAU1452 catalog

`data/catalog/adau1452/catalog.json` contains 17 ADAU1452/Sigma300 block records
derived from the local SigmaStudio 4.7 export and ADI module documentation. The
records carry `coreSupported=["ADAU1452"]`, `adau1452Compatibility`,
`nativeType` (the algorithm/plugin id prefix used by the graph normalizer) and
provenance. `CatalogStore.LoadFromDirectory` merges every catalog under
`data/catalog/*/catalog.json`; the Host therefore serves both chips without a
rebuild. `CatalogValidator` checks ADAU1452-supported records for ADI provenance
and installed-catalog availability.

Known catalog limitations: `Signal MixerC`, `L&H Loudness w/Ext Vol Ctrl`,
`LOGICst`, `GPO` and Input channel enables have empty 4.7 export descriptions;
their `controls` are empty and the warnings tell the caller to probe at runtime.
`Output` gets a synthesized `SelectedChannel` control (read-only through MCP).
