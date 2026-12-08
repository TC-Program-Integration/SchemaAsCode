using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>
    /// What the environment has and the files don't. Only components that are in the schema's
    /// solution, unmanaged, custom and named with the project's prefix are ever offered; one that is
    /// also in another solution is only taken out of this one. Nothing here is ticked by default
    /// </summary>
    internal static class DeletePlanner
    {
        public static void Plan(Plan plan)
        {
            var env = plan.Environment;
            var schema = plan.Schema;
            var wantedTables = new HashSet<string>(schema.Tables.Select(t => t.LogicalName), StringComparer.OrdinalIgnoreCase);
            var existing = new HashSet<string>(schema.ExistingTables.Select(t => t.LogicalName), StringComparer.OrdinalIgnoreCase);

            foreach (var table in env.Tables.Values)
            {
                if (existing.Contains(table.LogicalName)) continue;
                var tableId = table.Facts?.MetadataId ?? Guid.Empty;
                if (!wantedTables.Contains(table.LogicalName))
                {
                    if (Deletable(plan, table.Facts, table.SchemaName) && env.InSolution(ComponentTypes.Entity, tableId))
                        Offer(plan, ChangeKind.DeleteTable, table.LogicalName, table.LogicalName, table.SchemaName, table, ComponentTypes.Entity, tableId,
                            schema.Tables.FirstOrDefault(t => string.Equals(t.Previously, table.SchemaName, StringComparison.OrdinalIgnoreCase))?.LogicalName);
                    continue;
                }

                var wanted = schema.Tables.First(t => string.Equals(t.LogicalName, table.LogicalName, StringComparison.OrdinalIgnoreCase));
                var wantedColumns = new HashSet<string>(wanted.Columns.Select(c => c.LogicalName).Concat(new[] { wanted.Primary?.LogicalName }), StringComparer.OrdinalIgnoreCase);
                foreach (var column in table.Columns)
                {
                    if (wantedColumns.Contains(column.LogicalName) || column.IsLookup || column.AttributeOf != null || column.IsLogical || column.IsPrimaryId || column.IsPrimaryName) continue;
                    if (!Deletable(plan, column.Facts, column.SchemaName) || !env.InSolution(ComponentTypes.Attribute, column.Facts.MetadataId, tableId)) continue;
                    var replacement = wanted.Columns.FirstOrDefault(c => string.Equals(c.Previously, column.SchemaName, StringComparison.OrdinalIgnoreCase));
                    Offer(plan, ChangeKind.DeleteColumn, table.LogicalName, $"{table.LogicalName}/{column.LogicalName}", column.SchemaName, column, ComponentTypes.Attribute, column.Facts.MetadataId,
                        replacement == null ? null : $"{table.LogicalName}/{replacement.LogicalName}");
                }

                foreach (var key in table.Keys.Where(k => wanted.Keys.All(w => !string.Equals(w.LogicalName, k.LogicalName, StringComparison.OrdinalIgnoreCase))))
                    if (Deletable(plan, key.Facts, key.SchemaName) && env.InSolution(ComponentTypes.EntityKey, key.Facts.MetadataId, tableId))
                        Offer(plan, ChangeKind.DeleteKey, table.LogicalName, $"{table.LogicalName}/key:{key.LogicalName}", key.SchemaName, key, ComponentTypes.EntityKey, key.Facts.MetadataId, null);
            }

            var wantedRelationships = new HashSet<string>(schema.Relationships.SelectMany(r => new[] { r.SchemaName, r.AccountRelationship, r.ContactRelationship }).Where(n => n != null), StringComparer.OrdinalIgnoreCase);
            foreach (var relationship in env.Relationships.Values)
            {
                if (wantedRelationships.Contains(relationship.SchemaName) || relationship.Kind == "customer") continue;
                var table = relationship.Referencing ?? relationship.TableA;
                if (!wantedTables.Contains(table ?? string.Empty) && !(relationship.Kind == "manyToMany" && wantedTables.Contains(relationship.TableB ?? string.Empty))) continue;
                var tableId = env.Table(table)?.Facts?.MetadataId ?? Guid.Empty;
                if (Deletable(plan, relationship.Facts, relationship.SchemaName) && env.InSolution(ComponentTypes.EntityRelationship, relationship.Facts.MetadataId, tableId))
                    Offer(plan, ChangeKind.DeleteRelationship, relationship.Kind == "manyToMany" ? null : table, $"rel:{relationship.SchemaName.ToLowerInvariant()}", relationship.SchemaName, relationship, ComponentTypes.EntityRelationship, relationship.Facts.MetadataId, null);
            }

            var wantedChoices = new HashSet<string>(schema.Choices.Select(c => c.LogicalName).Concat(schema.ExistingChoices), StringComparer.OrdinalIgnoreCase);
            foreach (var choice in env.GlobalChoices.Values.Where(c => !wantedChoices.Contains(c.LogicalName)))
                if (Deletable(plan, choice.Facts, choice.SchemaName) && env.InSolution(ComponentTypes.OptionSet, choice.Facts.MetadataId))
                    Offer(plan, ChangeKind.DeleteChoice, null, $"choice:{choice.LogicalName}", choice.SchemaName, choice, ComponentTypes.OptionSet, choice.Facts.MetadataId, null);

            if (plan.DeletesAllowed) return;
            foreach (var delete in plan.Changes.Where(c => c.IsDelete && c.State == ChangeState.DeleteCandidate))
            {
                delete.State = ChangeState.Blocked;
                delete.Note = plan.DeletesRefusedBecause;
            }
        }

        /// <summary>Unmanaged, custom and named with the project's prefix: the only components ever offered</summary>
        private static bool Deletable(Plan plan, EnvironmentFacts facts, string schemaName) =>
            facts != null && !facts.IsManaged && facts.IsCustom && plan.OwnsName(schemaName);

        private static void Offer(Plan plan, ChangeKind kind, string table, string path, string name, object actual, int componentType, Guid id, string replacedBy)
        {
            var facts = (actual as TableDef)?.Facts ?? (actual as ColumnDef)?.Facts ?? (actual as KeyDef)?.Facts ?? (actual as RelationshipDef)?.Facts ?? (actual as ChoiceDef)?.Facts;
            var others = facts?.Solutions.Where(s => !string.Equals(s, plan.Schema.Project.SolutionUniqueName, StringComparison.OrdinalIgnoreCase)).ToList() ?? new List<string>();
            var change = plan.New(others.Count > 0 ? ChangeKind.RemoveFromSolution : kind, table, path, name);
            change.State = ChangeState.DeleteCandidate;
            change.Actual = actual;
            change.Desired = new AdoptTarget { ComponentType = componentType, ObjectId = id };
            change.Signature = $"{id}|{string.Join(",", others)}";
            change.Note = others.Count > 0
                ? $"Not in the files, but also in {string.Join(", ", others)}: it is only taken out of {plan.Schema.Project.SolutionUniqueName}, not deleted."
                : "Not in the files any more. Deleting it deletes its data too.";
            if (replacedBy != null)
            {
                var create = plan.Find($"{(kind == ChangeKind.DeleteTable ? ChangeKind.CreateTable : ChangeKind.CreateColumn)}:{replacedBy}");
                change.PairedWith = create?.Id;
                if (create != null && create.State != ChangeState.Same)
                {
                    change.State = ChangeState.Blocked;
                    change.Note = $"{replacedBy} replaces it (previously). Push the new one first, copy the data, then delete this one in a later push.";
                }
                else change.Note = $"Replaced by {replacedBy}: make sure its data was copied. " + change.Note;
            }

            plan.Add(change);
        }
    }
}
