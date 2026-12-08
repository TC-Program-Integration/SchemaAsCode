using SchemaAsCode.AppCode.Model;
using System;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>
    /// Whether the tool may change a component the environment already has: not managed,
    /// customizable, and in the solution (or adopted into it first)
    /// </summary>
    internal static class Ownership
    {
        /// <summary>
        /// Null when the component can be changed as it is. Otherwise the Adopt change it waits for
        /// (added to the plan), or a Blocked change explaining why it can't be changed
        /// </summary>
        public static SchemaChange Check(Plan plan, EnvironmentFacts facts, int componentType, Guid tableId, string table, string path, string name)
        {
            if (facts == null) return null;
            if (facts.IsManaged || !facts.IsCustomizable)
            {
                var blocked = plan.New(ChangeKind.Adopt, table, path, name);
                blocked.State = ChangeState.Blocked;
                blocked.Note = facts.IsManaged
                    ? $"{name} is managed{Where(facts)}: change it in the project that owns it."
                    : $"{name} can't be customized.";
                return plan.Add(blocked);
            }

            if (plan.Environment.InSolution(componentType, facts.MetadataId, tableId)) return null;

            var adopt = plan.New(ChangeKind.Adopt, table, path, name);
            adopt.State = ChangeState.Ready;
            adopt.Desired = new AdoptTarget { ComponentType = componentType, ObjectId = facts.MetadataId };
            adopt.Signature = string.Join(",", facts.Solutions);
            adopt.Note = facts.Solutions.Count == 0
                ? $"{name} exists here but isn't in {plan.Schema.Project.SolutionUniqueName} (it was made outside any solution). Adopting adds it."
                : $"{name} exists here in {string.Join(", ", facts.Solutions)}, not in {plan.Schema.Project.SolutionUniqueName}. Adopting adds it; it stays in the others.";
            adopt.Fields.Add(new FieldChange("solution", facts.Solutions.Count == 0 ? null : string.Join(", ", facts.Solutions), plan.Schema.Project.SolutionUniqueName));
            return plan.Add(adopt);
        }

        private static string Where(EnvironmentFacts facts) =>
            facts.Solutions.Count == 0 ? string.Empty : $" (in {string.Join(", ", facts.Solutions.Take(3))})";
    }

    /// <summary>The component an Adopt or RemoveFromSolution change concerns</summary>
    public sealed class AdoptTarget
    {
        public int ComponentType { get; set; }

        public Guid ObjectId { get; set; }
    }
}
