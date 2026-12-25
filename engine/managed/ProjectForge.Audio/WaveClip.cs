using System.Buffers.Binary;

namespace ProjectForge.Audio;

/// <summary>Validated integer PCM metadata; independent of devices and playback.</summary>
public sealed record WaveClipInfo(int Channels, int SampleRate, int DataBytes, long DataOffset)
{
    public int Frames => DataBytes / (Channels * 2);
    public double DurationSeconds => (double)Frames / SampleRate;
}

/// <summary>Bounded RIFF/WAVE PCM16 reader. Only inspects container headers, never synthesizes or plays audio.</summary>
public static class WaveClip
{
    public const long MaxFileBytes = 64L * 1024 * 1024;
    public const int MaxSeconds = 600;
    public const int MaxChunks = 256;

    /// <summary>Validates an entire seekable container from offset zero and returns the exact PCM payload range.</summary>
    public static WaveClipInfo Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek || !stream.CanRead || stream.Length is < 44 or > MaxFileBytes)
            throw new InvalidDataException("WAV length or stream unsupported.");
        stream.Position = 0;
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]) + 8L != stream.Length)
            throw new InvalidDataException("Invalid RIFF/WAVE header.");
        int channels = 0, rate = 0, dataBytes = 0, chunks = 0;
        long dataOffset = -1;
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> format = stackalloc byte[16];
        while (stream.Position < stream.Length)
        {
            if (++chunks > MaxChunks || stream.Length - stream.Position < 8)
                throw new InvalidDataException("Invalid WAV chunk count or header.");
            stream.ReadExactly(chunk);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            long start = stream.Position;
            long next = start + size + (size & 1);
            if (next > stream.Length) throw new InvalidDataException("WAV chunk exceeds container.");
            if (chunk[..4].SequenceEqual("fmt "u8))
            {
                if (channels != 0 || size != 16) throw new InvalidDataException("Only basic PCM format is supported.");
                stream.ReadExactly(format);
                ushort tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
                uint frequency = BinaryPrimitives.ReadUInt32LittleEndian(format[4..]);
                uint bytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(format[8..]);
                ushort alignment = BinaryPrimitives.ReadUInt16LittleEndian(format[12..]);
                ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(format[14..]);
                if (tag != 1 || channels is not (1 or 2) || frequency is < 8000 or > 192000 || bits != 16 ||
                    alignment != channels * 2 || bytesPerSecond != frequency * alignment)
                    throw new InvalidDataException("Expected 16-bit mono/stereo PCM, 8–192 kHz.");
                rate = checked((int)frequency);
            }
            else if (chunk[..4].SequenceEqual("data"u8))
            {
                if (dataOffset >= 0 || size == 0) throw new InvalidDataException("Missing or repeated audio data.");
                dataOffset = start;
                dataBytes = checked((int)size);
            }
            stream.Position = next;
        }
        if (rate == 0 || dataOffset < 0 || dataBytes % (channels * 2) != 0 ||
            dataBytes / (channels * 2) > (long)rate * MaxSeconds)
            throw new InvalidDataException("Incompatible or oversized PCM payload.");
        return new(channels, rate, dataBytes, dataOffset);
    }
}
