using CUE4Parse.GameTypes.TQ2.Objects;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Readers;

namespace CUE4Parse.Tests;

public class TQ2ExpressionTests
{
    [Fact]
    public void OperationConsumesThreeBytesBeforeTokenAndLeavesNextNodeAligned()
    {
        // Titan Quest II 0.7.2: operation header, three byte-sized operands, FString, next constant.
        byte[] bytes = [2, 0, 2, 1, 1, 2, 0, 0, 0, (byte)'-', 0, 0, 0, 0, 0, 128, 63];
        using var ar = new FAssetArchive(new FByteArchive("formula", bytes), null);
        var op = Assert.IsType<FTQ2OperationExpression>(FTQ2Expression.ReadFTQ2ExpressionNode(ar, ETQ2ConstantType.Float));
        Assert.Equal((2, 1, 1, "-"), (op.LeftHandOperandCount, op.AdditionalOperandCount, op.RightHandOperandCount, op.Token));
        Assert.Equal(11, ar.Position);
        var next = Assert.IsType<FTQ2ConstantExpression>(FTQ2Expression.ReadFTQ2ExpressionNode(ar, ETQ2ConstantType.Float));
        Assert.Equal(1f, Assert.IsType<float>(next.Value));
        Assert.Equal(ar.Length, ar.Position);
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0, 0, 0, 0x2A }, 5, false)]
    [InlineData(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0x2A }, 9, true)]
    public void AppearanceHandleConsumesFlagAndItsReferences(byte[] bytes, int consumed, bool instanced)
    {
        using var ar = new FAssetArchive(new FByteArchive("handle", bytes), null);
        var handle = new FGrimAppearanceHandle(ar);
        Assert.Equal(consumed, ar.Position);
        Assert.Equal(instanced, handle.pAppearance is null);
        Assert.Equal(instanced, handle.pInstancedArchetype is not null && handle.pInstancedAppearance is not null);
    }

    [Fact]
    public void AppearanceHandleRejectsUnknownFlag()
    {
        using var ar = new FAssetArchive(new FByteArchive("handle", new byte[] { 2, 0, 0, 0, 0 }), null);
        Assert.Throws<CUE4Parse.UE4.Exceptions.ParserException>(() => new FGrimAppearanceHandle(ar));
    }
}
