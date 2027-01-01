using System.Text.Json;
using Mono.Cecil;

// NativeAOT does not load a shared framework. Resolve Cecil references against
// the target's installed runtime, even when the SDK running VSTest is newer.
internal static class Frameworks
{
    private const string Core = "Microsoft.NETCore.App";
    private const string Web = "Microsoft.AspNetCore.App";

    internal static int Configure(DefaultAssemblyResolver resolver, string target, string listing)
    {
        var required = new Dictionary<string, Version>();
        var config = Path.ChangeExtension(target, ".runtimeconfig.json");
        if (File.Exists(config))
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(config));
            var options = doc.RootElement.GetProperty("runtimeOptions");
            void Require(JsonElement framework)
            {
                string? name = framework.GetProperty("name").GetString();
                if (name is Core or Web)
                    required[name] = Version.Parse(framework.GetProperty("version").GetString()!);
            }
            if (options.TryGetProperty("framework", out var single)) Require(single);
            if (options.TryGetProperty("frameworks", out var multiple))
                foreach (var framework in multiple.EnumerateArray()) Require(framework);
        }

        if (!required.TryGetValue(Core, out var core))
        {
            // Some class-library test hosts have no runtimeconfig. Consult
            // the target's metadata without loading it into this process.
            using var module = ModuleDefinition.ReadModule(target);
            int? major = module.AssemblyReferences.FirstOrDefault(a => a.Name == "System.Runtime")?.Version.Major;
            if (major is not (8 or 10))
                throw new NotSupportedException("Expected a .NET 8 or .NET 10 test DLL with a runtimeconfig.json");
            required[Core] = core = new Version(major.Value, 0, 0);
        }
        if (core.Major is not (8 or 10) || core.Minor != 0)
            throw new NotSupportedException($"Expected a .NET 8 or .NET 10 test DLL, found .NET {core}");

        var found = new Dictionary<string, (Version Version, string Path)>();
        foreach (var line in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Split only twice. The installation path can contain spaces.
            var parts = line.Split(' ', 3);
            if (parts.Length != 3 || !required.TryGetValue(parts[0], out var minimum) ||
                !Version.TryParse(parts[1], out var version) || version.Major != minimum.Major ||
                version.Minor != minimum.Minor || version < minimum ||
                !parts[2].StartsWith('[') || !parts[2].EndsWith(']')) continue;
            var path = Path.Combine(parts[2][1..^1], parts[1]);
            if ((!found.TryGetValue(parts[0], out var best) || best.Version < version) && Directory.Exists(path))
                found[parts[0]] = (version, path);
        }
        foreach (var (name, version) in required)
        {
            if (!found.TryGetValue(name, out var match))
                throw new InvalidOperationException($"expected .NET {version.Major} on PATH ({name} {version} or a later patch)");
            resolver.AddSearchDirectory(match.Path);
        }
        return core.Major;
    }
}
