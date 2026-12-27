using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SigmaStudio.Contracts;

namespace SigmaStudio.Graph;

/// <summary>
/// Reads the files produced by SigmaStudio's EXPORT_SYSTEM_FILES operation.
/// The NetList is authoritative for topology; the Schematic XML is used for
/// the visible module metadata and current control/parameter values.
///
/// SigmaStudio 4.7 exports for ADAU1452/Sigma300 use:
/// - &lt;NetList&gt;&lt;IC name="IC 1" type="ADAU1452"&gt;&lt;Schematic&gt;&lt;Algorithm ...&gt; children
/// - &lt;Schematic&gt;&lt;IC&gt;&lt;Name&gt;/&lt;PartNumber&gt;/&lt;Module&gt;...
/// Control descriptions contain GUI names with backtick sub-controls
/// (e.g. Gain`max, Frequency`lock) and repeat one ';' separated group per
/// growable repeat (e.g. each band of a multi-channel EQ).
/// </summary>
public sealed class SigmaStudioExportReader
{
    private static readonly Regex ControlPattern = new(@"(?<name>[A-Za-z_][A-Za-z0-9_`]*)\[(?<value>[^\]]*)\]", RegexOptions.Compiled);
    private static readonly Regex PinNumberPattern = new(@"_P(?<index>\d+)_", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly (string Prefix, string CatalogId)[] NativeCatalogMap =
    [
        ("ICInputADAU145X", "adau1452.input"),
        ("ICOutADAU145X", "adau1452.output"),
        ("HWGainADAU145XAlg", "adau1452.hw_gain"),
        ("DCInpAlg145X", "adau1452.dc_input"),
        ("SingleCtrlMixerS300", "adau1452.signal_mixer"),
        ("RMSTableAlgS300", "adau1452.rms_table"),
        ("LoudnessLHExt42Alg", "adau1452.loudness_ext"),
        ("TV_AVCassembly145X", "adau1452.avc"),
        ("SingleBandLevelDetS300", "adau1452.single_band_level"),
        ("SignalDetectAlgS300", "adau1452.signal_detection"),
        ("ADIsurroundAlgS300", "adau1452.adi_surround"),
        ("EQS300MultiSPHWSlewP1Alg", "adau1452.multi_channel_hw_slew_eq"),
        ("LogicAlgstSigma300", "adau1452.logic_gate"),
        ("GPOAlg300", "adau1452.gpo"),
        ("DelaySigma300PMAlg", "adau1452.growable_delay"),
        ("EQS300Invert", "adau1452.invert"),
        ("SuperBassAlgS300", "adau1452.super_bass")
    ];

    public GraphParseResult Read(string exportDirectory, string? projectPath = null, long designRevision = 0)
    {
        if (string.IsNullOrWhiteSpace(exportDirectory) || !Directory.Exists(exportDirectory))
            throw new DirectoryNotFoundException($"SigmaStudio export directory was not found: {exportDirectory}");

        var netListPath = Directory.EnumerateFiles(exportDirectory, "*_NetList.xml", SearchOption.TopDirectoryOnly).FirstOrDefault();
        var schematicPath = Directory.EnumerateFiles(exportDirectory, "*.xml", SearchOption.TopDirectoryOnly)
            .Where(path => !path.EndsWith("_NetList.xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (netListPath is null) throw new FormatException("SigmaStudio export does not contain a *_NetList.xml file.");
        if (schematicPath is null) throw new FormatException("SigmaStudio export does not contain a schematic XML file.");

        var schematic = ParseSchematic(XDocument.Load(schematicPath, LoadOptions.PreserveWhitespace));
        var netList = ParseNetList(XDocument.Load(netListPath, LoadOptions.PreserveWhitespace));
        return BuildGraph(projectPath, designRevision, schematic, netList, Path.GetFileNameWithoutExtension(schematicPath));
    }

    private static SchematicInfo ParseSchematic(XDocument document)
    {
        var root = document.Root ?? throw new FormatException("SigmaStudio schematic XML has no root element.");
        var chips = root.Descendants().Where(e => NameIs(e, "PartNumber")).Select(e => e.Value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var processors = new Dictionary<string, ProcessorSchematic>(StringComparer.OrdinalIgnoreCase);
        var containers = root.Elements().Where(e => NameIs(e, "IC")).ToArray();
        if (containers.Length == 0)
        {
            processors[string.Empty] = new ProcessorSchematic(chips.FirstOrDefault(), ParseModules(root));
        }
        else
        {
            for (var index = 0; index < containers.Length; index++)
            {
                var container = containers[index];
                var name = ChildValue(container, "Name") ?? $"IC {index + 1}";
                var chip = ChildValue(container, "PartNumber");
                processors[name] = new ProcessorSchematic(chip, ParseModules(container));
            }
        }

        var chipName = processors.Values.Select(processor => processor.Chip).FirstOrDefault(chip => !string.IsNullOrWhiteSpace(chip)) ?? chips.FirstOrDefault();
        return new SchematicInfo(chipName, processors);
    }

    private static Dictionary<string, ModuleInfo> ParseModules(XElement container)
    {
        var modules = new Dictionary<string, ModuleInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in container.Elements().Where(e => NameIs(e, "Module")))
        {
            var cell = ChildValue(module, "CellName");
            if (string.IsNullOrWhiteSpace(cell)) continue;
            var algorithms = new List<AlgorithmInfo>();
            var fallbackIndex = 0;
            foreach (var algorithm in module.Elements().Where(e => NameIs(e, "Algorithm")))
            {
                var detailedName = ChildValue(algorithm, "DetailedName") ?? ChildValue(algorithm, "AlgoName") ?? "";
                var description = ChildValue(algorithm, "Description") ?? "";
                var algorithmIndex = ParseAlgorithmIndex(ChildValue(algorithm, "AlgoName"), fallbackIndex);
                var controls = ParseControls(description, algorithmIndex);
                var parameters = algorithm.Descendants().Where(e => NameIs(e, "ModuleParameter"))
                    .Select(ParseParameter)
                    .Where(p => p is not null)
                    .Cast<ParameterDto>()
                    .ToArray();
                algorithms.Add(new AlgorithmInfo(detailedName, controls, parameters));
                fallbackIndex++;
            }
            modules[cell!] = new ModuleInfo(cell!, algorithms);
        }
        return modules;
    }

    private static NetListInfo ParseNetList(XDocument document)
    {
        var root = document.Root ?? throw new FormatException("SigmaStudio NetList XML has no root element.");
        var containers = root.Elements().Where(e => NameIs(e, "IC")).ToArray();
        if (containers.Length == 0) containers = root.Descendants().Where(e => NameIs(e, "IC")).Take(1).ToArray();
        var algorithms = new List<NetlistAlgorithm>();
        string? chip = null;
        var order = 0;
        for (var icIndex = 0; icIndex < containers.Length; icIndex++)
        {
            var ic = containers[icIndex];
            var processor = AttributeValue(ic, "name");
            if (string.IsNullOrWhiteSpace(processor)) processor = $"IC {icIndex + 1}";
            processor = processor!.Trim();
            var icChip = AttributeValue(ic, "type");
            if (!string.IsNullOrWhiteSpace(icChip)) chip ??= icChip!.Trim();

            foreach (var element in ic.Descendants().Where(e => NameIs(e, "Algorithm")))
            {
                var name = AttributeValue(element, "name") ?? $"Algorithm{order + 1}";
                var friendlyName = AttributeValue(element, "friendlyname") ?? name;
                var cell = AttributeValue(element, "cell");
                if (string.IsNullOrWhiteSpace(cell)) cell = name;
                var location = ParseLocation(AttributeValue(element, "location"));
                var sampleRateHz = ParseInt(AttributeValue(element, "FS"), 0);
                var links = element.Elements().Where(e => NameIs(e, "Link")).Select(link => new NetlistLink(
                    AttributeValue(link, "link") ?? "",
                    AttributeValue(link, "pin") ?? "",
                    string.Equals(AttributeValue(link, "dir"), "out", StringComparison.OrdinalIgnoreCase))).Where(l => l.LinkId.Length > 0).ToArray();
                algorithms.Add(new NetlistAlgorithm(processor, name, friendlyName, cell!, location, sampleRateHz, links, order++));
            }
        }
        return new NetListInfo(chip, algorithms);
    }

    private static GraphParseResult BuildGraph(string? projectPath, long designRevision, SchematicInfo schematic, NetListInfo netlist, string exportName)
    {
        if (netlist.Algorithms.Count == 0) throw new FormatException("SigmaStudio NetList contains no Algorithm elements.");

        var builders = new List<BlockBuilder>();
        var byKey = new Dictionary<string, BlockBuilder>(StringComparer.OrdinalIgnoreCase);
        foreach (var algorithm in netlist.Algorithms)
        {
            var key = $"{algorithm.Processor}\u001f{algorithm.Cell}";
            if (!byKey.TryGetValue(key, out var builder))
            {
                builder = new BlockBuilder(algorithm.Processor, algorithm.Cell, algorithm.Location);
                byKey.Add(key, builder);
                builders.Add(builder);
            }
            builder.Algorithms.Add(algorithm);
        }

        var objectNames = MakeObjectNames(builders);
        var blocks = new List<BlockDto>();
        var moduleMissingCells = new List<string>();
        foreach (var builder in builders)
        {
            var key = $"{builder.Processor}\u001f{builder.Cell}";
            var id = StableId("block", builder.Processor, builder.Cell);
            var module = FindModule(schematic, builder.Processor, builder.Cell);
            if (module is null && IsParameterizedBlock(builder)) moduleMissingCells.Add(builder.Cell);
            var controls = module?.Algorithms.SelectMany(a => a.Controls).ToArray() ?? [];
            if (module is null && builder.Algorithms[0].Name.StartsWith("ICOutADAU145X", StringComparison.OrdinalIgnoreCase))
            {
                // Output cells are omitted from the 4.7 schematic export, but the
                // official scripting sample documents SelectedChannel and a live
                // GET_OBJECT_PROPERTY("getControlValue", name, 0, 0, "SelectedChannel")
                // returns the current zero-based channel index (verified on ADAU1452).
                controls =
                [
                    new ControlDto(
                        "SelectedChannel",
                        null,
                        0,
                        null,
                        null,
                        "channel",
                        "ctrl_selectedchannel",
                        "Zero-based output channel selector; live readback verified through GET_OBJECT_PROPERTY in SigmaStudio 4.7 (observed values 1, 6, 27, 28, 35 and 36 on the reference project). MCP writes are disabled: writing an invalid channel value can raise a modal SigmaStudio error dialog (the Bridge now suppresses dialogs, but the valid channel set is not verified).",
                        "number",
                        "write-unsupported",
                        "sigmastudio-export",
                        GraphFreshness.Fresh)
                ];
            }
            var parameters = module?.Algorithms.SelectMany(a => a.Parameters).GroupBy(p => $"{p.Name}|{p.Address}", StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToArray() ?? [];
            var inputs = builder.Algorithms.SelectMany(a => a.Links.Where(l => !l.IsOutput).Select(l => l.PinName)).Distinct(StringComparer.OrdinalIgnoreCase).Select((name, index) => new PinDto(PinIndex(name, index), name, "input")).OrderBy(p => p.Index).ToArray();
            var outputs = builder.Algorithms.SelectMany(a => a.Links.Where(l => l.IsOutput).Select(l => l.PinName)).Distinct(StringComparer.OrdinalIgnoreCase).Select((name, index) => new PinDto(PinIndex(name, index), name, "output")).OrderBy(p => p.Index).ToArray();
            var first = builder.Algorithms[0];
            var catalogId = CatalogId(first.FriendlyName, first.Name);
            blocks.Add(new BlockDto(
                id,
                objectNames[key],
                builder.Cell,
                catalogId,
                first.FriendlyName,
                builder.Algorithms.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                inputs,
                outputs,
                controls,
                parameters,
                first.Location,
                builder.Cell,
                first.FriendlyName,
                string.Join("/", builder.Algorithms.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase))));
        }

        var blockByKey = builders.ToDictionary(builder => $"{builder.Processor}\u001f{builder.Cell}", builder => blocks.First(block => block.Id == StableId("block", builder.Processor, builder.Cell)), StringComparer.OrdinalIgnoreCase);
        var linkEndpoints = new Dictionary<string, List<(NetlistAlgorithm Algorithm, NetlistLink Link)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var algorithm in netlist.Algorithms)
        foreach (var link in algorithm.Links)
        {
            if (!linkEndpoints.TryGetValue(link.LinkId, out var endpoints)) linkEndpoints[link.LinkId] = endpoints = [];
            endpoints.Add((algorithm, link));
        }

        var connections = new List<ConnectionDto>();
        var warnings = new List<string>();
        foreach (var pair in linkEndpoints.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var producers = pair.Value.Where(e => e.Link.IsOutput).ToArray();
            var consumers = pair.Value.Where(e => !e.Link.IsOutput).ToArray();
            if (producers.Length == 0 || consumers.Length == 0)
            {
                warnings.Add($"NetList link '{pair.Key}' has {(producers.Length == 0 ? "no producer" : "no consumer")}.");
                continue;
            }
            foreach (var producer in producers)
            foreach (var consumer in consumers)
            {
                var sourceBlock = blockByKey[$"{producer.Algorithm.Processor}\u001f{producer.Algorithm.Cell}"];
                var targetBlock = blockByKey[$"{consumer.Algorithm.Processor}\u001f{consumer.Algorithm.Cell}"];
                if (sourceBlock.Id == targetBlock.Id) continue;
                var source = new PinRefDto(sourceBlock.ObjectName, PinIndex(producer.Link.PinName, 0), producer.Link.PinName, sourceBlock.Id);
                var target = new PinRefDto(targetBlock.ObjectName, PinIndex(consumer.Link.PinName, 0), consumer.Link.PinName, targetBlock.Id);
                // Connection identity is the topology, not the transient NetList link number:
                // SigmaStudio renumbers LinkN ids when an edge is removed and re-created.
                var id = StableId("connection", sourceBlock.Id, producer.Link.PinName, targetBlock.Id, consumer.Link.PinName);
                connections.Add(new ConnectionDto(source, target, id, pair.Key));
            }
        }

        if (moduleMissingCells.Count > 0)
            warnings.Add($"Schematic metadata is absent for {moduleMissingCells.Count} block(s) without parameterized modules ({string.Join(", ", moduleMissingCells)}); controls/parameters are empty for those blocks.");

        var sampleRate = netlist.Algorithms.Select(a => a.SampleRateHz).FirstOrDefault(rate => rate > 0);
        if (sampleRate <= 0) sampleRate = 48000;
        var project = new ProjectIdentityDto(projectPath, string.IsNullOrWhiteSpace(schematic.Chip) ? (string.IsNullOrWhiteSpace(netlist.Chip) ? "Unknown" : netlist.Chip!) : schematic.Chip!, sampleRate);
        var unknown = warnings;
        unknown.Add($"Source export: {exportName}; topology parsed from *_NetList.xml.");
        var graph = new ProjectGraphDto(project, blocks.OrderBy(b => b.Id, StringComparer.Ordinal).ToArray(), connections.GroupBy(c => c.Id ?? string.Empty, StringComparer.Ordinal).Select(g => g.First()).OrderBy(c => c.Id, StringComparer.Ordinal).ToArray(), designRevision, GraphFreshness.Fresh, unknown);
        return new GraphParseResult { Graph = GraphIdentity.WithIdentity(graph), UnknownFields = unknown.ToArray() };
    }

    private static ModuleInfo? FindModule(SchematicInfo schematic, string processor, string cell)
    {
        if (schematic.Processors.TryGetValue(processor, out var processorSchematic) && processorSchematic.Modules.TryGetValue(cell, out var found)) return found;
        // Some exports omit or normalize the IC name on one of the two files. Fall back to a
        // globally unique CellName match instead of dropping the module metadata.
        var matches = schematic.Processors.Values
            .SelectMany(entry => entry.Modules)
            .Where(pair => string.Equals(pair.Key, cell, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Value)
            .ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool IsParameterizedBlock(BlockBuilder builder)
    {
        // These blocks have no exported module metadata by design (their configuration
        // is emitted as registers/parameters in the generated headers).
        var native = builder.Algorithms[0].Name;
        return !(native.StartsWith("ICInputADAU145X", StringComparison.OrdinalIgnoreCase)
                 || native.StartsWith("ICOutADAU145X", StringComparison.OrdinalIgnoreCase)
                 || native.StartsWith("GPOAlg300", StringComparison.OrdinalIgnoreCase)
                 || native.StartsWith("LogicAlgstSigma300", StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string> MakeObjectNames(IEnumerable<BlockBuilder> builders)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in builders.GroupBy(b => b.Cell, StringComparer.OrdinalIgnoreCase))
        {
            var duplicate = group.Count() > 1;
            foreach (var builder in group) result[$"{builder.Processor}\u001f{builder.Cell}"] = duplicate ? $"{builder.Cell}::{builder.Processor}" : builder.Cell;
        }
        return result;
    }

    private static int PinIndex(string pinName, int fallback) => int.TryParse(PinNumberPattern.Match(pinName).Groups["index"].Value, out var index) ? index : fallback;

    private static string CatalogId(string friendlyName, string nativeName)
    {
        foreach (var mapping in NativeCatalogMap)
        {
            if (nativeName.StartsWith(mapping.Prefix, StringComparison.OrdinalIgnoreCase)) return mapping.CatalogId;
        }
        if (friendlyName.IndexOf("input", StringComparison.OrdinalIgnoreCase) >= 0) return "io.audio_input";
        if (friendlyName.IndexOf("output", StringComparison.OrdinalIgnoreCase) >= 0) return "io.audio_output";
        if (friendlyName.IndexOf("gain", StringComparison.OrdinalIgnoreCase) >= 0 && friendlyName.IndexOf("mixer", StringComparison.OrdinalIgnoreCase) < 0) return "volume.linear_gain";
        if (friendlyName.IndexOf("parametric", StringComparison.OrdinalIgnoreCase) >= 0 || friendlyName.IndexOf("peq", StringComparison.OrdinalIgnoreCase) >= 0) return "filter.parametric_eq";
        var normalized = Regex.Replace(friendlyName, @"[^A-Za-z0-9]+", "_").Trim('_').ToLowerInvariant();
        return normalized.Length == 0 ? $"adi.native.{nativeName}" : $"adi.native.{normalized}";
    }

    private static string StableId(string prefix, params string[] parts)
    {
        var canonical = string.Join("\u001f", parts.Select(p => p.Trim()));
        byte[] bytes;
        using (var sha = SHA256.Create()) bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        var hex = BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();
        return $"{prefix}-{hex.Substring(0, 16)}";
    }

    private static IReadOnlyList<ControlDto> ParseControls(string description, int algorithmIndex)
    {
        var controls = new List<ControlDto>();
        if (string.IsNullOrWhiteSpace(description)) return controls;
        var groups = SplitDescriptionGroups(description);
        for (var repeat = 0; repeat < groups.Count; repeat++)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in ControlPattern.Matches(groups[repeat]))
            {
                var name = match.Groups["name"].Value;
                if (name.Length == 0 || !seen.Add(name)) continue;
                var valueText = match.Groups["value"].Value.Trim();
                var isBoolean = bool.TryParse(valueText, out var boolean);
                double? numeric = isBoolean ? null : ParseNumber(valueText);
                JsonElement? typed;
                string valueType;
                if (isBoolean)
                {
                    typed = JsonSerializer.SerializeToElement(boolean);
                    valueType = "boolean";
                }
                else if (numeric is not null)
                {
                    typed = JsonSerializer.SerializeToElement(numeric.Value);
                    valueType = "number";
                }
                else if (TryParseArray(valueText, out var arrayElement))
                {
                    typed = arrayElement;
                    valueType = "array";
                }
                else
                {
                    typed = JsonSerializer.SerializeToElement(valueText);
                    valueType = "string";
                }

                var controlId = "ctrl_" + Regex.Replace(name, @"[^A-Za-z0-9]+", "_").Trim('_').ToLowerInvariant();
                if (algorithmIndex != 0) controlId += $"_a{algorithmIndex}";
                if (groups.Count > 1) controlId += $"_r{repeat}";
                controls.Add(new ControlDto(
                    name,
                    isBoolean ? (boolean ? 1 : 0) : numeric,
                    Enum: isBoolean ? ["false", "true"] : null,
                    ControlId: controlId,
                    ValueType: valueType,
                    Source: "sigmastudio-export",
                    Freshness: GraphFreshness.Fresh,
                    TypedValue: typed,
                    AlgorithmIndex: algorithmIndex,
                    RepeatIndex: repeat));
            }
        }
        return controls;
    }

    private static List<string> SplitDescriptionGroups(string description)
    {
        var groups = new List<string>();
        var start = 0;
        var depth = 0;
        for (var index = 0; index < description.Length; index++)
        {
            var character = description[index];
            if (character == '[') depth++;
            else if (character == ']' && depth > 0) depth--;
            else if (character == ';' && depth == 0)
            {
                AddGroup(groups, description.Substring(start, index - start));
                start = index + 1;
            }
        }
        AddGroup(groups, description.Substring(start));
        return groups.Count == 0 ? [description] : groups;
    }

    private static void AddGroup(List<string> groups, string candidate)
    {
        if (candidate.Contains('[')) groups.Add(candidate);
    }

    private static bool TryParseArray(string text, out JsonElement element)
    {
        element = default;
        if (!text.Contains('$')) return false;
        var parts = text.Split('$').Select(part => part.Trim()).Where(part => part.Length > 0).ToArray();
        if (parts.Length < 2) return false;
        var numbers = new double[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index])) return false;
        }
        element = JsonSerializer.SerializeToElement(numbers);
        return true;
    }

