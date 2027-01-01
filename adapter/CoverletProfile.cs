using System.IO.Enumeration;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;

// Coverlet 10 selection rules. Only read data from the XPlat configuration.
// Never give the file to VSTest, which would start a second collector.
internal sealed class CoverletProfile
{
    internal enum Sources { None, MissingAny, MissingAll }

    private readonly HashSet<string> excluded = new(StringComparer.Ordinal)
        { "ExcludeFromCoverageAttribute", "ExcludeFromCodeCoverageAttribute" };
    private readonly string[][] files = [];
    private readonly Filter[] includes = [];
    private readonly Filter[] excludes = [];
    private readonly bool skipAuto;
    private readonly Dictionary<string, bool> excludedFiles = new(StringComparer.Ordinal);
    private readonly List<(string Mapped, string Local)> roots = [];
    private readonly Dictionary<string, string> resolved = new(StringComparer.Ordinal);

    internal Sources SourceRule { get; }
    internal bool IncludeTests { get; } = true;
    internal string TestFilter { get; } = "";

    internal enum Release { V10_0_0, V10_0_1, V10_1_0, V10_1_1 }
    internal Release Version { get; }
    internal bool CheckReachability => Version >= Release.V10_1_1;
    private bool KeepLocalFunctions => Version >= Release.V10_1_1;
    internal bool SkipInitializers => skipAuto;

