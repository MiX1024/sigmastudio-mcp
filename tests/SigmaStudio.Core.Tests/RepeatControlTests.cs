global using Xunit;
using System.Text.Json;
using SigmaStudio.Catalog;
using SigmaStudio.Contracts;
using SigmaStudio.Core;
using SigmaStudio.Graph;

namespace SigmaStudio.Core.Tests;

public sealed class RepeatControlTests
{
    [Fact]
    public async Task Bare_name_is_ambiguous_for_repeated_controls_and_control_id_targets_one_repeat()
    {
        var automation = new RepeatControlAutomation();
        var options = new SigmaStudioOptions { AllowArbitraryPaths = true };
        var runtime = new SigmaRuntime(automation, new ProjectPathPolicy(options), new GraphValidator(), () => new CatalogStore().Blocks, options);

        var snapshot = await automation.GetSnapshotAsync(CancellationToken.None);
        var revision = snapshot.State.DesignRevision;

        var ambiguous = await runtime.BlockSetControlAsync(
            new SetControlInput("Filter1", "Q", JsonSerializer.SerializeToElement(15.0), new MutationInput(revision, "ambiguous-1")),
            CancellationToken.None);
        Assert.False(ambiguous.Ok);
        Assert.Equal("CONTROL_AMBIGUOUS", ambiguous.Error!.Code);
        Assert.NotNull(ambiguous.Error.Details);
        Assert.Equal(new[] { "ctrl_q_r0", "ctrl_q_r1" }, Assert.IsType<string[]>(ambiguous.Error.Details!["candidates"]));

        var selected = await runtime.BlockSetControlAsync(
            new SetControlInput("Filter1", "ctrl_q_r1", JsonSerializer.SerializeToElement(15.0), new MutationInput(revision, "repeat-1")),
            CancellationToken.None);
        Assert.True(selected.Ok, selected.Error?.Message);
        var selectedData = JsonSerializer.SerializeToElement(selected.Data);
        Assert.True(selectedData.GetProperty("verified").GetBoolean());
        var change = selectedData.GetProperty("changes")[0];
        Assert.Equal("ctrl_q_r1", change.GetProperty("controlId").GetString());
        Assert.Equal(0, change.GetProperty("algorithmIndex").GetInt32());
        Assert.Equal(1, change.GetProperty("repeatIndex").GetInt32());
        Assert.Equal(15, change.GetProperty("observedValue").GetDouble());

        var after = await runtime.BlockGetAsync("Filter1", refreshControls: true, CancellationToken.None);
        Assert.True(after.Ok, after.Error?.Message);
        var afterData = JsonSerializer.SerializeToElement(after.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var controls = afterData.GetProperty("controls").EnumerateArray().ToArray();
        var r0 = controls.Single(control => control.GetProperty("controlId").GetString() == "ctrl_q_r0");
        var r1 = controls.Single(control => control.GetProperty("controlId").GetString() == "ctrl_q_r1");
        Assert.Equal(1.4, r0.GetProperty("value").GetDouble());
        Assert.Equal(15, r1.GetProperty("value").GetDouble());
    }

    [Fact]
    public async Task Readback_unavailable_control_is_rejected_before_any_write()
    {
        var automation = new RepeatControlAutomation();
        var options = new SigmaStudioOptions { AllowArbitraryPaths = true };
        var runtime = new SigmaRuntime(automation, new ProjectPathPolicy(options), new GraphValidator(), () => new CatalogStore().Blocks, options);
        var snapshot = await automation.GetSnapshotAsync(CancellationToken.None);

        var result = await runtime.BlockSetControlAsync(
            new SetControlInput("Filter1", "slewType", JsonSerializer.SerializeToElement("Linear"), new MutationInput(snapshot.State.DesignRevision, "enum-1")),
            CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("CONTROL_READBACK_UNAVAILABLE", result.Error!.Code);
        Assert.Equal(0, automation.WriteCount);
    }

    [Fact]
    public async Task Write_unsupported_control_is_rejected_before_any_write()
    {
        var automation = new RepeatControlAutomation();
        var options = new SigmaStudioOptions { AllowArbitraryPaths = true };
        var runtime = new SigmaRuntime(automation, new ProjectPathPolicy(options), new GraphValidator(), () => new CatalogStore().Blocks, options);
        var snapshot = await automation.GetSnapshotAsync(CancellationToken.None);

        var result = await runtime.BlockSetControlAsync(
            new SetControlInput("Filter1", "ctrl_selectedchannel", JsonSerializer.SerializeToElement(1), new MutationInput(snapshot.State.DesignRevision, "readonly-1")),
            CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("CONTROL_WRITE_UNSUPPORTED", result.Error!.Code);
        Assert.Equal(0, automation.WriteCount);
    }

    /// <summary>
    /// Minimal fake backend exposing a block with repeated controls, a backtick
    /// control and one export-only enum control. It applies setControl writes so
    /// the runtime's live-readback verification can be exercised without ADI DLLs.
    /// </summary>
    private sealed class RepeatControlAutomation : ISigmaStudioAutomation
    {
        private long _designRevision = 1;
        private ProjectGraphDto _graph = BuildGraph();

        public string BackendName => "FakeRepeat";
        public int WriteCount { get; private set; }

        public Task<AutomationSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            var state = new ProjectStateDto("fake.dspproj", "fake", "ADAU1452", 96000, false, _designRevision, 0, null, SigmaStudioState.DesignMode, false);
            return Task.FromResult(new AutomationSnapshot(state, _graph with { DesignRevision = _designRevision }, [], BackendName, true));
        }

        public Task<AutomationResult> ExecuteAsync(AutomationCommand command, CancellationToken cancellationToken)
        {
            var payload = command.Parameters is null ? default : JsonSerializer.SerializeToElement(command.Parameters, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            switch (command.Name)
            {
                case "block.getControls":
                case "graph.refreshLive":
                    return Task.FromResult(AutomationResult.Success(new { block = "Filter1", controls = _graph.Blocks[0].Controls }));
                case "block.setControl":
                    WriteCount++;
                    var controlId = payload.TryGetProperty("controlId", out var idElement) ? idElement.GetString() : null;
                    var controlName = payload.GetProperty("control").GetString();
                    var value = payload.GetProperty("value");
                    var controls = _graph.Blocks[0].Controls.Select(control =>
                    {
                        var match = controlId is not null
                            ? string.Equals(control.ControlId, controlId, StringComparison.OrdinalIgnoreCase)
                            : string.Equals(control.Name, controlName, StringComparison.OrdinalIgnoreCase) &&
                              control.AlgorithmIndex == payload.GetProperty("algorithmIndex").GetInt32() &&
                              control.RepeatIndex == payload.GetProperty("repeatIndex").GetInt32();
                        if (!match) return control;
                        return control with
                        {
                            Value = value.TryGetDouble(out var number) ? number : null,
                            TypedValue = value.Clone(),
                            ValueType = ControlValueJson.ValueType(value)
                        };
                    }).ToArray();
                    _graph = _graph with { Blocks = [_graph.Blocks[0] with { Controls = controls }] };
                    return Task.FromResult(AutomationResult.Success(new { set = true }));
                default:
                    return Task.FromResult(AutomationResult.Success(new { }));
            }
        }

        private static ProjectGraphDto BuildGraph()
        {
            var controls = new[]
            {
                new ControlDto("Q", 1.4, ControlId: "ctrl_q_r0", ValueType: "number", Source: "live-sigmastudio-property", Freshness: GraphFreshness.Fresh, TypedValue: JsonSerializer.SerializeToElement(1.4), AlgorithmIndex: 0, RepeatIndex: 0),
                new ControlDto("Q", 13.59, ControlId: "ctrl_q_r1", ValueType: "number", Source: "live-sigmastudio-property", Freshness: GraphFreshness.Fresh, TypedValue: JsonSerializer.SerializeToElement(13.59), AlgorithmIndex: 0, RepeatIndex: 1),
                new ControlDto("slewType", null, ControlId: "ctrl_slewtype", ValueType: "string", UpdateMode: "readback-unavailable", Source: "sigmastudio-export", Freshness: GraphFreshness.Fresh, TypedValue: JsonSerializer.SerializeToElement("Exponential2"), AlgorithmIndex: 0, RepeatIndex: 0),
                new ControlDto("SelectedChannel", 0, Min: 0, Max: 15, ControlId: "ctrl_selectedchannel", ValueType: "number", UpdateMode: "write-unsupported", Source: "live-sigmastudio-property", Freshness: GraphFreshness.Fresh, TypedValue: JsonSerializer.SerializeToElement(0), AlgorithmIndex: 0, RepeatIndex: 0)
            };
            var block = new BlockDto("block-filter", "Filter1", "Filter1", "adau1452.multi_channel_hw_slew_eq", "Multi-Channel HW Slew - Single Precision", ["EQS300MultiSPHWSlewP1Alg2"],
                [new PinDto(1, "I_C20_A0_P1_in", "input")], [new PinDto(2, "O_C20_A0_P2_out", "output")], controls, [], null, "Filter1", "Multi-Channel HW Slew - Single Precision", "EQS300MultiSPHWSlewP1Alg2");
            return new ProjectGraphDto(new ProjectIdentityDto("fake.dspproj", "ADAU1452", 96000), [block], [], 1, GraphFreshness.Fresh);
        }
    }
}
