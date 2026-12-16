using System;
using System.Collections.Generic;
using System.Text;

using DesktopApp.Models;

namespace DesktopApp.Services;

/// <summary>
/// Parses the mixed serial stream used by OSCILLOSCOPE:
/// ASCII status/error lines and A5 5A binary capture packets.
/// Feed may be called with arbitrary serial chunk boundaries.
/// </summary>
public sealed class SerialStreamParser
{
    private const byte Sync1 = 0xA5;
    private const byte Sync2 = 0x5A;
    private const byte SupportedVersion = 0x01;
    private const byte CapturePacketType = 0x01;
    private const int HeaderLength = 14;
    private const int MaximumSamples = 500;
    private const int MaximumPacketLength = 16 + (2 * MaximumSamples);
    private const int MaximumStatusLineLength = 128;

    private readonly object _gate = new();
    private readonly StringBuilder _line = new();
    private readonly List<byte> _packet = new(MaximumPacketLength);

    private bool _sync1Pending;
    private int _expectedPacketLength;

    public event Action<string>? LineReceived;
    public event Action<CapturePacket>? PacketReceived;
    public event Action<string>? ProtocolError;

    public void Feed(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var lines = new List<string>();
        var packets = new List<CapturePacket>();
        var errors = new List<string>();

        lock (_gate)
        {
            foreach (byte value in data)
            {
                ProcessByte(value, lines, packets, errors);
            }
        }

        // Raise callbacks outside the parser lock. The UI callbacks only post
        // work to Avalonia's dispatcher and must not block byte processing.
        foreach (string line in lines)
            LineReceived?.Invoke(line);

        foreach (CapturePacket packet in packets)
            PacketReceived?.Invoke(packet);

        foreach (string error in errors)
            ProtocolError?.Invoke(error);
    }

    public void Reset()
    {
        lock (_gate)
        {
            _line.Clear();
            _packet.Clear();
            _sync1Pending = false;
            _expectedPacketLength = 0;
        }
    }

    private void ProcessByte(
        byte value,
        List<string> lines,
        List<CapturePacket> packets,
        List<string> errors)
    {
        if (_packet.Count > 0)
        {
            ProcessPacketByte(value, packets, errors);
            return;
        }

        if (_sync1Pending)
        {
            if (value == Sync2)
            {
                _packet.Clear();
                _packet.Add(Sync1);
                _packet.Add(Sync2);
                _sync1Pending = false;
                return;
            }

            // A5 A5 5A should still recognize the second A5 as the start.
            _sync1Pending = value == Sync1;
            if (_sync1Pending)
                return;
        }

        if (value == Sync1)
        {
            _sync1Pending = true;
            return;
        }

        ProcessStatusByte(value, lines, errors);
    }

    private void ProcessStatusByte(
        byte value,
        List<string> lines,
        List<string> errors)
    {
        if (value == (byte)'\n')
        {
            string line = _line.ToString().TrimEnd('\r');
            _line.Clear();

            if (!string.IsNullOrWhiteSpace(line))
                lines.Add(line);

            return;
        }

        if (value == (byte)'\r')
            return;

        if (value >= 32 && value <= 126)
        {
            if (_line.Length < MaximumStatusLineLength)
            {
                _line.Append((char)value);
            }
            else
            {
                _line.Clear();
                errors.Add("ASCII status line exceeded the parser limit and was discarded.");
            }
        }
        // Ignore non-printable noise outside a framed binary packet.
    }