    internal CoverletProfile(string settings, string version)
    {
        // 10.1.1 changed both how [CompilerGenerated] applies to local
        // functions and how the reporters count unreachable decisions.
        Version = version switch
        {
            "10.0.0" => Release.V10_0_0,
            "10.0.1" => Release.V10_0_1,
            "10.1.0" => Release.V10_1_0,
            "" or "10.1.1" => Release.V10_1_1,
            _ => throw new ArgumentException($"Unsupported Coverlet version {version}")
        };
        // With an explicit module list and no settings, portable PDBs also
        // work for assemblies built elsewhere (e.g. mapped CI source paths).
        if (settings.Length == 0) return;
        using var stream = File.OpenRead(settings);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000
        });
        var root = XDocument.Load(reader).Element("RunSettings");
        TestFilter = root?.Element("RunConfiguration")?.Element("TestCaseFilter")?.Value.Trim() ?? "";
        var collector = root?.Element("DataCollectionRunSettings")?.Element("DataCollectors")?
            .Elements("DataCollector").SingleOrDefault(x => string.Equals((string?)x.Attribute("friendlyName"),
                "XPlat Code Coverage", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Missing XPlat Code Coverage collector in --settings");
        if (!Boolean(collector.Attribute("enabled")?.Value, true))
            throw new InvalidDataException("XPlat Code Coverage is disabled in --settings");
        var conf = collector.Element("Configuration") ?? new XElement("Configuration");
        string[] Values(string option) => ((string?)conf.Element(option) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var setting in conf.Elements())
            if (setting.Name.LocalName is not ("Include" or "Exclude" or "ExcludeByAttribute" or "SkipAutoProps" or
                "ExcludeByFile" or "Format" or "IncludeTestAssembly" or "ExcludeAssembliesWithoutSources" or "SingleHit"))
                throw new NotSupportedException($"Unsupported coverage setting {setting.Name}");
        IncludeTests = Boolean((string?)conf.Element("IncludeTestAssembly"), false);
        skipAuto = Boolean((string?)conf.Element("SkipAutoProps"), false);
        SourceRule = conf.Element("ExcludeAssembliesWithoutSources")?.Value.Trim().ToLowerInvariant() switch
        {
            "none" => Sources.None,
            "missingany" => Sources.MissingAny,
            null or "" or "missingall" => Sources.MissingAll,
            _ => throw new InvalidDataException("Expected MissingAll, MissingAny or None for ExcludeAssembliesWithoutSources")
        };
        foreach (var name in Values("ExcludeByAttribute"))
        {
            excluded.Add(name);
            if (!name.EndsWith("Attribute", StringComparison.Ordinal)) excluded.Add(name + "Attribute");
        }
        files = Values("ExcludeByFile").Select(Segments).ToArray();
        includes = Values("Include").Select(Filter.Parse).ToArray();
        excludes = Values("Exclude").Concat([
            "[coverlet.*]*", "[xunit.*]*", "[NUnit3.*]*", "[Microsoft.Testing.*]*",
            "[Microsoft.Testplatform.*]*", "[Microsoft.VisualStudio.TestPlatform.*]*"
        ]).Select(Filter.Parse).ToArray();
    }

    // Deterministic builds can replace local source roots in the PDB.
    // Read the optional mapping next to the test assembly once. Resolve
    // documents for selection and reporting without changing the PDB itself.
    internal void LoadRoots(string source, string target)
    {
        var path = Path.Combine(source, "CoverletSourceRootsMapping_" + Path.GetFileNameWithoutExtension(target));
        if (!File.Exists(path)) return;
        var seen = new HashSet<(string, string)>();
        foreach (var record in File.ReadLines(path))
        {
            int bar = record.IndexOf('|'), equals = record.IndexOf('=', bar + 1);
            if (bar < 0 || equals <= bar + 1 || equals == record.Length - 1) continue;
            var mapped = record[(equals + 1)..];
            foreach (var local in record[(bar + 1)..equals].Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (mapped != local && seen.Add((mapped, local))) roots.Add((mapped, local));
        }
    }

    internal string Resolve(string document)
    {
        if (roots.Count == 0) return document;
        if (resolved.TryGetValue(document, out var cached)) return cached;
        foreach (var (mapped, local) in roots)
        {
            if (!document.StartsWith(mapped, StringComparison.Ordinal)) continue;
            string candidate = Path.GetFullPath(local + document[mapped.Length..]);
            if (File.Exists(candidate)) return resolved[document] = candidate;
        }
        return resolved[document] = document;
    }

    private static bool Boolean(string? value, bool fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : bool.Parse(value);

    // In assembly/type filters '?' makes the preceding character optional.
    // File globs below use ordinary filesystem wildcard semantics instead.
    private sealed record Filter(string Assembly, string Type)
    {
        internal static Filter Parse(string value)
        {
            int split = value.IndexOf(']');
            if (value[0] != '[' || split < 2 || split == value.Length - 1 ||
                value.LastIndexOf('[') != 0 || value.LastIndexOf(']') != split)
                throw new InvalidDataException($"Invalid coverage filter {value}, expected [assembly]type");
            return new Filter(value[1..split], value[(split + 1)..]);
        }

        private static bool Match(string pattern, string value) =>
            pattern == "*" || (!pattern.Contains('?')
                ? FileSystemName.MatchesSimpleExpression(pattern, value, false)
                : Regex.IsMatch(value, "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", "?") + "$",
                    RegexOptions.NonBacktracking));

        internal bool Matches(string module) => Match(Assembly, module);
        internal bool Matches(TypeDefinition type) => Matches(Path.GetFileNameWithoutExtension(type.Module.Name))
            && Match(Type, type.FullName);
    }

    internal bool SelectModule(string name) =>
        (includes.Length == 0 || includes.Any(f => f.Matches(name))) &&
        !excludes.Any(f => f.Type == "*" && f.Matches(name));

    internal bool IncludeType(TypeDefinition type) => includes.Length == 0 || includes.Any(f => f.Matches(type));

    private static string[] Segments(string path) =>
        path.Replace((char)92, '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

    // Globstar matches complete directories, including zero directories.
    private static bool Matches(string[] glob, string[] path)
    {
        int i = 0, j = 0, star = -1, pos = 0;
        while (j < path.Length)
        {
            if (i < glob.Length && glob[i] == "**")
                (star, pos) = (i++, j);
            else if (i < glob.Length && FileSystemName.MatchesSimpleExpression(glob[i], path[j], true))
                (i, j) = (i + 1, j + 1);
            else if (star >= 0)
                (i, j) = (star + 1, ++pos);
            else return false;
        }
        while (i < glob.Length && glob[i] == "**") ++i;
        return i == glob.Length;
    }

    internal bool FileExcluded(MethodDefinition method)
    {
        if (files.Length == 0) return false;
        string document = method.DebugInformation.SequencePoints[0].Document.Url;
        if (excludedFiles.TryGetValue(document, out bool skip)) return skip;
        var path = Segments(Resolve(document));
        return excludedFiles[document] = files.Any(glob => Matches(glob, path));
    }

    internal bool SkipAccessor(MethodDefinition method) =>
        skipAuto && (method.IsGetter || method.IsSetter) && Branches.Generated(method);

    internal bool Excluded(ICustomAttributeProvider owner)
    {
        if (owner is TypeDefinition type && excludes.Any(f => f.Type != "*" && f.Matches(type))) return true;
        foreach (var attribute in owner.CustomAttributes)
        {
            var a = attribute.AttributeType;
            if (!(excluded.Contains(a.Name) || excluded.Contains(a.FullName))) continue;
            // Keep user-written local functions and async/iterator bodies
            // when the configuration excludes compiler-generated members.
            if (a.FullName is "System.Runtime.CompilerServices.CompilerGeneratedAttribute" or
                    "System.CodeDom.Compiler.GeneratedCodeAttribute" &&
                (KeepLocalFunctions && owner is MethodDefinition m && m.Name.Contains(">g__") && m.Name.Contains('|') ||
                 owner is TypeDefinition t && t.Interfaces.Any(x => x.InterfaceType.GetElementType().FullName is
                    "System.Runtime.CompilerServices.IAsyncStateMachine" or "System.Collections.IEnumerator"
                    or "System.Collections.Generic.IEnumerator`1" or "System.Collections.Generic.IAsyncEnumerator`1")))
                continue;
            return true;
        }
        return false;
    }

    internal bool Initialization(MethodDefinition method, Instruction start)
    {
        if (!skipAuto || !method.IsConstructor || start.OpCode != Ldarg) return false;
        // SkipAutoProps in 10.0.x also hides a base Object constructor call.
        if (Version < Release.V10_1_0 && start.Next?.OpCode == Call &&
            start.Next.Operand is MethodReference { DeclaringType.FullName: "System.Object" }) return true;
        if (start.Next?.Next is not { OpCode: var op, Operand: FieldReference field } || op != Stfld ||
            !field.Name.EndsWith("k__BackingField", StringComparison.Ordinal)) return false;
        return method.DeclaringType.Fields.Any(f => f.FullName == field.FullName && Branches.Generated(f));
    }
}

// Associated lambdas can live in another compiler-generated type. In the
// collector's traversal order their spans still belong to the excluded method.
internal sealed class ExcludedSections
{
    private readonly Dictionary<string, List<(int Start, int End)>> byFile = new();
    internal bool Any => byFile.Count != 0;

    internal void Remember(MethodDefinition method)
    {
        var visible = method.DebugInformation.SequencePoints.Where(p => !p.IsHidden).ToList();
        if (visible.Count == 0) return;
        var file = visible[0].Document.Url;
        if (!byFile.TryGetValue(file, out var sections)) byFile.Add(file, sections = new());
        sections.Add((visible[0].StartLine, visible[^1].EndLine));
    }

    internal bool Contains(SequencePoint p) => byFile.TryGetValue(p.Document.Url, out var ranges)
        && ranges.Any(r => r.Start <= p.StartLine && p.StartLine <= r.End);
}
