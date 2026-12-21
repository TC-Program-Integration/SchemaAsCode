using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.AppCode.Reading;
using SchemaAsCode.UI.Guided;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using XrmToolBox.Extensibility;
using XrmTools.UI;

namespace SchemaAsCode
{
    public partial class SchemaControl
    {
        // Step 0
        private PageHost pageRepo;
        private TextBox txtRepoFolder;
        private WrapLabel lblRepoStatus;
        private Callout repoSchemaCallout;
        private FlatButton btnRepoDeletes;

        // Step 1
        private PageHost pageCheck;
        private WrapLabel lblCheckSummary;
        private Callout checkEnvCallout;
        private VStack checkEnvQuestionCard;
        private WrapLabel lblCheckEnvQuestion;
        private ActionRow checkDeletesRow;

        // Step 2
        private Centered pageReview;
        private WrapLabel reviewHeadline;
        private WrapLabel reviewSubline;
        private StatTile tileReady;
        private StatTile tileConfirm;
        private StatTile tileBlocked;
        private StatTile tileAll;
        private Callout reviewCallout;
        private TextBox txtSearch;
        private CheckBox chkShowSame;
        private FlatButton btnReviewDeletes;
        private FlatButton btnTickDefaults;
        private FlatButton btnClearTicks;
        private FlatButton btnReload;
        private ListView lv;
        private TextBox txtDetails;
        private SplitContainer split;

        // Step 3
        private PageHost pageUpdate;
        private VStack updatePreCard;
        private WrapLabel updateSummaryLabel;
        private Callout updateRiskCallout;
        private TextBox txtUpdatePreview;
        private VStack updateDoneCard;
        private WrapLabel updateDoneHeadline;
        private Callout updateResultCallout;
        private ActionRow updateLogRow;
        private ActionRow updatePublishRow;

        private void BuildRepoPage()
        {
            pageRepo = new PageHost();
            var col = pageRepo.Column;
            col.Controls.Add(Ui.Title("Schema as Code"));
            col.Controls.Add(Ui.Muted("Create and update Dataverse tables, columns, choices, relationships and keys from dist/schema.json in a development environment."));

            var repoCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            repoCard.Controls.Add(Ui.Heading("Repository folder"));
            repoCard.Controls.Add(Ui.Muted("Pick the folder of your repository holding schema/ and dist/schema.json (written by pnpm build). Remembered per environment."));

            var pickerRow = new Panel { Height = Look.Px(38), BackColor = Look.Surface };
            var btnBrowse = Ui.Secondary("Choose folder...", ChooseRepoFolder);
            txtRepoFolder = new TextBox
            {
                Font = Look.Body,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Text = repoFolder ?? string.Empty
            };
            Native.StyleInput(txtRepoFolder);
            Cue.Set(txtRepoFolder, "Select or paste your repository folder...");
            txtRepoFolder.Leave += (s, e) => ApplyTypedRepoFolder();
            pickerRow.Controls.Add(txtRepoFolder);
            pickerRow.Controls.Add(btnBrowse);
            pickerRow.Layout += (s, e) =>
            {
                btnBrowse.Location = new Point(pickerRow.Width - btnBrowse.Width, (pickerRow.Height - btnBrowse.Height) / 2);
                txtRepoFolder.SetBounds(0, (pickerRow.Height - txtRepoFolder.Height) / 2, Math.Max(Look.Px(120), btnBrowse.Left - Look.Px(10)), txtRepoFolder.Height);
            };
            tips.SetToolTip(txtRepoFolder, "Repository folder containing dist/schema.json");
            tips.SetToolTip(btnBrowse, "Browse for your repository folder");
            repoCard.Controls.Add(pickerRow);

            lblRepoStatus = Ui.Muted(string.Empty);
            repoCard.Controls.Add(lblRepoStatus);
            col.Controls.Add(repoCard);

            repoSchemaCallout = new Callout { Visible = false };
            col.Controls.Add(repoSchemaCallout);

            var safetyCard = new VStack
            {
                Card = true,
                Gap = Look.Px(8),
                Inset = new Padding(Look.Px(16)),
                BackColor = Look.Surface
            };
            safetyCard.Controls.Add(Ui.Heading("Safety guard"));
            safetyCard.Controls.Add(Ui.Muted("Only unmanaged components in the schema solution with your prefix can be changed or deleted. Deletes require explicit opt-in and typing the environment name."));
            btnRepoDeletes = Ui.Quiet("Deletes: blocked", ToggleDeletesDirect);
            btnRepoDeletes.Name = "btnRepoDeletes";
            tips.SetToolTip(btnRepoDeletes, "Deletes are blocked per environment by default. Click to toggle.");
            safetyCard.Controls.Add(Ui.Buttons(btnRepoDeletes));
            col.Controls.Add(safetyCard);

            RegisterPage(StepRepo, pageRepo);
        }

