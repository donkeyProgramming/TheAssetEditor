using System.Buffers.Binary;
using System.Text;

namespace DawnOfWar4.AssetPipeline;

// Based on Unity Addressables 2.7.6 ContentCatalogData.ResourceLocator and BinaryStorageBuffer.
public sealed record D4CatalogType(string AssemblyName, string ClassName);
public sealed record D4CatalogKey(D4CatalogType Type, object Value, IReadOnlyList<uint> LocationOffsets);
public sealed record D4CatalogLocation(uint Offset, string? PrimaryKey, string? InternalId, string? ProviderId,
    D4CatalogType? ResourceType, uint ExtraDataOffset, IReadOnlyList<uint> DependencyOffsets);
public sealed record D4BinaryCatalogV2(IReadOnlyList<D4CatalogKey> Keys, IReadOnlyDictionary<uint, D4CatalogLocation> Locations)
{
    public static D4BinaryCatalogV2 Parse(byte[] bytes) => new Reader(bytes).Parse();

    public IEnumerable<D4CatalogKey> FindStringKeys(string value) =>
        Keys.Where(key => key.Value is string text && string.Equals(text, value, StringComparison.Ordinal));

    public IReadOnlyList<D4CatalogLocation> GetDependencyClosure(uint locationOffset)
    {
        if (!Locations.ContainsKey(locationOffset))
            throw new KeyNotFoundException($"Catalog location offset {locationOffset} was not parsed.");

        var result = new List<D4CatalogLocation>();
        var visited = new HashSet<uint>();
        var pending = new Stack<uint>();
        pending.Push(locationOffset);
        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current))
                continue;
            if (!Locations.TryGetValue(current, out var location))
                throw new InvalidDataException($"Catalog dependency offset {current} was not parsed.");

            result.Add(location);
            for (var index = location.DependencyOffsets.Count - 1; index >= 0; index--)
                pending.Push(location.DependencyOffsets[index]);
        }

        return result;
    }

    private sealed class Reader(byte[] bytes)
    {
        private const uint Null = uint.MaxValue;
        private const uint Mask = 0x3fffffff;
        private readonly Dictionary<(uint Id, char Separator), string> _strings = [];
        private readonly Dictionary<uint, D4CatalogType> _types = [];

        public D4BinaryCatalogV2 Parse()
        {
            if (UInt(0) != 0x0de38942 || UInt(4) != 2)
                throw new InvalidDataException("Expected a Unity Addressables binary catalog version 2.");
            var keysOffset = UInt(8);
            var (offset, count) = Array(keysOffset, 8);
            var keys = new List<D4CatalogKey>(count);
            var pending = new Queue<uint>();
            for (var i = 0; i < count; i++)
            {
                var keyObject = UInt(offset + i * 8);
                var type = Type(UInt(keyObject));
                var data = UInt(CheckedOffset(keyObject, 4));
                var value = KeyValue(type, data);
                var locations = Offsets(UInt(offset + i * 8 + 4));
                foreach (var location in locations)
                    pending.Enqueue(location);
                keys.Add(new D4CatalogKey(type, value, locations));
            }

            var result = new Dictionary<uint, D4CatalogLocation>();
            while (pending.TryDequeue(out var id))
            {
                if (result.ContainsKey(id))
                    continue;
                var start = CheckedOffset(id, 0, 28);
                var dependencies = Offsets(UInt(start + 12));
                var typeId = UInt(start + 24);
                result.Add(id, new D4CatalogLocation(id, String(UInt(start), '/'), String(UInt(start + 4), '/'),
                    String(UInt(start + 8), '.'), typeId == Null ? null : Type(typeId), UInt(start + 20), dependencies));
                foreach (var dependency in dependencies)
                    pending.Enqueue(dependency);
            }
            return new D4BinaryCatalogV2(keys, result);
        }

        private object KeyValue(D4CatalogType type, uint id)
        {
            switch (type.ClassName)
            {
                case "System.String":
                    var start = CheckedOffset(id, 0, 6);
                    return String(UInt(start), (char)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 4, 2)))
                        ?? throw new InvalidDataException("Null catalog key.");
                case "System.Int32": return unchecked((int)UInt(id));
                case "System.Int64": return BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(CheckedOffset(id, 0, 8), 8));
                case "System.Boolean": return bytes[CheckedOffset(id, 0)] != 0;
                case "UnityEngine.Hash128": return Convert.ToHexString(bytes.AsSpan(CheckedOffset(id, 0, 16), 16));
                default: throw new NotSupportedException($"Unsupported catalog key type: {type.AssemblyName}, {type.ClassName}.");
            }
        }

        private D4CatalogType Type(uint id)
        {
            if (_types.TryGetValue(id, out var type))
                return type;
            var offset = CheckedOffset(id, 0, 8);
            type = new D4CatalogType(String(UInt(offset), '.') ?? throw new InvalidDataException("Null assembly name."),
                String(UInt(offset + 4), '.') ?? throw new InvalidDataException("Null class name."));
            _types.Add(id, type);
            return type;
        }

        private string? String(uint id, char separator)
        {
            if (id == Null)
                return null;
            if (_strings.TryGetValue((id, separator), out var cached))
                return cached;
            string value;
            if (separator != '\0' && (id & 0x40000000) != 0)
            {
                var parts = new List<string>();
                var seen = new HashSet<uint>();
                var current = id;
                while (current != Null)
                {
                    if (!seen.Add(current))
                        throw new InvalidDataException("Cyclic catalog string.");
                    var offset = CheckedOffset(current & Mask, 0, 8);
                    parts.Add(String(UInt(offset), '\0') ?? throw new InvalidDataException("Null string segment."));
                    current = UInt(offset + 4);
                }
                parts.Reverse();
                value = string.Join(separator, parts);
            }
            else
            {
                var unicode = (id & 0x80000000) != 0;
                var raw = id & (unicode ? Mask : uint.MaxValue);
                var (offset, length) = Array(raw, 1);
                if (unicode && length % 2 != 0)
                    throw new InvalidDataException("Invalid UTF-16 catalog string length.");
                value = (unicode ? Encoding.Unicode : Encoding.ASCII).GetString(bytes, offset, length);
            }
            _strings.Add((id, separator), value);
            return value;
        }

        private uint[] Offsets(uint id)
        {
            if (id == Null)
                return [];
            var (offset, count) = Array(id, 4);
            var result = new uint[count];
            for (var i = 0; i < count; i++)
                result[i] = UInt(offset + i * 4);
            return result;
        }

        private (int Offset, int Count) Array(uint id, int elementSize)
        {
            if (id < 4 || id == Null)
                throw new InvalidDataException("Invalid catalog array offset.");
            var size = UInt(id - 4);
            if (size % elementSize != 0 || size > int.MaxValue)
                throw new InvalidDataException("Invalid catalog array size.");
            return (CheckedOffset(id, 0, (int)size), (int)size / elementSize);
        }

        private uint UInt(uint id) => UInt(CheckedOffset(id, 0, 4));
        private uint UInt(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(CheckedOffset((uint)offset, 0, 4), 4));

        private int CheckedOffset(uint id, int relative, int length = 1)
        {
            var start = (long)id + relative;
            if (start < 0 || start + length > bytes.Length)
                throw new InvalidDataException($"Catalog offset {id} is outside the input.");
            return (int)start;
        }
    }
}