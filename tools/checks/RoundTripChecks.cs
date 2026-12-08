using SchemaAsCode.AppCode.Planning;
using System.Linq;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>Push a whole schema into an empty environment, read it back, plan again: nothing left to do</summary>
    internal static class RoundTripChecks
    {
        public static void Run()
        {
            foreach (var fixture in new[] { "minimal.json", "full.json" })
            {
                var env = fixture == "full.json" ? Env.Full() : Env.Minimal();
                var schema = Env.Schema(fixture);
                var first = env.Plan(schema);
                Check(first.All(c => c.State == ChangeState.Ready), $"{fixture}: everything is ready in an empty environment\n      {Env.Show(first.Where(c => c.State != ChangeState.Ready))}");
                Check(first.All(c => c.TickedByDefault), $"{fixture}: everything is ticked by default");
                Check(first.Any(c => c.Kind == ChangeKind.CreateSolution), $"{fixture}: the solution is created first");

                var lines = env.Push(schema);
                var failed = lines.Where(l => l.Outcome != "OK").ToList();
                Check(failed.Count == 0, $"{fixture}: every change applied\n      {string.Join("\n      ", failed.Select(l => $"{l.Outcome} {l.Change.Kind} {l.Change.Path}: {l.Message}"))}");
                Check(env.Service.Log.Count(l => l.StartsWith("PublishXml")) == 1, $"{fixture}: published once");

                var again = env.Plan(schema);
                var left = again.Where(c => c.State != ChangeState.Same).ToList();
                Check(left.Count == 0, $"{fixture}: read back, everything is the same\n      {Env.Show(left)}");
            }
        }
    }
}
