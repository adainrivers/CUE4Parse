using CUE4Parse.UE4;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Objects.UObject;

namespace CUE4Parse.GameTypes.Satisfactory.Objects;

/// <summary>
/// FactoryGame FInventoryItem (TStructOpsTypeTraits WithSerializer). The native serializer
/// writes the item class as an object reference followed by the FFGDynamicStruct item state:
/// its script struct reference, and the struct's tagged properties only when that reference
/// is set. Without this reader the tagged fallback parses the 8 native bytes as property tags
/// and the item class is lost (exported as null).
/// </summary>
public class FInventoryItem : IUStruct
{
    public readonly FPackageIndex ItemClass;
    public readonly FPackageIndex ItemStateStruct;
    public readonly FStructFallback? ItemState;

    public FInventoryItem(FAssetArchive Ar)
    {
        ItemClass = new FPackageIndex(Ar);
        ItemStateStruct = new FPackageIndex(Ar);
        if (!ItemStateStruct.IsNull)
            ItemState = new FStructFallback(Ar, ItemStateStruct.Name);
    }
}
