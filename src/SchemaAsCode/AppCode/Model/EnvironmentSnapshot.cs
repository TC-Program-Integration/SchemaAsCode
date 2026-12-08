using System;
using System.Collections.Generic;

namespace SchemaAsCode.AppCode.Model
{
    /// <summary>Component types of the solutioncomponent table</summary>
    public static class ComponentTypes
    {
        public const int Entity = 1;
        public const int Attribute = 2;
        public const int OptionSet = 9;
        public const int EntityRelationship = 10;
        public const int EntityKey = 14;
    }

    /// <summary>One row of the solutioncomponent table</summary>
    public sealed class SolutionComponent
    {
        public int Type { get; set; }

        public Guid ObjectId { get; set; }

        /// <summary>0 = with all subcomponents, 1 = without, 2 = shell only</summary>
        public int Behavior { get; set; }
    }

    /// <summary>The target solution and its publisher, as the environment has them</summary>
    public sealed class SolutionState
    {
        public bool Exists { get; set; }

        public Guid Id { get; set; }

        public bool IsManaged { get; set; }

        public string Description { get; set; }

        public string PublisherUniqueName { get; set; }

        public List<SolutionComponent> Components { get; set; } = new List<SolutionComponent>();
    }

    /// <summary>The publisher named by dist/schema.json</summary>
    public sealed class PublisherState
    {
        public bool Exists { get; set; }

        public Guid Id { get; set; }

        public string Prefix { get; set; }

        public int OptionPrefix { get; set; }
    }

    /// <summary>
    /// What the environment has, for the tables, choices and relationships the schema and its
    /// solution concern. Built by MetadataReader; the planner only reads it
    /// </summary>
    public sealed class EnvironmentSnapshot
    {
        public SolutionState Solution { get; set; } = new SolutionState();

        public PublisherState Publisher { get; set; } = new PublisherState();

        public Dictionary<string, TableDef> Tables { get; } = new Dictionary<string, TableDef>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, ChoiceDef> GlobalChoices { get; } = new Dictionary<string, ChoiceDef>(StringComparer.OrdinalIgnoreCase);

        /// <summary>One-to-many and many-to-many relationships of the tables in scope, by schema name</summary>
        public Dictionary<string, RelationshipDef> Relationships { get; } = new Dictionary<string, RelationshipDef>(StringComparer.OrdinalIgnoreCase);

        public HashSet<int> Languages { get; } = new HashSet<int>();

        public bool OrganizationAudit { get; set; } = true;

        /// <summary>Tables that can't be the target of a new lookup (CanBeReferenced false)</summary>
        public HashSet<string> NotReferenceable { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Tables that can't hold a new lookup (CanBeReferencing false)</summary>
        public HashSet<string> NotReferencing { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Tables that can't be in a many-to-many relationship (CanManyToMany false)</summary>
        public HashSet<string> NotManyToMany { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public TableDef Table(string logicalName) =>
            logicalName != null && Tables.TryGetValue(logicalName, out var table) ? table : null;

        /// <summary>True when the component, or its table with all subcomponents, is in the solution</summary>
        public bool InSolution(int type, Guid id, Guid tableId = default(Guid))
        {
            foreach (var c in Solution.Components)
            {
                if (c.ObjectId == id && c.Type == type) return true;
                if (tableId != Guid.Empty && c.ObjectId == tableId && c.Type == ComponentTypes.Entity && c.Behavior == 0) return true;
            }

            return false;
        }
    }
}
