using SchemaAsCode.AppCode.Model;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>
    /// Compares the options of a choice (global, local) or the status reasons of a table: added,
    /// relabelled, reordered and removed values. Values never change: a new value is a new option
    /// </summary>
    internal static class OptionPlanner
    {
        /// <summary>
        /// The changes that turn <paramref name="actual"/> into <paramref name="wanted"/>.
        /// <paramref name="owner"/> is the choice's logical name, or "table/column".
        /// </summary>
        public static IEnumerable<SchemaChange> Plan(
            Plan plan,
            string table,
            string owner,
            string ownerName,
            List<OptionDef> wanted,
            List<OptionDef> actual,
            bool status,
            string prerequisite)
        {
            actual = actual ?? new List<OptionDef>();
            var path = $"{(status ? "status" : "options")}:{owner}";
            foreach (var option in wanted)
            {
                var found = actual.FirstOrDefault(a => a.Value == option.Value);
                if (found == null)
                {
                    var add = plan.New(status ? ChangeKind.AddStatusReason : ChangeKind.AddOption, table, $"{path}/{option.Value}", $"{ownerName}: {option.Label}");
                    add.OptionOwner = owner;
                    add.OptionValue = option.Value;
                    add.Desired = option;
                    add.Fields.Add(new FieldChange("option", null, $"{option.Value} {option.Label}"));
                    if (prerequisite != null) add.Prerequisites.Add(prerequisite);
                    yield return add;
                    continue;
                }

                var compare = new Compare(plan.Languages)
                    .Label("label", found.Label, option.Label)
                    .Label("description", found.Description, option.Description);
                var update = plan.New(status ? ChangeKind.UpdateStatusReason : ChangeKind.UpdateOption, table, $"{path}/{option.Value}", $"{ownerName}: {option.Label}");
                update.OptionOwner = owner;
                update.OptionValue = option.Value;
                update.Desired = option;
                update.Actual = found;
                update.Signature = compare.Signature;
                update.Fields.AddRange(compare.Fields);
                if (prerequisite != null) update.Prerequisites.Add(prerequisite);
                if (update.Fields.Count == 0) update.State = ChangeState.Same;
                yield return update;
            }

            // Order: only the options both sides have, as the file lists them
            var common = wanted.Select(w => w.Value).Where(v => actual.Any(a => a.Value == v)).ToList();
            var actualOrder = actual.Select(a => a.Value).Where(v => common.Contains(v)).ToList();
            if (!status && !common.SequenceEqual(actualOrder))
            {
                var order = plan.New(ChangeKind.ReorderOptions, table, $"{path}/order", $"{ownerName}: order");
                order.OptionOwner = owner;
                order.Desired = wanted.Select(w => w.Value).ToList();
                order.Signature = string.Join(",", actual.Select(a => a.Value));
                order.Fields.Add(new FieldChange("order", string.Join(", ", actualOrder), string.Join(", ", common)));
                if (prerequisite != null) order.Prerequisites.Add(prerequisite);
                yield return order;
            }

            foreach (var gone in actual.Where(a => wanted.All(w => w.Value != a.Value)))
            {
                var delete = plan.New(status ? ChangeKind.DeleteStatusReason : ChangeKind.DeleteOption, table, $"{path}/{gone.Value}", $"{ownerName}: {gone.Label}");
                delete.State = ChangeState.DeleteCandidate;
                delete.OptionOwner = owner;
                delete.OptionValue = gone.Value;
                delete.Actual = gone;
                delete.Signature = Signatures.Options(new[] { gone });
                delete.Note = $"Option {gone.Value} \"{gone.Label}\" isn't in the files any more.";
                yield return delete;
            }
        }
    }
}
