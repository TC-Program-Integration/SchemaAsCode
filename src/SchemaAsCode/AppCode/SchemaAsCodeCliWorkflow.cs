using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.AppCode.Reading;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XrmToolBox.Extensibility.Interfaces;

namespace SchemaAsCode
{
    /// <summary>
    /// Shares SchemaAsCode validation, planning, confirmation, and apply workflows with the XrmToolBox CLI.
    /// </summary>
    [PartNotDiscoverable]
    internal static class SchemaAsCodeCliWorkflow
    {
        public static IReadOnlyList<CliCommandDescriptor> GetCommands()
        {
            return new[]
            {
                new CliCommandDescriptor
                {
                    Name = "validate",
                    Description = "Validate dist/schema.json without connecting to Dataverse.",
                    RequiresConnection = false,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." }
                    },
                    Examples = new[] { "xtb run schema-as-code -- validate --repo C:\\repo" }
                },
                new CliCommandDescriptor
                {
                    Name = "scan",
                    Description = "Scan dist/schema.json against the connected Dataverse environment.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." }
                    },
                    Examples = new[] { "xtb run schema-as-code -c MyDevOrg -- scan --repo C:\\repo" }
                },
                new CliCommandDescriptor
                {
                    Name = "push",
                    Description = "Interactively review, confirm, and push schema changes to a dev/test environment.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "repo", ShortName = "r", Description = "Path to repo or dist folder", ValueName = "dir", DefaultValue = "." },
                        new CliOptionDescriptor { Name = "allow-deletes", ShortName = "d", Description = "Allow table/column deletions on this dev/test environment", IsFlag = true },
                        new CliOptionDescriptor { Name = "include", Description = "Also tick these changes, by name or path, separated by semicolons (for an Adopt or a delete, which are never ticked by default)", ValueName = "names" },
                        new CliOptionDescriptor { Name = "env-type", Description = "Classify environment when running non-interactively (dev|prod)", ValueName = "dev|prod" }
                    },
                    Examples = new[] { "xtb run schema-as-code -c MyDevOrg -- push --repo C:\\repo" }
                }
            };
        }

        public static async Task<int> ExecuteAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var cmd = string.IsNullOrWhiteSpace(context.Command) ? "validate" : context.Command.Trim().ToLowerInvariant();
            var passedRepo = context.GetOption("repo", "folder", "r");
            var repo = !string.IsNullOrWhiteSpace(passedRepo)
                ? passedRepo
                : ui.PromptText("Repository folder containing dist/schema.json", ".", required: true);

            switch (cmd)
            {
                case "validate":
                    return RunValidate(repo, context, ui);
                case "scan":
                case "plan":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to scan schema differences.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to scan schema differences.");
                        return 4;
                    }
                    return RunScan(repo, context, ui, emitOutput: true, ct: ct) != null ? 0 : (ct.IsCancellationRequested ? 130 : 1);
                case "push":
                case "apply":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to push schema changes.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to push schema changes.");
                        return 4;
                    }
                    return RunPush(repo, context, ui, ct);
                default:
                    if (context.IsJsonOutput)
                    {
                        ui.WriteObject(new { Success = false, Error = $"Unknown command '{cmd}'. Supported: validate, scan, push." });
                    }
                    else
                    {
                        ui.WriteNotice(CliNoticeSeverity.Error, $"Unknown command '{cmd}'. Supported: validate, scan, push.");
                    }
                    return 2;
            }
        }

        public static async Task<int> RunInteractiveAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var passedRepo = context.GetOption("repo", "folder", "r");
            var repo = !string.IsNullOrWhiteSpace(passedRepo)
                ? passedRepo
                : ui.PromptText("Repository folder containing dist/schema.json", ".", required: true);

            while (!ct.IsCancellationRequested)
            {
                var connLabel = context.GetSafeEnvironmentName("(not connected)");
                var pick = ui.SelectOne(
                    $"=== Schema as Code (CLI Interactive Session) ===\nRepo: {repo}\nConnection: {connLabel}",
                    "Select action",
                    new[]
                    {
                        new CliChoice<string> { Label = "Validate dist/schema.json", Description = "Offline contract & model check", Value = "validate" },
                        new CliChoice<string> { Label = "Scan & preview diff vs Dataverse", Description = connLabel, Value = "scan" },
                        new CliChoice<string> { Label = "Select & push changes interactively", Description = "Checklist + delete confirmation", Value = "push" },
                        new CliChoice<string> { Label = "Change repository folder", Description = repo, Value = "repo" },
                        new CliChoice<string> { Label = "Connect / switch Dataverse environment", Description = connLabel, Value = "connect" }
                    });

                if (pick.IsCancelled) return 0;

                if (pick.Value == "repo")
                {
                    repo = ui.PromptText("Repository folder containing dist/schema.json", repo, required: true);
                    continue;
                }

                if (pick.Value == "connect")
                {
                    await context.SwitchConnectionAsync(null, ct);
                    continue;
                }

                if (pick.Value == "validate")
                {
                    RunValidate(repo, context, ui);
                    continue;
                }

                if (!await context.EnsureConnectedAsync("Connect to Dataverse to inspect/push schema.", ct))
                {
                    continue;
                }

                if (pick.Value == "scan")
                {
                    RunScan(repo, context, ui, emitOutput: true, ct: ct);
                }
                else if (pick.Value == "push")
                {
                    RunPush(repo, context, ui, ct);
                }
            }

            return ct.IsCancellationRequested ? 130 : 0;
        }

        private static void EmitConnectionError(CliExecutionContext context, ICliInteraction ui, string message)
        {
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new { Success = false, Connected = false, Error = message });
            }
        }

        private static SchemaFile TryLoadSchemaFile(string repo, CliExecutionContext context, ICliInteraction ui)
        {
            try
            {
                return SchemaFile.Load(repo);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Valid = false, Error = error.Message, Problems = new[] { error.Message } });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, error.Message);
                }
                return null;
            }
        }

        private static int RunValidate(string repo, CliExecutionContext context, ICliInteraction ui)
        {
            var file = TryLoadSchemaFile(repo, context, ui);
            if (file == null) return 1;

            var valid = file.Problems.Count == 0;
            var m = file.Model;

            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Valid = valid,
                    file.Path,
                    m.Project.SolutionUniqueName,
                    m.Project.Prefix,
                    Tables = m.Tables.Count,
                    Choices = m.Choices.Count,
                    Relationships = m.Relationships.Count,
                    Problems = file.Problems
                });
                return valid ? 0 : 1;
            }

            if (!valid)
            {
                foreach (var p in file.Problems)
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, p);
                }
                return 1;
            }

            ui.WriteNotice(CliNoticeSeverity.Success, $"Valid dist/schema.json for solution '{m.Project.SolutionUniqueName}' (prefix '{m.Project.Prefix}').");
            ui.WriteTable(
                new[] { "Component", "LogicalName", "Columns/Options", "Keys" },
                m.Tables.Select(t => new[] { "Table", t.LogicalName, t.Columns.Count.ToString(), t.Keys.Count.ToString() })
                    .Concat(m.Choices.Select(c => new[] { "Choice", c.LogicalName, c.Options.Count.ToString(), "-" }))
                    .Concat(m.Relationships.Select(r => new[] { "Relationship (" + r.Kind + ")", r.SchemaName, "-", "-" })));
            return 0;
        }

        private static Tuple<SchemaFile, EnvironmentSnapshot, List<SchemaChange>> RunScan(
            string repo,
            CliExecutionContext context,
            ICliInteraction ui,
            bool emitOutput,
            CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return null;

            var file = TryLoadSchemaFile(repo, context, ui);
            if (file == null) return null;

            if (file.Problems.Count > 0)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Valid = false, file.Path, Problems = file.Problems });
                }
                else
                {
                    foreach (var p in file.Problems) ui.WriteNotice(CliNoticeSeverity.Error, p);
                }
                return null;
            }

            EnvironmentSnapshot snapshot;
            try
            {
                ui.ReportProgress("Reading environment metadata...", 20);
                snapshot = new MetadataReader(context.Service).Read(file.Model);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Valid = true, Success = false, Error = error.Message });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, "Failed to read environment metadata: " + error.Message);
                }
                return null;
            }

            if (ct.IsCancellationRequested) return null;

            var changes = SchemaPlanner.Plan(file.Model, snapshot);
            var actionable = changes.Where(c => c.State != ChangeState.Same).ToList();

            if (emitOutput)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new
                    {
                        Valid = true,
                        file.Path,
                        file.Model.Project.SolutionUniqueName,
                        ActionableCount = actionable.Count,
                        Changes = actionable.Select(c => new
                        {
                            State = c.State.ToString(),
                            Kind = c.Kind.ToString(),
                            Name = c.Name ?? c.Path,
                            Description = c.Describe(),
                            c.IsDelete,
                            c.TickedByDefault,
                            c.CanTick,
                            c.Note
                        })
                    });
                }
                else
                {
                    ui.WriteTable(
                        new[] { "State", "Kind", "Name", "Details" },
                        actionable.Select(c => new[] { c.State.ToString(), c.Kind.ToString(), c.Name ?? c.Path, c.Describe() }));
                }
            }

            return Tuple.Create(file, snapshot, changes);
        }

        private static int RunPush(string repo, CliExecutionContext context, ICliInteraction ui, CancellationToken ct)
        {
            var settings = Settings.Load();
            var url = context.ConnectionDetail?.WebApplicationUrl ?? context.ConnectionDetail?.OriginalUrl;
            var envName = context.GetSafeEnvironmentName();

            var decision = EnvironmentGuard.Decide(settings, url, context.ConnectionDetail?.EnvironmentText);
            if (decision == EnvironmentDecision.Refused || decision == EnvironmentDecision.UnknownAddress)
            {
                var reason = $"Push blocked for '{envName}': production or unknown environment.";
                if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Blocked = true, Reason = reason });
                else ui.WriteNotice(CliNoticeSeverity.Error, reason);
                return 5;
            }

            if (decision == EnvironmentDecision.Ask)
            {
                var envTypeArg = context.GetOption("env-type");
                bool? explicitIsDev = null;
                if (!string.IsNullOrWhiteSpace(envTypeArg))
                {
                    if (string.Equals(envTypeArg, "dev", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(envTypeArg, "test", StringComparison.OrdinalIgnoreCase))
                    {
                        explicitIsDev = true;
                    }
                    else if (string.Equals(envTypeArg, "prod", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(envTypeArg, "production", StringComparison.OrdinalIgnoreCase))
                    {
                        explicitIsDev = false;
                    }
                    else
                    {
                        var err = $"Invalid --env-type '{envTypeArg}'. Use 'dev' or 'prod'.";
                        if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Error = err });
                        else ui.WriteNotice(CliNoticeSeverity.Error, err);
                        return 2;
                    }
                }

                bool isDev;
                if (explicitIsDev.HasValue)
                {
                    isDev = explicitIsDev.Value;
                }
                else if (ui.NonInteractive)
                {
                    var reason = $"Environment '{envName}' is not classified yet. Re-run interactively or pass --env-type dev.";
                    if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Blocked = true, Reason = reason });
                    else ui.WriteNotice(CliNoticeSeverity.Error, reason);
                    return 5;
                }
                else
                {
                    var envPick = ui.SelectOne(
                        "Confirm environment type",
                        $"Is '{envName}' a development/test environment?",
                        new[]
                        {
                            new CliChoice<bool> { Label = "Development or Test (allow direct schema pushes)", Value = true },
                            new CliChoice<bool> { Label = "Production (block direct schema pushes)", Value = false }
                        });
                    if (envPick.IsCancelled)
                    {
                        if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = true });
                        return 130;
                    }
                    isDev = envPick.Value;
                }

                settings.SetEnvironmentType(url, envName, isDev);
                try { settings.Save(); } catch (Exception ex) { if (!context.IsJsonOutput) ui.WriteNotice(CliNoticeSeverity.Warning, "Could not save settings: " + ex.Message); }

                if (!isDev)
                {
                    var reason = "Push cancelled: production environment.";
                    if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Blocked = true, Reason = reason });
                    else ui.WriteNotice(CliNoticeSeverity.Warning, reason);
                    return 5;
                }
            }

            var scanned = RunScan(repo, context, ui, emitOutput: false, ct: ct);
            if (scanned == null) return ct.IsCancellationRequested ? 130 : 1;

            var actionable = scanned.Item3.Where(c => c.State != ChangeState.Same).ToList();
            if (actionable.Count == 0)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Message = "Environment already matches dist/schema.json." });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Info, "Environment already matches dist/schema.json.");
                }
                return 0;
            }

            var included = IncludedNames(context);
            var choices = actionable.Select(c => new CliChoice<SchemaChange>
            {
                Label = $"{c.Kind} {c.Name ?? c.Path}",
                Description = $"{c.State}: {c.Describe()}",
                Value = c,
                IsSelected = c.TickedByDefault || (c.CanTick && IsIncluded(included, c)),
                Disabled = !c.CanTick,
                DisabledReason = c.Note
            }).ToList();

            var selection = ui.SelectMany("Select changes to push", "Toggle items", choices);
            if (selection.IsCancelled || selection.Values.Count == 0)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = selection.IsCancelled, Selected = 0 });
                }
                else
                {
                    ui.WriteNotice(CliNoticeSeverity.Info, "No changes selected.");
                }
                return selection.IsCancelled ? 130 : 0;
            }

            var selected = selection.Values.ToList();
            if (selected.Any(c => c.IsDelete) && !settings.AreDeletesAllowed(url))
            {
                var allowDeletes = false;
                if (context.HasOptionOrFlag("allow-deletes", "d", out allowDeletes))
                {
                    if (!allowDeletes)
                    {
                        var reason = $"Deletes are disabled for '{envName}'.";
                        if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Blocked = true, Reason = reason });
                        else ui.WriteNotice(CliNoticeSeverity.Warning, reason);
                        return 5;
                    }
                }
                else if (ui.NonInteractive)
                {
                    var reason = $"Deletes are disabled for '{envName}'. Pass --allow-deletes to enable deletions on this dev/test environment.";
                    if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Blocked = true, Reason = reason });
                    else ui.WriteNotice(CliNoticeSeverity.Error, reason);
                    return 5;
                }
                else
                {
                    allowDeletes = ui.Confirm(
                        "Allow deletes",
                        $"Deletes are off for '{envName}'. Allow deletes on this environment?",
                        defaultValue: false);
                    if (!allowDeletes)
                    {
                        if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = true });
                        else ui.WriteNotice(CliNoticeSeverity.Warning, "Deletes aborted.");
                        return 130;
                    }
                }

                settings.SetDeletesAllowed(url, true);
                try { settings.Save(); } catch (Exception ex) { if (!context.IsJsonOutput) ui.WriteNotice(CliNoticeSeverity.Warning, "Could not save settings: " + ex.Message); }
            }

            var risky = selected.Where(c => c.IsDelete || c.State == ChangeState.NeedsConfirmation).ToList();
            if (risky.Count > 0)
            {
                var checks = new DataChecks(context.Service, scanned.Item2);
                var details = risky.Select(c => $"{c.Kind} {c.Name} [{(c.IsDelete ? checks.Describe(c) : "irreversible")}]");
                if (!ui.ConfirmWithText("Confirm destructive schema changes", "Type the environment name to proceed:", envName, details))
                {
                    if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = true, Reason = "Destructive changes aborted." });
                    else ui.WriteNotice(CliNoticeSeverity.Warning, "Destructive changes aborted.");
                    return 130;
                }
            }
            else if (!ui.ConfirmList("Confirm Push", $"Push {selected.Count} change(s) to {envName}:", selected.Select(c => $"{c.Kind}: {c.Name ?? c.Path}")))
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = true });
                return 130;
            }

            if (ct.IsCancellationRequested)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Applied = 0, Skipped = 0, Failed = 0, Cancelled = true });
                return 130;
            }

            ui.ReportProgress("Checking environment again before apply...", 50);
            var fresh = new MetadataReader(context.Service).Read(scanned.Item1.Model);
            var replan = SchemaPlanner.Plan(scanned.Item1.Model, fresh).ToDictionary(c => c.Id);
            var skippedBeforeApply = new List<ApplyLine>();
            var toApply = new List<SchemaChange>();
            foreach (var change in selected)
            {
                if (!replan.TryGetValue(change.Id, out var now) || now.State == ChangeState.Same)
                {
                    skippedBeforeApply.Add(new ApplyLine { Change = change, Outcome = "SKIPPED", Message = "Already done on the environment." });
                }
                else if (now.Signature != change.Signature || now.State != change.State)
                {
                    skippedBeforeApply.Add(new ApplyLine { Change = change, Outcome = "SKIPPED", Message = "Changed on the environment since the scan: reload and check it." });
                }
                else
                {
                    toApply.Add(now);
                }
            }

            var applier = new SchemaApplier(context.Service, scanned.Item1.Model, fresh, m => ui.ReportProgress(m));
            var lines = skippedBeforeApply.Concat(applier.Apply(toApply)).ToList();
            var applied = lines.Count(l => l.Outcome == "OK");
            var skipped = lines.Count(l => l.Outcome == "SKIPPED");
            var failed = lines.Count(l => l.Outcome == "FAILED") + (applier.PublishError != null ? 1 : 0);

            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Applied = applied,
                    Skipped = skipped,
                    Failed = failed,
                    applier.PublishError,
                    Results = lines.Select(l => new
                    {
                        l.Outcome,
                        Kind = l.Change.Kind.ToString(),
                        Name = l.Change.Name ?? l.Change.Path,
                        l.Message
                    })
                });
            }
            else
            {
                ui.WriteTable(
                    new[] { "Outcome", "Kind", "Name", "Message" },
                    lines.Select(l => new[] { l.Outcome, l.Change.Kind.ToString(), l.Change.Name ?? l.Change.Path, l.Message }));
                if (applier.PublishError != null)
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, "Publish failed: " + applier.PublishError);
                }
            }

            return failed > 0 ? 1 : 0;
        }

        private static bool HasOptionOrFlag(this CliExecutionContext context, string longName, string shortName, out bool enabled)
        {
            enabled = false;
            if (context?.Options == null) return false;
            if (!context.Options.ContainsKey(longName) && (shortName == null || !context.Options.ContainsKey(shortName)))
            {
                return false;
            }
            enabled = context.GetFlag(longName, shortName);
            return true;
        }

        /// <summary>
        /// The names of --include, compared without case, or null when the option isn't given
        /// </summary>
        private static HashSet<string> IncludedNames(CliExecutionContext context)
        {
            var value = context.GetOption("include");
            if (string.IsNullOrWhiteSpace(value)) return null;
            return new HashSet<string>(
                value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0),
                StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True when --include names this change: its name, its path, or its label ("Adopt name")
        /// </summary>
        private static bool IsIncluded(HashSet<string> included, SchemaChange change)
        {
            if (included == null) return false;
            return (change.Name != null && included.Contains(change.Name))
                || (change.Path != null && included.Contains(change.Path))
                || included.Contains($"{change.Kind} {change.Name ?? change.Path}");
        }
    }
}
