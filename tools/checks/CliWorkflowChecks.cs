using McTools.Xrm.Connection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SchemaAsCode;
using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using XrmToolBox.Extensibility.Interfaces;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    internal sealed class TestCliInteraction : ICliInteraction
    {
        public bool NonInteractive { get; set; }
        public bool AutoConfirm { get; set; }
        public bool IsInputRedirected { get; set; }
        public CliOutputFormat OutputFormat { get; set; } = CliOutputFormat.Table;
        public TextReader Input { get; set; } = new StringReader(string.Empty);
        public TextWriter Output { get; set; } = new StringWriter();
        public TextWriter Error { get; set; } = new StringWriter();

        public List<string> Notices { get; } = new List<string>();
        public List<object> Objects { get; } = new List<object>();
        public List<string> ConfirmWithTextExpected { get; } = new List<string>();
        public Func<string, string, bool> OnConfirm { get; set; }
        public Func<string, bool> OnConfirmWithText { get; set; }

        public void WriteNotice(CliNoticeSeverity severity, string message) => Notices.Add($"{severity}:{message}");
        public void WritePanel(string title, string content) { }
        public void WriteTable(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows) { }
        public void WriteDiff(string title, string oldText, string newText, string oldLabel = "environment", string newLabel = "local") { }
        public void WriteObject(object jsonPayload, IEnumerable<KeyValuePair<string, string>> tableFields = null)
        {
            Objects.Add(jsonPayload);
            Output.WriteLine(JsonConvert.SerializeObject(jsonPayload));
        }
        public void ReportProgress(string message, int? percent = null) { }
        public string PromptText(string prompt, string defaultValue = null, bool required = false) => defaultValue;
        public string PromptSecret(string prompt) => null;

        public bool Confirm(string title, string message, IEnumerable<string> details = null, string confirmLabel = null, string cancelLabel = null, bool defaultValue = false)
            => OnConfirm != null ? OnConfirm(title, message) : AutoConfirm;

        public bool ConfirmWithText(string title, string message, string expectedText, IEnumerable<string> details = null, string warning = null)
        {
            ConfirmWithTextExpected.Add(expectedText);
            if (string.IsNullOrWhiteSpace(expectedText)) return false;
            return OnConfirmWithText != null && OnConfirmWithText(expectedText);
        }

        public bool ConfirmList(string title, string message, IEnumerable<string> items, string warning = null, string confirmLabel = null)
            => AutoConfirm;

        public CliSelection<T> SelectOne<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices, int? defaultIndex = null)
        {
            if (NonInteractive && !defaultIndex.HasValue) throw new InvalidOperationException("Non-interactive prompt blocked.");
            var idx = defaultIndex ?? 0;
            return new CliSelection<T> { SelectedIndex = idx, Value = choices[idx].Value };
        }

        public CliMultiSelection<T> SelectMany<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices)
        {
            var selected = new List<T>();
            var indices = new List<int>();
            for (var i = 0; i < choices.Count; i++)
            {
                if (!choices[i].Disabled && choices[i].IsSelected)
                {
                    selected.Add(choices[i].Value);
                    indices.Add(i);
                }
            }
            return new CliMultiSelection<T> { SelectedIndices = indices, Values = selected };
        }
    }

    internal static class CliWorkflowChecks
    {
        public static void Run()
        {
            var settingsFile = Path.Combine(Path.GetTempPath(), "schema-cli-settings-" + Guid.NewGuid().ToString("N") + ".xml");
            var repo = Path.Combine(Path.GetTempPath(), "schema-cli-repo-" + Guid.NewGuid().ToString("N"));
            Settings.FileOverride = settingsFile;
            try
            {
                Directory.CreateDirectory(Path.Combine(repo, "dist"));
                File.WriteAllText(Path.Combine(repo, "dist", "schema.json"), Fixture("minimal.json"));

                // 1. Short flags (-r) + JSON output work cleanly
                var validateUi = new TestCliInteraction { NonInteractive = true, OutputFormat = CliOutputFormat.Json };
                var validateCtx = new CliExecutionContext
                {
                    Command = "validate",
                    JsonOutput = true,
                    NonInteractive = true,
                    OutputFormat = CliOutputFormat.Json,
                    Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo },
                    Interaction = validateUi
                };
                var vCode = SchemaAsCodeCliWorkflow.ExecuteAsync(validateCtx, CancellationToken.None).GetAwaiter().GetResult();
                var vJson = JObject.Parse(((StringWriter)validateUi.Output).ToString());
                Check(vCode == 0 && (vJson["Valid"]?.Value<bool>() ?? false), "CLI validate accepts -r and emits Valid JSON");

                // 2. Missing repo error is caught cleanly and returns exit 1 with JSON error
                var badUi = new TestCliInteraction { NonInteractive = true, OutputFormat = CliOutputFormat.Json };
                var badCtx = new CliExecutionContext
                {
                    Command = "validate",
                    JsonOutput = true,
                    NonInteractive = true,
                    OutputFormat = CliOutputFormat.Json,
                    Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["repo"] = Path.Combine(repo, "missing") },
                    Interaction = badUi
                };
                var badCode = SchemaAsCodeCliWorkflow.ExecuteAsync(badCtx, CancellationToken.None).GetAwaiter().GetResult();
                var badJson = JObject.Parse(((StringWriter)badUi.Output).ToString());
                Check(badCode == 1 && !string.IsNullOrEmpty(badJson["Error"]?.ToString()), "CLI validate catches missing repo without throwing");

                // 3. Unknown environment under --non-interactive fails closed (exit 5) without crashing SelectOne
                var env = Env.Minimal();
                var detail = new ConnectionDetail(true)
                {
                    ConnectionName = "   ",
                    OrganizationFriendlyName = "MinimalDev",
                    WebApplicationUrl = "https://minimal-dev.crm3.dynamics.com"
                };
                var blockUi = new TestCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
                var blockCtx = new CliExecutionContext
                {
                    Command = "push",
                    Service = env.Service,
                    ConnectionDetail = detail,
                    JsonOutput = true,
                    NonInteractive = true,
                    AutoConfirm = true,
                    OutputFormat = CliOutputFormat.Json,
                    Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo },
                    Interaction = blockUi
                };
                var blockCode = SchemaAsCodeCliWorkflow.ExecuteAsync(blockCtx, CancellationToken.None).GetAwaiter().GetResult();
                var blockJson = JObject.Parse(((StringWriter)blockUi.Output).ToString());
                Check(blockCode == 5 && (blockJson["Blocked"]?.Value<bool>() ?? false), "CLI push fails closed (5) on unclassified env in --non-interactive");

                // 4. --env-type dev succeeds on non-destructive create and records env classification
                var pushUi = new TestCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
                var pushCtx = new CliExecutionContext
                {
                    Command = "push",
                    Service = env.Service,
                    ConnectionDetail = detail,
                    JsonOutput = true,
                    NonInteractive = true,
                    AutoConfirm = true,
                    OutputFormat = CliOutputFormat.Json,
                    Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["repo"] = repo, ["env-type"] = "dev" },
                    Interaction = pushUi
                };
                var pushCode = SchemaAsCodeCliWorkflow.ExecuteAsync(pushCtx, CancellationToken.None).GetAwaiter().GetResult();
                var pushJson = JObject.Parse(((StringWriter)pushUi.Output).ToString());
                Check(pushCode == 0 && pushJson["Applied"]?.Value<int>() > 0 && pushJson["Skipped"]?.Value<int>() == 0,
                    "CLI push --env-type dev applies schema changes cleanly");

                // 5. Delete gate blocks deletes unless --allow-deletes=true AND typed confirmation uses non-blank OrgFriendlyName (not whitespace ConnectionName)
                var reducedJ = JObject.Parse(Fixture("minimal.json"));
                var colsArr = (JArray)reducedJ["tables"][0]["columns"];
                colsArr.RemoveAt(colsArr.Count - 1);
                var reducedPath = Path.Combine(repo, "dist", "schema.json");
                File.WriteAllText(reducedPath, reducedJ.ToString());
                var reduced = SchemaFile.Load(repo).Model;

                var delOptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo, ["allow-deletes"] = "false" };
                // Force-select risky column via SelectMany override cleanly using custom test helper:
                var snap = env.Read(reduced);
                var deleteChange = SchemaPlanner.Plan(reduced, snap).First(c => c.IsDelete);
                Check(deleteChange != null && !Settings.Load().AreDeletesAllowed(detail.WebApplicationUrl),
                    "CLI delete gate setup has deletes off by default");

                // Delete gate interactively with non-whitespace confirmation name:
                var delUi = new DeleteSelectingCliInteraction
                {
                    NonInteractive = false,
                    AutoConfirm = false,
                    OutputFormat = CliOutputFormat.Json,
                    OnConfirm = (t, m) => true,
                    OnConfirmWithText = expected => string.Equals(expected, "MinimalDev", StringComparison.Ordinal)
                };
                var delCtx = new CliExecutionContext
                {
                    Command = "push",
                    Service = env.Service,
                    ConnectionDetail = detail,
                    JsonOutput = true,
                    OutputFormat = CliOutputFormat.Json,
                    Options = delOptions,
                    Interaction = delUi
                };
                var delGateCode = SchemaAsCodeCliWorkflow.ExecuteAsync(delCtx, CancellationToken.None).GetAwaiter().GetResult();
                Check(delGateCode == 5, "--allow-deletes=false refuses deletes cleanly (exit 5)");

                delOptions["allow-deletes"] = "true";
                var delAllowCode = SchemaAsCodeCliWorkflow.ExecuteAsync(delCtx, CancellationToken.None).GetAwaiter().GetResult();
                var delJson = JObject.Parse(((StringWriter)delUi.Output).ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Last());
                Check(delAllowCode == 0 && delUi.ConfirmWithTextExpected.Contains("MinimalDev") && delJson["Applied"]?.Value<int>() == 1,
                    "CLI push with --allow-deletes=true requires MinimalDev typed confirmation (not blank ConnectionName)");

                // 6. A delete is never ticked by default: --include ticks it by name, headless
                var colsLeft = (JArray)reducedJ["tables"][0]["columns"];
                var dropped = colsLeft[colsLeft.Count - 1]["logicalName"].ToString();
                colsLeft.RemoveAt(colsLeft.Count - 1);
                File.WriteAllText(reducedPath, reducedJ.ToString());
                Func<string, TestCliInteraction> headless = include => new TestCliInteraction
                {
                    NonInteractive = true,
                    AutoConfirm = true,
                    OutputFormat = CliOutputFormat.Json,
                    OnConfirmWithText = expected => true
                };
                Func<string, TestCliInteraction, int> run = (include, ui) =>
                {
                    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["r"] = repo, ["allow-deletes"] = "true" };
                    if (include != null) options["include"] = include;
                    return SchemaAsCodeCliWorkflow.ExecuteAsync(new CliExecutionContext
                    {
                        Command = "push",
                        Service = env.Service,
                        ConnectionDetail = detail,
                        JsonOutput = true,
                        NonInteractive = true,
                        AutoConfirm = true,
                        OutputFormat = CliOutputFormat.Json,
                        Options = options,
                        Interaction = ui
                    }, CancellationToken.None).GetAwaiter().GetResult();
                };
                var plainUi = headless(null);
                run(null, plainUi);
                var plainOut = ((StringWriter)plainUi.Output).ToString();
                Check(!plainOut.Contains("\"Applied\":1"), "CLI push without --include leaves the delete unticked");
                var includeUi = headless(dropped);
                var includeCode = run(dropped.ToUpperInvariant(), includeUi);
                var includeJson = JObject.Parse(((StringWriter)includeUi.Output).ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Last());
                Check(includeCode == 0 && includeJson["Applied"]?.Value<int>() == 1, "CLI push --include ticks the named delete (any case)");
            }
            finally
            {
                Settings.FileOverride = null;
                try { if (File.Exists(settingsFile)) File.Delete(settingsFile); } catch { }
                try { if (Directory.Exists(repo)) Directory.Delete(repo, true); } catch { }
            }
        }

        private sealed class DeleteSelectingCliInteraction : ICliInteraction
        {
            private readonly TestCliInteraction inner = new TestCliInteraction();
            public bool NonInteractive { get => inner.NonInteractive; set => inner.NonInteractive = value; }
            public bool AutoConfirm { get => inner.AutoConfirm; set => inner.AutoConfirm = value; }
            public bool IsInputRedirected => inner.IsInputRedirected;
            public CliOutputFormat OutputFormat { get => inner.OutputFormat; set => inner.OutputFormat = value; }
            public TextReader Input => inner.Input;
            public TextWriter Output => inner.Output;
            public TextWriter Error => inner.Error;
            public List<string> ConfirmWithTextExpected => inner.ConfirmWithTextExpected;
            public Func<string, string, bool> OnConfirm { get => inner.OnConfirm; set => inner.OnConfirm = value; }
            public Func<string, bool> OnConfirmWithText { get => inner.OnConfirmWithText; set => inner.OnConfirmWithText = value; }
            public void WriteNotice(CliNoticeSeverity severity, string message) => inner.WriteNotice(severity, message);
            public void WritePanel(string title, string content) => inner.WritePanel(title, content);
            public void WriteTable(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows) => inner.WriteTable(headers, rows);
            public void WriteDiff(string title, string oldText, string newText, string oldLabel = "environment", string newLabel = "local") => inner.WriteDiff(title, oldText, newText, oldLabel, newLabel);
            public void WriteObject(object jsonPayload, IEnumerable<KeyValuePair<string, string>> tableFields = null) => inner.WriteObject(jsonPayload, tableFields);
            public void ReportProgress(string message, int? percent = null) => inner.ReportProgress(message, percent);
            public string PromptText(string prompt, string defaultValue = null, bool required = false) => inner.PromptText(prompt, defaultValue, required);
            public string PromptSecret(string prompt) => inner.PromptSecret(prompt);
            public bool Confirm(string title, string message, IEnumerable<string> details = null, string confirmLabel = null, string cancelLabel = null, bool defaultValue = false)
                => inner.Confirm(title, message, details, confirmLabel, cancelLabel, defaultValue);
            public bool ConfirmWithText(string title, string message, string expectedText, IEnumerable<string> details = null, string warning = null)
                => inner.ConfirmWithText(title, message, expectedText, details, warning);
            public bool ConfirmList(string title, string message, IEnumerable<string> items, string warning = null, string confirmLabel = null) => true;
            public CliSelection<T> SelectOne<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices, int? defaultIndex = null)
                => inner.SelectOne(title, prompt, choices, defaultIndex);
            public CliMultiSelection<T> SelectMany<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices)
                => new CliMultiSelection<T> { SelectedIndices = new[] { 0 }, Values = new[] { choices[0].Value } };
        }
    }
}
