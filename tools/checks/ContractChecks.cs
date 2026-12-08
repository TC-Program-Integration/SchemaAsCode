using SchemaAsCode.AppCode.Contract;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>dist/schema.json as the starter writes it: the shared fixtures, versions, broken files</summary>
    internal static class ContractChecks
    {
        public static void Run()
        {
            Check(Hash() == Fixture("HASH").Trim(), "the fixtures are the starter's (same hash as test/fixtures/schema/HASH)");

            var minimal = SchemaFile.Parse(Fixture("minimal.json"));
            Check(minimal.Problems.Count == 0, "minimal.json reads without problems: " + string.Join("; ", minimal.Problems));
            var m = minimal.Model;
            Check(m.Project.Prefix == "pidev" && m.Project.SolutionUniqueName == "MyProjectTables" && m.Project.Languages.SequenceEqual(new[] { 1033, 1036 }), "project, publisher and languages");
            var callback = m.Tables.Single();
            Check(callback.LogicalName == "pidev_callbackrequest" && callback.Primary.SchemaName == "pidev_Topic" && callback.Primary.Required == "required", "table and primary column");
            var priority = callback.Columns.Single(c => c.LogicalName == "pidev_priority");
            Check(priority.LocalOptions.Select(o => o.Value).SequenceEqual(new[] { 0, 1, 2 }) && priority.DefaultValue == 1, "local raw choice with its default");
            Check(callback.Columns.Single(c => c.LogicalName == "pidev_preferreddate").Behavior == "dateOnly", "date behavior");
            Check(m.Relationships.Single().Lookup.SchemaName == "pidev_Contact" && m.Relationships.Single().Referenced == "contact", "lookup read from its relationship");
            Check(callback.Display[1036] == "Demande de rappel", "French labels by language code");

            var full = SchemaFile.Parse(Fixture("full.json"));
            Check(full.Problems.Count == 0, "full.json reads without problems");
            var f = full.Model;
            Check(f.Choices.Single().Options.Select(o => o.Value).SequenceEqual(new[] { 123450000, 123450001, 123450003 }), "global choice values, written order");
            var request = f.Tables.Single(t => t.LogicalName == "ft_request");
            Check(request.Status.Active.Count == 2 && request.Status.Inactive.Count == 1 && request.Status.StateLabels[0][1036] == "Ouverte", "status reasons and state labels");
            Check(request.Keys.Single().Columns.SequenceEqual(new[] { "ft_number", "ft_simulatorid" }), "key columns");
            Check(request.EntitySetName == "ft_requestlist" && request.Activities, "table settings");
            Check(f.Relationships.Count(r => r.Kind == "customer") == 1 && f.Relationships.Single(r => r.Kind == "customer").AccountRelationship != null, "customer lookup with both relationships");
            Check(f.Relationships.Count(r => r.Kind == "manyToMany") == 2, "many-to-many relationships");
            Check(f.ExistingChoices.Single() == "ft_region" && f.ExistingTables.Single().LogicalName == "systemuser", "existing tables and choices");

            var newer = SchemaFile.Parse(Fixture("minimal.json").Replace("\"formatVersion\": 1", "\"formatVersion\": 2"));
            Check(newer.Problems.Single().Contains("Update Schema as Code"), "a newer format is refused");
            Check(SchemaFile.Parse("{ not json").Problems.Single().Contains("isn't valid JSON"), "broken JSON reported");
            Check(SchemaFile.Parse("{\"format\":\"other\"}").Problems.Single().Contains("isn't a Schema as Code file"), "another JSON file reported");
        }

        /// <summary>sha256 of minimal.json then full.json, line endings normalized, as the starter computes it</summary>
        private static string Hash()
        {
            using (var sha = SHA256.Create())
            {
                var text = Fixture("minimal.json").Replace("\r\n", "\n") + Fixture("full.json").Replace("\r\n", "\n");
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));
            }
        }
    }
}
