using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SchemaChecks
{
    /// <summary>
    /// Checks of Schema as Code without Dataverse: the contract, the planner, the requests, the
    /// applier against a fake environment (round trip included), deletes and the dev/test rule.
    ///   dotnet run --project tools/checks
    /// </summary>
    internal static class Checks
    {
        private static int failures;
        private static int passes;

        [STAThread]
        public static int Main()
        {
            // A failure must fail its check with a stack trace, never open a modal dialog that blocks a headless run
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ContractChecks.Run();
            PlannerChecks.Run();
            RoundTripChecks.Run();
            SafetyChecks.Run();
            CliWorkflowChecks.Run();
            UiChecks.Run();
            LogoChecks.Run();
            Console.WriteLine(failures == 0 ? $"ALL PASSED ({passes} checks)" : $"{failures} FAILED, {passes} passed");
            return failures == 0 ? 0 : 1;
        }

        public static void Check(bool ok, string what)
        {
            if (ok) passes++;
            else failures++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {(ok ? what.Split('\n')[0] : what.TrimEnd())}");
        }

        /// <summary>A file of tools/checks/fixtures (copied from the starter's test/fixtures/schema)</summary>
        public static string Fixture(string name)
        {
            for (var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); dir != null; dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "fixtures", name);
                if (File.Exists(path)) return File.ReadAllText(path);
                path = Path.Combine(dir.FullName, "tools", "checks", "fixtures", name);
                if (File.Exists(path)) return File.ReadAllText(path);
            }

            throw new FileNotFoundException($"fixtures/{name} not found");
        }

        public static string Lines(System.Collections.Generic.IEnumerable<object> items) => string.Join("; ", items.Select(i => i.ToString()));
    }
}