        private void BuildCheckPage()
        {
            pageCheck = new PageHost();
            var col = pageCheck.Column;
            col.Controls.Add(Ui.Title("Check schema against environment"));
            col.Controls.Add(Ui.Muted("Read dist/schema.json and inspect tables, columns, choices, relationships, and keys on Dataverse."));

            var summaryCard = new VStack
            {
                Card = true,
                Gap = Look.Px(8),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            summaryCard.Controls.Add(Ui.Heading("Target and schema"));
            lblCheckSummary = Ui.Text(string.Empty);
            summaryCard.Controls.Add(lblCheckSummary);
            col.Controls.Add(summaryCard);

            checkEnvCallout = new Callout();
            col.Controls.Add(checkEnvCallout);

            checkEnvQuestionCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface,
                Visible = false
            };
            checkEnvQuestionCard.Controls.Add(Ui.Heading("Confirm environment type"));
            lblCheckEnvQuestion = Ui.Text(string.Empty);
            checkEnvQuestionCard.Controls.Add(lblCheckEnvQuestion);
            var btnDevTest = Ui.Secondary("Development or test", () => RecordEnvironmentAnswer(true));
            var btnProd = Ui.Secondary("Production (block pushes)", () => RecordEnvironmentAnswer(false));
            checkEnvQuestionCard.Controls.Add(Ui.Buttons(btnDevTest, btnProd));
            col.Controls.Add(checkEnvQuestionCard);

            var deletesCard = new VStack
            {
                Card = true,
                Gap = Look.Px(6),
                Inset = new Padding(Look.Px(16)),
                BackColor = Look.Surface
            };
            checkDeletesRow = new ActionRow(
                "Deletes policy",
                "Deletes are blocked on this environment until allowed.",
                "Deletes: blocked",
                ToggleDeletesDirect)
            {
                Divider = false
            };
            checkDeletesRow.Button.Name = "btnCheckDeletes";
            deletesCard.Controls.Add(checkDeletesRow);
            col.Controls.Add(deletesCard);

            RegisterPage(StepCheck, pageCheck);
        }

