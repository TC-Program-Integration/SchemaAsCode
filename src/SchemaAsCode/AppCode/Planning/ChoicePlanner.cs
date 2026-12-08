using SchemaAsCode.AppCode.Model;
using System;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>Global choices: create, update the name and description, then their options</summary>
    internal static class ChoicePlanner
    {
        public static void Plan(Plan plan, ChoiceDef wanted)
        {
            var path = $"choice:{wanted.LogicalName}";
            plan.Environment.GlobalChoices.TryGetValue(wanted.LogicalName, out var actual);
            if (actual == null)
            {
                var create = plan.New(ChangeKind.CreateChoice, null, path, wanted.SchemaName);
                create.Desired = wanted;
                create.Fields.Add(new FieldChange("options", null, string.Join(", ", wanted.Options.ConvertAll(o => $"{o.Value} {o.Label}"))));
                plan.Add(create);
                return;
            }

            var owner = Ownership.Check(plan, actual.Facts, ComponentTypes.OptionSet, Guid.Empty, null, path, wanted.SchemaName);
            if (owner != null && owner.State == ChangeState.Blocked) return;

            var compare = new Compare(plan.Languages)
                .Label("name", actual.Display, wanted.Display)
                .Label("description", actual.Description, wanted.Description);
            var update = plan.New(ChangeKind.UpdateChoice, null, path, wanted.SchemaName);
            update.Desired = wanted;
            update.Actual = actual;
            update.Signature = compare.Signature;
            update.Fields.AddRange(compare.Fields);
            if (update.Fields.Count == 0) update.State = ChangeState.Same;
            if (owner != null) update.Prerequisites.Add(owner.Id);
            plan.Add(update);

            foreach (var change in OptionPlanner.Plan(plan, null, wanted.LogicalName, wanted.SchemaName, wanted.Options, actual.Options, false, owner?.Id))
                plan.Add(change);
        }
    }
}
