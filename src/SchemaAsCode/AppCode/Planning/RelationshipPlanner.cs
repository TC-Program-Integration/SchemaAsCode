using SchemaAsCode.AppCode.Model;
using System;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>
    /// Relationships and their lookup columns: Dataverse creates the column with the relationship,
    /// so both are planned here. A lookup's target can't change
    /// </summary>
    internal static class RelationshipPlanner
    {
        public static void Plan(Plan plan, RelationshipDef wanted)
        {
            switch (wanted.Kind)
            {
                case "oneToMany":
                case "customer":
                    PlanLookup(plan, wanted);
                    break;
                case "manyToMany":
                    PlanManyToMany(plan, wanted);
                    break;
            }
        }

        /// <summary>The relationship that creates a table's lookup column, as used in change ids</summary>
        public static string LookupRelationship(Plan plan, string table, string column) =>
            plan.Schema.Relationships.FirstOrDefault(r => r.Lookup != null
                && string.Equals(r.Referencing, table, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Lookup.LogicalName, column, StringComparison.OrdinalIgnoreCase))?.Key;

        private static void PlanLookup(Plan plan, RelationshipDef wanted)
        {
            var path = $"rel:{wanted.Key}";
            var table = wanted.Referencing;
            var isCustomer = wanted.Kind == "customer";
            var actualTable = plan.Environment.Table(table);
            var actualColumn = actualTable?.Columns.FirstOrDefault(c => string.Equals(c.LogicalName, wanted.Lookup.LogicalName, StringComparison.OrdinalIgnoreCase));
            var actual = isCustomer ? null : FindRelationship(plan, wanted.SchemaName);

            if (actualColumn == null && actual == null)
            {
                var create = plan.New(ChangeKind.CreateRelationship, table, path, wanted.Lookup.SchemaName);
                create.Desired = wanted;
                create.Fields.Add(new FieldChange("lookup", null, isCustomer ? "account or contact" : $"to {wanted.Referenced} ({wanted.Cascade})"));
                Depends(plan, create, table);
                if (!isCustomer) Depends(plan, create, wanted.Referenced);
                if (!isCustomer && plan.Environment.NotReferenceable.Contains(wanted.Referenced))
                    TablePlanner.Block(create, $"Dataverse doesn't allow lookups to {wanted.Referenced}.");
                else if (plan.Environment.NotReferencing.Contains(table))
                    TablePlanner.Block(create, $"Dataverse doesn't allow lookups on {table}.");
                plan.Add(create);
                return;
            }

            var lookupPath = $"{table}/{wanted.Lookup.LogicalName}";
            if (actualColumn == null || !actualColumn.IsLookup)
            {
                var clash = plan.Add(plan.New(ChangeKind.UpdateColumn, table, lookupPath, wanted.Lookup.SchemaName));
                TablePlanner.Block(clash, actualColumn == null
                    ? $"The relationship {wanted.SchemaName} exists here with another lookup column; relationships can't be renamed."
                    : $"{wanted.Lookup.SchemaName} is a {actualColumn.Type} column here; it can't become a lookup. Add a new column.");
                return;
            }

            var owner = Ownership.Check(plan, actualColumn.Facts, ComponentTypes.Attribute, actualTable.Facts?.MetadataId ?? Guid.Empty, table, lookupPath, wanted.Lookup.SchemaName);
            if (owner != null && owner.State == ChangeState.Blocked) return;

            var column = plan.New(ChangeKind.UpdateColumn, table, lookupPath, wanted.Lookup.SchemaName);
            column.Desired = wanted.Lookup;
            column.Actual = actualColumn;
            if (owner != null) column.Prerequisites.Add(owner.Id);
            if (isCustomer != (actualColumn.Type == "customer"))
                TablePlanner.Block(column, $"{wanted.Lookup.SchemaName} is a {actualColumn.Type} here; it can't change between a lookup and a customer column.");
            else if (!isCustomer && actualColumn.Targets != null && !actualColumn.Targets.Contains(wanted.Referenced, StringComparer.OrdinalIgnoreCase))
                TablePlanner.Block(column, $"The lookup points to {string.Join(", ", actualColumn.Targets)} here; a lookup's target can't change. Add a new lookup.");
            else
            {
                var compare = new Compare(plan.Languages)
                    .Label("name", actualColumn.Display, wanted.Lookup.Display)
                    .Label("description", actualColumn.Description, wanted.Lookup.Description)
                    .Value("required", actualColumn.Required, wanted.Lookup.Required)
                    .Value("audit", actualColumn.Audit, wanted.Lookup.Audit)
                    .Value("searchable", actualColumn.Searchable, wanted.Lookup.Searchable);
                column.Signature = compare.Signature;
                column.Fields.AddRange(compare.Fields);
                if (column.Fields.Count == 0) column.State = ChangeState.Same;
            }

            plan.Add(column);
            if (isCustomer || actual == null || column.State == ChangeState.Blocked) return;

            var relationship = plan.New(ChangeKind.UpdateRelationship, table, path, wanted.SchemaName);
            relationship.Desired = wanted;
            relationship.Actual = actual;
            if (owner != null) relationship.Prerequisites.Add(owner.Id);
            var compare2 = new Compare(plan.Languages).Value("cascade", actual.Cascade, wanted.Cascade).Label("related list", actual.Menu, wanted.Menu);
            relationship.Signature = compare2.Signature;
            relationship.Fields.AddRange(compare2.Fields);
            if (relationship.Fields.Count == 0) relationship.State = ChangeState.Same;
            plan.Add(relationship);
        }

        private static void PlanManyToMany(Plan plan, RelationshipDef wanted)
        {
            var path = $"rel:{wanted.Key}";
            var actual = FindRelationship(plan, wanted.SchemaName);
            if (actual == null)
            {
                var create = plan.New(ChangeKind.CreateRelationship, null, path, wanted.SchemaName);
                create.Desired = wanted;
                create.Fields.Add(new FieldChange("many-to-many", null, $"{wanted.TableA} and {wanted.TableB} (stored in {wanted.Intersect})"));
                Depends(plan, create, wanted.TableA);
                Depends(plan, create, wanted.TableB);
                var refused = new[] { wanted.TableA, wanted.TableB }.FirstOrDefault(t => plan.Environment.NotManyToMany.Contains(t));
                if (refused != null) TablePlanner.Block(create, $"Dataverse doesn't allow many-to-many relationships on {refused}.");
                plan.Add(create);
                return;
            }

            var owner = Ownership.Check(plan, actual.Facts, ComponentTypes.EntityRelationship, Guid.Empty, null, path, wanted.SchemaName);
            if (owner != null && owner.State == ChangeState.Blocked) return;
            var update = plan.New(ChangeKind.UpdateRelationship, null, path, wanted.SchemaName);
            update.Desired = wanted;
            update.Actual = actual;
            if (owner != null) update.Prerequisites.Add(owner.Id);
            var compare = new Compare(plan.Languages).Label("related list A", actual.MenuA, wanted.MenuA).Label("related list B", actual.MenuB, wanted.MenuB);
            update.Signature = compare.Signature;
            update.Fields.AddRange(compare.Fields);
            if (update.Fields.Count == 0) update.State = ChangeState.Same;
            plan.Add(update);
        }

        private static RelationshipDef FindRelationship(Plan plan, string schemaName) =>
            schemaName != null && plan.Environment.Relationships.TryGetValue(schemaName, out var found) ? found : null;

        /// <summary>A new relationship waits for its tables to be created or adopted</summary>
        private static void Depends(Plan plan, SchemaChange change, string table)
        {
            foreach (var kind in new[] { ChangeKind.CreateTable, ChangeKind.Adopt })
            {
                var before = plan.Find($"{kind}:{table}");
                if (before != null && !change.Prerequisites.Contains(before.Id)) change.Prerequisites.Add(before.Id);
            }
        }
    }
}
