using CUE4Parse.UE4;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Assets.Objects.Properties;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Objects.UObject;

namespace CUE4Parse.GameTypes.TQ2.Objects;

public static class TQ2Structs
{
    // Native custom-version initializers 0x14110AD60 and 0x140F97BB0 (Steam 26953643).
    public static readonly FGuid GrimDialogueCustomVersionGuid = new(0x93670868, 0x564F4F74, 0xBE1D3947, 0x959DCD6C);
    public static readonly FGuid GrimInstancedObjectCustomVersionGuid = new(0x2CEA7FD8, 0x078E49AE, 0xB77C180C, 0x0A111DDA);

    public static bool HasCustomVersion(FAssetArchive Ar, FGuid guid)
    {
        if (Ar.Owner?.Summary is { } summary)
        {
            // Cooked unversioned packages always serialize with current custom versions,
            // even if a shared Vfs.Versions.CustomVersions was mutated by an earlier IoPackage.
            if (summary.bUnversioned) return true;
            return Ar.Versions.CustomVersions?.GetVersion(guid) is >= 0 ||
                   summary.CustomVersionContainer?.GetVersion(guid) is >= 0;
        }

        return Ar.Versions.CustomVersions is null || Ar.Versions.CustomVersions.GetVersion(guid) >= 0;
    }

    public static IUStruct ParseTQ2Struct(FAssetArchive Ar, string? structName, UStruct? struc, ReadType? type)
    {
        if (structName is null) return type == ReadType.ZERO ? new FStructFallback() : struc != null ? new FStructFallback(Ar, struc) : new FStructFallback(Ar, structName);
        if (type == ReadType.ZERO)
        {
            return structName switch
            {
                "GrimItemDescriptionPtr" or "GrimAbilityProjectileParametersPtr" or "SoftJsonDataAssetPtr" or
                    "GrimAbilitySummonDataPtr" or "GrimAbilitySummonInitializationDataPtr" or
                    "JsonDataAssetPath" or "JsonDataAssetPtr" => new FSoftObjectPath(),
                "GrimDialogueVariableValue" => new FGrimDialogueVariableValue(),
                "GrimAppearanceHandle" => new FGrimAppearanceHandle(),
                "GrimArchetypeCategoryExpression" or
                    "GrimArchetypeDeformationExpressionVector" or "GrimArchetypeMaterialExpressionVector" or
                    "GrimArchetypeEffectExpressionVector" or
                    "GrimArchetypeMaterialExpressionFloat" or "GrimArchetypeDeformationExpressionFloat" or
                    "GrimArchetypeEffectExpressionFloat" or
                    "GrimItemValue" or "GrimDynamicsFormula" or "GrimAbilityDynamicsFormula" or
                    "TQ2ItemCraftingCostFormula" or "GrimUnrealExpression" => new FGrimUnrealExpression(),
                _ when structName.StartsWith("GrimDialogue") && structName.EndsWith("Ref") =>
                    HasCustomVersion(Ar, GrimDialogueCustomVersionGuid) ? new FArticyId() : new FStructFallback(),
                _ when structName.StartsWith("TQ2") && structName.EndsWith("Ptr") => new FSoftObjectPath(),
                _ when structName.StartsWith("Grim") && structName.EndsWith("SoftPtr") => new FSoftObjectPath(),
                _ when structName.StartsWith("Grim") && structName.EndsWith("Ptr") => new FGrimInstancedObjectPtr(),
                _ => new FStructFallback()
            };
        }

        return structName switch
        {
            "GrimItemDescriptionPtr" or "GrimAbilityProjectileParametersPtr" or "SoftJsonDataAssetPtr" or
                "GrimAbilitySummonDataPtr" or "GrimAbilitySummonInitializationDataPtr" or
                "JsonDataAssetPath" or "JsonDataAssetPtr" => new FSoftObjectPath(Ar),
            "GrimDialogueVariableValue" => new FGrimDialogueVariableValue(Ar),
            "GrimAppearanceHandle" => new FGrimAppearanceHandle(Ar),
            // Native serializer 0x14517B3C0 (node reader 0x145173850): no trailing UObject*.
            "GrimArchetypeCategoryExpression" => new FGrimUnrealExpression(Ar, structName, false, ETQ2ConstantType.Name, ETQ2VariableType.GameplayTag),
            // Native serializer 0x14517C0B0 -> 0x145183CB0 (node reader 0x145183E30): trailing UObject* at +0x60.
            "GrimArchetypeDeformationExpressionVector" or "GrimArchetypeMaterialExpressionVector" or
                "GrimArchetypeEffectExpressionVector" => new FGrimUnrealExpression(Ar, structName, true, ETQ2ConstantType.Vector, ETQ2VariableType.ArchetypeVariant),
            // Native serializer 0x14517C2F0 -> 0x145183B50 (node reader 0x1451735F0): trailing UObject* at +0x60.
            "GrimArchetypeMaterialExpressionFloat" or "GrimArchetypeDeformationExpressionFloat" or
                "GrimArchetypeEffectExpressionFloat" => new FGrimUnrealExpression(Ar, structName, true, ETQ2ConstantType.Float, ETQ2VariableType.ArchetypeVariant),
            // Native serializers 0x1451DAFB0 / 0x1451F35A0 (node reader 0x1451F3050): trailing UObject*.
            "GrimItemValue" or "GrimDynamicsFormula" or "GrimAbilityDynamicsFormula" or
                "TQ2ItemCraftingCostFormula" => new FGrimUnrealExpression(Ar, structName, true, ETQ2ConstantType.Float, ETQ2VariableType.DynamicsAttribute),
            "GrimUnrealExpression" => new FGrimUnrealExpression(Ar, structName, false, ETQ2ConstantType.Float, ETQ2VariableType.DynamicsAttribute, readCompiled: false),
            // Native serializer 0x146935520 -> 0x146962980: returns false (tagged fallback) when custom version is absent.
            _ when structName.StartsWith("GrimDialogue") && structName.EndsWith("Ref") =>
                !HasCustomVersion(Ar, GrimDialogueCustomVersionGuid)
                    ? (struc != null ? new FStructFallback(Ar, struc) : new FStructFallback(Ar, structName))
                    : new FArticyId(Ar),
            _ when structName.StartsWith("TQ2") && structName.EndsWith("Ptr") => new FSoftObjectPath(Ar),
            _ when structName.StartsWith("Grim") && structName.EndsWith("SoftPtr") => new FSoftObjectPath(Ar),
            _ when structName.StartsWith("Grim") && structName.EndsWith("Ptr") => new FGrimInstancedObjectPtr(Ar),
            _ => struc != null ? new FStructFallback(Ar, struc) : new FStructFallback(Ar, structName)
        };
    }
}

