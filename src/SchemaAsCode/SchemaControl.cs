using McTools.Xrm.Connection;
using Microsoft.Xrm.Sdk;
using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.UI.Guided;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using XrmToolBox.Extensibility;

namespace SchemaAsCode
{
    /// <summary>
    /// Main screen: every difference between dist/schema.json and the environment, grouped by
    /// table, and the guided 4-step update flow
    /// </summary>
    public partial class SchemaControl : PluginControlBase
    {
        private const int StepRepo = 0;
        private const int StepCheck = 1;
        private const int StepReview = 2;
        private const int StepUpdate = 3;

        private readonly Settings settings = Settings.Load();
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 12000, InitialDelay = 450 };

        private List<SchemaChange> changes = new List<SchemaChange>();
        private HashSet<string> ticked = new HashSet<string>();
        private EnvironmentSnapshot snapshot;
        private SchemaFile file;
        private string repoFolder;
        private string staleNote;
        private bool planShown;
        private bool filling;
        private bool busy;
        private int step;
        private FilterBucket reviewFilter = FilterBucket.All;
        private bool showSame;

        private enum FilterBucket
        {
            All,
            Ready,
            Confirm,
            Blocked
        }

        public SchemaControl()
        {
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Font = Look.Body;
            MinimumSize = new Size(Look.Px(760), Look.Px(480));

            BuildShell();
            BuildRepoPage();
            BuildCheckPage();
            BuildReviewPage();
            BuildUpdatePage();
            BuildMoreMenu();

            ArrangeDocking();
            GoTo(StepRepo);
            Native.WatchTheme(this, RefreshAfterThemeChange);

            Load += (s, e) =>
            {
                UpdateEnvironmentChip();
                UpdateDeletes();
                RefreshCurrentPage();
                ArrangeDocking();
            };
        }

        private void RefreshAfterThemeChange()
        {
            Native.StyleMenu(moreMenu);
            if (chkShowSame != null)
            {
                chkShowSame.BackColor = Look.Page;
                chkShowSame.ForeColor = Look.Ink;
            }

            RecolorList();
            lv?.Invalidate();
            if (pages != null && step >= 0 && step < pages.Length && pages[step] is PageHost currentHost)
            {
                currentHost.Fit();
            }

            Invalidate(true);
        }

        /// <summary>The changes listed, for the checks</summary>
        public IReadOnlyList<SchemaChange> Changes => changes;

        /// <summary>The ids ticked, for the checks</summary>
        public IReadOnlyCollection<string> Ticked => ticked;

        /// <summary>Shows a plan without XrmToolBox, for the checks</summary>
        public void ShowForTests(SchemaFile schema, EnvironmentSnapshot environment)
        {
            file = schema;
            snapshot = environment;
            if (!string.IsNullOrWhiteSpace(schema?.Path))
            {
                repoFolder = Path.GetDirectoryName(Path.GetDirectoryName(schema.Path)) ?? repoFolder;
            }

            Show(SchemaPlanner.Plan(schema.Model, environment));
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            repoFolder = settings.GetFolder(detail?.WebApplicationUrl);
            changes = new List<SchemaChange>();
            ticked = new HashSet<string>();
            snapshot = null;
            file = null;
            planShown = false;
            pushDone = false;
            pushLastLines.Clear();
            reviewFilter = FilterBucket.All;
            if (txtRepoFolder != null)
            {
                txtRepoFolder.Text = repoFolder ?? string.Empty;
            }

            UpdateEnvironmentChip();
            UpdateDeletes();

            if (repoFolder != null && Directory.Exists(repoFolder))
            {
                GoTo(StepCheck);
                ExecuteMethod(Reload);
            }
            else
            {
                FillList();
                GoTo(StepRepo);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5 && !busy && !string.IsNullOrEmpty(repoFolder) && Service != null)
            {
                ExecuteMethod(Reload);
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
