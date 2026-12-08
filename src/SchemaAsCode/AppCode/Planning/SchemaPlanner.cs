using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>
    /// Compares dist/schema.json with the environment and lists every change, with its state.
    /// Pure: no call to Dataverse, so every rule is checked without one
    /// </summary>
    public static class SchemaPlanner
    {
        public static List<SchemaChange> Plan(SchemaModel schema, EnvironmentSnapshot environment)
        {
            var plan = new Plan(schema, environment);
            if (!PlanSolution(plan)) return Finish(plan);
            foreach (var choice in schema.Choices) ChoicePlanner.Plan(plan, choice);
            foreach (var table in schema.Tables) TablePlanner.Plan(plan, table);
            foreach (var relationship in schema.Relationships) RelationshipPlanner.Plan(plan, relationship);
            foreach (var table in schema.Tables) TablePlanner.PlanKeys(plan, table);
            DeletePlanner.Plan(plan);
            return Finish(plan);
        }

        /// <summary>The publisher, the solution and whether it is this project's. False when nothing else can be planned</summary>
        private static bool PlanSolution(Plan plan)
        {
            var project = plan.Schema.Project;
            var env = plan.Environment;
            var solution = plan.New(ChangeKind.CreateSolution, null, $"solution:{project.SolutionUniqueName}", project.SolutionUniqueName);
            if (!env.Publisher.Exists)
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"The publisher \"{project.PublisherUniqueName}\" doesn't exist here. Ask an administrator to create it (prefix {project.Prefix}, option prefix {project.OptionPrefix}): this tool never creates publishers.";
                plan.Changes.Add(solution);
                return false;
            }

            if (!string.Equals(env.Publisher.Prefix, project.Prefix, StringComparison.OrdinalIgnoreCase) || env.Publisher.OptionPrefix != project.OptionPrefix)
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"The publisher \"{project.PublisherUniqueName}\" has prefix {env.Publisher.Prefix} and option prefix {env.Publisher.OptionPrefix} here, but flows/solution.json says {project.Prefix} and {project.OptionPrefix}. Fix flows/solution.json.";
                plan.Changes.Add(solution);
                return false;
            }

            var missing = project.Languages.Where(l => !env.Languages.Contains(l)).ToList();
            if (missing.Count > 0)
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"Language {string.Join(", ", missing)} isn't enabled in this environment, so its labels would be lost. Ask an administrator to enable it (Settings > Languages).";
                plan.Changes.Add(solution);
                return false;
            }

            if (!env.Solution.Exists)
            {
                solution.Fields.Add(new FieldChange("solution", null, $"{project.SolutionUniqueName} (publisher {project.PublisherUniqueName})"));
                solution.Desired = project;
                plan.Changes.Add(solution);
                plan.SolutionPrerequisite = solution.Id;
                return true;
            }

            if (env.Solution.IsManaged)
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"{project.SolutionUniqueName} is a managed solution here: this environment receives managed imports. Push to development and move a managed solution instead.";
                plan.Changes.Add(solution);
                return false;
            }

            if (!string.Equals(env.Solution.PublisherUniqueName, project.PublisherUniqueName, StringComparison.OrdinalIgnoreCase))
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"The solution {project.SolutionUniqueName} belongs to the publisher {env.Solution.PublisherUniqueName}, not {project.PublisherUniqueName}.";
                plan.Changes.Add(solution);
                return false;
            }

            var description = env.Solution.Description ?? string.Empty;
            var line = description.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Schema as Code:", StringComparison.Ordinal));
            if (line != null && line != project.OwnershipLine)
            {
                solution.State = ChangeState.Blocked;
                solution.Note = $"The solution {project.SolutionUniqueName} belongs to another schema (\"{line}\"); this one is \"{project.OwnershipLine}\". One solution, one schema.";
                plan.Changes.Add(solution);
                return false;
            }

            if (line == null)
            {
                var claim = plan.New(ChangeKind.ClaimSolution, null, $"solution:{project.SolutionUniqueName}", project.SolutionUniqueName);
                claim.State = ChangeState.NeedsConfirmation;
                claim.Note = "The solution existed before this tool. Confirm it belongs to this schema to allow deletes: its description gets the line \"" + project.OwnershipLine + "\".";
                claim.Fields.Add(new FieldChange("description", null, project.OwnershipLine));
                claim.Desired = project;
                plan.Changes.Add(claim);
                plan.DeletesAllowed = false;
                plan.DeletesRefusedBecause = "Deletes wait until the solution is confirmed as this schema's (tick \"" + project.SolutionUniqueName + "\").";
            }

            return true;
        }

        /// <summary>Propagates states through prerequisites and decides what is ticked by default</summary>
        private static List<SchemaChange> Finish(Plan plan)
        {
            var byId = plan.Changes.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var change in plan.Changes.Where(c => c.CanTick))
                {
                    var blocker = change.Prerequisites.Select(p => byId.TryGetValue(p, out var c) ? c : null)
                        .FirstOrDefault(p => p != null && (p.State == ChangeState.Blocked || p.State == ChangeState.Invalid));
                    if (blocker == null) continue;
                    change.State = ChangeState.Blocked;
                    change.Note = $"Waits for {blocker.Name}: {blocker.Note}";
                    changed = true;
                }
            }

            // Adopting a component is a decision: never ticked by default, nor what waits for it
            foreach (var change in plan.Changes)
            {
                change.TickedByDefault = change.State == ChangeState.Ready && change.Kind != ChangeKind.Adopt && change.Prerequisites
                    .Select(p => byId.TryGetValue(p, out var c) ? c : null)
                    .All(p => p == null || (p.State == ChangeState.Ready && p.Kind != ChangeKind.Adopt) || p.State == ChangeState.Same);
            }

            return plan.Changes
                .OrderBy(c => c.State == ChangeState.Same ? 1 : 0)
                .ThenBy(c => c.Table ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.Kind)
                .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
