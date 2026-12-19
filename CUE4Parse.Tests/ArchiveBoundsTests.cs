using System.Text;
using CUE4Parse.UE4.Assets.Objects.Properties;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.UE4.Readers;

namespace CUE4Parse.Tests;

public class ArchiveBoundsTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("table", false)]
    [InlineData("水🚀", true)]
    [InlineData("", true)]
    public void StringPropertyRequiresEveryByteIncludingTheTerminator(string value, bool wide)
    {
        var payload = (wide ? Encoding.Unicode : Encoding.ASCII).GetBytes(value + '\0');
        var prefix = BitConverter.GetBytes(wide ? -(value.Length + 1) : payload.Length);
        byte[] bytes = [.. prefix, .. payload];
        // Keep the entire backing array: a regression can only read into padding, not off the heap.
        for (var end = 0; end < bytes.Length; end++)
        {
            using var truncated = new FAssetArchive(new FByteArchive("row", bytes, end), null);
            Assert.ThrowsAny<ParserException>(() => new StrProperty(truncated, ReadType.ARRAY));
            Assert.Equal(end < sizeof(int) ? 0 : sizeof(int), truncated.Position);
        }

        using var valid = new FAssetArchive(new FByteArchive("row", bytes), null);
        Assert.Equal(value, new StrProperty(valid, ReadType.ARRAY).Value);
        Assert.Equal(bytes.Length, valid.Position);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1073741824)]
    [InlineData(-2)]
    [InlineData(4)]
    public void InvalidStringCannotMovePastPrefixOnReadOrSkip(int length)
    {
        byte[] bytes = [.. BitConverter.GetBytes(length), 0, 0, 0, 0];
        using var archive = new FByteArchive("row", bytes, 7);
        Assert.ThrowsAny<ParserException>(() => archive.ReadFString());
        Assert.Equal(4, archive.Position);
        archive.Position = 0;
        Assert.ThrowsAny<ParserException>(() => archive.SkipFString());
        Assert.Equal(4, archive.Position);
    }

    [Theory]
    [InlineData(0x40000001)] // 4 * count wraps to 4 in 32-bit math and would pass a wrapped check.
    [InlineData(3)]
    [InlineData(-1)]
    public void CorruptArrayCountIsRejectedBeforeAllocation(int count)
    {
        var bytes = new byte[12]; // Logical length 8 below: room for two ints.
        using var archive = new FByteArchive("row", bytes, 8);
        Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(count));
        Assert.ThrowsAny<ParserException>(() => archive.ReadArray(new int[3]));
        Assert.Equal(0, archive.Position);
        Assert.Equal(2, archive.ReadArray<int>(2).Length);
    }

    [Fact]
    public void InvalidBackingRangeIsRejected()
    {
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => new FByteArchive("row", new byte[4], 5));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => new FByteArchive("row", new byte[4], -1));
    }

    [Fact]
    public void DirectSerializationCannotReadPaddingEither()
    {
        // ReadString uses a one-byte count here, then calls Serialize independently of ReadFString.
        using var archive = new FByteArchive("row", [3, 65, 66, 67], 3);
        Assert.ThrowsAny<ParserException>(() => archive.ReadString());
        Assert.Equal(1, archive.Position);
    }

    [Fact]
    public void LargeArchiveRejectsInt32OverflowInFStringAndArray()
    {
        using var archive = new PrefixOnlyLargeArchive(BitConverter.GetBytes(-0x40000000), 5L * 1024 * 1024 * 1024);
        Assert.ThrowsAny<ParserException>(() => archive.ReadFString());
        Assert.Equal(4, archive.Position);

        archive.Position = 0;
        Assert.ThrowsAny<ParserException>(() => archive.SkipFString());
        Assert.Equal(4, archive.Position);

        // 2 GiB (negative as int32) and >4 GiB (wraps to 8 as int32).
        Assert.ThrowsAny<ParserException>(() => archive.CheckArrayReadSize<int>(0x20000000));
        Assert.ThrowsAny<ParserException>(() => archive.CheckArrayReadSize<long>(0x20000001));
    }

    [Fact]
    public unsafe void PointerArchiveGuardsNegativePositionAndOverruns()
    {
        var backing = new byte[16];
        fixed (byte* basePtr = &backing[4])
        {
            using var archive = new FPointerArchive("ptr", basePtr, 8);
            var buf = new byte[4];

            archive.Position = -1;
            Assert.ThrowsAny<ParserException>(() => archive.Read(buf, 0, 4));
            Assert.ThrowsAny<ParserException>(() => archive.ReadAt(-1, buf, 0, 4));
            Assert.ThrowsAny<ParserException>(() => archive.ReadAtAsync(-1, buf, 0, 4, default).GetAwaiter().GetResult());
            Assert.ThrowsAny<ParserException>(() => archive.Read<int>());
            Assert.ThrowsAny<ParserException>(() => archive.Serialize(null, 1));
            Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(1));

            archive.Position = 0;
            Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(0x40000001));
            Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(3));
            Assert.ThrowsAny<ParserException>(() => archive.ReadArray(new int[3]));
            Assert.Equal(0, archive.Position);
            archive.Serialize(null, 0);
            Assert.Equal(0, archive.Position);
            Assert.Equal(2, archive.ReadArray<int>(2).Length);
            Assert.Equal(8, archive.Position);
        }
    }

    [Fact]
    public void BigEndianArchiveRejectsWrappedArrayCount()
    {
        using var archive = new FArchiveBigEndian(new FByteArchive("be", new byte[12], 8));
        Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(0x40000001));
        Assert.ThrowsAny<ParserException>(() => archive.ReadArray<int>(3));
        Assert.Equal(0, archive.Position);
        Assert.Equal(2, archive.ReadArray<int>(2).Length);
        Assert.Equal(8, archive.Position);
    }

    private sealed class PrefixOnlyLargeArchive(byte[] prefix, long virtualLength) : FArchive
    {
        public override bool CanSeek => true;
        public override long Length => virtualLength;
        public override long Position { get; set; }
        public override string Name => "large-prefix";

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (Position < 0 || Position + count > prefix.Length)
                throw new InvalidOperationException($"Unexpected read past prefix at {Position} for {count} bytes");
            Buffer.BlockCopy(prefix, (int) Position, buffer, offset, count);
            Position += count;
            return count;
        }

        public override byte[] ReadBytes(int length)
        {
            if (Position < 0 || Position + length > prefix.Length)
                throw new InvalidOperationException($"Unexpected ReadBytes past prefix at {Position} for {length} bytes");
            return base.ReadBytes(length);
        }

        public override unsafe void Serialize(byte* ptr, int length) =>
            throw new InvalidOperationException($"Unexpected Serialize past prefix at {Position} for {length} bytes");

        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        public override object Clone() => new PrefixOnlyLargeArchive(prefix, virtualLength) { Position = Position };
    }
}