public class FGrimUnrealExpression : IUStruct
{
    public FStructFallback Struct;
    public int CompilationState;
    public FPackageIndex Owner = new();
    public FPackageIndex StructType = new();

    public FName PropertyName;
    public string SourceText = string.Empty;
    public object? Value;
    public FPackageIndex? Instance = new();

    public FGrimUnrealExpression()
    {
        Struct = new FStructFallback();
    }

    public FGrimUnrealExpression(
        FAssetArchive Ar,
        string type,
        bool readTemplate,
        ETQ2ConstantType readtype,
        ETQ2VariableType variableType = ETQ2VariableType.DynamicsAttribute,
        bool readCompiled = true)
    {
        Struct = new FStructFallback(Ar, type);

        // Native base serializer 0x144FE61E0 (Steam 26953643):
        // int32 state (0 = uncompiled, 1 = compiled, 2 = invalid), 4-byte bool hasOwnerInfo,
        // then (only when hasOwnerInfo != 0) Owner, StructType, PropertyName, SourceText.
        CompilationState = Ar.Read<int>();
        if ((uint)CompilationState > 2)
        {
            throw new ParserException(Ar, $"Invalid FGrimUnrealExpression CompilationState {CompilationState}");
        }

        var hasOwnerInfo = Ar.ReadBoolean();
        if (hasOwnerInfo)
        {
            Owner = new FPackageIndex(Ar);
            StructType = new FPackageIndex(Ar);
            PropertyName = Ar.ReadFName();
            SourceText = Ar.ReadFString();
        }

        if (readCompiled && CompilationState == 1)
        {
            Value = FTQ2Expression.ReadFTQ2ExpressionNode(Ar, readtype, variableType);
        }

        Instance = readTemplate ? new FPackageIndex(Ar) : new FPackageIndex();
    }
}

public enum ETQ2VariableType
{
    DynamicsAttribute,
    GameplayTag,
    ArchetypeVariant
}

public abstract class FTQ2Expression
{
    public byte Flags;

