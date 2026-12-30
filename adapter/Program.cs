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
    bool direct = args[2] switch
    {
        "edge" => true,
        "coverlet" => false,
        _ => throw new ArgumentException("Expected branch mode coverlet or edge")
    };
    foreach (var name in args.Skip(3).Distinct(StringComparer.Ordinal))
    {
        if (Path.GetFileName(name) != name || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected a DLL filename, got {name}");
        var path = Path.Combine(stage, name);
        using var module = ModuleDefinition.ReadModule(path, new ReaderParameters {
            ReadSymbols = true, InMemory = true, AssemblyResolver = resolver
        });
        if (!module.Attributes.HasFlag(ModuleAttributes.ILOnly))
            throw new NotSupportedException($"Expected an IL-only assembly: {name}");
        // CoreCLR binds by identity without verifying strong-name signatures.
        // Retain the public key for references and InternalsVisibleTo. Changing
        // IL invalidates the signature, so mark only this disposable copy unsigned.
        module.Attributes &= ~ModuleAttributes.StrongNameSigned;
        if (Excluded(module) || Excluded(module.Assembly))
            throw new InvalidOperationException($"{name} excludes coverage");

        var destinations = new Dictionary<(int, int, int), int>();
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
        var plans = new List<MethodPlan>();
        foreach (var type in module.GetTypes())
        {
            if (excludedMachines.Contains(type.FullName) || SkipType(type)) continue;
            foreach (var method in type.Methods.OrderBy(m => m.IsConstructor))
            {
                if (!method.HasBody || !method.DebugInformation.HasSequencePoints || Excluded(method)) continue;
                if (type.Properties.Any(p => (p.GetMethod == method || p.SetMethod == method) && Excluded(p))) continue;
                if (method.IsConstructor && Branches.Generated(method)) continue;
                method.Body.SimplifyMacros();
                plans.Add(new MethodPlan(method, Branches.Find(method, direct)));
            }
        }
        var projection = new Projection(plans, direct);
        foreach (var plan in plans)
            Rewrite(plan, field, probes, FileId, direct, destinations, projection);
        if (first == probes.Count) throw new InvalidDataException($"No visible sequence points in {name}");
        var embedded = module.SymbolReader is EmbeddedPortablePdbReader;
        module.Write(path, new WriterParameters {
            WriteSymbols = true,
            SymbolWriterProvider = embedded ? new EmbeddedPortablePdbWriterProvider() : new PortablePdbWriterProvider()
        });
    }
    using (var stream = File.Create(hits)) stream.SetLength(probes.Count);
    // DRP2 is little-endian. The hit byte index is the probe ordinal.
    using var map = new BinaryWriter(File.Create(Path.Combine(root, "map")));
    map.Write("DRP2"u8);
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
        map.Write(p.offset >= 0);
        if (p.offset >= 0)
        {
            map.Write(p.offset);
            map.Write(p.target);
            map.Write(p.path);
            map.Write(p.ordinal);
            map.Write(p.listed);
        }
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

static void Rewrite(MethodPlan plan, FieldDefinition field, List<Point> probes, Func<string, int> fileId,
    bool direct, Dictionary<(int File, int Line, int Ordinal), int> destinations, Projection projection)
{
    var method = plan.Method;
    var body = method.Body;
    var il = body.GetILProcessor();
    var original = body.Instructions.ToArray();
    var points = method.DebugInformation.GetSequencePointMapping();
    var heads = new Dictionary<Instruction, Instruction>();
    Instruction Head(Instruction i) => heads.GetValueOrDefault(i, i);
    Instruction Probe(Instruction before, SequencePoint p, Outcome? branch)
    {
        int file = fileId(p.Document.Url);
        int id = probes.Count;
        if (branch != null && !direct)
        {
            var key = (file, p.StartLine, branch.Ordinal);
            if (!destinations.TryAdd(key, id)) id = destinations[key];
        }
        if (id == probes.Count)
            probes.Add(new(file, p.StartLine, branch == null ? p.EndLine : p.StartLine,
                branch?.Origin.Offset ?? -1, branch?.Destination.Offset ?? 0,
                branch?.Path ?? 0, branch?.Ordinal ?? 0,
                branch == null || projection.Listed(method, p)));
        var start = il.Create(Ldsfld, field);
        il.InsertBefore(before, start);
        il.InsertBefore(before, il.Create(Ldc_I4, id));
        il.InsertBefore(before, il.Create(Add));
        il.InsertBefore(before, il.Create(Ldc_I4_1));
        il.InsertBefore(before, il.Create(Stind_I1));
        return start;
    }

    // Resolve every destination before editing any instruction or exception
    // boundary. A jump to a line must execute all its destination probes too.
    var outcomes = plan.Outcomes;
    var byTarget = direct || outcomes.Count == 0 ? null :
        outcomes.Where(b => projection.Include(method, b.Location)).ToLookup(b => b.Destination);
    foreach (var i in original)
    {
        if (points.TryGetValue(i, out var p) && !p.IsHidden && projection.Include(method, p))
        {
            if (i.Previous?.OpCode.OpCodeType == OpCodeType.Prefix)
                throw new InvalidDataException($"Sequence point splits an IL prefix in {method.FullName}");
            heads.Add(i, Probe(i, p, null));
        }
        if (byTarget != null)
            foreach (var b in byTarget[i])
                heads.TryAdd(i, Probe(i, b.Location, b));
    }

    foreach (var h in body.ExceptionHandlers)
    {
        h.TryStart = Head(h.TryStart);
        h.HandlerStart = Head(h.HandlerStart);
        if (h.TryEnd != null) h.TryEnd = Head(h.TryEnd);
        if (h.HandlerEnd != null) h.HandlerEnd = Head(h.HandlerEnd);
        if (h.FilterStart != null) h.FilterStart = Head(h.FilterStart);
    }
    foreach (var i in original)
    {
        if (i.Operand is Instruction dest) i.Operand = Head(dest);
        if (i.Operand is Instruction[] targets) i.Operand = targets.Select(Head).ToArray();
    }
    if (direct)
    {
        foreach (var group in outcomes.GroupBy(b => b.Origin))
        {
            var i = group.Key;
            var next = i.Next;
            // Each path gets a private landing pad even when destinations coincide.
            foreach (var b in group)
            {
                var pad = Probe(next, b.Location, b);
                il.InsertBefore(next, il.Create(Br, Head(b.Destination)));
                if (b.Path == 0) continue;
                if (i.Operand is Instruction[] targets) targets[b.Path - 1] = pad;
                else i.Operand = pad;
            }
        }
    }
    body.OptimizeMacros();
}

record DocumentInfo(string module, string path);
readonly record struct Point(int file, int start, int end, int offset, int target, int path, int ordinal, bool listed);
