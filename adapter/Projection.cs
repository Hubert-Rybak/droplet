using Mono.Cecil;
using Mono.Cecil.Cil;

internal sealed record MethodPlan(MethodDefinition Method,
    IDictionary<Instruction, SequencePoint> Points, List<Outcome> Outcomes);

// A source line can span multiple methods, e.g. a lambda inside an expression.
// Coverlet assigns the line to the first method and folds some display classes
// into the enclosing source. Only shared locations remain for those classes.
internal sealed class Projection
{
    private readonly Dictionary<(string File, int Line), MethodDefinition> owners = new();
    private readonly HashSet<TypeDefinition> folded = new();

    internal Projection(List<MethodPlan> plans, bool direct, bool modern)
    {
        if (direct) return;
        // A shared line without decisions can still contain a nested span.
        // Assign all lines before folding, including those without branches.
        var documents = plans.SelectMany(p => p.Outcomes)
            .Select(b => b.Location.Document.Url).ToHashSet();
        foreach (var plan in plans)
        {
            IEnumerable<SequencePoint> points = modern ? plan.Points.Values : plan.Method.DebugInformation.SequencePoints;
            foreach (var p in points)
            {
                if (p.IsHidden || !documents.Contains(p.Document.Url)) continue;
                for (int n = p.StartLine; n <= p.EndLine; ++n)
                    owners.TryAdd((p.Document.Url, n), plan.Method);
            }
        }
        foreach (var plan in plans)
        {
            var type = plan.Method.DeclaringType;
            if (type.Name.StartsWith("<>c", StringComparison.Ordinal) && Branches.Generated(type) &&
                plan.Outcomes.Any(b => Shared(type, b.Location)))
                folded.Add(type);
        }
    }

    private bool Shared(TypeDefinition type, SequencePoint p) =>
        owners.TryGetValue((p.Document.Url, p.StartLine), out var owner) && owner.DeclaringType != type;

    internal bool Include(MethodDefinition method, SequencePoint p) =>
        !folded.Contains(method.DeclaringType) || Shared(method.DeclaringType, p);

    // Coverlet's Cobertura writer only lists conditions belonging to the
    // method that owns the line. Other outcomes still count toward totals.
    internal bool Listed(MethodDefinition method, SequencePoint p) =>
        folded.Contains(method.DeclaringType) ||
        !owners.TryGetValue((p.Document.Url, p.StartLine), out var owner) || owner == method;
}
