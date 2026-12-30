using System.IO.MemoryMappedFiles;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using static Mono.Cecil.Cil.OpCodes;

try
{
    var root = args[0];
    var target = Path.GetFullPath(args[1]);
    if (!File.Exists(target)) throw new FileNotFoundException($"Missing target {target}");
    var stage = Path.Combine(root, "app");
    CopyTree(new DirectoryInfo(Path.GetDirectoryName(target)!), stage, root);

    var hits = Path.Combine(root, "hits");
    var probes = new List<Point>();
    var files = new List<DocumentInfo>();
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(stage);
    resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
    foreach (var name in args.Skip(2).Distinct(StringComparer.Ordinal))
    {
        if (Path.GetFileName(name) != name || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected a DLL filename, got {name}");
        var path = Path.Combine(stage, name);
        using var module = ModuleDefinition.ReadModule(path, new ReaderParameters {
            ReadSymbols = true, InMemory = true, AssemblyResolver = resolver
        });
        if (!module.Attributes.HasFlag(ModuleAttributes.ILOnly) ||
            module.Attributes.HasFlag(ModuleAttributes.StrongNameSigned))
            throw new NotSupportedException($"Expected unsigned IL-only assembly: {name}");
        if (Excluded(module) || Excluded(module.Assembly))
            throw new InvalidOperationException($"{name} excludes coverage");

        var first = probes.Count;
        var field = InstallBuffer(module, hits);
        var documents = new Dictionary<string, int>();
        int FileId(string url)
        {
            if (!documents.TryGetValue(url, out var id))
            {
                documents.Add(url, id = files.Count);
                files.Add(new(name, url));
            }
            return id;
        }

        // An excluded async/iterator method runs in its generated state machine.
        var excludedMachines = module.GetTypes().SelectMany(t => t.Methods)
            .Where(m => Excluded(m) || SkipType(m.DeclaringType))
            .SelectMany(m => m.CustomAttributes)
            .Where(a => a.AttributeType.FullName is
                "System.Runtime.CompilerServices.AsyncStateMachineAttribute" or
                "System.Runtime.CompilerServices.IteratorStateMachineAttribute" or
                "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute")
            .Select(a => ((TypeReference)a.ConstructorArguments[0].Value).FullName).ToHashSet();
        foreach (var type in module.GetTypes())
        {
            if (excludedMachines.Contains(type.FullName) || SkipType(type)) continue;
            foreach (var method in type.Methods)
            {
                if (!method.HasBody || !method.DebugInformation.HasSequencePoints || Excluded(method)) continue;
                if (type.Properties.Any(p => (p.GetMethod == method || p.SetMethod == method) && Excluded(p))) continue;
                Rewrite(method, field, probes, FileId);
            }
        }
        if (first == probes.Count) throw new InvalidDataException($"No visible sequence points in {name}");
        var embedded = module.SymbolReader is EmbeddedPortablePdbReader;
        module.Write(path, new WriterParameters {
            WriteSymbols = true,
            SymbolWriterProvider = embedded ? new EmbeddedPortablePdbWriterProvider() : new PortablePdbWriterProvider()
        });
    }
    using (var stream = File.Create(hits)) stream.SetLength(probes.Count);
    // DRP1 is little-endian. The hit byte index is the probe ordinal.
    using var map = new BinaryWriter(File.Create(Path.Combine(root, "map")));
    map.Write("DRP1"u8);
    map.Write(files.Count);
    foreach (var file in files)
    {
        foreach (var text in new[] { file.module, file.path })
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            map.Write(bytes.Length);
            map.Write(bytes);
        }
    }
    foreach (var p in probes)
    {
        map.Write(p.file);
        map.Write(p.start);
        map.Write(p.end);
        map.Write(p.edge);
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"droplet: {error.Message}");
    return 2;
}

static void CopyTree(DirectoryInfo source, string destination, string root)
{
    Directory.CreateDirectory(destination);
    foreach (var item in source.EnumerateFileSystemInfos())
    {
        if (item.FullName == root) continue;
        var path = Path.Combine(destination, item.Name);
        if (item.LinkTarget != null) throw new IOException($"Symlink in build output: {item.FullName}");
        if (item is DirectoryInfo dir) CopyTree(dir, path, root);
        else File.Copy(item.FullName, path);
    }
}

static bool Excluded(ICustomAttributeProvider owner) =>
    owner.CustomAttributes.Any(a => a.AttributeType.FullName ==
        "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute");

static bool SkipType(TypeDefinition type)
{
    for (var t = type; t != null; t = t.DeclaringType)
        if (Excluded(t)) return true;
    return false;
}

