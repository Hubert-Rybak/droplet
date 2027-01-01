using System.Text;
using Mono.Cecil.Cil;

// A slot identifies one store in the instrumented code. A point identifies
// one report entry. Several outcomes and a line can share a slot, and a
// Coverlet branch key can be reached from multiple slots in different methods.
internal sealed class ProbeMap(bool direct)
{
    private readonly Dictionary<(string Module, string File), int> documents = new();
    private readonly List<Point> points = new();
    private readonly Dictionary<(int File, int Line, int Ordinal), int> destinations = new();
    private readonly List<(int Point, int Slot)> aliases = new();
    private int slots;

    internal int Count => points.Count;
    internal int Allocate() => slots++;

    // A selected assembly can have every type or member excluded. Preserve
    // the package in the manifest without inventing a source line or a slot.
    internal void EmptyPackage(string module) => documents.Add((module, ""), documents.Count);

    internal void Record(string module, int slot, SequencePoint location, Outcome? branch, bool listed)
    {
        var doc = (module, location.Document.Url);
        if (!documents.TryGetValue(doc, out int file))
            documents.Add(doc, file = documents.Count);

        int line = location.StartLine;
        if (branch != null && !direct)
        {
            var key = (file, line, branch.Ordinal);
            if (!destinations.TryAdd(key, points.Count))
            {
                aliases.Add((destinations[key], slot));
                return;
            }
        }
        points.Add(new(slot, file, line, branch == null ? location.EndLine : line,
            branch?.Origin.Offset ?? -1, branch?.Destination.Offset ?? 0,
            branch?.Path ?? 0, branch?.Ordinal ?? 0, listed, branch?.Reachable ?? true));
    }

    internal void Write(string root, CoverletProfile? profile)
    {
        using (var stream = File.Create(Path.Combine(root, "hits"))) stream.SetLength(slots);
        using var map = new BinaryWriter(File.Create(Path.Combine(root, "map")));
        map.Write("DRP4"u8);
        map.Write(documents.Count);
        foreach (var doc in documents.OrderBy(entry => entry.Value))
        {
            WriteName(doc.Key.Module);
            WriteName(profile?.Resolve(doc.Key.File) ?? doc.Key.File);
        }
        map.Write(slots);
        map.Write(points.Count);
        map.Write(aliases.Count);
        foreach (var p in points)
        {
            map.Write(p.Slot);
            map.Write(p.File);
            map.Write(p.Start);
            map.Write(p.End);
            map.Write(p.Offset >= 0);
            if (p.Offset < 0) continue;
            map.Write(p.Offset);
            map.Write(p.Target);
            map.Write(p.Path);
            map.Write(p.Ordinal);
            map.Write(p.Listed);
            map.Write(p.Reachable);
        }
        foreach (var alias in aliases)
        {
            map.Write(alias.Point);
            map.Write(alias.Slot);
        }

        void WriteName(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            map.Write(bytes.Length);
            map.Write(bytes);
        }
    }

    private readonly record struct Point(int Slot, int File, int Start, int End, int Offset,
        int Target, int Path, int Ordinal, bool Listed, bool Reachable);
}
