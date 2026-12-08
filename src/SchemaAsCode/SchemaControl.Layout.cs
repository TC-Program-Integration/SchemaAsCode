using SchemaAsCode.AppCode;
using SchemaAsCode.UI.Guided;
using System;
using System.Drawing;
using System.Windows.Forms;
using XrmTools.UI;

namespace SchemaAsCode
{
    public partial class SchemaControl
    {
        private HeaderBar header;
        private StepperBar stepper;
        private FooterBar footer;
        private BusyBar busyBar;
        private NoticeStrip notice;
        private Panel pagesHost;
        private Control[] pages;
        private ContextMenuStrip moreMenu;
        private ToolStripMenuItem miAllowDeletes;

        private void BuildShell()
        {
            header = new HeaderBar();
            stepper = new StepperBar("Get schema", "Check", "Review", "Update") { Name = "stepper" };
            stepper.StepClicked += idx =>
            {
                if (!busy && idx <= MaxReachableStep())
                {
                    GoTo(idx);
                }
            };
            header.Host(stepper);
            header.Help.Click += (s, e) => ShowHelp();
            header.More.Click += (s, e) => moreMenu.Show(header.More, new Point(0, header.More.Height));
            tips.SetToolTip(header.ThemeButton, "Switch visual theme (Light, Dark, Midnight, Forest, Sand)");
            tips.SetToolTip(header.Help, "What Schema as Code does and how to use it");
            tips.SetToolTip(header.More, "More options: allow deletes, publish again, forget environment answers");

            notice = new NoticeStrip();
            notice.VisibleChanged += (s, e) => ArrangeDocking();

            busyBar = new BusyBar();
            busyBar.Stop.Visible = false;

            footer = new FooterBar();
            footer.Back.Click += (s, e) =>
            {
                if (!busy && step > StepRepo)
                {
                    GoTo(step - 1);
                }
            };
            footer.Primary.Click += (s, e) => OnPrimary();

            pagesHost = new Panel { Name = "pagesHost", Dock = DockStyle.Fill, BackColor = Look.Page };
            pages = new Control[4];

            Controls.Add(pagesHost);
            Controls.Add(busyBar);
            Controls.Add(notice);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void BuildMoreMenu()
        {
            moreMenu = new ContextMenuStrip();
            miAllowDeletes = new ToolStripMenuItem("Allow deletes here")
            {
                CheckOnClick = true,
                ToolTipText = "Deletes are refused on this environment until this is ticked"
            };
            miAllowDeletes.Click += (s, e) => ToggleDeletes();

            var reloadItem = new ToolStripMenuItem("Reload from repo and org (F5)")
            {
                ToolTipText = "Read dist/schema.json and Dataverse metadata again"
            };
            reloadItem.Click += (s, e) =>
            {
                if (!busy && !string.IsNullOrEmpty(repoFolder))
                {
                    ExecuteMethod(Reload);
                }
            };

            var publishAgainItem = new ToolStripMenuItem("Publish again")
            {
                ToolTipText = "Publish the tables of the changes pushed in this session again. Use it when the publish failed."
            };
            publishAgainItem.Click += (s, e) => ExecuteMethod(PublishAgain);

            var forgetItem = new ToolStripMenuItem("Forget environment answers...")
            {
                ToolTipText = "Ask again whether each remembered environment is development or test, at the next push. Deletes are blocked again."
            };
            forgetItem.Click += (s, e) => ForgetEnvironmentAnswers();

            moreMenu.Opening += (s, e) =>
            {
                miAllowDeletes.Checked = DeletesAllowedHere;
                miAllowDeletes.Enabled = ConnectionDetail != null && !busy;
                reloadItem.Enabled = !busy && !string.IsNullOrEmpty(repoFolder) && Service != null;
                publishAgainItem.Enabled = !busy && lastPushed.Count > 0 && Service != null;
            };

            moreMenu.Items.AddRange(new ToolStripItem[]
            {
                miAllowDeletes,
                reloadItem,
                publishAgainItem,
                new ToolStripSeparator(),
                forgetItem,
                new ToolStripSeparator(),
                ThemeToggleButton.CreateThemeSubmenu()
            });
            Native.StyleMenu(moreMenu);
        }

        private void RegisterPage(int index, Control page)
        {
            pages[index] = page;
            page.Visible = false;
            pagesHost.Controls.Add(page);
        }

        private void GoTo(int nextStep)
        {
            step = Math.Max(StepRepo, Math.Min(StepUpdate, nextStep));
            for (var i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null)
                {
                    pages[i].Visible = i == step;
                }
            }

            RefreshCurrentPage();
            if (pages[step] is PageHost host)
            {
                host.Fit();
            }

            ArrangeDocking();
        }

        private int MaxReachableStep()
        {
            if (planShown && ticked.Count > 0)
            {
                return StepUpdate;
            }

            if (planShown)
            {
                return StepReview;
            }

            return string.IsNullOrWhiteSpace(repoFolder) ? StepRepo : StepCheck;
        }

        private void RefreshCurrentPage()
        {
            switch (step)
            {
                case StepRepo:
                    RefreshRepoPage();
                    break;
                case StepCheck:
                    RefreshCheckPage();
                    break;
                case StepReview:
                    RefreshReviewPage();
                    break;
                case StepUpdate:
                    RefreshUpdatePage();
                    break;
            }

            RefreshStepper();
            UpdateFooter();
        }

