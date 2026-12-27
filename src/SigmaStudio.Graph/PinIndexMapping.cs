using SigmaStudio.Contracts;

namespace SigmaStudio.Graph;

/// <summary>
/// Converts an exported graph pin index (the NetList P&lt;n&gt; label, which can be
/// interleaved across grown channels, e.g. P1/P3 inputs and P2/P4 outputs on a
/// stereo block) to the zero-based, direction-relative ordinal used by
/// SigmaStudioServer's CONNECT_OBJECT / DISCONNECT_OBJECT pin arguments.
///
/// The exported PinDto.Index remains the NetList P&lt;n&gt; number so agents can correlate
/// it with the XML/header export; only the Bridge boundary translates it.
/// </summary>
public static class PinIndexMapping
{
    public static int ToServerPinIndex(BlockDto block, int graphPinIndex, string? pinName, bool isOutput)
    {
        var pins = (isOutput ? block.Outputs : block.Inputs)
            .OrderBy(pin => pin.Index)
            .ThenBy(pin => pin.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var ordinal = -1;
        if (!string.IsNullOrWhiteSpace(pinName))
            ordinal = Array.FindIndex(pins, pin => string.Equals(pin.Name, pinName, StringComparison.OrdinalIgnoreCase));
        if (ordinal < 0)
            ordinal = Array.FindIndex(pins, pin => pin.Index == graphPinIndex);
        if (ordinal < 0)
            throw new ArgumentException($"Graph pin '{pinName ?? graphPinIndex.ToString()}' was not found on block '{block.ObjectName}'.");
        return ordinal;
    }
}
