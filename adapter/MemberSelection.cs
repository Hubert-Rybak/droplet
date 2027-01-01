using Mono.Cecil;
using Mono.Cecil.Rocks;

// Build the exclusion sets once. Checking every property and every ancestor
// for every method is costly on large models with many generated accessors.
internal sealed class MemberSelection(CoverletProfile? profile)
{
    internal bool Excluded(ICustomAttributeProvider owner) => profile?.Excluded(owner) ??
        owner.CustomAttributes.Any(a => a.AttributeType.FullName ==
            "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute");

    private readonly HashSet<TypeDefinition> skipped = [];
    private readonly HashSet<MethodDefinition> omitted = [];
    private readonly Dictionary<MethodDefinition, MethodDefinition> machines = [];

    private void Index(TypeDefinition type)
    {
        // Cecil enumerates declaring types before their nested types.
        if (skipped.Contains(type.DeclaringType) || Excluded(type))
        {
            skipped.Add(type);
            return;
        }
        foreach (var property in type.Properties)
        {
            if (!property.HasCustomAttributes || !Excluded(property)) continue;
            if (property.GetMethod != null) omitted.Add(property.GetMethod);
            if (property.SetMethod != null) omitted.Add(property.SetMethod);
        }
        foreach (var method in type.Methods)
        {
            if (!method.HasCustomAttributes || !Excluded(method)) continue;
            omitted.Add(method);
            foreach (var attr in method.CustomAttributes)
            {
                if (attr.AttributeType.FullName is not (
                    "System.Runtime.CompilerServices.AsyncStateMachineAttribute" or
                    "System.Runtime.CompilerServices.IteratorStateMachineAttribute" or
                    "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute")) continue;
                if (attr.ConstructorArguments[0].Value is not TypeReference state ||
                    state.Resolve() is not { } definition) continue;
                skipped.Add(definition);
                if (definition.Methods.FirstOrDefault(m => m.Name == "MoveNext") is { } move)
                    machines[method] = move;
            }
        }
    }

    internal List<MethodPlan> Plan(ModuleDefinition module, bool direct)
    {
        var plans = new List<MethodPlan>();
        var sections = new ExcludedSections();
        var types = module.GetTypes().ToArray();
        foreach (var type in types) Index(type);
        foreach (var type in types)
        {
            if (skipped.Contains(type) || profile?.IncludeType(type) == false) continue;
            // Both Coverlet 6 and 10 visit constructors last. When an auto-property
            // and its initializer share a line, the getter owns the XML entry.
            var methods = type.Methods.Where(m => !m.IsConstructor)
                .Concat(type.Methods.Where(m => m.IsConstructor));
            foreach (var method in methods)
            {
                if (!method.HasBody || profile?.SkipAccessor(method) == true) continue;
                if (omitted.Contains(method))
                {
                    if (profile != null && !method.IsConstructor)
                    {
                        sections.Remember(method);
                        if (machines.TryGetValue(method, out var move)) sections.Remember(move);
                    }
                    continue;
                }
                if (!method.DebugInformation.HasSequencePoints || profile?.FileExcluded(method) == true) continue;
                if (method.IsConstructor && Branches.Generated(method)) continue;
                method.Body.SimplifyMacros();
                var points = method.DebugInformation.GetSequencePointMapping();
                var branches = Branches.Find(method, points, direct, profile);
                if (profile != null && (sections.Any || (method.IsConstructor && profile.SkipInitializers)))
                {
                    foreach (var (instruction, sequence) in points.ToArray())
                    {
                        if (sequence.IsHidden || !(sections.Contains(sequence) || profile.Initialization(method, instruction))) continue;
                        points.Remove(instruction);
                        branches.RemoveAll(b => b.Destination == instruction);
                    }
                }
                plans.Add(new MethodPlan(method, points, branches));
            }
        }
        return plans;
    }
}
