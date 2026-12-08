using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.AppCode.Reading;
using SchemaAsCode.Forms;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using XrmToolBox.Extensibility;
using XrmTools.UI;

namespace SchemaAsCode
{
    public partial class SchemaControl
    {
        private List<SchemaChange> lastPushed = new List<SchemaChange>();
        private bool pushDone;
        private List<ApplyLine> pushLastLines = new List<ApplyLine>();
        private int pushLastOk;
        private string pushLastPublishError;

        private string EnvironmentName => ConnectionDetail?.ConnectionName ?? ConnectionDetail?.OrganizationFriendlyName ?? "this environment";

        private static string BuildPreviewText(IList<SchemaChange> selected)
        {
            var preview = new StringBuilder();
            foreach (var group in selected.GroupBy(c => c.Kind))
            {
                preview.AppendLine($"{group.Key} ({group.Count()})");
                foreach (var c in group)
                {
                    preview.AppendLine($"    {c.Name}  {c.Describe()}");
                }
                preview.AppendLine();
            }

            return preview.ToString().Replace("\n", Environment.NewLine).Replace("\r\r", "\r");
        }

        private void Push()
        {
            var selected = changes.Where(c => ticked.Contains(c.Id)).ToList();
            if (selected.Count == 0 || !ConfirmEnvironment()) return;
            if (selected.Any(c => c.IsDelete) && !settings.AreDeletesAllowed(ConnectionDetail.WebApplicationUrl))
            {
                using (var allowDialog = new ConfirmDialog(
                    "Allow deletes",
                    $"Deletes are off for {EnvironmentName}. Allow deletes on this environment?",
                    "Each delete will still be listed with its live data count and confirmed by typing the environment's name.",
                    "Allow deletes"))
                {
                    if (allowDialog.ShowDialog(this) != DialogResult.OK) return;
                }

                settings.SetDeletesAllowed(ConnectionDetail.WebApplicationUrl, true);
                settings.Save();
                UpdateDeletes();
                FillList();
                RefreshCurrentPage();
            }

            var risky = selected.Where(c => c.IsDelete || c.State == ChangeState.NeedsConfirmation).ToList();
            var environment = snapshot;
            notice.Dismiss();
            SetBusy(true, "Counting data for deletes and confirmations...");

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Counting the data the deletes would remove...",
                Work = (w, e) =>
                {
                    var checks = new DataChecks(Service, environment);
                    e.Result = risky.ToDictionary(c => c.Id, c => c.IsDelete ? checks.Describe(c) : "can't be undone");
                },
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("The data couldn't be counted", e.Error);
                        return;
                    }

                    var counts = (Dictionary<string, string>)e.Result;
                    if (risky.Count > 0)
                    {
                        var text = new StringBuilder();
                        foreach (var c in risky)
                        {
                            text.AppendLine($"{c.Kind,-20} {c.Name}   [{counts[c.Id]}]").AppendLine($"    {c.Note}");
                        }

                        using (var dialog = new ConfirmDialog("Confirm", $"These {risky.Count} change(s) can't be undone. Deleting a table or a column deletes its data.", text.ToString().Replace("\n", Environment.NewLine).Replace("\r\r", "\r"), "Go ahead", EnvironmentName))
                        {
                            if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        }
                    }

                    using (var dialog = new ConfirmDialog("Push", $"{selected.Count} change(s) to {EnvironmentName}, then one publish.", BuildPreviewText(selected), "Push"))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    }

