using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Sources = CoverletProfile.Sources;

internal static class ModuleSelection
{
    internal static IEnumerable<string> Select(string source, string target, string[] modules, CoverletProfile? profile)
    {
        bool discover = modules.Length == 0;
        if (discover && profile == null) throw new ArgumentException("Expected at least one --include");
        IEnumerable<string> names = discover
            ? Directory.EnumerateFiles(source, "*.dll").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)
            : modules.Distinct(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (Path.GetFileName(name) != name || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Expected a DLL filename, got {name}");
            var path = Path.Combine(source, name);
            if (!File.Exists(path)) throw new FileNotFoundException($"Missing module {name}");
            if (profile != null)
            {
                if (!profile.IncludeTests && name == Path.GetFileName(target)) continue;
                if (!profile.SelectModule(Path.GetFileNameWithoutExtension(name))) continue;
                if ((discover || profile.SourceRule != Sources.None) && !Eligible(path, profile))
                    continue;
            }
            yield return name;
        }
    }

    // Check symbol availability before asking Cecil to materialize a module.
    // Probe the PDB's document table, including hidden/generated documents.
    private static bool Eligible(string path, CoverletProfile profile)
    {
        var rule = profile.SourceRule;
        var pdb = Path.ChangeExtension(path, ".pdb");
        if (File.Exists(pdb))
        {
            if (rule == Sources.None) return true;
            using var stream = File.OpenRead(pdb);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(stream);
            return HasSources(provider.GetMetadataReader(), profile);
        }

        // A test directory can also contain native DLLs without a PE header.
        using var image = new PEReader(File.OpenRead(path));
        DebugDirectoryEntry[] entries;
        try
        {
            if (!image.HasMetadata) return false;
            entries = image.ReadDebugDirectory().ToArray();
        }
        catch (BadImageFormatException) { return false; }
        foreach (var entry in entries)
        {
            if (entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb) continue;
            if (rule == Sources.None) return true;
            using var provider = image.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
            return HasSources(provider.GetMetadataReader(), profile);
        }
        return false;
    }

    private static bool HasSources(MetadataReader reader, CoverletProfile profile)
    {
        var rule = profile.SourceRule;
        foreach (var handle in reader.Documents)
        {
            var name = reader.GetDocument(handle).Name;
            bool exists = File.Exists(profile.Resolve(reader.GetString(name)));
            if (rule == Sources.MissingAll && exists) return true;
            if (rule == Sources.MissingAny && !exists) return false;
        }
        return rule == Sources.MissingAny;
    }
}
