using System.Buffers.Binary;
using System.IO.Hashing;
using CUE4Parse.UE4.Exceptions;
using K4os.Compression.LZ4;

namespace CUE4Parse.GameTypes.Aion2.Objects;

/// <summary>Expands the version-1 ATBK row blocks into the ordinary table row stream.</summary>
internal static class FAion2TableBlockContainer
{
    private const uint Magic = 0x4B425441;
    private const int HeaderSize = 48;

    public static byte[] Expand(byte[] data)
    {
        if (data.Length < 8 || BinaryPrimitives.ReadInt32LittleEndian(data) != 13)
            return data;

        var stringLength = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        var startLong = 8L + (stringLength < 0 ? -2L * stringLength : stringLength);
        if (startLong > data.Length - 4)
            throw new ParserException("Invalid AION2 table ID string length");
        var start = (int) startLong;
        if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(start)) != Magic)
            return data;
        if (data.Length - start < HeaderSize)
            throw new ParserException("Truncated AION2 ATBK header");

        var header = data.AsSpan(start, HeaderSize);
        var version = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var rowCount = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        var blockCount = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        var indexOffset = BinaryPrimitives.ReadUInt64LittleEndian(header[20..]);
        var indexSize = BinaryPrimitives.ReadUInt64LittleEndian(header[28..]);
        var packedIndexSize = BinaryPrimitives.ReadUInt64LittleEndian(header[36..]);
        var indexCrc = BinaryPrimitives.ReadUInt32LittleEndian(header[44..]);
        if (version != 1 || rowCount < 0 || blockCount < 0 || blockCount > rowCount ||
            (rowCount == 0) != (blockCount == 0) || indexOffset < (ulong) (start + HeaderSize) ||
            indexOffset > (ulong) data.Length || packedIndexSize != (ulong) data.Length - indexOffset ||
            packedIndexSize == 0 || indexSize > 0x10000000 || packedIndexSize > indexSize ||
            indexSize > packedIndexSize * 255 || indexSize < (ulong) rowCount * 2 + (ulong) blockCount * 6 + 9)
            throw new ParserException("Invalid AION2 ATBK index bounds or counts");

        var index = Decode(data.AsSpan((int) indexOffset, (int) packedIndexSize), (int) indexSize, indexCrc);
        var cursor = new IndexReader(index);
        var blocks = new Block[blockCount];
        var rowsLeft = rowCount;
        for (var i = 0; i < blocks.Length; i++)
        {
            var count = cursor.ReadInt();
            var checksum = cursor.ReadUInt32();
            var packedSize = cursor.ReadInt();
            if (count <= 0 || count > rowsLeft || packedSize <= 0)
                throw new ParserException("Invalid AION2 ATBK block description");
            blocks[i] = new Block(count, checksum, packedSize);
            rowsLeft -= count;
        }
        if (rowsLeft != 0)
            throw new ParserException("AION2 ATBK block row counts do not match the header");

        long totalSize = start + 4L;
        foreach (var block in blocks)
        {
            long rawSize = 0;
            for (var row = 0; row < block.RowCount; row++)
            {
                var rowSize = cursor.ReadInt();
                if (rowSize <= 0)
                    throw new ParserException("Invalid AION2 ATBK row size");
                rawSize += rowSize;
            }
            if (rawSize > 0x4000000 || block.PackedSize > rawSize || rawSize > block.PackedSize * 255L)
                throw new ParserException("Invalid AION2 ATBK block size");
            block.RawSize = (int) rawSize;
            totalSize += rawSize;
        }
        if (totalSize > int.MaxValue)
            throw new ParserException("AION2 ATBK expanded table is too large");

        // The remaining index contains row lookup metadata. Sequential extraction uses the row stream.
        var output = new byte[(int) totalSize];
        data.AsSpan(0, start).CopyTo(output);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(start), rowCount);
        var sourceOffset = start + HeaderSize;
        var outputOffset = start + 4;
        foreach (var block in blocks)
        {
            if (block.PackedSize > (long) indexOffset - sourceOffset)
                throw new ParserException("AION2 ATBK block overlaps the index");
            var decoded = Decode(data.AsSpan(sourceOffset, block.PackedSize), block.RawSize, block.Checksum);
            decoded.CopyTo(output, outputOffset);
            sourceOffset += block.PackedSize;
            outputOffset += block.RawSize;
        }
        if (sourceOffset != (int) indexOffset)
            throw new ParserException("AION2 ATBK blocks do not fill the payload region");
        return output;
    }

    private static byte[] Decode(ReadOnlySpan<byte> packed, int size, uint checksum)
    {
        var output = new byte[size];
        if (packed.Length == size)
            packed.CopyTo(output);
        else if (LZ4Codec.Decode(packed, output) != size)
            throw new ParserException("AION2 ATBK LZ4 decode failed");
        if (Crc32.HashToUInt32(output) != checksum)
            throw new ParserException("AION2 ATBK checksum mismatch");
        return output;
    }

    private sealed class Block(int rowCount, uint checksum, int packedSize)
    {
        public int RowCount { get; } = rowCount;
        public uint Checksum { get; } = checksum;
        public int PackedSize { get; } = packedSize;
        public int RawSize { get; set; }
    }

    private sealed class IndexReader(byte[] data)
    {
        private int _position;

        public int ReadInt()
        {
            uint result = 0;
            for (var shift = 0; shift < 35; shift += 7)
            {
                if (_position == data.Length)
                    throw new ParserException("Truncated AION2 ATBK index");
                var value = data[_position++];
                if (shift == 28 && value > 7)
                    throw new ParserException("AION2 ATBK index integer overflow");
                result |= (uint) (value & 0x7F) << shift;
                if (value < 0x80)
                    return (int) result;
            }
            throw new ParserException("Invalid AION2 ATBK index integer");
        }

        public uint ReadUInt32()
        {
            if (data.Length - _position < 4)
                throw new ParserException("Truncated AION2 ATBK checksum");
            var value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(_position));
            _position += 4;
            return value;
        }
    }
}