        private void BuildReviewPage()
        {
            var reviewBody = new Panel { BackColor = Look.Page };

            var reviewTop = new VStack
            {
                Dock = DockStyle.Top,
                Gap = Look.Px(10),
                Inset = new Padding(0, 0, 0, Look.Px(10)),
                BackColor = Look.Page
            };

            reviewHeadline = Ui.Title(string.Empty);
            reviewSubline = Ui.Muted(string.Empty);
            reviewTop.Controls.Add(reviewHeadline);
            reviewTop.Controls.Add(reviewSubline);

            tileReady = new StatTile();
            tileConfirm = new StatTile();
            tileBlocked = new StatTile();
            tileAll = new StatTile();
            tileReady.Click += (s, e) => ToggleBucket(FilterBucket.Ready);
            tileConfirm.Click += (s, e) => ToggleBucket(FilterBucket.Confirm);
            tileBlocked.Click += (s, e) => ToggleBucket(FilterBucket.Blocked);
            tileAll.Click += (s, e) => ToggleBucket(FilterBucket.All);
            tips.SetToolTip(tileReady, "Show Ready changes");
            tips.SetToolTip(tileConfirm, "Show Deletes and Needs confirmation changes");
            tips.SetToolTip(tileBlocked, "Show Blocked or Invalid changes");
            tips.SetToolTip(tileAll, "Show all changes");

            var tiles = new TileRow();
            tiles.Controls.AddRange(new Control[] { tileReady, tileConfirm, tileBlocked, tileAll });
            reviewTop.Controls.Add(tiles);

            reviewCallout = new Callout { Visible = false };
            reviewTop.Controls.Add(reviewCallout);

            var reviewBar = new Panel { Dock = DockStyle.Top, Height = Look.Px(46), BackColor = Look.Page };
            txtSearch = new TextBox { Width = Look.Px(210), Font = Look.Body, BackColor = Look.Surface, ForeColor = Look.Ink };
            Native.StyleInput(txtSearch);
            Cue.Set(txtSearch, "Filter by name, table, state...");
            var searchUpdate = new XrmTools.UI.DebouncedAction(this, FillList);
            txtSearch.TextChanged += (s, e) => searchUpdate.Schedule(txtSearch.Text.Length == 0);
            tips.SetToolTip(txtSearch, "Filter rows by component name, table, kind, or note");

            chkShowSame = new CheckBox
            {
                AutoSize = true,
                Text = "Show unchanged",
                Font = Look.Body,
                ForeColor = Look.Ink,
                BackColor = Look.Page,
                UseMnemonic = false
            };
            chkShowSame.CheckedChanged += (s, e) =>
            {
                showSame = chkShowSame.Checked;
                FillList();
                RefreshReviewPage();
            };
            tips.SetToolTip(chkShowSame, "Also list what the environment already matches");

            btnReviewDeletes = Ui.Quiet("Deletes: blocked", ToggleDeletesDirect);
            btnReviewDeletes.Name = "btnDeletes";
            btnTickDefaults = Ui.Quiet("Reset ticks", ResetDefaultTicks);
            btnClearTicks = Ui.Quiet("Clear", ClearAllTicks);
            btnReload = Ui.Secondary("Reload", () => ExecuteMethod(Reload));
            tips.SetToolTip(btnTickDefaults, "Re-tick all Ready changes (without deletes)");
            tips.SetToolTip(btnClearTicks, "Untick every row");
            tips.SetToolTip(btnReload, "Read dist/schema.json and the environment again (F5)");

            reviewBar.Controls.AddRange(new Control[] { txtSearch, chkShowSame, btnReviewDeletes, btnTickDefaults, btnClearTicks, btnReload });
            reviewBar.Layout += (s, e) =>
            {
                var midY = reviewBar.Height / 2;
                txtSearch.Location = new Point(0, midY - txtSearch.Height / 2);
                chkShowSame.Location = new Point(txtSearch.Right + Look.Px(12), midY - chkShowSame.Height / 2);
                btnReload.Location = new Point(reviewBar.Width - btnReload.Width, midY - btnReload.Height / 2);
                btnClearTicks.Location = new Point(btnReload.Left - Look.Px(4) - btnClearTicks.Width, midY - btnClearTicks.Height / 2);
                btnTickDefaults.Location = new Point(btnClearTicks.Left - Look.Px(4) - btnTickDefaults.Width, midY - btnTickDefaults.Height / 2);
                btnReviewDeletes.Location = new Point(btnTickDefaults.Left - Look.Px(8) - btnReviewDeletes.Width, midY - btnReviewDeletes.Height / 2);
            };

            lv = new ListView
            {
                Name = "list",
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                ShowItemToolTips = true,
                ShowGroups = true,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Font = Look.Body
            };
            ListViewHelpers.FitColumns(lv,
                new ColumnSpec("Component", 220, 3),
                new ColumnSpec("Change", 130, 0),
                new ColumnSpec("State", 140, 1),
                new ColumnSpec("Details", 240, 4));
            ListViewHelpers.EnableDoubleBuffer(lv);
            lv.ItemCheck += OnItemCheck;
            lv.ItemChecked += OnItemChecked;
            lv.SelectedIndexChanged += (s, e) => ShowDetails();

            txtDetails = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                BorderStyle = BorderStyle.None,
                Font = Look.Mono
            };

            split = new SplitContainer
            {
                Name = "split",
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                BackColor = Look.Line
            };
            split.Panel1.BackColor = Look.Surface;
            split.Panel1.Controls.Add(lv);
            split.Panel2.BackColor = Look.Surface;
            split.Panel2.Padding = new Padding(Look.Px(10), Look.Px(8), Look.Px(6), Look.Px(6));
            split.Panel2.Controls.Add(txtDetails);

            var splitFrame = new Panel { Dock = DockStyle.Fill, BackColor = Look.Line, Padding = new Padding(1) };
            splitFrame.Controls.Add(split);