                    Apply(selected);
                }
            });
        }

        private void Apply(List<SchemaChange> selected)
        {
            var schema = file.Model;
            SetBusy(true, "Checking the environment again...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Checking the environment again...",
                Work = (w, e) =>
                {
                    var fresh = new MetadataReader(Service).Read(schema);
                    var replan = SchemaPlanner.Plan(schema, fresh).ToDictionary(c => c.Id);
                    var skipped = new List<ApplyLine>();
                    var apply = new List<SchemaChange>();
                    foreach (var change in selected)
                    {
                        if (!replan.TryGetValue(change.Id, out var now) || now.State == ChangeState.Same)
                            skipped.Add(new ApplyLine { Change = change, Outcome = "SKIPPED", Message = "Already done on the environment." });
                        else if (now.Signature != change.Signature || now.State != change.State)
                            skipped.Add(new ApplyLine { Change = change, Outcome = "SKIPPED", Message = "Changed on the environment since the scan: Reload and check it." });
                        else apply.Add(now);
                    }

                    var applier = new SchemaApplier(Service, schema, fresh, m => w.ReportProgress(0, m));
                    var lines = skipped.Concat(applier.Apply(apply)).ToList();
                    e.Result = new KeyValuePair<List<ApplyLine>, string>(lines, applier.PublishError);
                },
                ProgressChanged = e => busyBar.Message = e.UserState as string ?? string.Empty,
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("The push stopped", e.Error);
                        return;
                    }

                    var result = (KeyValuePair<List<ApplyLine>, string>)e.Result;
                    lastPushed = selected;
                    pushLastLines = result.Key;
                    pushLastOk = pushLastLines.Count(l => l.Outcome == "OK");
                    pushLastPublishError = result.Value;
                    pushDone = true;
                    GoTo(StepUpdate);
                }
            });
        }

        private void ShowPushResultsDialog()
        {
            var text = new StringBuilder();
            foreach (var l in pushLastLines.OrderBy(l => l.Outcome == "OK" ? 1 : 0))
            {
                text.AppendLine($"{l.Outcome,-8}{l.Change.Kind,-20} {l.Change.Name}").AppendLine($"        {l.Message}");
            }

            if (pushLastPublishError != null)
            {
                text.AppendLine().AppendLine(pushLastPublishError);
            }

            DetailsDialog.Show(this, "Push results", text.ToString());
        }

        private void PublishAgain()
        {
            if (file == null || lastPushed.Count == 0)
            {
                notice.Show(Severity.Info, "Nothing was pushed in this session yet.");
                ArrangeDocking();
                return;
            }

            var schema = file.Model;
            var pushed = lastPushed;
            SetBusy(true, "Publishing...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Publishing...",
                Work = (w, e) =>
                {
                    var applier = new SchemaApplier(Service, schema, snapshot ?? new EnvironmentSnapshot());
                    applier.PublishAgain(pushed);
                    e.Result = applier.PublishError;
                },
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("The publish failed", e.Error);
                        return;
                    }

                    var publishErr = (string)e.Result;
                    if (publishErr != null)
                    {
                        pushLastPublishError = publishErr;
                        notice.Show(Severity.Warn, publishErr);
                    }
                    else
                    {
                        pushLastPublishError = null;
                        notice.Show(Severity.Good, "Published successfully.");
                    }

                    RefreshCurrentPage();
                }
            });
        }

        private bool ConfirmEnvironment()
        {
            var url = ConnectionDetail?.WebApplicationUrl;
            switch (EnvironmentGuard.Decide(settings, url, ConnectionDetail?.EnvironmentText))
            {
                case EnvironmentDecision.Allowed:
                    return true;

                case EnvironmentDecision.UnknownAddress:
                    EnvironmentPrompt.ShowUnknownAddress(this, EnvironmentName, "Push ticked");
                    return false;

                case EnvironmentDecision.Refused:
                    EnvironmentPrompt.ShowRefusal(this, EnvironmentName, $"{EnvironmentName} is a production environment: tables aren't changed there directly. Move them with a managed solution.");
                    return false;
            }

            var answer = EnvironmentPrompt.Ask(this, EnvironmentName, url, "Push ticked", "Schema as Code changes tables only in development and test environments.");
            if (answer == EnvironmentAnswer.Cancel) return false;

            settings.SetEnvironmentType(url, EnvironmentName, answer == EnvironmentAnswer.DevOrTest);
            settings.Save();
            UpdateEnvironmentChip();
            RefreshCurrentPage();
            return answer == EnvironmentAnswer.DevOrTest;
        }
    }
}
