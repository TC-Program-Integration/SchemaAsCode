using SchemaAsCode.AppCode.Model;
using System;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>A table: create or update it, then its columns, status reasons and keys</summary>
    internal static class TablePlanner
    {
        public static void Plan(Plan plan, TableDef wanted)
        {
            var name = wanted.LogicalName;
            var actual = plan.Environment.Table(name);
            if (actual == null)
            {
                var create = plan.New(ChangeKind.CreateTable, name, name, wanted.SchemaName);
                create.Desired = wanted;
                create.Fields.Add(new FieldChange("table", null, $"{wanted.SchemaName} ({wanted.Ownership}), primary column {wanted.Primary?.SchemaName}"));
                if (wanted.Previously != null) create.Note = $"Replaces {wanted.Previously}: copy its data before deleting it.";
                plan.Add(create);
                foreach (var column in wanted.Columns) ColumnPlanner.Plan(plan, wanted, column, null, create.Id);
                PlanStatus(plan, wanted, null, create.Id);
                return;
            }

            var owner = Ownership.Check(plan, actual.Facts, ComponentTypes.Entity, Guid.Empty, name, name, wanted.SchemaName);
            if (owner != null && owner.State == ChangeState.Blocked) return;
            var prerequisite = owner?.Id;

            var update = plan.New(ChangeKind.UpdateTable, name, name, wanted.SchemaName);
            update.Desired = wanted;
            update.Actual = actual;
            if (prerequisite != null) update.Prerequisites.Add(prerequisite);
            if (!string.Equals(actual.Ownership, wanted.Ownership, StringComparison.OrdinalIgnoreCase))
                Block(update, $"The table is {actual.Ownership}-owned here; ownership can't change after creation. Make a new table and move the data.");
            else if (actual.SchemaName != wanted.SchemaName)
                Block(update, $"The table is named {actual.SchemaName} here; names can't change, not even their case.");
            else if (actual.Notes && !wanted.Notes)
                Block(update, "Notes can't be turned off once on: set notes: true.");
            else if (actual.Activities && !wanted.Activities)
                Block(update, "Activities can't be turned off once on: set activities: true.");
            else
            {
                var compare = new Compare(plan.Languages)
                    .Label("name", actual.Display, wanted.Display)
                    .Label("plural", actual.Plural, wanted.Plural)
                    .Label("description", actual.Description, wanted.Description)
                    .Value("audit", actual.Audit, wanted.Audit)
                    .Value("notes", actual.Notes, wanted.Notes)
                    .Value("activities", actual.Activities, wanted.Activities)
                    .Value("quick create", actual.QuickCreate, wanted.QuickCreate)
                    .Value("change tracking", actual.ChangeTracking, wanted.ChangeTracking)
                    .Value("duplicate detection", actual.DuplicateDetection, wanted.DuplicateDetection)
                    .Value("entity set name", actual.EntitySetName, wanted.EntitySetName);
                update.Signature = compare.Signature;
                update.Fields.AddRange(compare.Fields);
                if (update.Fields.Count == 0) update.State = ChangeState.Same;
                if (wanted.Audit && !plan.Environment.OrganizationAudit && update.State == ChangeState.Same)
                    update.Note = "Auditing is off for the whole environment: changes aren't kept until an administrator turns it on.";
            }

            plan.Add(update);
            if (update.State == ChangeState.Blocked) return;

            if (wanted.Primary != null && actual.Primary != null && !string.Equals(actual.Primary.LogicalName, wanted.Primary.LogicalName, StringComparison.OrdinalIgnoreCase))
            {
                var primary = plan.Add(plan.New(ChangeKind.UpdateColumn, name, $"{name}/{wanted.Primary.LogicalName}", wanted.Primary.SchemaName));
                Block(primary, $"The primary column here is {actual.Primary.SchemaName}; it can't change after creation.");
            }
            else if (wanted.Primary != null) ColumnPlanner.Plan(plan, wanted, wanted.Primary, actual.Primary, prerequisite);

            foreach (var column in wanted.Columns)
                ColumnPlanner.Plan(plan, wanted, column, actual.Columns.FirstOrDefault(c => string.Equals(c.LogicalName, column.LogicalName, StringComparison.OrdinalIgnoreCase)), prerequisite);
            PlanStatus(plan, wanted, actual, prerequisite);
        }

        /// <summary>The table's keys. Planned after the relationships, because a key can use a lookup column they create</summary>
        public static void PlanKeys(Plan plan, TableDef wanted)
        {
            var actual = plan.Environment.Table(wanted.LogicalName);
            if (actual != null && (actual.Facts?.IsManaged == true || plan.Find($"{ChangeKind.UpdateTable}:{wanted.LogicalName}")?.State == ChangeState.Blocked)) return;
            foreach (var key in wanted.Keys) PlanKey(plan, wanted, key, actual);
        }

        private static void PlanStatus(Plan plan, TableDef wanted, TableDef actual, string prerequisite)
        {
            var status = wanted.Status;
            if (status == null) status = new StatusDef();
            var name = wanted.LogicalName;
            var current = actual?.Status ?? new StatusDef();
            foreach (var state in new[] { 0, 1 })
            {
                var wantedReasons = state == 0 ? status.Active : status.Inactive;
                var actualReasons = (state == 0 ? current.Active : current.Inactive).Where(o => o.Value != 1 && o.Value != 2).ToList();
                foreach (var option in wantedReasons) option.State = state;
                foreach (var change in OptionPlanner.Plan(plan, name, $"{name}/statuscode/{state}", $"{wanted.SchemaName} status", wantedReasons, actualReasons, true, prerequisite))
                    plan.Add(change);

                if (!status.StateLabels.TryGetValue(state, out var label) || label == null || label.IsEmpty) continue;
                current.StateLabels.TryGetValue(state, out var actualLabel);
                var compare = new Compare(plan.Languages).Label("label", actualLabel, label);
                var change2 = plan.New(ChangeKind.UpdateStateLabel, name, $"{name}/statecode/{state}", $"{wanted.SchemaName} state {(state == 0 ? "Active" : "Inactive")}");
                change2.OptionOwner = $"{name}/statecode";
                change2.OptionValue = state;
                change2.Desired = label;
                change2.Signature = compare.Signature;
                change2.Fields.AddRange(compare.Fields);
                if (change2.Fields.Count == 0) change2.State = ChangeState.Same;
                if (prerequisite != null) change2.Prerequisites.Add(prerequisite);
                plan.Add(change2);
            }
        }

        private static void PlanKey(Plan plan, TableDef table, KeyDef wanted, TableDef actualTable)
        {
            var path = $"{table.LogicalName}/key:{wanted.LogicalName}";
            var actual = actualTable?.Keys.FirstOrDefault(k => string.Equals(k.LogicalName, wanted.LogicalName, StringComparison.OrdinalIgnoreCase));
            var change = plan.New(actual == null ? ChangeKind.CreateKey : ChangeKind.RecreateKey, table.LogicalName, path, wanted.SchemaName);
            change.Desired = wanted;
            change.Actual = actual;
            change.Signature = Signatures.Key(actual);
            foreach (var column in wanted.Columns)
            {
                var create = plan.Find($"{ChangeKind.CreateColumn}:{table.LogicalName}/{column}") ?? plan.Find($"{ChangeKind.CreateRelationship}:rel:{RelationshipPlanner.LookupRelationship(plan, table.LogicalName, column)}");
                if (create != null) change.Prerequisites.Add(create.Id);
            }

            var createTable = plan.Find($"{ChangeKind.CreateTable}:{table.LogicalName}");
            if (createTable != null) change.Prerequisites.Add(createTable.Id);

            if (actual == null)
            {
                change.Fields.Add(new FieldChange("key", null, string.Join(" + ", wanted.Columns)));
            }
            else if (!actual.Columns.OrderBy(c => c).SequenceEqual(wanted.Columns.OrderBy(c => c), StringComparer.OrdinalIgnoreCase))
            {
                change.State = ChangeState.NeedsConfirmation;
                change.Note = "Keys can't be changed: the key is deleted and made again with the new columns. Dataverse rebuilds its index; it fails if the values aren't unique.";
                change.Fields.Add(new FieldChange("columns", string.Join(" + ", actual.Columns), string.Join(" + ", wanted.Columns)));
            }
            else if (!Labels.Covers(actual.Display, wanted.Display))
            {
                Block(change, "A key's name can't be changed. Give the key a new code name to make a new one, or keep the old name.");
            }
            else if (actual.IndexStatus == "Failed")
            {
                change.Kind = ChangeKind.ReactivateKey;
                change.Note = "The key's index failed (usually duplicate values). Fix the data, then reactivate it.";
                change.Fields.Add(new FieldChange("index", "Failed", "rebuild"));
            }
            else
            {
                change.State = ChangeState.Same;
                if (actual.IndexStatus != "Active" && actual.IndexStatus != null) change.Note = $"Index {actual.IndexStatus}.";
            }

            plan.Add(change);
        }

        internal static void Block(SchemaChange change, string reason)
        {
            change.State = ChangeState.Blocked;
            change.Note = reason;
            change.Fields.Clear();
        }
    }
}