// The mapped view stays rooted for the lifetime of the assembly. Each process maps
// the same bytes at offset zero. All writers store 1, so hits never need a lock.
static FieldDefinition InstallBuffer(ModuleDefinition m, string path)
{
    var type = new TypeDefinition("", "<Droplet>", TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
        m.TypeSystem.Object);
    m.Types.Add(type);
    var ptr = new FieldDefinition("Data", FieldAttributes.Assembly | FieldAttributes.Static | FieldAttributes.InitOnly,
        m.TypeSystem.IntPtr);
    var view = new FieldDefinition("View", FieldAttributes.Private | FieldAttributes.Static,
        m.ImportReference(typeof(MemoryMappedViewAccessor)));
    type.Fields.Add(ptr);
    type.Fields.Add(view);
    var init = new MethodDefinition(".cctor", MethodAttributes.Private | MethodAttributes.Static |
        MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, m.TypeSystem.Void);
    type.Methods.Add(init);
    var il = init.Body.GetILProcessor();
    il.Emit(Ldstr, path);
    il.Emit(Ldc_I4, (int)FileMode.Open);
    il.Emit(Call, m.ImportReference(typeof(MemoryMappedFile).GetMethod("CreateFromFile", [typeof(string), typeof(FileMode)])!));
    il.Emit(Callvirt, m.ImportReference(typeof(MemoryMappedFile).GetMethod("CreateViewAccessor", Type.EmptyTypes)!));
    il.Emit(Dup);
    il.Emit(Stsfld, view);
    il.Emit(Callvirt, m.ImportReference(typeof(MemoryMappedViewAccessor).GetProperty("SafeMemoryMappedViewHandle")!.GetMethod!));
    il.Emit(Callvirt, m.ImportReference(typeof(System.Runtime.InteropServices.SafeHandle).GetMethod("DangerousGetHandle")!));
    il.Emit(Stsfld, ptr);
    il.Emit(Ret);
    return ptr;
}

static void Rewrite(MethodDefinition method, FieldDefinition field, List<Point> probes, Func<string, int> fileId)
{
    var body = method.Body;
    var il = body.GetILProcessor();
    var original = body.Instructions.ToArray();
    var points = method.DebugInformation.GetSequencePointMapping();
    var heads = new Dictionary<Instruction, Instruction>();
    Instruction Head(Instruction i) => heads.GetValueOrDefault(i, i);
    Instruction Probe(Instruction before, SequencePoint p, bool edge)
    {
        var start = il.Create(Ldsfld, field);
        il.InsertBefore(before, start);
        il.InsertBefore(before, il.Create(Ldc_I4, probes.Count));
        il.InsertBefore(before, il.Create(Add));
        il.InsertBefore(before, il.Create(Ldc_I4_1));
        il.InsertBefore(before, il.Create(Stind_I1));
        probes.Add(new(fileId(p.Document.Url), p.StartLine, edge ? p.StartLine : p.EndLine, edge));
        return start;
    }

    body.SimplifyMacros();
    foreach (var i in original)
    {
        if (!points.TryGetValue(i, out var p) || p.IsHidden) continue;
        if (i.Previous?.OpCode.OpCodeType == OpCodeType.Prefix)
            throw new InvalidDataException($"Sequence point splits an IL prefix in {method.FullName}");
        heads.Add(i, Probe(i, p, false));
    }
    // Move incoming jumps and both ends of protected ranges together with their instruction.
    foreach (var h in body.ExceptionHandlers)
    {
        h.TryStart = Head(h.TryStart);
        h.HandlerStart = Head(h.HandlerStart);
        if (h.TryEnd != null) h.TryEnd = Head(h.TryEnd);
        if (h.HandlerEnd != null) h.HandlerEnd = Head(h.HandlerEnd);
        if (h.FilterStart != null) h.FilterStart = Head(h.FilterStart);
    }
    // A Release switch can start in a hidden prologue. Attach its outcomes to
    // the first visible point when no previous one exists. Don't count dispatch
    // into async/iterator states, await readiness or filter type checks.
    var firstVisible = method.DebugInformation.SequencePoints.FirstOrDefault(p => !p.IsHidden);
    var machine = method.Name == "MoveNext" && method.DeclaringType.Interfaces.Any(i =>
        i.InterfaceType.FullName is "System.Runtime.CompilerServices.IAsyncStateMachine" or
            "System.Collections.IEnumerator");
    SequencePoint? current = null;
    bool hidden = false;
    bool filterPrologue = false;
    var filters = body.ExceptionHandlers.Where(h => h.FilterStart != null).Select(h => h.FilterStart).ToHashSet();
    foreach (var i in original)
    {
        if (filters.Contains(i)) filterPrologue = true;
        if (points.TryGetValue(i, out var point))
        {
            hidden = point.IsHidden;
            if (!hidden)
            {
                current = point;
                filterPrologue = false;
            }
        }
        if (i.Operand is Instruction dest) i.Operand = Head(dest);
        if (i.Operand is Instruction[] targets) i.Operand = targets.Select(Head).ToArray();
        if (i.OpCode.FlowControl != FlowControl.Cond_Branch || filterPrologue) continue;
        if (machine && (current == null || (hidden && i.Previous?.Operand is MethodReference { Name: "get_IsCompleted" })))
            continue;
        var location = current ?? firstVisible;
        if (location == null) continue;

        // Private landing pads distinguish edges even when several share a destination.
        var next = i.Next;
        Instruction Pad(Instruction target)
        {
            var pad = Probe(next, location, true);
            il.InsertBefore(next, il.Create(Br, target));
            return pad;
        }
        Pad(next);
        i.Operand = i.Operand is Instruction[] arms ? arms.Select(Pad).ToArray() : Pad((Instruction)i.Operand);
    }
    body.OptimizeMacros();
}

record DocumentInfo(string module, string path);
readonly record struct Point(int file, int start, int end, bool edge);
