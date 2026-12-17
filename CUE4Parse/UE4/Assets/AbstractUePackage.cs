using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Readers;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.UE4.Objects.Engine;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.UE4.Versions;
using Newtonsoft.Json;

namespace CUE4Parse.UE4.Assets;

[JsonConverter(typeof(PackageConverter))]
public abstract class AbstractUePackage : UObject, IPackage
{
    public IFileProvider? Provider { get; }
    public string? ArchiveName { get; }
    public TypeMappings? Mappings => Provider?.MappingsForGame;

    public abstract FPackageFileSummary Summary { get; }
    public abstract FNameEntrySerialized[] NameMap { get; }
    public abstract int ImportMapLength { get; }
    public abstract int ExportMapLength { get; }

    public Lazy<UObject>[] ExportsLazy { get; protected init; }
    public bool IsFullyLoaded { get; protected init; }
    public bool CanDeserialize
    {
        get
        {
            if (HasFlags(EPackageFlags.PKG_UnversionedProperties) && Mappings is null)
                throw new MappingException("Package has unversioned properties but mapping file is missing, can't serialize");
            return true;
        }
    }

    protected AbstractUePackage(string name, IFileProvider? provider, string? archiveName = null)
    {
        Name = name;
        Provider = provider;
        ArchiveName = archiveName;
        Flags |= EObjectFlags.RF_WasLoaded;
    }

    /// <summary>Upper bound on class-chain walks, guarding against cyclic metadata.</summary>
    private const int MaxClassChainDepth = 64;

    /// <summary>
    /// TODO: make this protected and use <see cref="LoadableObjectExtensions.IsA{T}"/> to type check instead
    /// </summary>
    public UObject ConstructObject(ResolvedObject? struc, IPackage? owner = null, EObjectFlags flags = EObjectFlags.RF_NoFlags)
        => ConstructObject(struc, owner, flags, owner?.Provider?.Versions.Game ?? Provider?.Versions.Game);

    protected UObject ConstructObject(ResolvedObject? struc, IPackage? owner, EObjectFlags flags, EGame? game)
    {
        UObject? obj = null;
        var mappings = owner?.Mappings;

        // Walk the class chain through export/import map metadata only. Loading the class
        // objects themselves would force a full load of every referenced Blueprint class
        // package (and each of its parents) for every export that uses it, when all this
        // needs is the chain of class names up to the first one registered in code.
        var current = struc?.Object != null ? struc : null;
        for (var depth = 0; current != null && depth < MaxClassChainDepth; depth++)
        {
            var type = ObjectTypeRegistry.Get(current.Name.Text);
            if (type is null && flags.HasFlag(EObjectFlags.RF_ClassDefaultObject) && UseBlueprintDefaultObject(current, mappings, game))
            {
                type = typeof(UObject);
            }

            if (type != null)
            {
                // We know this is a class defined in code at this point
                obj = UClass.ConstructObject(type);
                if (obj != null)
                    break;
            }

            current = NextInClassChain(current, mappings);
        }

        obj ??= new UObject();
        obj.Class = struc;
        obj.Flags |= EObjectFlags.RF_WasLoaded;
        return obj;
    }

    /// <summary>
    /// Parent class from the export map's SuperIndex; falls back to the usmap SuperType
    /// for script classes, whose parents are not serialized in any package.
    /// </summary>
    private static ResolvedObject? NextInClassChain(ResolvedObject current, TypeMappings? mappings)
    {
        var super = current.Super;
        if (super != null || mappings is null) return super;

        var name = current.Name.Text;
        if (!mappings.Types.TryGetValue(name, out var structMappings)) return null;
        // added guard for infinite loop
        if (string.IsNullOrEmpty(structMappings.SuperType) || name == structMappings.SuperType) return null;
        return new ResolvedLoadedObject(new UScriptClass(structMappings.SuperType));
    }

