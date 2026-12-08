using Microsoft.Xrm.Sdk.Messages;
using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System.Linq;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>The dev/test rule, deletes, the publish, failures and retries</summary>
    internal static class SafetyChecks
    {
        public static void Run()
        {
            Guard();
            Publish();
            Counts();
            Failures();
        }

        private static void Guard()
        {
            var settings = new Settings();
            Check(EnvironmentGuard.Decide(settings, null, null) == EnvironmentDecision.UnknownAddress, "an unknown address is refused");
            Check(EnvironmentGuard.Decide(settings, "https://org-prod.crm3.dynamics.com", "PROD") == EnvironmentDecision.Refused, "a PROD label is refused without asking");
            Check(EnvironmentGuard.Decide(settings, "https://dev.crm3.dynamics.com", "Dev") == EnvironmentDecision.Ask, "a new environment is asked about");
            settings.SetEnvironmentType("https://dev.crm3.dynamics.com/", "dev", true);
            Check(EnvironmentGuard.Decide(settings, "https://DEV.crm3.dynamics.com", null) == EnvironmentDecision.Allowed, "the answer is remembered by address");
            Check(!settings.AreDeletesAllowed("https://dev.crm3.dynamics.com"), "deletes are off until allowed");
            settings.SetDeletesAllowed("https://dev.crm3.dynamics.com/", true);
            Check(settings.AreDeletesAllowed("https://DEV.crm3.dynamics.com"), "allowing deletes is remembered by address");
        }

        private static void Publish()
        {
            var env = Env.Full();
            env.Push(Env.Schema("full.json"));
            var xml = env.Service.Log.Single(l => l.StartsWith("PublishXml"));
            Check(xml.Contains("<entities><entity>ft_finding</entity><entity>ft_request</entity><entity>ft_simulator</entity></entities>") && xml.Contains("<optionsets><optionset>ft_level</optionset></optionsets>"),
                "one publish with the tables and the choice touched, sorted\n      " + xml);
            Check(new Publisher().Xml() == null, "nothing touched, nothing published");
        }

        private static void Counts()
        {
            var env = Env.Full();
            var schema = Env.Schema("full.json");
            env.Push(schema);
            Table(schema, "ft_request").Columns.RemoveAll(c => c.LogicalName == "ft_counter");
            schema.Tables.RemoveAll(t => t.LogicalName == "ft_finding");
            schema.Relationships.RemoveAll(r => r.Referencing == "ft_finding" || r.Referenced == "ft_finding");
            Table(schema, "ft_request").Keys.Clear();
            var snapshot = env.Read(schema);
            var plan = SchemaPlanner.Plan(schema, snapshot);
            var checks = new DataChecks(env.Service, snapshot);
            env.Service.Counts["'ft_counter' operator='not-null'"] = 12;
            env.Service.Counts["ft_finding"] = -1;
            Check(checks.Describe(plan.Single(c => c.Kind == ChangeKind.DeleteColumn)) == "12 rows", "a column's rows are counted live");
            Check(checks.Describe(plan.Single(c => c.Kind == ChangeKind.DeleteTable)) == "50,000+ rows", "over the aggregate limit shows 50,000+");
            Check(plan.Where(c => c.IsDelete).All(c => !c.TickedByDefault), "no delete is ticked by default\n      " + Env.Show(plan.Where(c => c.State != ChangeState.Same)));
        }

        private static void Failures()
        {
            var env = Env.Full();
            env.Service.Fail = r => r is Microsoft.Xrm.Sdk.Messages.CreateEntityRequest c && c.Entity.SchemaName == "ft_Simulator" ? FakeService.Fault(-1, "Simulated failure") : null;
            var lines = env.Push(Env.Schema("full.json"));
            Check(lines.Single(l => l.Change.Path == "ft_simulator" && l.Change.Kind == ChangeKind.CreateTable).Outcome == "FAILED", "a failed create is reported");
            Check(lines.Where(l => l.Change.Table == "ft_simulator" && l.Change.Kind != ChangeKind.CreateTable).All(l => l.Outcome == "SKIPPED"), "what waits for it is skipped");
            Check(lines.Where(l => l.Change.Table == "ft_finding").Any(l => l.Outcome == "OK"), "the rest goes on");
            Check(lines.Single(l => l.Change.Path == "ft_simulator").Message.Contains("Simulated failure"), "the error is in the line");
            env.Service.Fail = r => null;
            var retry = env.Push(Env.Schema("full.json"));
            Check(retry.All(l => l.Outcome == "OK") && env.Plan(Env.Schema("full.json")).All(c => c.State == ChangeState.Same), "pushing again finishes the job");

            var busy = Env.Full();
            var first = true;
            busy.Service.Fail = r =>
            {
                if (!first || !(r is CreateOptionSetRequest)) return null;
                first = false;
                return FakeService.Fault(-1, "Cannot start another customization operation: another is in progress");
            };
            var busyLines = busy.Push(Env.Schema("full.json"));
            Check(busyLines.All(l => l.Outcome == "OK") && busy.Service.Log.Count(l => l.Contains("CreateOptionSet")) == 3, "busy with another customization: waits and tries again");
        }

        private static TableDef Table(SchemaModel s, string name) => s.Tables.Single(t => t.LogicalName == name);
    }
}
