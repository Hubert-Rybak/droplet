using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;
using Release = CoverletProfile.Release;

internal enum ProbePlacement { Destination, AtEnd, AfterBranch }

// Offsets refer to the unmodified method. A branch ordinal is local to one
// method, while Coverlet's reporting key is (document, source line, ordinal).
internal sealed record Outcome(Instruction Origin, Instruction Destination, SequencePoint Location,
    int Ordinal, int Path, ProbePlacement Placement, bool Reachable = true);

internal static class Branches
{
    internal static bool Generated(IMemberDefinition member) =>
        member.CustomAttributes.Any(a => a.AttributeType.FullName ==
            "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

    internal static List<Outcome> Find(MethodDefinition method,
        IDictionary<Instruction, SequencePoint> points, bool direct, CoverletProfile? profile)
    {
        // 10.0.1 introduced independent jump counters and relational-pattern
        // filtering. 10.1.0 added generic delegate caches and string patterns.
        bool splitJumps = profile?.Version >= Release.V10_0_1;
        bool genericCaches = profile?.Version >= Release.V10_1_0;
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
        var first = method.DebugInformation.SequencePoints.FirstOrDefault(p => !p.IsHidden);
        if (first == null) return result;
        var visible = body.ExceptionHandlers.Count == 0 ? [] :
            points.Where(x => !x.Value.IsHidden).Select(x => x.Key.Offset).ToArray();
        // Appending a jump pad would extend an open-ended protected region.
        bool canSplit = splitJumps && !body.ExceptionHandlers.Any(h =>
            h.TryEnd == null || h.HandlerEnd == null);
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
        bool hidden = false, gap = false, checkReachability = false;
        foreach (var i in body.Instructions)
        {
            if (points.TryGetValue(i, out var point))
            {
                hidden = point.IsHidden;
                if (!hidden) current = point;
            }
            if (i.OpCode.FlowControl != FlowControl.Cond_Branch)
            {
                if (i.OpCode.FlowControl is FlowControl.Branch or FlowControl.Throw or FlowControl.Return ||
                    i.OpCode == Jmp) gap = true;
                continue;
            }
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
            if (DelegateCache(i, profile != null, direct || genericCaches) || Breakpoint(i)) continue;
            if (profile != null && CombinedTokens(i)) continue;
            if (splitJumps && Pattern(i, genericCaches)) continue;

            void AddPath(Instruction target, int path)
            {
                // In destination mode an unconditional forwarding jump is
                // transparent. Bound the walk, including self-loops in valid IL.
                if (!direct)
                {
                    int budget = body.Instructions.Count;
                    while (target.OpCode == Br && budget-- > 0) target = (Instruction)target.Operand;
                }
                var placement = ProbePlacement.Destination;
                if (canSplit && path > 0 && target.Previous != null &&
                    target.Previous.OpCode.FlowControl is not (FlowControl.Branch or FlowControl.Throw or FlowControl.Return)
                    && !Protected(body, i) && !Protected(body, target))
                    placement = ProbePlacement.AtEnd;
                // In an optimized loop the jump can land on the NOP before a
                // try block whose finally extends to the end of the method.
                // 10.1.1 counts that jump locally, outside the protected block.
                else if (!canSplit && path > 0 && profile?.Version >= Release.V10_1_1 &&
                    i.Operand is Instruction && PrecedesTry(body, target))
                    placement = ProbePlacement.AfterBranch;
                result.Add(new Outcome(i, target, current ?? first, result.Count, path, placement));
            }
            checkReachability |= gap;
            AddPath(i.Next, 0);
            if (i.Operand is Instruction[] arms)
            {
                for (int n = 0; n < arms.Length; ++n) AddPath(arms[n], n + 1);
            }
            else AddPath((Instruction)i.Operand, 1);
        }
        // Before the first break in fall-through, every decision is live.
        if (checkReachability && profile?.CheckReachability == true)
            MarkUnreachable(body, result);
        return result;
    }

    // Coverlet 10.1.1 preserves unreachable decisions and their ordinals in
    // JSON but excludes them from coverage totals. A handler becomes reachable
    // only when execution can reach the start of its protected region.
    private static void MarkUnreachable(MethodBody body, List<Outcome> outcomes)
    {
        var seen = new HashSet<Instruction>();
        var pending = new Stack<Instruction>();
        pending.Push(body.Instructions[0]);
        while (pending.TryPop(out var start))
        {
            for (var i = start; i != null && seen.Add(i); i = i.Next)
            {
                foreach (var h in body.ExceptionHandlers)
                {
                    if (h.TryStart != i) continue;
                    pending.Push(h.HandlerStart);
                    if (h.FilterStart != null) pending.Push(h.FilterStart);
                }
                if (i.Operand is Instruction jump) pending.Push(jump);
                if (i.Operand is Instruction[] targets)
                    foreach (var target in targets) pending.Push(target);
                if (i.OpCode.FlowControl is FlowControl.Branch or FlowControl.Throw or FlowControl.Return ||
                    i.OpCode == Jmp) break;
            }
        }
        for (int n = 0; n < outcomes.Count; n++)
            if (!seen.Contains(outcomes[n].Origin))
                outcomes[n] = outcomes[n] with { Reachable = false };
    }

    private static bool PrecedesTry(MethodBody body, Instruction target)
    {
        foreach (var h in body.ExceptionHandlers)
            if (h.TryStart?.Previous == target) return true;
        return false;
    }

    private static bool Protected(MethodBody body, Instruction i)
    {
        bool Inside(Instruction? a, Instruction? b) =>
            a != null && a.Offset <= i.Offset && (b == null || i.Offset < b.Offset);
        foreach (var h in body.ExceptionHandlers)
            if (Inside(h.TryStart, h.TryEnd) || Inside(h.HandlerStart, h.HandlerEnd) ||
                Inside(h.FilterStart, h.HandlerStart)) return true;
        return false;
    }

    // Generic async iterators reference fields through a constructed type.
    // Coverlet 10 recognizes both definitions and references in this cleanup.
    private static bool CombinedTokens(Instruction i) =>
        i.OpCode == Brfalse && i.Previous?.OpCode == Ldfld && i.Previous.Previous?.OpCode == Ldarg &&
        i.Previous.Operand is FieldReference { Name: "<>x__combinedTokens",
            FieldType.FullName: "System.Threading.CancellationTokenSource" };

    private static bool Pattern(Instruction branch, bool stringPatterns)
    {
        if (stringPatterns && branch.OpCode == Brtrue && (branch.Previous?.OpCode == Call || branch.Previous?.OpCode == Callvirt)
            && branch.Previous.Operand is MethodReference { Name: "op_Equality" or "Equals", DeclaringType.FullName: "System.String" })
        {
            var after = branch.Next;
            while (after?.OpCode == Nop) after = after.Next;
            return after?.OpCode.FlowControl == FlowControl.Branch;
        }
        if (branch.OpCode.Code is not (Code.Bge or Code.Bgt or Code.Ble or Code.Blt or
            Code.Bge_Un or Code.Bgt_Un or Code.Ble_Un or Code.Blt_Un)) return false;
        return branch.Operand is Instruction target && target.OpCode == Ldc_I4 && target.Operand is 0
            && target.Next?.OpCode.FlowControl == FlowControl.Branch;
    }

    private static bool DelegateCache(Instruction i, bool modern, bool references)
    {
        var load = i.Previous?.OpCode == Dup ? i.Previous.Previous : i.Previous;
        if (load?.OpCode != Ldsfld || load.Operand is not FieldReference field) return false;
        // The collector's two-instruction lookback stops before the method's
        // first instruction. A cache loaded at offset zero remains a decision.
        if (modern && load.Previous == null) return false;
        if (field is FieldDefinition def)
        {
            if (!Generated(def.DeclaringType)) return false;
        }
        else if (!references) return false;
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
            // Coverlet 6 only recognizes field definitions here.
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