    /// <summary>
    /// Whether this Blueprint default should use UObject instead of its native parent,
    /// decided from its own class chain without loading it.
    /// </summary>
    private static bool UseBlueprintDefaultObject(ResolvedObject cls, TypeMappings? mappings, EGame? game)
    {
        var current = cls.Class;
        for (var depth = 0; current != null && depth < MaxClassChainDepth; depth++)
        {
            if (ObjectTypeRegistry.Get(current.Name.Text) is { } type)
            {
                return typeof(UBlueprintGeneratedClass).IsAssignableFrom(type)
                    && !(game is EGame.GAME_PUBGNewState && typeof(UWidgetBlueprintGeneratedClass).IsAssignableFrom(type));
            }

            current = NextInClassChain(current, mappings);
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void DeserializeObject(UObject obj, FAssetArchive Ar, long serialSize)
    {
        var serialOffset = Ar.Position;
        var validPos = serialOffset + serialSize;
        try
        {
            if (serialSize == 0) return; // Empty Export
            obj.Deserialize(Ar, validPos);
            Globals.ExportReadEnd?.Invoke(obj, validPos - Ar.Position);
#if DEBUG
            var remaining = validPos - Ar.Position;
            switch (remaining)
            {
                case > 0:
                    Log.Warning("Did not read {0} correctly, {1} bytes remaining ({2}%)", obj.ExportType, remaining,
                        Math.Round((decimal)remaining / validPos * 100, 2));
                    break;
                case < 0:
                    Log.Warning("Did not read {0} correctly, {1} bytes exceeded", obj.ExportType, Math.Abs(remaining));
                    break;
                default:
                    break;
            }
#endif
        }
        catch (Exception e)
        {
            if (Globals.FatalObjectSerializationErrors)
            {
                throw new ParserException($"Could not read {obj.ExportType} named {obj.Name} correctly", e);
            }

            if (e is ParserException)
            {
                Log.Error(e, "Could not read {0} named {1} correctly", obj.ExportType, obj.Name);
            }
            else
            {
                Log.Error(e, "Could not read {0} named {1} correctly ({2})", obj.ExportType, obj.Name, Ar.Name);
            }
        }
    }

    public override bool IsNameStableForNetworking() => true;   // For now, assume all packages have stable net names

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool HasFlags(EPackageFlags flags) => Summary.PackageFlags.HasFlag(flags);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public abstract int GetExportIndex(string name, StringComparison comparisonType = StringComparison.Ordinal);

    public abstract ResolvedObject? ResolvePackageIndex(FPackageIndex? index);

    public override string ToString() => Name;
}

[JsonConverter(typeof(ResolvedObjectConverter))]
public abstract class ResolvedObject(IPackage package, int exportIndex = -1) : ILoadableObject
{
    public readonly IPackage Package = package;

    public int ExportIndex { get; } = exportIndex;
    public abstract FName Name { get; }
    public virtual ResolvedObject? Outer => null;
    public virtual ResolvedObject? Class => null;
    public virtual ResolvedObject? Super => null;
    public virtual Lazy<UObject>? Object => ExportIndex >= 0 && ExportIndex < Package.ExportsLazy.Length
        ? Package.ExportsLazy[ExportIndex]
        : null;

    // same walk as ConstructObject (class, supers, then mappings)
    public Type? GetObjectType()
    {
        var cls = Class;
        var name = cls?.Name.Text;
        while (!string.IsNullOrEmpty(name))
        {
            if (ObjectTypeRegistry.Get(name) is { } type) return type;

            cls = cls?.Super;
            if (cls != null)
            {
                name = cls.Name.Text;
                continue;
            }

            if (Package.Mappings?.Types.TryGetValue(name, out var struc) != true || struc.SuperType == name) break;
            name = struc.SuperType;
        }

        return Class != null ? typeof(UObject) : null;
    }

    public string GetFullName(bool includeOuterMostName = true, bool includeClassPackage = false)
    {
        var result = new StringBuilder(128);
        GetFullName(includeOuterMostName, result, includeClassPackage);
        return result.ToString();
    }

    public void GetFullName(bool includeOuterMostName, StringBuilder resultString, bool includeClassPackage = false)
    {
        resultString.Append(includeClassPackage ? Class?.GetPathName() : Class?.Name);
        resultString.Append('\'');
        GetPathName(includeOuterMostName, resultString);
        resultString.Append('\'');
    }

    public string GetPathName(bool includeOuterMostName = true)
    {
        var result = new StringBuilder();
        GetPathName(includeOuterMostName, result);
        return result.ToString();
    }

    public void GetPathName(bool includeOuterMostName, StringBuilder resultString)
    {
        var objOuter = Outer;
        if (objOuter != null)
        {
            var objOuterOuter = objOuter.Outer;
            if (objOuterOuter != null || includeOuterMostName)
            {
                objOuter.GetPathName(includeOuterMostName, resultString);
                resultString.Append(objOuterOuter is { Outer: null } ? ':' : '.');
            }
        }

        resultString.Append(Name);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UObject? Load() => Object?.Value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryLoad([MaybeNullWhen(false)] out UObject export)
    {
        try
        {
            export = Object?.Value;
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not load {0} named {1} correctly", Class?.Name, Name);
            export = null;
        }
        return export != null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<UObject?> LoadAsync() => Task.FromResult(Object?.Value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<UObject?> TryLoadAsync()
    {
        try
        {
            return Task.FromResult(Object?.Value);
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not load {0} named {1} correctly", Class?.Name, Name);
            return Task.FromResult<UObject?>(null);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(ResolvedObject? other)
        => other != null && ExportIndex == other.ExportIndex && Name == other.Name && Package == other.Package;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals(object? obj) => obj is ResolvedObject other && Equals(other);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode()
    {
        return HashCode.Combine(ExportIndex, Name.GetHashCode(), Package.GetHashCode());
    }

    public override string ToString() => GetFullName();
}

public class ResolvedLoadedObject(UObject uobject) : ResolvedObject(uobject.Owner)
{
    public override FName Name => new(uobject.Name);
    public override ResolvedObject? Outer => uobject.Outer;
    public override ResolvedObject? Class => uobject.Class;
    public override ResolvedObject? Super => uobject.Super;
    public override Lazy<UObject> Object => new(() => uobject);
}

public class ResolvedPackageObject(IPackage package) : ResolvedObject(package)
{
    public override FName Name => new(Package.Name);
    public override Lazy<UObject> Object => new(() => (AbstractUePackage) Package);
}
