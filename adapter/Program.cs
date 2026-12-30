using System.IO.MemoryMappedFiles;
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
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(stage);
    // The native adapter has no CoreCLR installation directory of its own.
    resolver.AddSearchDirectory(args[3]);
    bool direct = args[2] switch
    {
        "edge" => true,
        "coverlet" => false,
        _ => throw new ArgumentException("Expected branch mode coverlet or edge")
    };
    var probes = new ProbeMap(direct);
    foreach (var name in args.Skip(4).Distinct(StringComparer.Ordinal))
    {
        if (Path.GetFileName(name) != name || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected a DLL filename, got {name}");
        var path = Path.Combine(stage, name);
        using var module = ModuleDefinition.ReadModule(path, new ReaderParameters {
            InMemory = true, AssemblyResolver = resolver
        });
        // Use the portable readers directly. Buffer the external PDB once so
        // random symbol lookups do not keep seeking and refilling a file stream.
        var embedded = module.GetDebugHeader().Entries.Any(e => e.Directory.Type == ImageDebugType.EmbeddedPortablePdb);
        using var pdb = embedded ? null : new MemoryStream(File.ReadAllBytes(Path.ChangeExtension(path, ".pdb")), false);
        module.ReadSymbols(embedded
            ? new EmbeddedPortablePdbReaderProvider().GetSymbolReader(module, path)
            : new PortablePdbReaderProvider().GetSymbolReader(module, pdb!));
        if (!module.Attributes.HasFlag(ModuleAttributes.ILOnly))
            throw new NotSupportedException($"Expected an IL-only assembly: {name}");
        // CoreCLR binds by identity without verifying strong-name signatures.
        // Retain the public key for references and InternalsVisibleTo. Changing
        // IL invalidates the signature, so mark only this disposable copy unsigned.
        module.Attributes &= ~ModuleAttributes.StrongNameSigned;
        if (Excluded(module) || Excluded(module.Assembly))
            throw new InvalidOperationException($"{name} excludes coverage");

        var first = probes.Count;
        var field = InstallBuffer(module, hits);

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
                var points = method.DebugInformation.GetSequencePointMapping();
                plans.Add(new MethodPlan(method, points, Branches.Find(method, points, direct)));
            }
        }
        var projection = new Projection(plans, direct);
        foreach (var plan in plans)
            Rewrite(plan, field, probes, name, direct, projection);
        if (first == probes.Count) throw new InvalidDataException($"No visible sequence points in {name}");
        module.Write(path, new WriterParameters {
            WriteSymbols = true,
            SymbolWriterProvider = embedded ? new EmbeddedPortablePdbWriterProvider() : new PortablePdbWriterProvider()
        });
    }
    probes.Write(root);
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

static void Rewrite(MethodPlan plan, FieldDefinition field, ProbeMap probes, string module,
    bool direct, Projection projection)
{
    var method = plan.Method;
    var body = method.Body;
    var il = body.GetILProcessor();
    var heads = new Dictionary<Instruction, Instruction>();
    Instruction Head(Instruction i) => heads.GetValueOrDefault(i, i);
    Instruction Emit(int slot)
    {
        var start = il.Create(Ldsfld, field);
        il.Append(start);
        il.Emit(Ldc_I4, slot);
        il.Emit(Add);
        il.Emit(Ldc_I4_1);
        il.Emit(Stind_I1);
        return start;
    }

    var groups = plan.Outcomes.Count == 0 ? null : plan.Outcomes
        .Where(b => projection.Include(method, b.Location))
        .ToLookup(b => direct ? b.Origin : b.Destination);

    // Cecil has already resolved portable PDB offsets to instruction objects.
    // Append each original object once to keep those references intact and
    // avoid shifting the remaining method body for every injected instruction.
    var original = body.Instructions.ToArray();
    body.Instructions.Clear();
    foreach (var i in original)
    {
        int slot = -1;
        if (plan.Points.TryGetValue(i, out var p) && !p.IsHidden && projection.Include(method, p))
        {
            if (i.Previous?.OpCode.OpCodeType == OpCodeType.Prefix)
                throw new InvalidDataException($"Sequence point splits an IL prefix in {method.FullName}");
            slot = probes.Allocate();
            heads.Add(i, Emit(slot));
            probes.Record(module, slot, p, null, true);
        }
        if (!direct && groups != null)
        {
            // All paths to this exact instruction hit the same set of points.
            // Never share across distinct instructions, even on the same line.
            foreach (var b in groups[i])
            {
                if (slot < 0)
                {
                    slot = probes.Allocate();
                    heads.Add(i, Emit(slot));
                }
                probes.Record(module, slot, b.Location, b, projection.Listed(method, b.Location));
            }
        }
        il.Append(i);
        if (direct && groups != null)
        {
            // Path 0 falls through to the first pad. Keep every other pad
            // private, including switch entries that share a destination.
            foreach (var b in groups[i])
            {
                int edge = probes.Allocate();
                probes.Record(module, edge, b.Location, b, true);
                var pad = Emit(edge);
                il.Emit(Br, b.Destination);
                if (b.Path == 0) continue;
                if (i.Operand is Instruction[] targets) targets[b.Path - 1] = pad;
                else i.Operand = pad;
            }
        }
    }

    // Incoming jumps, new landing pads and exception boundaries all need
    // the same remapping, including the exclusive ends of protected ranges.
    foreach (var h in body.ExceptionHandlers)
    {
        h.TryStart = Head(h.TryStart);
        h.HandlerStart = Head(h.HandlerStart);
        if (h.TryEnd != null) h.TryEnd = Head(h.TryEnd);
        if (h.HandlerEnd != null) h.HandlerEnd = Head(h.HandlerEnd);
        if (h.FilterStart != null) h.FilterStart = Head(h.FilterStart);
    }
    foreach (var i in body.Instructions)
    {
        if (i.Operand is Instruction dest) i.Operand = Head(dest);
        if (i.Operand is Instruction[] targets)
            for (int j = 0; j < targets.Length; j++) targets[j] = Head(targets[j]);
    }
    body.OptimizeMacros();
}
