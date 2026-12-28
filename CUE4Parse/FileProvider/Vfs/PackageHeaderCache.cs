using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.IO.Objects;

namespace CUE4Parse.FileProvider.Vfs;

// Header export stubs can retain a full package and its imports. Keep a working
// set for adjacent cells, not every dependency seen since the initial mount.
// Reads and upgrades happen outside the lock. Eviction only drops our reference:
// packages already handed to resolving workers must remain usable.
internal sealed class PackageHeaderCache
{
    internal const int Capacity = 1024;
    private readonly Dictionary<FPackageId, LinkedListNode<(FPackageId Id, IoPackage? Package)>> _entries = [];
    private readonly LinkedList<(FPackageId Id, IoPackage? Package)> _recent = [];

    public bool TryGetValue(FPackageId id, out IoPackage? package)
    {
        lock (_entries)
        {
            if (_entries.TryGetValue(id, out var node))
            {
                _recent.Remove(node);
                _recent.AddFirst(node);
                package = node.Value.Package;
                return true;
            }
        }
        package = null;
        return false;
    }

    public IoPackage? Store(FPackageId id, IoPackage? package)
    {
        lock (_entries)
        {
            // Competing misses may finish out of order. Never replace a
            // successful read with a miss or enqueue the same key twice.
            if (_entries.TryGetValue(id, out var existing))
            {
                if (existing.Value.Package == null) existing.Value = (id, package);
                return existing.Value.Package;
            }
            if (_entries.Count == Capacity)
            {
                _entries.Remove(_recent.Last!.Value.Id);
                _recent.RemoveLast();
            }
            _entries.Add(id, _recent.AddFirst((id, package)));
            return package;
        }
    }
}