            reviewBody.Controls.Add(splitFrame);
            reviewBody.Controls.Add(reviewBar);
            reviewBody.Controls.Add(reviewTop);
            foreach (var c in new Control[] { splitFrame, reviewBar, reviewTop })
            {
                reviewBody.Controls.SetChildIndex(c, reviewBody.Controls.Count - 1);
            }

            pageReview = new Centered(reviewBody, Look.Px(1080));
            RegisterPage(StepReview, pageReview);
        }

        private void BuildUpdatePage()
        {
            pageUpdate = new PageHost();
            var col = pageUpdate.Column;

            updatePreCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface
            };
            updatePreCard.Controls.Add(Ui.Title("Confirm and push"));
            updateSummaryLabel = Ui.Text(string.Empty);
            updatePreCard.Controls.Add(updateSummaryLabel);
            updateRiskCallout = new Callout { Tone = Severity.Warn, Visible = false };
            updatePreCard.Controls.Add(updateRiskCallout);
            txtUpdatePreview = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = Look.Mono,
                BackColor = Look.Page,
                ForeColor = Look.Ink,
                BorderStyle = BorderStyle.FixedSingle,
                Height = Look.Px(200)
            };
            updatePreCard.Controls.Add(txtUpdatePreview);
            updatePreCard.Controls.Add(Ui.Muted("Safety: if any delete or irreversible change is ticked, data counts are checked live and you will type the environment name to confirm before anything runs."));
            col.Controls.Add(updatePreCard);

            updateDoneCard = new VStack
            {
                Card = true,
                Gap = Look.Px(10),
                Inset = new Padding(Look.Px(18)),
                BackColor = Look.Surface,
                Visible = false
            };
            updateDoneHeadline = Ui.Title(string.Empty);
            updateDoneCard.Controls.Add(updateDoneHeadline);
            updateResultCallout = new Callout();
            updateDoneCard.Controls.Add(updateResultCallout);
            updateLogRow = new ActionRow("Detailed push log", "View every applied or skipped change and any error message.", "View log...", ShowPushResultsDialog);
            updateDoneCard.Controls.Add(updateLogRow);
            updatePublishRow = new ActionRow("Retry publish", "Run publish again for the tables pushed in this session.", "Publish again", () => ExecuteMethod(PublishAgain))
            {
                Divider = false,
                Visible = false
            };
            updateDoneCard.Controls.Add(updatePublishRow);
            col.Controls.Add(updateDoneCard);

            RegisterPage(StepUpdate, pageUpdate);
        }

        private void RefreshRepoPage()
        {
            if (txtRepoFolder != null && repoFolder != null && txtRepoFolder.Text != repoFolder)
            {
                txtRepoFolder.Text = repoFolder;
            }

            if (string.IsNullOrWhiteSpace(repoFolder))
            {
                lblRepoStatus.Text = "No repository folder chosen yet.";
                repoSchemaCallout.Visible = false;
            }
            else if (!Directory.Exists(repoFolder))
            {
                lblRepoStatus.Text = "Selected folder: " + repoFolder;
                repoSchemaCallout.Tone = Severity.Warn;
                repoSchemaCallout.Text = "That folder does not exist on this computer.";
                repoSchemaCallout.Visible = true;
            }
            else
            {
                try
                {
                    var probe = SchemaFile.Load(repoFolder);
                    if (probe.Problems.Count > 0)
                    {
                        lblRepoStatus.Text = "Found " + probe.Path;
                        repoSchemaCallout.Tone = Severity.Warn;
                        repoSchemaCallout.Text = string.Join(" ", probe.Problems);
                        repoSchemaCallout.Visible = true;
                    }
                    else
                    {
                        var stale = StaleNote(repoFolder, probe);
                        lblRepoStatus.Text = $"{probe.Path} ({probe.WrittenAt:yyyy-MM-dd HH:mm}) · Solution {probe.Model.Project.SolutionUniqueName} ({probe.Model.Project.Prefix})";
                        if (stale != null)
                        {
                            repoSchemaCallout.Tone = Severity.Warn;
                            repoSchemaCallout.Text = stale;
                            repoSchemaCallout.Visible = true;
                        }
                        else
                        {
                            repoSchemaCallout.Visible = false;
                        }
                    }
                }
                catch (FileNotFoundException err)
                {
                    lblRepoStatus.Text = "Folder: " + repoFolder;
                    repoSchemaCallout.Tone = Severity.Warn;
                    repoSchemaCallout.Text = err.Message;
                    repoSchemaCallout.Visible = true;
                }
            }

            pageRepo.Fit();
        }

        private void RefreshCheckPage()
        {
            lblCheckSummary.Text =
                "Repository: " + (repoFolder ?? "not chosen") + Environment.NewLine
                + "Target environment: " + (ConnectionDetail == null ? "not connected" : EnvironmentName);

            checkEnvQuestionCard.Visible = false;
            if (ConnectionDetail == null)
            {
                checkEnvCallout.Tone = Severity.Info;
                checkEnvCallout.Text = "Not connected to Dataverse yet. Pick a connection at the top of XrmToolBox first.";
            }
            else
            {
                switch (EnvironmentGuard.Decide(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText))
                {
                    case EnvironmentDecision.Allowed:
                        checkEnvCallout.Tone = Severity.Good;
                        checkEnvCallout.Text = EnvironmentName + " is confirmed as development or test.";
                        break;
                    case EnvironmentDecision.Refused:
                        checkEnvCallout.Tone = Severity.Danger;
                        checkEnvCallout.Text = EnvironmentName + " is production: updates are blocked here (you can still inspect differences).";
                        break;
                    case EnvironmentDecision.UnknownAddress:
                        checkEnvCallout.Tone = Severity.Warn;
                        checkEnvCallout.Text = EnvironmentName + " has no environment address on record; pushes will be blocked.";
                        break;
                    default:
                        checkEnvCallout.Tone = Severity.Warn;
                        checkEnvCallout.Text = "Confirm whether " + EnvironmentName + " is a development/test environment or production.";
                        lblCheckEnvQuestion.Text = "Is " + EnvironmentName + " a development or test environment?";
                        checkEnvQuestionCard.Visible = true;
                        break;
                }
            }

            UpdateDeletes();
            pageCheck.Fit();
        }

        private void RefreshReviewPage()
        {
            var open = changes.Count(c => c.State != ChangeState.Same);
            var ready = changes.Count(c => c.State == ChangeState.Ready && !c.IsDelete);
            var confirm = changes.Count(c => c.IsDelete || c.State == ChangeState.NeedsConfirmation);
            var blocked = changes.Count(c => c.State == ChangeState.Blocked || c.State == ChangeState.Invalid);

            if (!planShown)
            {
                reviewHeadline.Text = "No schema check loaded yet";
                reviewSubline.Text = "Run Reload from repo and org on Check to compare dist/schema.json with Dataverse.";
            }
            else if (open == 0)
            {
                reviewHeadline.Text = "The environment matches dist/schema.json";
                reviewSubline.Text = $"{file?.Path} ({file?.WrittenAt:yyyy-MM-dd HH:mm}) · Solution {file?.Model.Project.SolutionUniqueName}";
            }
            else
            {
                reviewHeadline.Text = $"{open} difference(s), {ticked.Count} ticked";
                reviewSubline.Text = $"{file?.Path} ({file?.WrittenAt:yyyy-MM-dd HH:mm}) · Solution {file?.Model.Project.SolutionUniqueName}, publisher {file?.Model.Project.PublisherUniqueName} ({file?.Model.Project.Prefix})";
            }

            tileReady.Set(ready, "Ready to push", Severity.Good);
            tileConfirm.Set(confirm, "Confirm / delete", Severity.Warn);
            tileBlocked.Set(blocked, "Blocked / invalid", Severity.Danger);
            tileAll.Set(showSame ? changes.Count : open, showSame ? "All rows" : "All differences", Severity.Info);

            tileReady.Selected = reviewFilter == FilterBucket.Ready;
            tileConfirm.Selected = reviewFilter == FilterBucket.Confirm;
            tileBlocked.Selected = reviewFilter == FilterBucket.Blocked;
            tileAll.Selected = reviewFilter == FilterBucket.All;

            var tickedDeletes = changes.Count(c => ticked.Contains(c.Id) && c.IsDelete);
            if (IsProductionRefused())
            {
                reviewCallout.Tone = Severity.Danger;
                reviewCallout.Text = EnvironmentName + " is production: direct changes are blocked. Only inspect rows here.";
                reviewCallout.Visible = true;
            }
            else if (!string.IsNullOrEmpty(staleNote))
            {
                reviewCallout.Tone = Severity.Warn;
                reviewCallout.Text = staleNote;
                reviewCallout.Visible = true;
            }
            else if (tickedDeletes > 0)
            {
                reviewCallout.Tone = Severity.Warn;
                reviewCallout.Text = $"{tickedDeletes} delete(s) ticked. Each delete will count live records and ask you to type the environment name.";
                reviewCallout.Visible = true;
            }
            else if (DeletesAllowedHere)
            {
                reviewCallout.Tone = Severity.Warn;
                reviewCallout.Text = "Deletes are allowed on this environment (delete rows are highlighted in bold red).";
                reviewCallout.Visible = true;
            }
            else
            {
                reviewCallout.Visible = false;
            }

            UpdateDeletes();
        }

        private void RefreshUpdatePage()
        {
            updatePreCard.Visible = !pushDone;
            updateDoneCard.Visible = pushDone;

            if (!pushDone)
            {
                var selected = changes.Where(c => ticked.Contains(c.Id)).ToList();
                var risky = selected.Count(c => c.IsDelete || c.State == ChangeState.NeedsConfirmation);
                updateSummaryLabel.Text = $"Target: {EnvironmentName}{Environment.NewLine}Selected: {selected.Count} change(s), followed by one publish.";

                if (risky > 0)
                {
                    updateRiskCallout.Visible = true;
                    updateRiskCallout.Text = $"{risky} selected change(s) are deletes or cannot be undone. You will review live data counts and type {EnvironmentName} to confirm.";
                }
                else
                {
                    updateRiskCallout.Visible = false;
                }

                txtUpdatePreview.Text = BuildPreviewText(selected);
            }
            else
            {
                updateDoneHeadline.Text = pushLastOk == pushLastLines.Count && pushLastPublishError == null
                    ? $"{pushLastOk} change(s) applied and published"
                    : $"{pushLastOk} of {pushLastLines.Count} change(s) applied";
                updateResultCallout.Tone = pushLastOk < pushLastLines.Count || pushLastPublishError != null ? Severity.Warn : Severity.Good;
                updateResultCallout.Text = pushLastPublishError != null
                    ? $"{pushLastOk} of {pushLastLines.Count} change(s) applied, but publishing failed: {pushLastPublishError}"
                    : pushLastOk == pushLastLines.Count
                        ? "All selected changes were applied and published."
                        : "Some changes were skipped or failed. Every change is safe to run again: reload to see what remains.";
                updateLogRow.Description = $"{pushLastLines.Count} log entries";
                updatePublishRow.Visible = pushLastPublishError != null && lastPushed.Count > 0;
            }

            pageUpdate.Fit();
        }

        private void RecordEnvironmentAnswer(bool isDevOrTest)
        {
            if (ConnectionDetail?.WebApplicationUrl == null)
            {
                return;
            }

            settings.SetEnvironmentType(ConnectionDetail.WebApplicationUrl, EnvironmentName, isDevOrTest);
            settings.Save();
            UpdateEnvironmentChip();
            RefreshCurrentPage();
        }

        private void ApplyTypedRepoFolder()
        {
            var typed = (txtRepoFolder.Text ?? string.Empty).Trim();
            if (string.Equals(typed, repoFolder ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            repoFolder = string.IsNullOrWhiteSpace(typed) ? null : typed;
            if (repoFolder != null && ConnectionDetail != null)
            {
                settings.SetFolder(ConnectionDetail.WebApplicationUrl, repoFolder);
                settings.Save();
            }

            RefreshCurrentPage();
        }

        private void ChooseRepoFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = @"The folder of your repository (it holds schema/ and dist/schema.json)", SelectedPath = repoFolder ?? string.Empty })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                repoFolder = dialog.SelectedPath;
                txtRepoFolder.Text = repoFolder;
            }

            if (ConnectionDetail != null)
            {
                settings.SetFolder(ConnectionDetail.WebApplicationUrl, repoFolder);
                settings.Save();
            }

            RefreshCurrentPage();
            if (Service != null && Directory.Exists(repoFolder))
            {
                ExecuteMethod(Reload);
            }
        }

        private void Reload()
        {
            if (string.IsNullOrEmpty(repoFolder))
            {
                notice.Show(Severity.Info, "Pick the folder of your repository first.");
                return;
            }

            try
            {
                file = SchemaFile.Load(repoFolder);
            }
            catch (FileNotFoundException error)
            {
                notice.Show(Severity.Warn, error.Message);
                return;
            }

            if (file.Problems.Count > 0)
            {
                notice.Show(Severity.Warn, string.Join(Environment.NewLine, file.Problems));
                return;
            }

            notice.Dismiss();
            var schema = file.Model;
            SetBusy(true, "Reading the environment...");
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Reading the environment...",
                Work = (w, e) => e.Result = new MetadataReader(Service, m => w.ReportProgress(0, m)).Read(schema),
                ProgressChanged = e => busyBar.Message = e.UserState as string ?? string.Empty,
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (e.Error != null)
                    {
                        ShowError("The environment couldn't be read", e.Error);
                        return;
                    }

                    snapshot = (EnvironmentSnapshot)e.Result;
                    Show(SchemaPlanner.Plan(schema, snapshot));
                }
            });
        }

        private void Show(System.Collections.Generic.List<SchemaChange> plan)
        {
            changes = plan;
            ticked = TickRules.Defaults(plan);
            planShown = true;
            pushDone = false;
            reviewFilter = FilterBucket.All;
            staleNote = StaleNote(repoFolder, file);
            FillList();
            GoTo(StepReview);
        }

        private void ToggleBucket(FilterBucket bucket)
        {
            reviewFilter = reviewFilter == bucket && bucket != FilterBucket.All ? FilterBucket.All : bucket;
            FillList();
            RefreshReviewPage();
        }

        private void ResetDefaultTicks()
        {
            ticked = TickRules.Defaults(changes);
            FillList();
            RefreshReviewPage();
            UpdateFooter();
            RefreshStepper();
        }

        private void ClearAllTicks()
        {
            ticked = new System.Collections.Generic.HashSet<string>();
            FillList();
            RefreshReviewPage();
            UpdateFooter();
            RefreshStepper();
        }

        /// <summary>The stale-schema warning as a sentence, or null when dist/schema.json is up to date</summary>
        private static string StaleNote(string folder, SchemaFile schemaFile)
        {
            var warning = Stale.Warning(folder, schemaFile).Trim().TrimStart('-').Trim();
            if (warning.Length == 0)
            {
                return null;
            }

            return char.ToUpperInvariant(warning[0]) + warning.Substring(1);
        }

        /// <summary>True when deletes are allowed for the connected environment</summary>
        private bool DeletesAllowedHere => ConnectionDetail != null && settings.AreDeletesAllowed(ConnectionDetail.WebApplicationUrl);

        private void UpdateDeletes()
        {
            var allowed = DeletesAllowedHere;
            var text = allowed ? "Deletes: allowed" : "Deletes: blocked";
            var tip = ConnectionDetail == null
                ? "Connect to an environment first: deletes are allowed per environment."
                : allowed
                    ? "Deletes are allowed on this environment: each delete is listed with its data and confirmed by typing the environment's name. Click to block them again."
                    : "Deletes are blocked on this environment. Click to allow them: each delete is still listed with its data and confirmed by typing the environment's name.";

            if (miAllowDeletes != null)
            {
                miAllowDeletes.Checked = allowed;
            }

            if (btnRepoDeletes != null)
            {
                btnRepoDeletes.Text = text;
                btnRepoDeletes.ForeColor = allowed ? Theme.RowConflict : Look.Muted;
                tips.SetToolTip(btnRepoDeletes, tip);
            }

            if (checkDeletesRow != null)
            {
                checkDeletesRow.Button.Text = text;
                checkDeletesRow.Description = allowed
                    ? "Deletes are allowed on " + EnvironmentName + ". Click to block deletes again."
                    : "Deletes are blocked on " + (ConnectionDetail == null ? "the environment" : EnvironmentName) + ". Click to allow them.";
                tips.SetToolTip(checkDeletesRow.Button, tip);
            }

            if (btnReviewDeletes != null)
            {
                btnReviewDeletes.Text = text;
                btnReviewDeletes.ForeColor = allowed ? Theme.RowConflict : Look.Muted;
                tips.SetToolTip(btnReviewDeletes, tip);
            }
        }
    }
}
