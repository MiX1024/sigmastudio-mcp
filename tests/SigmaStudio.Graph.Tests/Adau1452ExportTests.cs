global using Xunit;
using SigmaStudio.Graph;

namespace SigmaStudio.Graph.Tests;

public sealed class Adau1452ExportTests
{
    private const string Schematic = """
        <Schematic>
          <IC>
            <Name>IC 1</Name>
            <PartNumber>ADAU1452</PartNumber>
            <Module>
              <CellName>Stereo Gain</CellName>
              <Algorithm>
                <AlgoName>ALG0</AlgoName>
                <DetailedName>HWGainADAU145XAlg1</DetailedName>
                <Description>Gain (HW slew)( 1 ) : Gain`max[ 50 ],Gain`min[ -50 ],Gain`res[ 50 ],Gain[ -16 ],slewType[ Exponential2 ];</Description>
                <ModuleParameter><Name>HWGainADAU145XAlg1target</Name><Type>FixedPoint</Type><Address>10</Address><Value>0.158</Value></ModuleParameter>
              </Algorithm>
            </Module>
            <Module>
              <CellName>Mid Filter1_2</CellName>
              <Algorithm>
                <AlgoName>ALG0</AlgoName>
                <DetailedName>EQS300MultiSPHWSlewP1Alg2</DetailedName>
                <Description> Multi-Channel HW Slew - Single Precision( 2 ) : Frequency`lock[ False ],Gain[ 0 ],Q[ 1.4 ],Slope`res[ 20 ],Frequency[ 300 ],Boost`max[ 0 ],FilterEnable[ True ];Frequency`lock[ False ],Gain[ 0 ],Q[ 13.59 ],Slope`res[ 20 ],Frequency[ 1800 ],Boost`max[ 10 ],FilterEnable[ True ];</Description>
              </Algorithm>
            </Module>
          </IC>
          <IC>
            <Name>IC 2</Name>
            <PartNumber>ADAU1452</PartNumber>
            <Module>
              <CellName>Inv1_9</CellName>
              <Algorithm>
                <AlgoName>ALG0</AlgoName>
                <DetailedName>EQS300Invert1</DetailedName>
                <Description>Invert( 1 ) : OnOff[ True ];</Description>
              </Algorithm>
            </Module>
          </IC>
        </Schematic>
        """;

    private const string NetList = """
        <NetList>
          <IC name=" IC 1 " type="ADAU1452"><Schematic>
            <Algorithm name="ICInputADAU145X1" friendlyname="ADAU145x Inputs 0-15 " cell="Input1 " location="{X=0, Y=0} " Growth="2 " GrowthB="0" FS="96000">
              <Link pin="O_C0_A0_P1_out" dir="out" link="Link1" />
              <Link pin="O_C0_A0_P2_out" dir="out" link="Link2" />
            </Algorithm>
            <Algorithm name="HWGainADAU145XAlg1" friendlyname="Gain (HW slew) " cell="Stereo Gain " location="{X=10, Y=20} " Growth="2 " GrowthB="0">
              <Link pin="I_C49_A0_P1_in" dir="in" link="Link1" />
              <Link pin="I_C49_A0_P3_in" dir="in" link="Link2" />
              <Link pin="O_C49_A0_P2_out" dir="out" link="Link3" />
              <Link pin="O_C49_A0_P4_out" dir="out" link="Link4" />
            </Algorithm>
            <Algorithm name="EQS300MultiSPHWSlewP1Alg2" friendlyname="Multi-Channel HW Slew - Single Precision " cell="Mid Filter1_2 " location="{X=100, Y=0} " Growth="2 " GrowthB="0">
              <Link pin="I_C20_A0_P1_in" dir="in" link="Link3" />
              <Link pin="I_C20_A0_P3_in" dir="in" link="Link4" />
              <Link pin="O_C20_A0_P2_out" dir="out" link="Link5" />
              <Link pin="O_C20_A0_P4_out" dir="out" link="Link6" />
            </Algorithm>
            <Algorithm name="ICOutADAU145X1" friendlyname="Output " cell="左低音 " location="{X=200, Y=0}">
              <Link pin="I_C25_A0_P1_in" dir="in" link="Link5" />
            </Algorithm>
            <Algorithm name="ICOutADAU145X2" friendlyname="Output " cell="右低音 " location="{X=200, Y=50}">
              <Link pin="I_C26_A0_P1_in" dir="in" link="Link6" />
            </Algorithm>
            <Algorithm name="MysteryAlg1" friendlyname="Mystery " cell="Mystery1 " location="{X=300, Y=0}" />
          </Schematic></IC>
          <IC name=" IC 2 " type="ADAU1452"><Schematic>
            <Algorithm name="EQS300Invert1" friendlyname="Invert " cell="Inv1_9 " location="{X=0, Y=100}" />
          </Schematic></IC>
        </NetList>
        """;

