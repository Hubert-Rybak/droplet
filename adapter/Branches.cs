using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;

// Offsets refer to the unmodified method. A branch ordinal is local to one
// method, while Coverlet's reporting key is (document, source line, ordinal).
internal sealed record Outcome(Instruction Origin, Instruction Destination, SequencePoint Location,
    int Ordinal, int Path);

internal static class Branches
{
    internal static bool Generated(IMemberDefinition member) =>
        member.CustomAttributes.Any(a => a.AttributeType.FullName ==
            "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

    internal static List<Outcome> Find(MethodDefinition method, bool direct)
    {
        var result = new List<Outcome>();
        var body = method.Body;
        var type = method.DeclaringType;
        var move = method.Name == "MoveNext";
        bool Implements(string name) => type.Interfaces.Any(i => i.InterfaceType.FullName == name);
        var iterator = move && Implements("System.Collections.IEnumerator");
        var asyncMethod = move && Implements("System.Runtime.CompilerServices.IAsyncStateMachine") &&
            body.Instructions.Take(3).Any(op => op.Operand is FieldReference { Name: "<>1__state" });
        var iteratorDispatch = !direct && iterator && Generated(type);
        var secondDispatch = false;
        var points = method.DebugInformation.GetSequencePointMapping();
        var first = method.DebugInformation.SequencePoints.FirstOrDefault(p => !p.IsHidden);
        if (first == null) return result;
        var visible = body.ExceptionHandlers.Count == 0 ? [] :
            points.Where(x => !x.Value.IsHidden).Select(x => x.Key.Offset).ToArray();
        var hiddenRanges = new List<(int Start, int End)>();
        foreach (var h in body.ExceptionHandlers)
        {
            if (h.FilterStart != null)
            {
                // In edge mode only suppress the type check before the user's filter.
                int filter = h.FilterStart.Offset;
                int stop = h.HandlerStart.Offset;
                if (direct)
                    stop = visible.Where(n => filter <= n && n < stop).DefaultIfEmpty(stop).Min();
                hiddenRanges.Add((filter, stop));
            }
            if (h.HandlerType != ExceptionHandlerType.Finally) continue;
            var start = h.HandlerStart.Offset;
            var end = h.HandlerEnd?.Offset ?? int.MaxValue;
            if (!visible.Any(n => start <= n && n < end))
                hiddenRanges.Add((start, end));
        }

        SequencePoint? current = null;
        bool hidden = false;
        foreach (var i in body.Instructions)
        {
            if (points.TryGetValue(i, out var point))
            {
                hidden = point.IsHidden;
                if (!hidden) current = point;
            }
            if (i.OpCode.FlowControl != FlowControl.Cond_Branch) continue;
            if (direct && (iterator || asyncMethod) && current == null) continue;
            if (iteratorDispatch)
            {
                iteratorDispatch = false;
                secondDispatch = i.OpCode != Switch;
                continue;
            }
            if (secondDispatch) { secondDispatch = false; continue; }
            if (asyncMethod && AsyncScaffolding(i, body, direct, hidden)) continue;
            if (hiddenRanges.Any(r => r.Start <= i.Offset && i.Offset < r.End)) continue;
            if (DelegateCache(i, direct) || Breakpoint(i)) continue;

            void AddPath(Instruction target, int path)
            {
                // In destination mode an unconditional forwarding jump is
                // transparent. Bound the walk, including self-loops in valid IL.
                if (!direct)
                {
                    int budget = body.Instructions.Count;
                    while (target.OpCode == Br && budget-- > 0) target = (Instruction)target.Operand;
                }
                result.Add(new Outcome(i, target, current ?? first, result.Count, path));
            }
            AddPath(i.Next, 0);
            if (i.Operand is Instruction[] arms)
            {
                for (int n = 0; n < arms.Length; ++n) AddPath(arms[n], n + 1);
            }
            else AddPath((Instruction)i.Operand, 1);
        }
        return result;
    }

    private static bool DelegateCache(Instruction i, bool direct)
    {
        var load = i.Previous?.OpCode == Dup ? i.Previous.Previous : i.Previous;
        if (load?.OpCode != Ldsfld || load.Operand is not FieldReference field) return false;
        if (field is FieldDefinition def)
        {
            if (!Generated(def.DeclaringType)) return false;
        }
        else if (!direct) return false;
        string name = field.Name;
        if (name.StartsWith("<>9_", StringComparison.Ordinal)) return true;
        int marker = name.IndexOf(">__", StringComparison.Ordinal);
        return marker > 1 && name[0] == '<' && int.TryParse(name.AsSpan(1, marker - 1), out _);
    }

    private static bool Breakpoint(Instruction i) => i.Previous?.OpCode == Ldc_I4 &&
        i.Previous.Operand is 1 && i.Next?.OpCode == Nop && i.Operand == i.Next.Next;

    private static bool AsyncScaffolding(Instruction i, MethodBody body, bool direct, bool hidden)
    {
        // Roslyn saves the state in local zero. Dispatch can be repeated after
        // a try block, well after the first visible point.
        var cursor = i.Previous;
        for (int n = 0; n < 3 && cursor != null; n++, cursor = cursor.Previous)
            if (cursor.OpCode == Ldloc && cursor.Operand is VariableDefinition { Index: 0 })
                return true;
        // An await in a catch compiles to a handler index followed by a
        // comparison just past the catch. Do not mask user comparisons.
        if ((i.OpCode == Bne_Un || i.OpCode == Beq) &&
            i.Previous?.OpCode == Ldc_I4 && i.Previous.Previous?.OpCode == Ldloc &&
            body.ExceptionHandlers.Any(h => h.HandlerEnd == i.Previous.Previous))
            return true;

        if (ExceptionCleanup(i, hidden)) return true;
        if (i.OpCode == Brfalse && Disposal(i, body, direct, hidden)) return true;
        if (i.Previous?.Operand is MethodReference { Name: "get_IsCompleted" } awaiter)
        {
            var name = awaiter.DeclaringType.Name;
            if ((direct && hidden) || name.StartsWith("TaskAwaiter", StringComparison.Ordinal) ||
                name.StartsWith("ValueTaskAwaiter", StringComparison.Ordinal) ||
                name.StartsWith("ConfiguredTaskAwait", StringComparison.Ordinal) ||
                name.StartsWith("ConfiguredValueTaskAwait", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool ExceptionCleanup(Instruction i, bool hidden)
    {
        // A return through an await-using declaration is delayed until the
        // exception (if any) is rethrown. Roslyn then tests a saved exit kind.
        if (hidden && (i.OpCode == Beq || i.OpCode == Bne_Un) && i.Previous?.OpCode == Ldc_I4)
        {
            var kind = i.Previous.Previous;
            if (kind?.OpCode == Ldloc && kind.Previous?.OpCode == Stloc &&
                kind.Previous.Operand == kind.Operand)
                kind = kind.Previous.Previous;
            if (kind?.OpCode == Ldfld && kind.Operand is FieldReference code &&
                code.Name.StartsWith("<>", StringComparison.Ordinal))
            {
                var before = kind.Previous?.Previous;
                if (before?.OpCode == Nop) before = before.Previous;
                if (before?.Operand is MethodReference { Name: "Throw",
                    DeclaringType.FullName: "System.Runtime.ExceptionServices.ExceptionDispatchInfo" })
                    return true;
            }
        }

        // The state machine rethrows using ExceptionDispatchInfo.Capture.
        // Mark only the synthetic type check, not an ordinary "is Exception".
        if (i.OpCode == Brtrue && i.Operand is Instruction target)
        {
            // Debug builds spill the exception into a temporary local.
            var capture = target.OpCode == Ldloc ? target.Next : target;
            if (capture?.Operand is MethodReference { Name: "Capture",
                DeclaringType.FullName: "System.Runtime.ExceptionServices.ExceptionDispatchInfo" } &&
                target.Previous?.OpCode == Throw)
                return true;
        }
        return false;
    }

    private static bool Disposal(Instruction i, MethodBody body, bool direct, bool hidden)
    {
        // The async-disposal null check reloads the same resource for
        // DisposeAsync on the fall-through path.
        if (hidden && i.Previous != null)
        {
            var reload = i.Previous.OpCode == Ldfld ? i.Next?.Next : i.Next;
            if (reload?.OpCode == i.Previous.OpCode && reload.Operand == i.Previous.Operand &&
                reload.Next?.Operand is MethodReference { Name: "DisposeAsync",
                    DeclaringType.FullName: "System.IAsyncDisposable" })
                return true;
        }

        if (i.Previous?.OpCode == Ldfld && i.Previous.Operand is FieldReference f)
        {
            // In generic iterators cancellation tokens can be references
            // to fields on an instantiated type. Coverlet filters only
            // definitions for this check, and only directly attributed
            // state machines for the iterator disposal check.
            if (f.Name == "<>x__combinedTokens" && (direct || f is FieldDefinition)) return true;
            if ((direct || Generated(body.Method.DeclaringType)) &&
                (f.Name == "<>w__disposeMode" ||
                 f.FieldType.FullName.StartsWith("System.Collections.Generic.IAsyncEnumerator`1",
                     StringComparison.Ordinal)))
                return true;
        }
        // Testing a saved exception after await foreach / await using
        // cleanup. Look immediately before the generated object spill.
        var load = i.Previous;
        for (int n = 0; n < 3 && load != null; n++, load = load.Previous)
        {
            if (load.OpCode != Ldfld || load.Operand is not FieldReference { FieldType.FullName: "System.Object" } saved ||
                !saved.Name.StartsWith("<>", StringComparison.Ordinal)) continue;
            var call = load.Previous;
            for (int j = 0; j < 4 && call != null; j++, call = call.Previous)
                if (call.Operand is MethodReference { Name: "GetResult" } get &&
                    get.DeclaringType.Name.Contains("TaskAwait", StringComparison.Ordinal))
                    return true;
        }
        return false;
    }
}
