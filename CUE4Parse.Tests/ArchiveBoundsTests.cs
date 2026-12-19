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
}
