namespace DesktopApp.Models;

/// <summary>
/// A decoded Project capture packet received from the ATmega328P.
/// All multi-byte packet fields are decoded from little-endian wire format.
/// </summary>
public sealed class CapturePacket
{
    public byte Version { get; }
    public byte PacketType { get; }
    public ushort SequenceNumber { get; }
    public ushort SampleCount { get; }
    public uint SampleIntervalNanoseconds { get; }
    public ushort ReferenceVoltageMillivolts { get; }
    public ushort ReceivedCrc { get; }
    public ushort ComputedCrc { get; }
    public ushort[] Samples { get; }
    public int FrameLengthBytes { get; }

    public double ActualSamplingRateHz =>
        SampleIntervalNanoseconds == 0
            ? 0.0
            : 1_000_000_000.0 / SampleIntervalNanoseconds;

    public CapturePacket(
        byte version,
        byte packetType,
        ushort sequenceNumber,
        ushort sampleCount,
        uint sampleIntervalNanoseconds,
        ushort referenceVoltageMillivolts,
        ushort receivedCrc,
        ushort computedCrc,
        ushort[] samples,
        int frameLengthBytes)
    {
        Version = version;
        PacketType = packetType;
        SequenceNumber = sequenceNumber;
        SampleCount = sampleCount;
        SampleIntervalNanoseconds = sampleIntervalNanoseconds;
        ReferenceVoltageMillivolts = referenceVoltageMillivolts;
        ReceivedCrc = receivedCrc;
        ComputedCrc = computedCrc;
        Samples = samples;
        FrameLengthBytes = frameLengthBytes;
    }
}
