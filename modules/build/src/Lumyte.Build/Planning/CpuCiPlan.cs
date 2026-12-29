using System.Collections.Immutable;

namespace Lumyte.Build.Planning;

/// <summary>Selects and executes the prerequisite closure of affected CPU verification actions.</summary>
public static class CpuCiPlan
{
    /// <summary>Validates the action DAG and selects only affected CPU tests and their prerequisites.</summary>
    /// <param name="plan">The complete planner result.</param>
    public static ImmutableArray<PlannedAction> Select(BuildPlan plan)
    {
        if (plan.RequiresReplanning)
        {
            throw new InvalidOperationException("Native preparation requires replanning before CPU verification.");
        }
        var actions = new Dictionary<string, PlannedAction>(StringComparer.Ordinal);
        foreach (PlannedAction action in plan.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.Id) || !actions.TryAdd(action.Id, action) || !Enum.IsDefined(action.Kind))
            {
                throw new InvalidDataException("Duplicate, empty, or invalid action.");
            }
        }

        var states = new Dictionary<string, int>(StringComparer.Ordinal);
        void Validate(string id)
        {
            if (!actions.TryGetValue(id, out PlannedAction? action)) { throw new InvalidDataException("Missing prerequisite: " + id); }
            if (states.TryGetValue(id, out int state))
            {
                if (state == 1) { throw new InvalidDataException("Action dependency cycle: " + id); }
                return;
            }
            states[id] = 1;
            foreach (string dependency in action.PrerequisiteIds) { Validate(dependency); }
            states[id] = 2;
        }
        foreach (string id in actions.Keys) { Validate(id); }

        var selected = new HashSet<string>(StringComparer.Ordinal);
        void Include(string id)
        {
            if (!selected.Add(id)) { return; }
            PlannedAction action = actions[id];
            if (action.Kind == ActionKind.Verify && (!action.Affected || !string.Equals(action.Category, "Cpu", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("CPU prerequisites contain unrelated verification: " + id);
            }
            foreach (string dependency in action.PrerequisiteIds)
            {
                PlannedAction prerequisite = actions[dependency];
                int Phase(ActionKind kind) => kind is ActionKind.Build or ActionKind.Reuse ? 0 : kind == ActionKind.Publish ? 1 : 2;
                if (Phase(prerequisite.Kind) > Phase(action.Kind)) { throw new InvalidDataException("Prerequisite follows its execution phase: " + dependency); }
                Include(dependency);
            }
        }
        foreach (PlannedAction action in plan.Actions.Where(a => a.Kind == ActionKind.Verify && a.Affected && string.Equals(a.Category, "Cpu", StringComparison.OrdinalIgnoreCase)))
        {
            Include(action.Id);
        }
        return plan.Actions.Where(a => selected.Contains(a.Id)).ToImmutableArray();
    }

    /// <summary>Runs exact selected IDs in build/reuse, publish, and verify order with one executor.</summary>
    /// <param name="plan">The complete planner result.</param>
    /// <param name="executor">The executor retaining prerequisite completion across phases.</param>
    /// <param name="cancellationToken">Cancellation for all phases.</param>
    public static async Task<ImmutableArray<PlannedAction>> ExecuteAsync(BuildPlan plan, IPlanExecutor executor, CancellationToken cancellationToken = default)
    {
        ImmutableArray<PlannedAction> selected = Select(plan);
        foreach (ActionKind phase in new[] { ActionKind.Build, ActionKind.Publish, ActionKind.Verify })
        {
            var ids = selected.Where(a => phase == ActionKind.Build ? a.Kind is ActionKind.Build or ActionKind.Reuse : a.Kind == phase).Select(a => a.Id).ToImmutableArray();
            if (!ids.IsEmpty) { await executor.ExecuteAsync(plan, ids, cancellationToken).ConfigureAwait(false); }
        }
        return selected;
    }
}
