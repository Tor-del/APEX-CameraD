using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace ApexCamera;

// Single-worker encoder for live video. Reuse scratch buffers and favor latency
// over smallest-file compression; retain exact straight RGB and alpha values.
public sealed class StreamingPngEncoder : IDisposable
{
    readonly MemoryStream stream = new();
    readonly bool forceUncompressed;
    int previousWidth, previousHeight, previousFps, retry;
    bool preferUncompressed;

    public bool LastUncompressed
    {
        get; private set;
    }

    public StreamingPngEncoder(bool uncompressed = false)
    {
        forceUncompressed = uncompressed;
    }

    byte[] row = [];
    static readonly uint[] crcTable = CreateCrcTable();

    public byte[] Encode(int width, int height, ReadOnlySpan<byte> bgra, int fps = 0)
    {
        if (width <= 0 || height <= 0 || bgra.Length != checked(width * height * 4))
            throw new ArgumentException("Invalid BGRA frame dimensions");
        if (width != previousWidth || height != previousHeight || fps != previousFps)
        {
            previousWidth = width;
            previousHeight = height;
            previousFps = fps;
            preferUncompressed = false;
            retry = 0;
        }
        // Retry compression periodically: a quiet scene may fit the budget again.
        bool trial = preferUncompressed && --retry <= 0;
        LastUncompressed = forceUncompressed || fps > 0 && preferUncompressed && !trial;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        int stride = checked(width * 4);
        if (row.Length != stride + 1)
            row = new byte[stride + 1];
        stream.SetLength(0);
        stream.Position = 0;
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = 6; // 8-bit RGBA, no interlace.
        Chunk("IHDR"u8, header);
        int chunkStart = (int)stream.Position;
        stream.Write(new byte[4]);
        stream.Write("IDAT"u8);
        using (var zlib = new ZLibStream(stream, LastUncompressed ? CompressionLevel.NoCompression : CompressionLevel.Fastest, leaveOpen: true))
        {
            row[0] = 1; // Sub filter: neighboring pixels compress without adaptive filter trials.
            for (int y = 0; y < height; y++)
            {
                var source = bgra.Slice(y * stride, stride);
                int r = 0, g = 0, b = 0, a = 0;
                for (int x = 0; x < stride; x += 4)
                {
                    row[x + 1] = unchecked((byte)(source[x + 2] - r));
                    row[x + 2] = unchecked((byte)(source[x + 1] - g));
                    row[x + 3] = unchecked((byte)(source[x] - b));
                    row[x + 4] = unchecked((byte)(source[x + 3] - a));
                    r = source[x + 2];
                    g = source[x + 1];
                    b = source[x];
                    a = source[x + 3];
                }

                zlib.Write(row);
            }
        }

        int chunkEnd = (int)stream.Position;
        var bytes = stream.GetBuffer();
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(chunkStart, 4), chunkEnd - chunkStart - 8);
        WriteUInt(Crc(bytes.AsSpan(chunkStart + 4, chunkEnd - chunkStart - 4)));
        Chunk("IEND"u8, []);
        var result = stream.ToArray();
        if (fps > 0 && !forceUncompressed && !LastUncompressed)
        {
            double elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            // Avoid spending most of a frame on compression with little size benefit.
            preferUncompressed = elapsed > 1000d / fps * .65 && result.Length > bgra.Length * .3;
            retry = Math.Max(1, fps) * 2;
        }

        return result;
    }

    void WriteUInt(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }

    void Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        WriteUInt((uint)data.Length);
        int start = (int)stream.Position;
        stream.Write(type);
        stream.Write(data);
        WriteUInt(Crc(stream.GetBuffer().AsSpan(start, 4 + data.Length)));
    }

    static uint[] CreateCrcTable()
    {
        var table = new uint[8 * 256];
        for (int i = 0; i < 256; i++)
        {
            uint value = (uint)i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xedb88320u ^ (value >> 1) : value >> 1;
            table[i] = value;
        }

        for (int slice = 1; slice < 8; slice++)
            for (int i = 0; i < 256; i++)
            {
                uint value = table[(slice - 1) * 256 + i];
                table[slice * 256 + i] = table[value & 255] ^ (value >> 8);
            }

        return table;
    }

    static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        int i = 0;
        for (; i <= data.Length - 8; i += 8)
        {
            crc ^= BinaryPrimitives.ReadUInt32LittleEndian(data[i..]);
            crc = crcTable[7 * 256 + (crc & 255)] ^ crcTable[6 * 256 + ((crc >> 8) & 255)] ^ crcTable[5 * 256 + ((crc >> 16) & 255)] ^ crcTable[4 * 256 + (crc >> 24)] ^ crcTable[3 * 256 + data[i + 4]] ^ crcTable[2 * 256 + data[i + 5]] ^ crcTable[256 + data[i + 6]] ^ crcTable[data[i + 7]];
        }

        for (; i < data.Length; i++)
            crc = crcTable[(crc ^ data[i]) & 255] ^ (crc >> 8);
        return ~crc;
    }

    public void Dispose() => stream.Dispose();
}