        private void RefreshStepper()
        {
            var max = MaxReachableStep();
            stepper.Set(step, new[] { true, max >= StepCheck, max >= StepReview, max >= StepUpdate });
        }

        private void UpdateFooter()
        {
            footer.Back.Visible = step > StepRepo;
            footer.Back.Enabled = !busy;
            footer.Back.Text = step == StepUpdate && pushDone ? "Back to review" : "Back";

            switch (step)
            {
                case StepRepo:
                    footer.Primary.Text = string.IsNullOrWhiteSpace(repoFolder) ? "Choose folder..." : "Next";
                    footer.Primary.Enabled = !busy;
                    footer.Hint = string.IsNullOrWhiteSpace(repoFolder)
                        ? "Pick your repository folder containing dist/schema.json."
                        : "Continue to check dist/schema.json against Dataverse.";
                    tips.SetToolTip(footer.Primary, "Pick the repository folder or continue to Check");
                    break;

                case StepCheck:
                    footer.Primary.Text = "Reload from repo and org";
                    footer.Primary.Enabled = !busy && !string.IsNullOrWhiteSpace(repoFolder) && Service != null;
                    footer.Hint = Service == null
                        ? "Connect to a Dataverse environment in XrmToolBox first."
                        : string.IsNullOrWhiteSpace(repoFolder)
                            ? "Choose a repository folder first."
                            : "Reads dist/schema.json and Dataverse metadata. Nothing is modified yet.";
                    tips.SetToolTip(footer.Primary, "Read dist/schema.json and the environment, then list every difference (F5)");
                    break;

                case StepReview:
                    var prodBlocked = IsProductionRefused();
                    footer.Primary.Text = "Next (" + ticked.Count + ")";
                    footer.Primary.Enabled = !busy && planShown && ticked.Count > 0 && !prodBlocked;
                    footer.Hint = prodBlocked
                        ? "Pushes are blocked on production environments."
                        : ticked.Count == 0
                            ? "Tick the rows you want to apply, then continue."
                            : ticked.Count + " change(s) selected to apply.";
                    tips.SetToolTip(footer.Primary, "Review selected changes before applying them");
                    break;

                case StepUpdate:
                    if (pushDone)
                    {
                        footer.Primary.Text = "Reload and check again";
                        footer.Primary.Enabled = !busy && Service != null && !string.IsNullOrWhiteSpace(repoFolder);
                        footer.Hint = "Reload from repo and Dataverse to confirm everything now matches.";
                        tips.SetToolTip(footer.Primary, "Re-read schema and environment");
                    }
                    else
                    {
                        footer.Primary.Text = "Push " + ticked.Count + " change(s)";
                        footer.Primary.Enabled = !busy && ticked.Count > 0 && !IsProductionRefused();
                        footer.Hint = IsProductionRefused()
                            ? "Pushes are blocked on production."
                            : "Confirms deletes/risky items, applies changes, and publishes once.";
                        tips.SetToolTip(footer.Primary, "Confirm and apply the ticked changes to Dataverse");
                    }
                    break;
            }

            footer.Primary.Apply();
            footer.Back.Apply();
            footer.PerformLayout();
        }

        private void OnPrimary()
        {
            if (busy)
            {
                return;
            }

            switch (step)
            {
                case StepRepo:
                    if (string.IsNullOrWhiteSpace(repoFolder))
                    {
                        ChooseRepoFolder();
                    }
                    else
                    {
                        GoTo(StepCheck);
                    }
                    break;

                case StepCheck:
                    ExecuteMethod(Reload);
                    break;

                case StepReview:
                    pushDone = false;
                    GoTo(StepUpdate);
                    break;

                case StepUpdate:
                    if (pushDone)
                    {
                        pushDone = false;
                        ExecuteMethod(Reload);
                    }
                    else
                    {
                        ExecuteMethod(Push);
                    }
                    break;
            }
        }

        private void ArrangeDocking()
        {
            foreach (var control in new Control[] { pagesHost, busyBar, notice, footer, header })
            {
                Controls.SetChildIndex(control, Controls.Count - 1);
            }
        }

        private void SetBusy(bool running, string message = null)
        {
            busy = running;
            busyBar.Message = message ?? string.Empty;
            busyBar.SetProgress(running ? -1 : (int?)null);
            UpdateFooter();
            RefreshStepper();
            ArrangeDocking();
        }

        private bool IsProductionRefused()
        {
            return ConnectionDetail != null
                && EnvironmentGuard.Decide(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText) == EnvironmentDecision.Refused;
        }

        private void UpdateEnvironmentChip()
        {
            var detail = ConnectionDetail;
            if (detail == null)
            {
                header.Chip.Set("Not connected", Severity.Info);
                header.PerformLayout();
                return;
            }

            switch (EnvironmentGuard.Decide(settings, detail.WebApplicationUrl, detail.EnvironmentText))
            {
                case EnvironmentDecision.Allowed:
                    header.Chip.Set(EnvironmentName + ": dev/test", Severity.Good);
                    break;
                case EnvironmentDecision.Refused:
                    header.Chip.Set(EnvironmentName + ": production, pushes blocked", Severity.Danger);
                    break;
                default:
                    header.Chip.Set(EnvironmentName + ": type not confirmed", Severity.Warn);
                    break;
            }

            header.PerformLayout();
        }
    }
}