    [Fact]
    public void Adau1452_export_parses_repeats_backticks_pins_multi_ic_and_synthetic_output_control()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sigmastudio-mcp-adau1452-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "fixture.xml"), Schematic);
            File.WriteAllText(Path.Combine(directory, "fixture_NetList.xml"), NetList);

            var graph = new SigmaStudioExportReader().Read(directory, "fixture.dspproj", 3).Graph;

            Assert.Equal("ADAU1452", graph.Project.Chip);
            Assert.Equal(96000, graph.Project.SampleRateHz);
            Assert.Equal(7, graph.Blocks.Count);
            Assert.Equal(6, graph.Connections.Count);

            var gain = graph.Blocks.Single(block => block.ObjectName == "Stereo Gain");
            Assert.Equal("adau1452.hw_gain", gain.CatalogId);
            Assert.Equal(new[] { "Gain`max", "Gain`min", "Gain`res", "Gain", "slewType" }, gain.Controls.Select(control => control.Name));
            Assert.Equal(-16, gain.Controls.Single(control => control.Name == "Gain").Value);
            Assert.Equal("Exponential2", gain.Controls.Single(control => control.Name == "slewType").TypedValue!.Value.GetString());
            Assert.Equal("string", gain.Controls.Single(control => control.Name == "slewType").ValueType);

            var filter = graph.Blocks.Single(block => block.ObjectName == "Mid Filter1_2");
            Assert.Equal("adau1452.multi_channel_hw_slew_eq", filter.CatalogId);
            Assert.Equal(14, filter.Controls.Count);
            var q0 = filter.Controls.Single(control => control.ControlId == "ctrl_q_r0");
            var q1 = filter.Controls.Single(control => control.ControlId == "ctrl_q_r1");
            Assert.Equal(1.4, q0.Value);
            Assert.Equal(13.59, q1.Value);
            Assert.Equal(0, q0.RepeatIndex);
            Assert.Equal(1, q1.RepeatIndex);
            Assert.Equal(0, q0.AlgorithmIndex);
            Assert.Equal("Frequency`lock", filter.Controls.First(control => control.RepeatIndex == 0).Name);

            var output = graph.Blocks.Single(block => block.ObjectName == "左低音");
            Assert.Equal("adau1452.output", output.CatalogId);
            var selected = Assert.Single(output.Controls);
            Assert.Equal("SelectedChannel", selected.Name);
            Assert.Equal("ctrl_selectedchannel", selected.ControlId);
            Assert.Equal(0, selected.Min);
            Assert.Null(selected.Max);
            Assert.Equal("write-unsupported", selected.UpdateMode);

            var inverter = graph.Blocks.Single(block => block.ObjectName == "Inv1_9");
            Assert.Equal("adau1452.invert", inverter.CatalogId);
            Assert.Equal("OnOff", Assert.Single(inverter.Controls).Name);
            Assert.True(inverter.Controls[0].TypedValue!.Value.GetBoolean());

            var mystery = graph.Blocks.Single(block => block.ObjectName == "Mystery1");
            Assert.Empty(mystery.Controls);
            Assert.Contains(graph.Warnings!, warning => warning.Contains("Schematic metadata is absent for 1 block", StringComparison.Ordinal));
            Assert.Contains(graph.Warnings!, warning => warning.Contains("Source export: fixture", StringComparison.Ordinal));

            // Server pin arguments are zero-based ordinals per direction (P1/P3 -> 0/1,
            // P2/P4 -> 0/1), not P<n>-1.
            Assert.Equal(0, PinIndexMapping.ToServerPinIndex(gain, 2, "O_C49_A0_P2_out", isOutput: true));
            Assert.Equal(1, PinIndexMapping.ToServerPinIndex(gain, 4, "O_C49_A0_P4_out", isOutput: true));
            Assert.Equal(0, PinIndexMapping.ToServerPinIndex(gain, 1, "I_C49_A0_P1_in", isOutput: false));
            Assert.Equal(1, PinIndexMapping.ToServerPinIndex(gain, 3, "I_C49_A0_P3_in", isOutput: false));
            Assert.Equal(1, PinIndexMapping.ToServerPinIndex(filter, 4, "O_C20_A0_P4_out", isOutput: true));
            Assert.Throws<ArgumentException>(() => PinIndexMapping.ToServerPinIndex(gain, 99, null, isOutput: true));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Connection_ids_do_not_depend_on_transient_netlist_link_numbers()
    {
        var first = ReadTwoBlockFixture("Link1");
        var second = ReadTwoBlockFixture("Link999");

        Assert.Equal(first.Blocks.Select(block => block.Id), second.Blocks.Select(block => block.Id));
        Assert.Equal(first.Connections.Select(connection => connection.Id), second.Connections.Select(connection => connection.Id));
        Assert.Equal("Link1", first.Connections.Single().NativeLinkId);
        Assert.Equal("Link999", second.Connections.Single().NativeLinkId);
    }

    private static SigmaStudio.Contracts.ProjectGraphDto ReadTwoBlockFixture(string linkId)
    {
        var directory = Path.Combine(Path.GetTempPath(), "sigmastudio-mcp-links-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "fixture.xml"), """
                <Schematic><IC><Name>IC 1</Name><PartNumber>ADAU1452</PartNumber></IC></Schematic>
                """);
            File.WriteAllText(Path.Combine(directory, "fixture_NetList.xml"), $$"""
                <NetList><IC name="IC 1" type="ADAU1452"><Schematic>
                  <Algorithm name="ICInputADAU145X1" friendlyname="ADAU145x Inputs 0-15" cell="Input1">
                    <Link pin="O_C0_A0_P1_out" dir="out" link="{{linkId}}" />
                  </Algorithm>
                  <Algorithm name="ICOutADAU145X1" friendlyname="Output" cell="Output1">
                    <Link pin="I_C1_A0_P1_in" dir="in" link="{{linkId}}" />
                  </Algorithm>
                </Schematic></IC></NetList>
                """);
            return new SigmaStudioExportReader().Read(directory, "fixture.dspproj", 1).Graph;
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