    public static FTQ2Expression? ReadFTQ2ExpressionNode(
        FAssetArchive Ar,
        ETQ2ConstantType readtype,
        ETQ2VariableType variableType = ETQ2VariableType.DynamicsAttribute,
        bool allowFormula = true)
    {
        // Native node header (0x145173850 / 0x1451735F0 / 0x145183E30 / 0x1451F3050):
        // uint8 nodeType (0..4) followed by uint8 flags (bit 0 = default/synthetic operand node).
        var type = Ar.Read<byte>();
        var flags = Ar.Read<byte>();
        if (type == 3 && variableType != ETQ2VariableType.DynamicsAttribute)
        {
            throw new ParserException(Ar, $"FTQ2FunctionExpression is not valid for {variableType}");
        }

        if (type == 4 && !allowFormula)
        {
            throw new ParserException(Ar, "Nested FTQ2FormulaExpression is not valid");
        }

        FTQ2Expression expr = type switch
        {
            0 => new FTQ2ConstantExpression(Ar, readtype),
            1 => new FTQ2PropertyPathExpression(Ar, variableType),
            2 => new FTQ2OperationExpression(Ar),
            3 => new FTQ2FunctionExpression(Ar),
            4 => new FTQ2FormulaExpression(Ar, readtype, variableType),
            _ => throw new ParserException(Ar, $"Unknown FTQ2Expression type {type}"),
        };
        expr.Flags = flags;
        return expr;
    }
}

public class FTQ2PropertyPathExpression : FTQ2Expression
{
    public FName Base;
    public FName Path;
    public byte type;
    public ulong? VariantIndex;
    public FStructFallback? DataSlotGuid;
    public FStructFallback? ParameterGuid;

    public FTQ2PropertyPathExpression(
        FAssetArchive Ar,
        ETQ2VariableType variableType = ETQ2VariableType.DynamicsAttribute)
    {
        switch (variableType)
        {
            case ETQ2VariableType.DynamicsAttribute:
                // Native serializer 0x1451F3370 (FGrimDynamicsAttributeIdentifier):
                // FName Base, uint8 Type (0..4), and FName Path when Type <= 3.
                Base = Ar.ReadFName();
                type = Ar.Read<byte>();
                if (type > 4)
                {
                    throw new ParserException(Ar, $"Invalid EGrimDynamicsAttributeIdentifierType {type}");
                }

                if (type <= 3)
                {
                    Path = Ar.ReadFName();
                }
                break;

            case ETQ2VariableType.GameplayTag:
                // Native serializer 0x1451745C0: UScriptStruct("GameplayTag")->SerializeItem.
                var tagStruct = new FStructFallback(Ar, "GameplayTag");
                Base = "None";
                Path = tagStruct.GetOrDefault<FName>("TagName");
                break;

            case ETQ2VariableType.ArchetypeVariant:
                // Native serializer 0x1451BD770: uint64 TVariant index (0..3).
                var variant = Ar.Read<ulong>();
                VariantIndex = variant;
                Base = "None";
                switch (variant)
                {
                    case 0:
                        DataSlotGuid = new FStructFallback(Ar, "GrimArchetypeDataSlotGUID");
                        break;
                    case 1:
                        DataSlotGuid = new FStructFallback(Ar, "GrimArchetypeDataSlotGUID");
                        ParameterGuid = new FStructFallback(Ar, "GrimArchetypeModificationParameterGUID");
                        break;
                    case 2:
                        var archetypeTag = new FStructFallback(Ar, "GameplayTag");
                        Path = archetypeTag.GetOrDefault<FName>("TagName");
                        break;
                    case 3:
                        Path = Ar.ReadFString();
                        type = Ar.Read<byte>();
                        break;
                    default:
                        throw new ParserException(Ar, $"Unknown GrimArchetypeExpression variable variant {variant}");
                }
                break;

            default:
                throw new ParserException(Ar, $"Unsupported ETQ2VariableType {variableType}");
        }
    }
}

public enum ETQ2ConstantType
{
    Float,
    Name,
    Vector
}

public class FTQ2ConstantExpression : FTQ2Expression
{
    public object Value;

    public FTQ2ConstantExpression(FAssetArchive Ar, ETQ2ConstantType readtype)
    {
        Value = readtype switch
        {
            ETQ2ConstantType.Vector => new FVector(Ar),
            ETQ2ConstantType.Name => Ar.ReadFName(),
            _ => Ar.Read<float>(),
        };
    }
}

public class FTQ2OperationExpression : FTQ2Expression
{
    public int LeftHandOperandCount;
    public int AdditionalOperandCount;
    public int RightHandOperandCount;
    public string Token;

    public FTQ2OperationExpression(FAssetArchive Ar)
    {
        // goes from right to left, so AdditionalOperands -> RightHandOperandCount -> LeftHandOperandCount
        LeftHandOperandCount = Ar.Read<byte>();
        AdditionalOperandCount = Ar.Read<byte>();
        RightHandOperandCount = Ar.Read<byte>();
        Token = Ar.ReadFString();
    }
}

public class FTQ2FunctionExpression : FTQ2OperationExpression
{
    public (string, string)[] DefaultValues;
    public byte IdentifierType;
    public string Path;

