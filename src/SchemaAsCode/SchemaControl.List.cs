using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.Forms;
using SchemaAsCode.UI.Guided;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using XrmTools.UI;

namespace SchemaAsCode
{
    public partial class SchemaControl
    {
        private void FillList()
        {
            if (lv == null)
            {
                return;
            }

            var query = (txtSearch?.Text ?? string.Empty).Trim();
            var filtered = changes.Where(c =>
            {
                if (!showSame && c.State == ChangeState.Same)
                {
                    return false;
                }

                switch (reviewFilter)
                {
                    case FilterBucket.Ready:
                        if (c.State != ChangeState.Ready || c.IsDelete) return false;
                        break;
                    case FilterBucket.Confirm:
                        if (!c.IsDelete && c.State != ChangeState.NeedsConfirmation) return false;
                        break;
                    case FilterBucket.Blocked:
                        if (c.State != ChangeState.Blocked && c.State != ChangeState.Invalid) return false;
                        break;
                }

                if (query.Length > 0)
                {
                    var match = (c.Name?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                        || (c.Table?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                        || c.Kind.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                        || StateText(c).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                        || (c.Note?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
                    if (!match) return false;
                }

                return true;
            }).ToList();

            filling = true;
            // Force native handle creation while filling=true so WinForms does not fire ItemChecked after load
            _ = lv.Handle;
            var deletesAllowed = DeletesAllowedHere;
            lv.BeginUpdate();
            lv.Items.Clear();
            lv.Groups.Clear();
            foreach (var group in filtered.GroupBy(c => c.Table ?? string.Empty))
            {
                var header = new ListViewGroup(group.Key.Length == 0 ? "Solution, choices and many-to-many" : group.Key);
                lv.Groups.Add(header);
                foreach (var change in group)
                {
                    var item = new ListViewItem(change.Name ?? change.Path)
                    {
                        Tag = change,
                        Group = header,
                        Checked = ticked.Contains(change.Id),
                        ToolTipText = change.Note
                    };
                    item.SubItems.Add(change.Kind.ToString());
                    item.SubItems.Add(StateText(change));
                    item.SubItems.Add(change.Describe().Replace(Environment.NewLine, " "));
                    item.ForeColor = ColorOf(change, deletesAllowed);
                    if (deletesAllowed && change.IsDelete)
                    {
                        item.Font = Look.Bold;
                    }

                    lv.Items.Add(item);
                }
            }

            lv.EndUpdate();
            filling = false;
            ShowDetails();
        }

        private void RecolorList()
        {
            if (lv == null)
            {
                return;
            }

            var deletesAllowed = DeletesAllowedHere;
            foreach (ListViewItem item in lv.Items)
            {
                if (item.Tag is SchemaChange change)
                {
                    item.ForeColor = ColorOf(change, deletesAllowed);
                }
            }
        }

        private static string StateText(SchemaChange change)
        {
            switch (change.State)
            {
                case ChangeState.NeedsConfirmation: return "Needs confirmation";
                case ChangeState.DeleteCandidate: return change.Kind == ChangeKind.RemoveFromSolution ? "Take out of solution" : "Delete candidate";
                default: return change.Kind == ChangeKind.Adopt && change.State == ChangeState.Ready ? "Adopt" : change.State.ToString();
            }
        }

        private static Color ColorOf(SchemaChange change, bool deletesAllowed)
        {
            if (change.State == ChangeState.Blocked || change.State == ChangeState.Invalid) return Theme.RowConflict;
            if (change.State == ChangeState.Same) return Look.Muted;
            if (change.IsDelete && deletesAllowed) return Theme.RowConflict;
            if (change.IsDelete || change.State == ChangeState.NeedsConfirmation) return Theme.Fore(Severity.Warn);
            return change.Kind.ToString().StartsWith("Create", StringComparison.Ordinal) || change.Kind.ToString().StartsWith("Add", StringComparison.Ordinal)
                ? Theme.RowDone
                : Theme.RowReady;
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (filling) return;
            var change = lv.Items[e.Index].Tag as SchemaChange;
            if (change == null) return;
            if (e.NewValue == CheckState.Checked && !change.CanTick)
            {
                e.NewValue = CheckState.Unchecked;
            }
        }

        private void OnItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (filling || !(e.Item.Tag is SchemaChange)) return;
            var change = (SchemaChange)e.Item.Tag;
            if (e.Item.Checked && !change.CanTick)
            {
                filling = true;
                e.Item.Checked = false;
                filling = false;
                return;
            }

            ticked = e.Item.Checked
                ? TickRules.Tick(changes, ticked, change.Id, p => ConfirmPrerequisite(change, p))
                : TickRules.Untick(changes, ticked, change.Id);

            if (e.Item.Checked && !ticked.Contains(change.Id))
            {
                filling = true;
                e.Item.Checked = false;
                filling = false;
            }

            filling = true;
            foreach (var item in lv.Items.Cast<ListViewItem>().Where(i => i != null && i.Tag is SchemaChange))
            {
                item.Checked = ticked.Contains(((SchemaChange)item.Tag).Id);
            }

            filling = false;
            RefreshReviewPage();
            UpdateFooter();
            RefreshStepper();
        }

        private bool ConfirmPrerequisite(SchemaChange change, SchemaChange prerequisite)
        {
            using (var dialog = new ConfirmDialog(
                "Prerequisite required",
                $"{change.Name} waits for {prerequisite.Name} ({prerequisite.Kind}).",
                prerequisite.Note ?? "Tick the prerequisite as well?",
                "Tick both"))
            {
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }

        private void ShowDetails()
        {
            if (txtDetails == null) return;
            if (lv.SelectedItems.Count == 0)
            {
                txtDetails.Text = string.Empty;
                return;
            }

            var change = (SchemaChange)lv.SelectedItems[0].Tag;
            var text = new StringBuilder();
            text.AppendLine($"{change.Kind} - {change.Name}  ({StateText(change)})");
            text.AppendLine(change.Path);
            text.AppendLine();
            foreach (var field in change.Fields)
            {
                text.AppendLine($"  {field.Field}: {field.Old ?? "(none)"}  ->  {field.New ?? "(none)"}");
            }

            if (!string.IsNullOrEmpty(change.Note))
            {
                text.AppendLine().AppendLine(change.Note);
            }

            if (change.Prerequisites.Count > 0)
            {
                text.AppendLine().AppendLine("Waits for: " + string.Join(", ", change.Prerequisites));
            }

            txtDetails.Text = text.ToString().Replace("\n", Environment.NewLine).Replace("\r\r", "\r");
        }

        private void ToggleDeletes()
        {
            var url = ConnectionDetail?.WebApplicationUrl;
            if (url == null)
            {
                if (miAllowDeletes != null) miAllowDeletes.Checked = false;
                UpdateDeletes();
                return;
            }

            settings.SetDeletesAllowed(url, miAllowDeletes.Checked);
            settings.Save();
            UpdateDeletes();
            FillList();
            RefreshCurrentPage();
        }

        private void ToggleDeletesDirect()
        {
            var url = ConnectionDetail?.WebApplicationUrl;
            if (url == null)
            {
                notice.Show(Severity.Info, "Connect to an environment first: deletes are allowed per environment.");
                return;
            }

            settings.SetDeletesAllowed(url, !DeletesAllowedHere);
            settings.Save();
            UpdateDeletes();
            FillList();
            RefreshCurrentPage();
        }

        private static string ForgetNote(IList<string> addresses)
        {
            if (addresses.Count == 0) return null;
            var list = string.Join(", ", addresses);
            if (addresses.Count > 3 || list.Length > 120) return "Deletes will be blocked again.";
            return $"Deletes will be blocked again on these environments: {list}.";
        }

        private void ForgetEnvironmentAnswers()
        {
            var answers = settings.EnvironmentTypes.Select(t => t.ToString()).ToList();
            var deletesAddresses = settings.DeletesAllowed.ToList();
            var deletesWereAllowed = deletesAddresses.Count > 0;

            if (!EnvironmentPrompt.ConfirmForget(this, answers, ForgetNote(deletesAddresses))) return;

            settings.EnvironmentTypes.Clear();
            settings.DeletesAllowed.Clear();
            settings.Save();
            UpdateDeletes();
            UpdateEnvironmentChip();
            FillList();
            RefreshCurrentPage();
            notice.Show(Severity.Info, "Environment answers forgotten: you'll be asked again." + (deletesWereAllowed ? " Deletes will be blocked again." : string.Empty));
        }

        private void ShowHelp()
        {
            DetailsDialog.Show(this, "Schema as Code - Help", HelpContent.Text);
        }

        private void ShowError(string what, Exception error)
        {
            LogError($"{what}: {error}");
            var environment = $"{ConnectionDetail?.ConnectionName} ({ConnectionDetail?.WebApplicationUrl})";
            notice.Show(Severity.Danger, $"{what}: {error.Message}", "Show details...", () => ShowErrorReport(what, error, environment));
            ArrangeDocking();
        }

        private void ShowErrorReport(string what, Exception error, string environment)
        {
            DetailsDialog.Show(this, "Schema as Code - Error report", ErrorReport.Build(what, error, environment));
        }
    }
}
