global using Xunit;
using SigmaStudio.Contracts;
using SigmaStudio.Core;

namespace SigmaStudio.IntegrationTests;

/// <summary>
/// Opt-in acceptance test for a live SigmaStudio 4.7 session with an ADAU1452
/// project open (the reference project is adau1452 qcc3084 tas6424e 6CH).
/// It is read-only: it refreshes the graph and inspects exported metadata.
/// </summary>
public sealed class Adau1452HilTests
{
    [Fact]
    [Trait("Category", "HIL")]
    public async Task Live_adau1452_graph_exposes_repeat_controls_backtick_names_and_output_selected_channel()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("SIGMASTUDIO_MCP_HIL_ADAU1452"), "1", StringComparison.Ordinal)) return;

        var automation = new NamedPipeSigmaStudioAutomation(connectTimeout: TimeSpan.FromSeconds(5));
        var refresh = await automation.ExecuteAsync(new AutomationCommand("graph.refreshLive"), CancellationToken.None);
        Assert.True(refresh.Ok, refresh.ErrorMessage);
        var snapshot = await automation.GetSnapshotAsync(CancellationToken.None);

        Assert.True(snapshot.Connected);
        Assert.Equal("SigmaStudioServer", snapshot.Backend);
        Assert.Equal("ADAU1452", snapshot.Graph.Project.Chip);

        var filter = snapshot.Graph.Blocks.Single(block => block.ObjectName == "Mid Filter1_2");
        var qControls = filter.Controls.Where(control => control.Name == "Q").ToArray();
        Assert.True(qControls.Length >= 4);
        Assert.Contains(qControls, control => control.ControlId == "ctrl_q_r0" && control.AlgorithmIndex == 0 && control.RepeatIndex == 0);
        Assert.Contains(qControls, control => control.ControlId == "ctrl_q_r1" && control.AlgorithmIndex == 0 && control.RepeatIndex == 1);

        var gain = snapshot.Graph.Blocks.Single(block => block.ObjectName == "Single 1");
        Assert.Contains(gain.Controls, control => control.Name == "Gain`max");
        Assert.Contains(gain.Controls, control => control.Name == "Gain");
        Assert.Equal(
            new[] { new PinDto(2, "O_C49_A0_P2_out", "output"), new PinDto(4, "O_C49_A0_P4_out", "output") },
            gain.Outputs);

        var output = snapshot.Graph.Blocks.First(block => block.CatalogId == "adau1452.output");
        Assert.Contains(output.Controls, control => control.Name == "SelectedChannel");
        Assert.DoesNotContain(snapshot.Graph.Blocks, block => block.CatalogId == "io.audio_input" || block.CatalogId == "volume.linear_gain");
    }
}
