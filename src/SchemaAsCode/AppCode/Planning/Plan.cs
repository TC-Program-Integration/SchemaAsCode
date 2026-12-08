using SchemaAsCode.AppCode.Model;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>What every part of the planner shares: the two sides and the changes found so far</summary>
    internal sealed class Plan
    {
        public Plan(SchemaModel schema, EnvironmentSnapshot environment)
        {
            Schema = schema;
            Environment = environment;
            Languages = schema.Project.Languages.Count > 0 ? schema.Project.Languages : new List<int> { 1033, 1036 };
        }

        public SchemaModel Schema { get; }

        public EnvironmentSnapshot Environment { get; }

        public IReadOnlyList<int> Languages { get; }

        public List<SchemaChange> Changes { get; } = new List<SchemaChange>();

        public string Prefix => Schema.Project.Prefix;

        /// <summary>Id of the change that creates or adopts the solution, when one is needed</summary>
        public string SolutionPrerequisite { get; set; }

        /// <summary>Deletes are offered only once the solution is known to be this project's</summary>
        public bool DeletesAllowed { get; set; } = true;

        public string DeletesRefusedBecause { get; set; }

        public SchemaChange New(ChangeKind kind, string table, string path, string name) =>
            new SchemaChange { Kind = kind, State = ChangeState.Ready, Table = table, Path = path, Name = name };

        public SchemaChange Add(SchemaChange change)
        {
            if (SolutionPrerequisite != null && change.Kind != ChangeKind.CreateSolution && change.Kind != ChangeKind.ClaimSolution)
                change.Prerequisites.Add(SolutionPrerequisite);
            Changes.Add(change);
            return change;
        }

        public SchemaChange Find(string id) => Changes.FirstOrDefault(c => c.Id == id);

        /// <summary>True when the name carries the project's prefix ("contoso_…")</summary>
        public bool OwnsName(string name) =>
            name != null && name.StartsWith(Prefix + "_", System.StringComparison.OrdinalIgnoreCase);
    }
}
