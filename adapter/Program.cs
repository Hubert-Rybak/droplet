using System.IO.MemoryMappedFiles;
using System.Runtime;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using static Mono.Cecil.Cil.OpCodes;

try
{
    var root = args[0];
    var target = Path.GetFullPath(args[1]);
    if (!File.Exists(target)) throw new FileNotFoundException($"Missing target {target}");
    using var resolver = new DefaultAssemblyResolver();
    var stage = Path.Combine(root, "app");
    var source = Path.GetDirectoryName(target)!;
    resolver.AddSearchDirectory(source);
    var major = Frameworks.Configure(resolver, target, args[3]);
    bool direct = args[2] == "edge";
    bool modern = !direct && (major == 10 || args[4].Length != 0 || args[5].Length != 0);
    var profile = modern ? new CoverletProfile(args[4], args[5]) : null;
    if (profile != null && args[4].Length != 0)
        File.WriteAllText(Path.Combine(root, "filter"), profile.TestFilter);

    var files = Contents(new DirectoryInfo(source), root).ToArray();
    profile?.LoadRoots(source, target);
    var modules = ModuleSelection.Select(source, target, args[6..], profile).ToArray();
    var outputs = modules.ToHashSet(StringComparer.Ordinal);
    long imageBytes = 0;
    foreach (var name in modules)
    {
        outputs.Add(Path.ChangeExtension(name, ".pdb"));
        imageBytes += new FileInfo(Path.Combine(source, name)).Length;
    }
    Directory.CreateDirectory(stage);

    // A one-shot rewrite can spend much of its time moving live Cecil data
    // between generations. Defer collections within a bounded allocation
    // budget on larger inputs. The GC resumes automatically if we exceed it.
    const long MiB = 1024 * 1024;
    bool deferred = imageBytes >= 128 * 1024 &&
        GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >= 1024 * MiB &&
        GC.TryStartNoGCRegion(96 * MiB, disallowFullBlockingGC: true);

    // Cecil reads the original DLLs and symbols into memory, then writes the
    // replacements directly into the private stage. Copy unrelated files in
    // parallel without sharing a resolver or ever linking to the input tree.
    void CopyDependencies() => CopyTree(files.Where(f => !outputs.Contains(f.Name)), stage, root);
    Task? copying = null;
    if (files.Length >= 16 && Environment.ProcessorCount > 1)
        copying = Task.Run(CopyDependencies);
    else CopyDependencies();
    try
    {
        var probes = new ProbeMap(direct);
        var hits = Path.Combine(root, "hits");
        foreach (var name in modules)
            Instrument(source, stage, name, resolver, hits, probes, profile, major, direct);
        if (probes.Count == 0)
            throw new InvalidDataException("No visible sequence points after exclusions");
        // Selected but excluded assemblies and unused sidecars still belong
        // in the staged build, unchanged.
        foreach (var file in files)
        {
            if (!outputs.Contains(file.Name)) continue;
            var destination = Path.Combine(stage, file.Name);
            if (!File.Exists(destination)) File.Copy(file.FullName, destination);
        }
        probes.Write(root, profile);
    }
    finally
    {
        // Even a failed rewrite must finish all file operations before the
        // parent removes its temporary directory.
        copying?.GetAwaiter().GetResult();
        if (deferred && GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            GC.EndNoGCRegion();
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"droplet: {error.Message}");
    return 2;
}

static IEnumerable<FileSystemInfo> Contents(DirectoryInfo source, string root)
{
    foreach (var item in source.EnumerateFileSystemInfos())
    {
        if (item.FullName == root) continue;
        if (item.LinkTarget != null) throw new IOException($"Symlink in build output: {item.FullName}");
        yield return item;
    }
}

static void CopyTree(IEnumerable<FileSystemInfo> files, string destination, string root)
{
    foreach (var item in files)
    {
        var path = Path.Combine(destination, item.Name);
        if (item is DirectoryInfo dir)
        {
            Directory.CreateDirectory(path);
            CopyTree(Contents(dir, root), path, root);
        }
        else File.Copy(item.FullName, path);
    }
}

static void Instrument(string source, string stage, string name, DefaultAssemblyResolver resolver,
    string hits, ProbeMap probes, CoverletProfile? profile, int major, bool direct)
{
    var path = Path.Combine(source, name);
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
    var selection = new MemberSelection(profile);
    if (selection.Excluded(module) || selection.Excluded(module.Assembly))
    {
        if (profile != null) return;
        throw new InvalidOperationException($"{name} excludes coverage");
    }

    var first = probes.Count;
    var plans = selection.Plan(module, direct);
    var field = InstallBuffer(module, hits, major);
    var projection = new Projection(plans, direct, profile != null);
    foreach (var plan in plans)
        Rewrite(plan, field, probes, name, direct, projection);
    if (first == probes.Count)
    {
        if (profile == null) throw new InvalidDataException($"No visible sequence points in {name}");
        probes.EmptyPackage(name);
        return;
    }
    module.Write(Path.Combine(stage, name), new WriterParameters {
        WriteSymbols = true,
        SymbolWriterProvider = embedded ? new EmbeddedPortablePdbWriterProvider() : new PortablePdbWriterProvider()
    });
}

// The mapped view stays rooted for the lifetime of the assembly. Each process maps
// the same bytes at offset zero. All writers store 1, so hits never need a lock.
static FieldDefinition InstallBuffer(ModuleDefinition m, string path, int runtime)
{
    int existing = m.AssemblyReferences.Count;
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
    // Cecil imports reflection references using the build runtime's versions.
    // These APIs are available on both supported targets. Bind only the new
    // references to the target, leaving all application references untouched.
    for (int i = existing; i < m.AssemblyReferences.Count; ++i)
    {
        var reference = m.AssemblyReferences[i];
        if (reference.Version.Major > runtime)
            reference.Version = new Version(runtime, 0, 0, 0);
    }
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
    Instruction Emit(int slot, Instruction? before = null)
    {
        void Put(Instruction instruction)
        {
            if (before == null) il.Append(instruction);
            else il.InsertBefore(before, instruction);
        }
        var start = il.Create(Ldsfld, field);
        Put(start);
        Put(il.Create(Ldc_I4, slot));
        Put(il.Create(Add));
        Put(il.Create(Ldc_I4_1));
        Put(il.Create(Stind_I1));
        return start;
    }

    var groups = plan.Outcomes.Count == 0 ? null : plan.Outcomes
        .Where(b => projection.Include(method, b.Location))
        .ToLookup(b => direct ? b.Origin : b.Destination);

    // Cecil has already resolved portable PDB offsets to instruction objects.
    // Append each original object once to keep those references intact and
    // avoid shifting the remaining method body for every injected instruction.
    List<(Outcome Branch, int Slot, Instruction Entry)>? split = null;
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
                if (b.Placement != ProbePlacement.Destination)
                {
                    int independent = probes.Allocate();
                    // Capture the entry when this outcome is processed. If a
                    // later fall-through path also reaches this instruction,
                    // that later counter must not fire for the earlier jump.
                    (split ??= new()).Add((b, independent, Head(i)));
                    probes.Record(module, independent, b.Location, b, projection.Listed(method, b.Location));
                    continue;
                }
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
    // Only the taken jump enters its private counter. If a final handler is
    // open ended, put the pad next to the branch with a fall-through bypass.
    if (split != null)
    {
        foreach (var (b, slot, entry) in split)
        {
            var next = b.Placement == ProbePlacement.AfterBranch ? b.Origin.Next : null;
            if (next != null) il.InsertBefore(next, il.Create(Br, next));
            var pad = Emit(slot, next);
            if (next == null) il.Emit(Br, entry);
            else il.InsertBefore(next, il.Create(Br, entry));
            if (b.Origin.Operand is Instruction[] targets) targets[b.Path - 1] = pad;
            else b.Origin.Operand = pad;
        }
    }

    body.OptimizeMacros();
}
