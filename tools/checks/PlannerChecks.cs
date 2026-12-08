using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.Linq;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>One change at a time on a pushed schema: what the planner proposes, and what it refuses</summary>
    internal static class PlannerChecks
    {
        public static void Run()
        {
            Scenario("a label change is one update with its field", s => Column(s, "ft_request", "ft_duedate").Display[1033] = "Due on",
                plan => Only(plan, ChangeKind.UpdateColumn, "ft_request/ft_duedate", ChangeState.Ready) && plan.Single(c => c.State != ChangeState.Same).Fields.Single().Field == "name");
            Scenario("a longer text is an update", s => Column(s, "ft_request", "ft_contactemail").MaxLength = 300,
                plan => Only(plan, ChangeKind.UpdateColumn, "ft_request/ft_contactemail", ChangeState.Ready));
            Scenario("a type change is blocked with its remedy", s => Column(s, "ft_request", "ft_ratio").Type = "decimal",
                plan => Only(plan, ChangeKind.UpdateColumn, "ft_request/ft_ratio", ChangeState.Blocked) && Note(plan, "ft_request/ft_ratio").Contains("type can't change"));
            Scenario("a change of case in a name is blocked", s => Column(s, "ft_request", "ft_duedate").SchemaName = "ft_Duedate",
                plan => Only(plan, ChangeKind.UpdateColumn, "ft_request/ft_duedate", ChangeState.Blocked));
            Scenario("a new option, a new label and a new order", s =>
                {
                    var level = s.Choices.Single();
                    level.Options.Add(new OptionDef { Value = 123450004, Label = Labels.Of(Pair(1033, "Level E"), Pair(1036, "Niveau E")) });
                    level.Options[0].Label[1033] = "Level A+";
                    level.Options.Reverse();
                },
                plan => Has(plan, ChangeKind.AddOption, ChangeState.Ready) && Has(plan, ChangeKind.UpdateOption, ChangeState.Ready) && Has(plan, ChangeKind.ReorderOptions, ChangeState.Ready),
                push: true);
            Scenario("a new status reason", s => Table(s, "ft_request").Status.Active.Add(new OptionDef { Value = 123450009, Label = Labels.Of(Pair(1033, "Paused"), Pair(1036, "En pause")) }),
                plan => Only(plan, ChangeKind.AddStatusReason, "status:ft_request/statuscode/0/123450009", ChangeState.Ready), push: true);
            Scenario("other key columns recreate the key, after confirmation", s => Table(s, "ft_request").Keys.Single().Columns.RemoveAt(1),
                plan => Only(plan, ChangeKind.RecreateKey, "ft_request/key:ft_request_number", ChangeState.NeedsConfirmation), push: true, tick: c => c.Kind == ChangeKind.RecreateKey);
            Scenario("a key's new name is blocked", s => Table(s, "ft_request").Keys.Single().Display[1033] = "Other",
                plan => Only(plan, ChangeKind.RecreateKey, "ft_request/key:ft_request_number", ChangeState.Blocked));
            Scenario("user-local to date-only needs confirmation", s => { var c = Column(s, "ft_request", "ft_seenon"); c.Behavior = "dateOnly"; c.DateFormat = "date"; },
                plan => Has(plan, ChangeKind.ChangeDateBehavior, ChangeState.NeedsConfirmation), push: true, tick: c => c.Kind == ChangeKind.ChangeDateBehavior);
            Scenario("date-only back to user-local is blocked", s => { var c = Column(s, "ft_request", "ft_duedate"); c.Behavior = "userLocal"; c.DateFormat = "dateTime"; },
                plan => Has(plan, ChangeKind.UpdateColumn, ChangeState.Blocked));
            Scenario("a column removed from the files is offered for deletion, unticked", s => Table(s, "ft_request").Columns.RemoveAll(c => c.LogicalName == "ft_counter"),
                plan => Only(plan, ChangeKind.DeleteColumn, "ft_request/ft_counter", ChangeState.DeleteCandidate) && !plan.Single(c => c.Kind == ChangeKind.DeleteColumn).TickedByDefault,
                push: true, tick: c => c.Kind == ChangeKind.DeleteColumn);
            Scenario("a renamed column: create the new one, the old one's delete waits", s =>
                {
                    var counter = Column(s, "ft_request", "ft_counter");
                    counter.Previously = "ft_Counter";
                    counter.SchemaName = "ft_Count";
                    counter.LogicalName = "ft_count";
                },
                plan => Has(plan, ChangeKind.CreateColumn, ChangeState.Ready) && plan.Single(c => c.Kind == ChangeKind.DeleteColumn).State == ChangeState.Blocked
                        && plan.Single(c => c.Kind == ChangeKind.DeleteColumn).PairedWith == "CreateColumn:ft_request/ft_count");
            Scenario("a table's notes can't be turned off", s => Table(s, "ft_simulator").Notes = false,
                plan => Only(plan, ChangeKind.UpdateTable, "ft_simulator", ChangeState.Blocked));
            Scenario("a lookup's new target is blocked", s => s.Relationships.Single(r => r.SchemaName == "ft_finding_request_findingid").Referenced = "ft_simulator",
                plan => Has(plan, ChangeKind.UpdateColumn, ChangeState.Blocked));
            Scenario("a cascade change is a relationship update", s => s.Relationships.Single(r => r.SchemaName == "ft_finding_request_findingid").Cascade = "restrict",
                plan => Only(plan, ChangeKind.UpdateRelationship, "rel:ft_finding_request_findingid", ChangeState.Ready), push: true);

            Searchable();
            Environments();
        }

        /// <summary>Searchable: Dataverse decides it for files and images; it is only ever changed for the other types</summary>
        private static void Searchable()
        {
            var schema = Env.Schema("full.json");
            Check(!Column(schema, "ft_request", "ft_sladocument").Searchable && !Column(schema, "ft_simulator", "ft_picture").Searchable && Column(schema, "ft_request", "ft_contactemail").Searchable,
                "fixture: the file and image columns want searchable false, the text column wants true");

            // Older projects ask for searchable on a file or an image: set explicitly here, Dataverse still decides it.
            // The environment as Dataverse reports it: not searchable, whatever the file says
            var file = NotSearchable("ft_request", "ft_sladocument", Asking("ft_request", "ft_sladocument"));
            Check(file.All(c => c.State == ChangeState.Same), $"a file column that is not searchable here, but wanted so, is not offered a change\n      {Env.Show(file.Where(c => c.State != ChangeState.Same))}");
            var image = NotSearchable("ft_simulator", "ft_picture", Asking("ft_simulator", "ft_picture"));
            Check(image.All(c => c.State == ChangeState.Same), $"an image column that is not searchable here, but wanted so, is not offered a change\n      {Env.Show(image.Where(c => c.State != ChangeState.Same))}");
            var text = NotSearchable("ft_request", "ft_contactemail", Env.Schema("full.json"));
            Check(Only(text, ChangeKind.UpdateColumn, "ft_request/ft_contactemail", ChangeState.Ready) && text.Single(c => c.State != ChangeState.Same).Fields.Single().Field == "searchable",
                "a text column that is not searchable here, but wanted so, is still an update");

            // The starter's defaults as they are: a file or an image column not wanted searchable, not searchable here, is the same
            var fixtureFile = NotSearchable("ft_request", "ft_sladocument", Env.Schema("full.json"));
            var fixtureImage = NotSearchable("ft_simulator", "ft_picture", Env.Schema("full.json"));
            Check(fixtureFile.All(c => c.State == ChangeState.Same) && fixtureImage.All(c => c.State == ChangeState.Same),
                $"the fixture as is: a file or image column not wanted searchable and not searchable here is the same\n      {Env.Show(fixtureFile.Concat(fixtureImage).Where(c => c.State != ChangeState.Same))}");

            // What the requests send: searchable is left out for a file or an image, and sent for the other types
            Check(AttributeBuilder.Build(Column(schema, "ft_request", "ft_sladocument")).IsValidForAdvancedFind == null
                && AttributeBuilder.Build(Column(schema, "ft_simulator", "ft_picture")).IsValidForAdvancedFind == null,
                "a new file or image column is created without searchable");
            Check(AttributeBuilder.Build(Column(schema, "ft_request", "ft_contactemail")).IsValidForAdvancedFind.Value,
                "a new text column is created searchable when the file says so");

            var env = Env.Full();
            env.Push(schema);
            var edited = Env.Schema("full.json");
            Column(edited, "ft_request", "ft_sladocument").Display[1033] = "SLA doc";
            Column(edited, "ft_request", "ft_contactemail").MaxLength = 300;
            var changes = env.Plan(edited);
            var fileUpdate = UpdateRequest(env, changes.Single(c => c.Path == "ft_request/ft_sladocument"));
            Check(fileUpdate.Attribute.IsValidForAdvancedFind == null, "an update of a file column does not send searchable");
            var textUpdate = UpdateRequest(env, changes.Single(c => c.Path == "ft_request/ft_contactemail"));
            Check(textUpdate.Attribute.IsValidForAdvancedFind != null && textUpdate.Attribute.IsValidForAdvancedFind.Value, "an update of a text column sends searchable");
        }

        /// <summary>The full environment, with one column reported as not searchable, planned against the given schema</summary>
        private static List<SchemaChange> NotSearchable(string table, string column, SchemaModel wanted)
        {
            var env = Env.Full();
            env.Push(Env.Schema("full.json"));
            env.Service.Entities[table].Attributes.Single(a => a.LogicalName == column).IsValidForAdvancedFind = new BooleanManagedProperty(false);
            return env.Plan(wanted);
        }

        /// <summary>The fixture, with one file or image column asking for searchable, as older projects do</summary>
        private static SchemaModel Asking(string table, string column)
        {
            var schema = Env.Schema("full.json");
            Column(schema, table, column).Searchable = true;
            return schema;
        }

        /// <summary>The attribute request an update of this column sends, built as the applier builds it</summary>
        private static UpdateAttributeRequest UpdateRequest(Env env, SchemaChange change) =>
            UpdateBuilder.Build(change, env.Service.Execute(UpdateBuilder.Retrieve(change)), "FullTest").OfType<UpdateAttributeRequest>().Single();

        /// <summary>Pushes full.json, applies <paramref name="edit"/> to the model, plans, checks; then optionally pushes and expects all Same</summary>
        private static void Scenario(string name, Action<SchemaModel> edit, Func<List<SchemaChange>, bool> expect, bool push = false, Func<SchemaChange, bool> tick = null)
        {
            var env = Env.Full();
            env.Push(Env.Schema("full.json"));
            var schema = Env.Schema("full.json");
            edit(schema);
            var plan = env.Plan(schema);
            Check(expect(plan), $"{name}\n      {Env.Show(plan.Where(c => c.State != ChangeState.Same))}");
            if (!push) return;
            var failed = env.Push(schema, tick).Where(l => l.Outcome != "OK").ToList();
            var left = env.Plan(schema).Where(c => c.State != ChangeState.Same).ToList();
            Check(failed.Count == 0 && left.Count == 0, $"{name}: pushed, then all same\n      {string.Join("\n      ", failed.Select(l => $"{l.Outcome} {l.Change.Path}: {l.Message}"))}\n      {Env.Show(left)}");
        }

        /// <summary>Environments that can't take the schema at all</summary>
        private static void Environments()
        {
            var schema = Env.Schema("full.json");
            var noPublisher = new Env("SomeoneElse", "ft", 12345).Plan(schema);
            Check(noPublisher.Count == 1 && noPublisher[0].State == ChangeState.Blocked && noPublisher[0].Note.Contains("never creates publishers"), "a missing publisher blocks everything");
            var otherPrefix = new Env("FullTestPublisher", "xx", 12345).Plan(schema);
            Check(otherPrefix.Single().Note.Contains("Fix flows/solution.json"), "a publisher with another prefix blocks everything");

            var noFrench = Env.Full();
            noFrench.Service.Languages.Remove(1036);
            Check(noFrench.Plan(schema).Single().Note.Contains("1036"), "French not enabled blocks everything");

            var managed = Env.Full();
            managed.Service.AddSolution("FullTest", managed: true);
            Check(managed.Plan(schema).Single().Note.Contains("managed imports"), "a managed copy of the solution refuses the environment");

            var otherOwner = Env.Full();
            otherOwner.Service.AddSolution("FullTest", "Schema as Code: someone (00000000-0000-0000-0000-000000000001)");
            Check(otherOwner.Plan(schema).Single().Note.Contains("One solution, one schema"), "a solution of another schema is refused");

            var byHand = Env.Full();
            byHand.Service.AddSolution("FullTest", "Made by hand");
            byHand.Push(schema);
            var unclaimed = Env.Schema("full.json");
            Table(unclaimed, "ft_request").Columns.RemoveAll(c => c.LogicalName == "ft_counter");
            var plan = byHand.Plan(unclaimed);
            Check(plan.Single(c => c.Kind == ChangeKind.ClaimSolution).State == ChangeState.NeedsConfirmation && plan.Single(c => c.Kind == ChangeKind.DeleteColumn).State == ChangeState.Blocked,
                "a solution made by hand: deletes wait until it is claimed");

            var shared = Env.Full();
            shared.Push(schema);
            shared.Service.AddSolution("Other");
            var details = shared.Service.Entities["ft_request"].Attributes.Single(a => a.LogicalName == "ft_details");
            shared.Service.AddComponent("Other", ComponentTypes.Attribute, details.MetadataId.Value);
            var removed = Env.Schema("full.json");
            Table(removed, "ft_request").Columns.RemoveAll(c => c.LogicalName == "ft_details");
            Check(shared.Plan(removed).Single(c => c.State != ChangeState.Same).Kind == ChangeKind.RemoveFromSolution, "a column also in another solution is only taken out of this one");

            var managedColumn = Env.Full();
            managedColumn.Push(schema);
            Reflect.Set(managedColumn.Service.Entities["ft_request"].Attributes.Single(a => a.LogicalName == "ft_duedate"), "IsManaged", true);
            var relabel = Env.Schema("full.json");
            Column(relabel, "ft_request", "ft_duedate").Display[1033] = "Due on";
            Check(managedColumn.Plan(relabel).Any(c => c.Kind == ChangeKind.Adopt && c.State == ChangeState.Blocked && c.Note.Contains("managed")), "a managed column is blocked");

            // A table made by hand, outside the solution (its columns follow it: a table with all subcomponents)
            var handMade = Env.Full();
            handMade.Push(schema);
            handMade.Service.AddEntity(new EntityMetadata { SchemaName = "ft_Gadget", OwnershipType = OwnershipTypes.UserOwned, DisplayName = new Microsoft.Xrm.Sdk.Label("Gadget", 1033) },
                new StringAttributeMetadata { SchemaName = "ft_GadgetName", MaxLength = 100 });
            var adopting = Env.Schema("full.json");
            var gadget = Table(adopting, "ft_finding");
            adopting.Tables.Add(new TableDef
            {
                SchemaName = "ft_Gadget", LogicalName = "ft_gadget", EntitySetName = "ft_gadgets", PrimaryId = "ft_gadgetid", Ownership = "user",
                Display = Labels.Of(Pair(1033, "Gadget"), Pair(1036, "Gadget")),
                Primary = new ColumnDef { SchemaName = "ft_GadgetName", LogicalName = "ft_gadgetname", Type = "text", MaxLength = 100, Format = "text" }
            });
            var adoptPlan = handMade.Plan(adopting);
            var adopts = adoptPlan.Where(c => c.Kind == ChangeKind.Adopt).ToList();
            Check(adopts.Any(c => c.Path == "ft_gadget") && adopts.All(c => c.State == ChangeState.Ready && !c.TickedByDefault) && adoptPlan.Where(c => c.Table == "ft_gadget").All(c => !c.TickedByDefault),
                $"a table made outside the solution is adopted, never by default, nor what waits for it\n      {Env.Show(adoptPlan.Where(c => c.State != ChangeState.Same))}");
            var adopted = handMade.Push(adopting, c => c.Table == "ft_gadget");
            Check(adopted.All(l => l.Outcome == "OK") && handMade.Plan(adopting).All(c => c.State == ChangeState.Same), "once adopted and updated, everything is the same");
            Check(gadget != null, "fixture table found");
        }

        private static TableDef Table(SchemaModel s, string name) => s.Tables.Single(t => t.LogicalName == name);

        private static ColumnDef Column(SchemaModel s, string table, string name) => Table(s, table).Columns.Single(c => c.LogicalName == name);

        private static KeyValuePair<int, string> Pair(int lcid, string text) => new KeyValuePair<int, string>(lcid, text);

        /// <summary>Exactly one change isn't Same, and it is this one</summary>
        private static bool Only(List<SchemaChange> plan, ChangeKind kind, string path, ChangeState state)
        {
            var changes = plan.Where(c => c.State != ChangeState.Same).ToList();
            return changes.Count == 1 && changes[0].Kind == kind && changes[0].Path == path && changes[0].State == state;
        }

        private static bool Has(List<SchemaChange> plan, ChangeKind kind, ChangeState state) => plan.Any(c => c.Kind == kind && c.State == state);

        private static string Note(List<SchemaChange> plan, string path) => plan.First(c => c.Path == path && c.State != ChangeState.Same).Note ?? string.Empty;
    }
}