    private void ProcessPacketByte(
        byte value,
        List<CapturePacket> packets,
        List<string> errors)
    {
        if (_packet.Count >= MaximumPacketLength)
        {
            errors.Add("Binary packet exceeded the maximum permitted frame length.");
            ResetPacket();
            return;
        }

        _packet.Add(value);

        if (_packet.Count == HeaderLength)
        {
            ushort sampleCount = ReadUInt16LittleEndian(_packet, 6);

            if (sampleCount == 0 || sampleCount > MaximumSamples)
            {
                errors.Add($"Binary packet contains an invalid sample count: {sampleCount}.");
                ResetPacket();
                return;
            }

            // Packet layout: 14-byte header + 2*N sample bytes + 2-byte CRC.
            _expectedPacketLength = 16 + (2 * sampleCount);
        }

        if (_expectedPacketLength > 0 && _packet.Count == _expectedPacketLength)
        {
            byte[] frame = _packet.ToArray();
            ResetPacket();

            if (TryDecodeFrame(frame, out CapturePacket? decoded, out string error))
            {
                packets.Add(decoded!);
            }
            else
            {
                errors.Add(error);
            }
        }
    }

    private static bool TryDecodeFrame(
        byte[] frame,
        out CapturePacket? packet,
        out string error)
    {
        packet = null;
        error = string.Empty;

        if (frame.Length < 18 || frame[0] != Sync1 || frame[1] != Sync2)
        {
            error = "Binary packet has an invalid synchronization/header length.";
            return false;
        }

        byte version = frame[2];
        byte packetType = frame[3];
        ushort sequence = ReadUInt16LittleEndian(frame, 4);
        ushort sampleCount = ReadUInt16LittleEndian(frame, 6);
        uint intervalNs = ReadUInt32LittleEndian(frame, 8);
        ushort referenceMv = ReadUInt16LittleEndian(frame, 12);

        int expectedLength = 16 + (2 * sampleCount);
        if (frame.Length != expectedLength)
        {
            error = $"Binary packet length mismatch: received {frame.Length}, expected {expectedLength}.";
            return false;
        }

        if (version != SupportedVersion)
        {
            error = $"Unsupported packet version: {version}.";
            return false;
        }

        if (packetType != CapturePacketType)
        {
            error = $"Unsupported packet type: {packetType}.";
            return false;
        }

        if (intervalNs == 0)
        {
            error = "Binary packet reports a zero sample interval.";
            return false;
        }

        if (referenceMv == 0)
        {
            error = "Binary packet reports an invalid zero-millivolt ADC reference.";
            return false;
        }

        // CRC-16/CCITT-FALSE covers Version through the final sample byte.
        // It excludes the two synchronization bytes and the two CRC bytes.
        ushort computedCrc = ComputeCrc16(frame, 2, frame.Length - 4);
        ushort receivedCrc = ReadUInt16LittleEndian(frame, frame.Length - 2);

        if (computedCrc != receivedCrc)
        {
            error = $"CRC mismatch: received 0x{receivedCrc:X4}, computed 0x{computedCrc:X4}.";
            return false;
        }

        var samples = new ushort[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            ushort sample = ReadUInt16LittleEndian(frame, 14 + (2 * i));
            if (sample > 1023)
            {
                error = $"ADC sample {i} is outside the 10-bit range: {sample}.";
                return false;
            }

            samples[i] = sample;
        }

        packet = new CapturePacket(
            version,
            packetType,
            sequence,
            sampleCount,
            intervalNs,
            referenceMv,
            receivedCrc,
            computedCrc,
            samples,
            frame.Length);

        return true;
    }

    private static ushort ComputeCrc16(byte[] data, int offset, int count)
    {
        ushort crc = 0xFFFF;

        for (int i = offset; i < offset + count; i++)
        {
            crc ^= (ushort)(data[i] << 8);

            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    private static ushort ReadUInt16LittleEndian(IReadOnlyList<byte> data, int offset)
    {
        return (ushort)(data[offset] | (data[offset + 1] << 8));
    }

    private static ushort ReadUInt16LittleEndian(byte[] data, int offset)
    {
        return (ushort)(data[offset] | (data[offset + 1] << 8));
    }

    private static uint ReadUInt32LittleEndian(byte[] data, int offset)
    {
        return (uint)data[offset]
             | ((uint)data[offset + 1] << 8)
             | ((uint)data[offset + 2] << 16)
             | ((uint)data[offset + 3] << 24);
    }

    private void ResetPacket()
    {
        _packet.Clear();
        _expectedPacketLength = 0;
    }
}
