using SchemaAsCode.AppCode.Model;
using System;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>A column that isn't a lookup: create it, or compare what can change and block what can't</summary>
    internal static class ColumnPlanner
    {
        public static void Plan(Plan plan, TableDef table, ColumnDef wanted, ColumnDef actual, string prerequisite)
        {
            var path = $"{table.LogicalName}/{wanted.LogicalName}";
            if (actual == null)
            {
                var create = plan.New(ChangeKind.CreateColumn, table.LogicalName, path, wanted.SchemaName);
                create.Desired = wanted;
                create.Fields.Add(new FieldChange("column", null, Describe(wanted)));
                if (wanted.Previously != null) create.Note = $"Replaces {wanted.Previously}: copy its data, then delete the old column in a later push.";
                if (prerequisite != null) create.Prerequisites.Add(prerequisite);
                plan.Add(create);
                return;
            }

            var owner = Ownership.Check(plan, actual.Facts, ComponentTypes.Attribute, plan.Environment.Table(table.LogicalName)?.Facts?.MetadataId ?? Guid.Empty, table.LogicalName, path, wanted.SchemaName);
            if (owner != null && owner.State == ChangeState.Blocked) return;

            var update = plan.New(ChangeKind.UpdateColumn, table.LogicalName, path, wanted.SchemaName);
            update.Desired = wanted;
            update.Actual = actual;
            if (owner != null) update.Prerequisites.Add(owner.Id);
            if (prerequisite != null) update.Prerequisites.Add(prerequisite);
            plan.Add(update);

            var blocked = WhyFixed(wanted, actual);
            if (blocked != null)
            {
                TablePlanner.Block(update, blocked);
                return;
            }

            var compare = new Compare(plan.Languages)
                .Label("name", actual.Display, wanted.Display)
                .Label("description", actual.Description, wanted.Description)
                .Value("required", actual.Required, wanted.Required)
                .Value("audit", actual.Audit, wanted.Audit);
            // Files and images: Dataverse reports searchable false and ignores a change, so it is never offered
            if (wanted.SearchableIsDecided) compare.Decided("searchable", actual.Searchable);
            else compare.Value("searchable", actual.Searchable, wanted.Searchable);
            switch (wanted.Type)
            {
                case "text":
                    compare.Optional("max length", actual.MaxLength, wanted.MaxLength)
                        .Value("format", actual.Format, wanted.Format)
                        .Value("autonumber", Empty(actual.Autonumber), Empty(wanted.Autonumber));
                    break;
                case "memo":
                    compare.Optional("max length", actual.MaxLength, wanted.MaxLength);
                    break;
                case "wholeNumber":
                case "decimal":
                case "money":
                case "float":
                    compare.Number("minimum", actual.Min, wanted.Min).Number("maximum", actual.Max, wanted.Max).Optional("precision", actual.Precision, wanted.Precision);
                    break;
                case "yesNo":
                    compare.Label("yes", actual.Yes, wanted.Yes).Label("no", actual.No, wanted.No).Optional("default", actual.DefaultBool, wanted.DefaultBool);
                    break;
                case "date":
                    compare.Value("format", actual.DateFormat, wanted.DateFormat);
                    break;
                case "choice":
                case "multiChoice":
                    compare.Optional("default", actual.DefaultValue, wanted.DefaultValue);
                    break;
                case "file":
                case "image":
                    compare.Optional("max size (KB)", actual.MaxSizeKb, wanted.MaxSizeKb);
                    if (wanted.Type == "image") compare.Optional("table picture", actual.PrimaryImage, wanted.PrimaryImage);
                    break;
            }

            update.Signature = compare.Signature;
            update.Fields.AddRange(compare.Fields);
            if (update.Fields.Count == 0) update.State = ChangeState.Same;

            if (wanted.Type == "date" && actual.Behavior != wanted.Behavior)
            {
                var behavior = plan.New(ChangeKind.ChangeDateBehavior, table.LogicalName, path, wanted.SchemaName);
                behavior.Desired = wanted;
                behavior.Actual = actual;
                behavior.State = ChangeState.NeedsConfirmation;
                behavior.Signature = actual.Behavior;
                behavior.Note = "Can't be undone, and existing values aren't converted.";
                behavior.Fields.Add(new FieldChange("behavior", actual.Behavior, wanted.Behavior));
                if (owner != null) behavior.Prerequisites.Add(owner.Id);
                plan.Add(behavior);
            }

            if (wanted.IsChoice && wanted.LocalOptions != null)
                foreach (var change in OptionPlanner.Plan(plan, table.LogicalName, $"{table.LogicalName}/{wanted.LogicalName}", wanted.SchemaName, wanted.LocalOptions, actual.LocalOptions, false, owner?.Id))
                    plan.Add(change);
        }

        /// <summary>Why the column can't become what the file says, or null</summary>
        private static string WhyFixed(ColumnDef wanted, ColumnDef actual)
        {
            if (actual.Type != wanted.Type)
                return $"The column is a {actual.Type} here; a column's type can't change. Add a new column, copy the data, then delete this one.";
            if (actual.SchemaName != wanted.SchemaName)
                return $"The column is named {actual.SchemaName} here; names can't change, not even their case.";
            if (wanted.IsChoice && (wanted.GlobalChoice == null) != (actual.GlobalChoice == null))
                return "A choice column can't switch between a global and a local choice. Add a new column.";
            if (wanted.IsChoice && wanted.GlobalChoice != null && !string.Equals(wanted.GlobalChoice, actual.GlobalChoice, StringComparison.OrdinalIgnoreCase))
                return $"The column uses the choice {actual.GlobalChoice} here; it can't switch to {wanted.GlobalChoice}. Add a new column.";
            if (wanted.Type == "date" && actual.Behavior != wanted.Behavior && !(actual.Behavior == "userLocal" && actual.CanChangeDateBehavior))
                return $"The date behavior is {actual.Behavior} here and can only change once, from userLocal. Add a new column.";
            if (wanted.Type == "image" && actual.PrimaryImage == true && wanted.PrimaryImage == false)
                return "An image can't stop being the table's picture directly: make another image column the picture instead.";
            return null;
        }

        private static string Empty(string value) => string.IsNullOrEmpty(value) ? null : value;

        internal static string Describe(ColumnDef column)
        {
            switch (column.Type)
            {
                case "text": return $"text ({column.MaxLength ?? 100}{(column.Autonumber != null ? ", " + column.Autonumber : string.Empty)})";
                case "memo": return $"memo ({column.MaxLength})";
                case "choice":
                case "multiChoice": return $"{column.Type} ({column.GlobalChoice ?? (column.LocalOptions?.Count ?? 0) + " options"})";
                case "date": return $"date ({column.Behavior})";
                default: return column.Type;
            }
        }
    }
}
