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
}
