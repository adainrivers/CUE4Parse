using CUE4Parse.GameTypes.TQ2.Objects;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Assets.Objects.Properties;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Objects.Core.Serialization;
using CUE4Parse.UE4.Readers;
using CUE4Parse.UE4.Versions;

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
        Assert.Throws<ParserException>(() => new FGrimAppearanceHandle(ar));
    }

    [Fact]
    public void ReadTypeZeroConsumesZeroBytesAndReturnsConcreteTypes()
    {
        byte[] bytes = [0xAA, 0xBB, 0xCC, 0xDD];
        using var ar = new FAssetArchive(new FByteArchive("zero_init", bytes), null);
        Assert.IsType<FGrimAppearanceHandle>(TQ2Structs.ParseTQ2Struct(ar, "GrimAppearanceHandle", null, ReadType.ZERO));
        var expr = Assert.IsType<FGrimUnrealExpression>(TQ2Structs.ParseTQ2Struct(ar, "GrimArchetypeDeformationExpressionFloat", null, ReadType.ZERO));
        Assert.True(expr.Owner.IsNull);
        Assert.True(expr.StructType.IsNull);
        Assert.IsType<FArticyId>(TQ2Structs.ParseTQ2Struct(ar, "GrimDialogueSpeakerRef", null, ReadType.ZERO));
        Assert.IsType<FGrimInstancedObjectPtr>(TQ2Structs.ParseTQ2Struct(ar, "GrimCustomObjectPtr", null, ReadType.ZERO));
        Assert.IsType<FGrimDialogueVariableValue>(TQ2Structs.ParseTQ2Struct(ar, "GrimDialogueVariableValue", null, ReadType.ZERO));
        Assert.Equal(0, ar.Position);
    }

    [Fact]
    public void ArchetypeVariantNodeReadsFlagsAndCustomVariableArm()
    {
        // Native serializer 0x1451735F0 + 0x1451BD770: node header (type=1, flags=1 default/synthetic operand) + ArchetypeVariant index=3 (FString "Scale", type=2).
        byte[] bytes =
        [
            1, 1,                               // nodeType = 1 (PropertyPath), flags = 1 (default/synthetic operand)
            3, 0, 0, 0, 0, 0, 0, 0,             // uint64 TVariant index = 3 (custom string variable)
            6, 0, 0, 0, (byte)'S', (byte)'c', (byte)'a', (byte)'l', (byte)'e', 0, // FString "Scale"
            2,                                  // byte variable kind = 2
            0x7F                                // trailing sentinel
        ];
        using var ar = new FAssetArchive(new FByteArchive("archetype_var", bytes), null);
        var node = Assert.IsType<FTQ2PropertyPathExpression>(
            FTQ2Expression.ReadFTQ2ExpressionNode(ar, ETQ2ConstantType.Float, ETQ2VariableType.ArchetypeVariant));
        Assert.Equal((byte)1, node.Flags);
        Assert.Equal(3UL, node.VariantIndex);
        Assert.Equal("Scale", node.Path.Text);
        Assert.Equal((byte)2, node.type);
        Assert.Equal(bytes.Length - 1, ar.Position);
    }

    [Fact]
    public void ArchetypeVariantRejectsOutOfRangeDiscriminatorAndFunctionNode()
    {
        byte[] badVariant = [1, 0, 4, 0, 0, 0, 0, 0, 0, 0];
        using var ar1 = new FAssetArchive(new FByteArchive("bad_variant", badVariant), null);
        Assert.Throws<ParserException>(() =>
            FTQ2Expression.ReadFTQ2ExpressionNode(ar1, ETQ2ConstantType.Float, ETQ2VariableType.ArchetypeVariant));

        byte[] fnInArchetype = [3, 0];
        using var ar2 = new FAssetArchive(new FByteArchive("fn_in_archetype", fnInArchetype), null);
        Assert.Throws<ParserException>(() =>
            FTQ2Expression.ReadFTQ2ExpressionNode(ar2, ETQ2ConstantType.Float, ETQ2VariableType.ArchetypeVariant));
    }

    [Fact]
    public void CustomVersionHelperHandlesPresentEmptyAndMissingContainers()
    {
        byte[] bytes = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99];
        var withGuid = new VersionContainer(
            EGame.GAME_TitanQuest2,
            customVersions: new FCustomVersionContainer([new FCustomVersion(TQ2Structs.GrimDialogueCustomVersionGuid, 1)]));
        using var arPresent = new FAssetArchive(new FByteArchive("dialogue_ref", bytes, withGuid), null);
        var parsed = Assert.IsType<FArticyId>(TQ2Structs.ParseTQ2Struct(arPresent, "GrimDialogueSpeakerRef", null, ReadType.NORMAL));
        Assert.Equal(0x8877665544332211UL, parsed.ID);
        Assert.Equal(8, arPresent.Position);

        var emptyContainer = new VersionContainer(
            EGame.GAME_TitanQuest2,
            customVersions: new FCustomVersionContainer([]));
        using var arEmpty = new FAssetArchive(new FByteArchive("instanced_empty", bytes, emptyContainer), null);
        var ptrEmpty = Assert.IsType<FGrimInstancedObjectPtr>(TQ2Structs.ParseTQ2Struct(arEmpty, "GrimTestPtr", null, ReadType.NORMAL));
        Assert.True(ptrEmpty.StructType.IsNull);
        Assert.Equal(0, arEmpty.Position);

        var otherGuidOnly = new VersionContainer(
            EGame.GAME_TitanQuest2,
            customVersions: new FCustomVersionContainer([new FCustomVersion(new FGuid(1, 2, 3, 4), 1)]));
        using var arOther = new FAssetArchive(new FByteArchive("instanced_other", bytes, otherGuidOnly), null);
        var ptrOther = Assert.IsType<FGrimInstancedObjectPtr>(TQ2Structs.ParseTQ2Struct(arOther, "GrimTestPtr", null, ReadType.NORMAL));
        Assert.True(ptrOther.StructType.IsNull);
        Assert.Equal(0, arOther.Position);
    }

    [Fact]
    public void FormulaAndDynamicsIdentifierValidateBounds()
    {
        byte[] negCount = [4, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF];
        using var arNeg = new FAssetArchive(new FByteArchive("neg_formula", negCount), null);
        Assert.Throws<ParserException>(() =>
            FTQ2Expression.ReadFTQ2ExpressionNode(arNeg, ETQ2ConstantType.Float));

        byte[] nestedFormula = [4, 0, 0, 0, 0, 0, 1, 0, 0, 0, 4, 0];
        using var arNested = new FAssetArchive(new FByteArchive("nested_formula", nestedFormula), null);
        Assert.Throws<ParserException>(() =>
            FTQ2Expression.ReadFTQ2ExpressionNode(arNested, ETQ2ConstantType.Float));
    }
}
