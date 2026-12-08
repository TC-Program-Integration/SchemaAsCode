using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode
{
    /// <summary>
    /// Which changes are ticked: ticking one ticks what it waits for (asking first for an adoption
    /// or an irreversible change); unticking one unticks what waits for it. Pure, so the screen
    /// and the checks share it
    /// </summary>
    public static class TickRules
    {
        public static HashSet<string> Defaults(IEnumerable<SchemaChange> changes) =>
            new HashSet<string>(changes.Where(c => c.TickedByDefault).Select(c => c.Id));

        /// <summary>
        /// The ticks after ticking <paramref name="id"/>. <paramref name="confirm"/> is asked for each
        /// prerequisite that needs a decision; a "no" leaves the ticks as they were
        /// </summary>
        public static HashSet<string> Tick(IReadOnlyList<SchemaChange> changes, ISet<string> ticked, string id, Func<SchemaChange, bool> confirm)
        {
            var byId = changes.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
            var result = new HashSet<string>(ticked);
            if (!byId.TryGetValue(id, out var change) || !change.CanTick) return result;

            var pending = new Stack<SchemaChange>();
            pending.Push(change);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (!result.Add(current.Id)) continue;
                foreach (var prerequisite in current.Prerequisites.Select(p => byId.TryGetValue(p, out var c) ? c : null).Where(p => p != null && p.State != ChangeState.Same))
                {
                    if (result.Contains(prerequisite.Id)) continue;
                    if (!prerequisite.CanTick) return new HashSet<string>(ticked);
                    var needsDecision = prerequisite.Kind == ChangeKind.Adopt || prerequisite.State == ChangeState.NeedsConfirmation;
                    if (needsDecision && !confirm(prerequisite)) return new HashSet<string>(ticked);
                    pending.Push(prerequisite);
                }
            }

            return result;
        }

        /// <summary>The ticks after unticking <paramref name="id"/>: everything that waits for it goes too</summary>
        public static HashSet<string> Untick(IReadOnlyList<SchemaChange> changes, ISet<string> ticked, string id)
        {
            var result = new HashSet<string>(ticked);
            var pending = new Queue<string>();
            pending.Enqueue(id);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (!result.Remove(current) && current != id) continue;
                foreach (var dependent in changes.Where(c => c.Prerequisites.Contains(current) && result.Contains(c.Id))) pending.Enqueue(dependent.Id);
            }

            return result;
        }
    }
}