    private static int ParseAlgorithmIndex(string? algorithmName, int fallback)
    {
        if (string.IsNullOrWhiteSpace(algorithmName)) return fallback;
        var match = Regex.Match(algorithmName, @"(\d+)\s*$");
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) ? index : fallback;
    }

    private static ParameterDto? ParseParameter(XElement element)
    {
        var name = AttributeValue(element, "Name") ?? ChildValue(element, "Name");
        if (string.IsNullOrWhiteSpace(name)) return null;
        var address = AttributeValue(element, "Address") ?? ChildValue(element, "Address");
        var format = AttributeValue(element, "Type") ?? ChildValue(element, "Type");
        var value = ParseNumber(AttributeValue(element, "Value") ?? ChildValue(element, "Value"));
        return new ParameterDto(name!, address, format, value);
    }

    private static double? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (bool.TryParse(text, out var boolean)) return boolean ? 1 : 0;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return number;
        return null;
    }

    private static GraphPositionDto? ParseLocation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var matches = Regex.Matches(value, @"[XY]\s*=\s*(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        if (matches.Count < 2) return null;
        return new GraphPositionDto(ParseDouble(matches[0].Groups[1].Value), ParseDouble(matches[1].Groups[1].Value));
    }

    private static double ParseDouble(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : 0;
    private static int ParseInt(string? value, int fallback) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : fallback;
    private static string? AttributeValue(XElement element, string name) => element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value.Trim();
    private static string? ChildValue(XElement element, string name) => element.Elements().FirstOrDefault(e => NameIs(e, name))?.Value.Trim();
    private static bool NameIs(XElement element, string name) => string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);

    private sealed record SchematicInfo(string? Chip, IReadOnlyDictionary<string, ProcessorSchematic> Processors);
    private sealed record ProcessorSchematic(string? Chip, IReadOnlyDictionary<string, ModuleInfo> Modules);
    private sealed record ModuleInfo(string Cell, IReadOnlyList<AlgorithmInfo> Algorithms);
    private sealed record AlgorithmInfo(string Name, IReadOnlyList<ControlDto> Controls, IReadOnlyList<ParameterDto> Parameters);
    private sealed record NetListInfo(string? Chip, IReadOnlyList<NetlistAlgorithm> Algorithms);
    private sealed record NetlistAlgorithm(string Processor, string Name, string FriendlyName, string Cell, GraphPositionDto? Location, int SampleRateHz, IReadOnlyList<NetlistLink> Links, int Order);
    private sealed record NetlistLink(string LinkId, string PinName, bool IsOutput);
    private sealed class BlockBuilder(string processor, string cell, GraphPositionDto? location)
    {
        public string Processor { get; } = processor;
        public string Cell { get; } = cell;
        public GraphPositionDto? Location { get; } = location;
        public List<NetlistAlgorithm> Algorithms { get; } = [];
    }
}