    public FTQ2FunctionExpression(FAssetArchive Ar) : base(Ar)
    {
        DefaultValues = Ar.ReadArray(() => (Ar.ReadFString(), Ar.ReadFString()));
        var part1 = Ar.ReadFName();
        IdentifierType = Ar.Read<byte>();
        if (IdentifierType > 4)
        {
            throw new ParserException(Ar, $"Invalid FTQ2FunctionExpression identifier type {IdentifierType}");
        }

        if (IdentifierType <= 3)
        {
            var part2 = Ar.ReadFName();
            Path = $"{part1.Text}.{part2.Text}";
        }
        else
        {
            Path = part1.Text;
        }
    }
}

public class FTQ2FormulaExpression : FTQ2Expression
{
    public int UnknownCount;
    public int ExpressionsCount;
    public FTQ2Expression?[] Expressions;

    public FTQ2FormulaExpression(
        FAssetArchive Ar,
        ETQ2ConstantType readtype,
        ETQ2VariableType variableType = ETQ2VariableType.DynamicsAttribute)
    {
        UnknownCount = Ar.Read<int>(); // or index?
        ExpressionsCount = Ar.Read<int>();
        if (ExpressionsCount < 0)
        {
            throw new ParserException(Ar, $"Invalid FTQ2FormulaExpression count {ExpressionsCount}");
        }

        Expressions = Ar.ReadArray(ExpressionsCount, () => ReadFTQ2ExpressionNode(Ar, readtype, variableType, allowFormula: false));
    }
}

public enum EGrimDialogueVariableType : byte
{
    Bool,
    Int,
    Float,
    String,
    NumOf,
}

public class FGrimDialogueVariableValue : IUStruct
{
    public EGrimDialogueVariableType Type;
    public dynamic Value;

    public FGrimDialogueVariableValue()
    {
        Value = false;
    }

    public FGrimDialogueVariableValue(FAssetArchive Ar)
    {
        Type = Ar.Read<EGrimDialogueVariableType>();
        Value = Type switch
        {
            EGrimDialogueVariableType.Bool => Ar.ReadBoolean(),
            EGrimDialogueVariableType.Int => (Ar.Read<int>(), Ar.Read<int>()),
            _ => throw new ParserException($"Unsupported GrimDialogueVariableType: {Type}"),
        };
    }
}

public struct FArticyId(FAssetArchive Ar) : IUStruct
{
    public ulong ID = Ar.Read<ulong>();
}

public class FGrimInstancedObjectPtr : IUStruct
{
    public int Type;
    public int Index;
    public FPackageIndex StructType = new();
    public FStructFallback? NonConstStruct;
    public FGuid? ObjectGuid;

    public FGrimInstancedObjectPtr() { }

    public FGrimInstancedObjectPtr(FAssetArchive Ar)
    {
        if (!TQ2Structs.HasCustomVersion(Ar, TQ2Structs.GrimInstancedObjectCustomVersionGuid))
        {
            return;
        }

        var bValid = Ar.ReadBoolean();
        StructType = new FPackageIndex(Ar);
        if (StructType.IsNull || !bValid) return;

        Type = Ar.Read<int>();
        Index = Ar.Read<int>();

        if (StructType.TryLoad<UStruct>(out var struc))
        {
            NonConstStruct = new FStructFallback(Ar, struc);
        }
        else if (StructType.ResolvedObject is { } obj)
        {
            NonConstStruct = new FStructFallback(Ar, obj.Name.ToString());
        }
        else
        {
            Log.Warning("Failed to read FGrimInstancedObjectPtr of type {0}, skipping it", StructType.ResolvedObject?.GetFullName());
        }

        if (Ar.ReadBoolean())
        {
            ObjectGuid = Ar.Read<FGuid>();
        }
    }
}

// Native serializer 0x1451AFA90 (Steam 26953643): one flag byte, then either the shared
// appearance reference or the instanced archetype and appearance references.
public class FGrimAppearanceHandle : IUStruct
{
    public FPackageIndex? pAppearance;
    public FPackageIndex? pInstancedArchetype;
    public FPackageIndex? pInstancedAppearance;

    public FGrimAppearanceHandle() { }

    public FGrimAppearanceHandle(FAssetArchive Ar)
    {
        var instanced = Ar.Read<byte>();
        if (instanced > 1) throw new ParserException(Ar, $"Invalid GrimAppearanceHandle flag {instanced}");
        if (instanced == 0)
        {
            pAppearance = new FPackageIndex(Ar);
            return;
        }

        pInstancedArchetype = new FPackageIndex(Ar);
        pInstancedAppearance = new FPackageIndex(Ar);
    }
}
