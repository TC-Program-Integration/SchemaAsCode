using SchemaAsCode;
using System;
using System.Collections.Generic;
using SchemaAsCode.AppCode;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.UI.Guided;
using System.Linq;
using System.Windows.Forms;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>The tick rules and the screen, with a real plan</summary>
    internal static class UiChecks
    {
        public static void Run()
        {
            var env = Env.Full();
            var schema = Env.Schema("full.json");
            env.Push(schema);
            schema.Tables.Single(t => t.LogicalName == "ft_request").Columns.RemoveAll(c => c.LogicalName == "ft_counter");
            schema.Choices.Single().Options[0].Label[1033] = "Level A+";
            var plan = env.Plan(schema);

            var defaults = TickRules.Defaults(plan);
            Check(defaults.Contains("UpdateOption:options:ft_level/123450000") && !defaults.Any(id => id.StartsWith("DeleteColumn")), "ready changes are ticked, deletes aren't");

            var delete = plan.Single(c => c.Kind == ChangeKind.DeleteColumn).Id;
            var withDelete = TickRules.Tick(plan, defaults, delete, _ => true);
            Check(withDelete.Contains(delete), "a delete can be ticked by hand");
            var blocked = env.Plan(WithBlock());
            Check(TickRules.Tick(blocked, TickRules.Defaults(blocked), blocked.First(c => c.State == ChangeState.Blocked).Id, _ => true).All(id => blocked.Single(c => c.Id == id).CanTick), "a blocked change can't be ticked");

            // A table made outside the solution: its changes wait for the adoption
            var handMade = Env.Full();
            handMade.Push(Env.Schema("full.json"));
            handMade.Service.Entities.Remove("ft_simulator");
            handMade.Service.Components.Clear();
            var relabelled = Env.Schema("full.json");
            relabelled.Tables.Single(t => t.LogicalName == "ft_request").Columns.Single(c => c.LogicalName == "ft_duedate").Display[1033] = "Due on";
            var adoptPlan = handMade.Plan(relabelled);
            var waiting = adoptPlan.FirstOrDefault(c => c.Path == "ft_request/ft_duedate" && c.Kind == ChangeKind.UpdateColumn && c.Prerequisites.Any(p => p.StartsWith("Adopt:")));
            if (waiting != null)
            {
                var refused = TickRules.Tick(adoptPlan, TickRules.Defaults(adoptPlan), waiting.Id, _ => false);
                Check(!refused.Contains(waiting.Id), "refusing the adoption leaves the change unticked");
                var accepted = TickRules.Tick(adoptPlan, TickRules.Defaults(adoptPlan), waiting.Id, _ => true);
                Check(accepted.Contains(waiting.Id) && waiting.Prerequisites.All(accepted.Contains), "accepting ticks the adoption too");
                var untick = TickRules.Untick(adoptPlan, accepted, waiting.Prerequisites.First(p => p.StartsWith("Adopt:")));
                Check(!untick.Contains(waiting.Id), "unticking the adoption unticks what waits for it");
            }
            else Check(false, "a change waiting for an adoption was expected\n      " + Env.Show(adoptPlan.Where(c => c.State != ChangeState.Same)));

            using (var form = new Form())
            {
                var control = new SchemaControl { Dock = DockStyle.Fill };
                form.Controls.Add(control);
                form.Show();
                control.ShowForTests(SchemaFile.Parse(Fixture("full.json").Replace("\"Level A\"", "\"Level A+\"")), env.Read(Env.Schema("full.json")));
                Application.DoEvents();
                Check(control.Changes.Count > 0 && control.Ticked.Count == control.Changes.Count(c => c.TickedByDefault), "the screen lists the plan and ticks the defaults");
                form.Close();
            }

            Screen();
        }

        /// <summary>Every control under a control, at any depth</summary>
        private static IEnumerable<Control> Descendants(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var grandchild in Descendants(child)) yield return grandchild;
            }
        }

        private static bool ShownInParent(Control child)
        {
            for (var c = child; c != null; c = c.Parent)
            {
                if (!c.Visible) return false;
            }
            return true;
        }

        /// <summary>The main screen as the user sees it: guided shell, deletes state, groups, tiles and width</summary>
        private static void Screen()
        {
            var env = Env.Full();
            var schema = Env.Schema("full.json");
            using (var control = new SchemaControl { Dock = DockStyle.Fill })
            using (var host = new Form { Width = 1200, Height = 700 })
            {
                host.Controls.Add(control);
                host.Show();
                Application.DoEvents();

                var header = Descendants(control).OfType<HeaderBar>().Single();
                var stepper = Descendants(control).OfType<StepperBar>().Single();
                var footer = Descendants(control).OfType<FooterBar>().Single();
                Check(stepper.Current == 0, "starts on step 0 (Get schema)");
                Check(!footer.Back.Visible, "Back button hidden on step 0");
                Check(footer.Primary.Visible, "Primary button visible on step 0");

                var repoDeletes = Descendants(control).OfType<FlatButton>().Single(b => b.Name == "btnRepoDeletes");
                Check(ShownInParent(repoDeletes) && repoDeletes.Text == "Deletes: blocked",
                    "deletes state is visible on step 0: " + repoDeletes.Text);

                control.ShowForTests(SchemaFile.Parse(Fixture("full.json")), env.Read(schema));
                Application.DoEvents();
                Check(stepper.Current == 2, "ShowForTests moves to step 2 (Review)");

                var deletes = Descendants(control).OfType<FlatButton>().Single(b => b.Name == "btnDeletes");
                Check(ShownInParent(deletes) && deletes.Text == "Deletes: blocked",
                    "deletes state is on the main Review screen: " + deletes.Text);

                var list = Descendants(control).OfType<ListView>().Single(l => l.Name == "list");
                Check(ShownInParent(list), "list visible on Review step");
                // Regression: the list's native handle inserts rows and reports them as ticks; that must not change the ticks
                var before = control.Ticked.OrderBy(id => id).ToList();
                Application.DoEvents();
                Check(control.Ticked.OrderBy(id => id).SequenceEqual(before) && list.CheckedItems.Count == before.Count,
                    "showing the list does not change the ticks: " + list.CheckedItems.Count + " checked, " + before.Count + " ticked");
                Check(list.ShowGroups && list.Groups.Count > 0 && list.Items.Cast<ListViewItem>().All(i => i.Group != null),
                    "rows are grouped by table");
                var tiles = Descendants(control).OfType<StatTile>().ToList();
                Check(tiles.Count == 4, "four summary StatTiles shown on Review");
                host.Close();
            }

            // At 1000 px the guided header, footer and review bar must stay within bounds without overlapping.
            using (var narrow = new SchemaControl { Dock = DockStyle.Fill })
            using (var host = new Form { Width = 1000, Height = 700 })
            {
                host.Controls.Add(narrow);
                host.Show();
                narrow.ShowForTests(SchemaFile.Parse(Fixture("full.json")), env.Read(schema));
                host.PerformLayout();
                narrow.PerformLayout();
                Application.DoEvents();
                var header = Descendants(narrow).OfType<HeaderBar>().Single();
                var stepper = Descendants(narrow).OfType<StepperBar>().Single();
                var footer = Descendants(narrow).OfType<FooterBar>().Single();
                Check(stepper.Right <= header.Chip.Left, "stepper fits before env chip at 1000 px");
                Check(header.Chip.Right <= header.Help.Left, "env chip fits before Help at 1000 px");
                Check(header.Help.Right <= header.More.Left && header.More.Right <= header.ClientSize.Width, "header buttons fit inside 1000 px width");
                Check(footer.Primary.Right <= footer.ClientSize.Width, "footer primary button fits inside 1000 px width");
                var showSame = Descendants(narrow).OfType<CheckBox>().Single();
                var deletesBtn = Descendants(narrow).OfType<FlatButton>().Single(b => b.Name == "btnDeletes");
                Check(showSame.Right <= deletesBtn.Left, "review filter bar does not overlap at 1000 px");
                Check(header.ThemeButton != null && header.ThemeButton.Visible && header.ThemeButton.Right <= header.Chip.Left, "theme toggle fits before env chip at 1000 px");

                XrmTools.UI.Theme.KeepInMemory = true;
                try
                {
                    foreach (var kind in XrmTools.UI.Theme.ExplicitThemes)
                    {
                        XrmTools.UI.Theme.SetTheme(kind, save: false);
                        Application.DoEvents();
                        var expected = XrmTools.UI.Theme.ForKind(kind);
                        Check(narrow.BackColor.ToArgb() == expected.Page.ToArgb(), "theme " + kind + " updates SchemaAsCode Page background");
                        var narrowList = Descendants(narrow).OfType<ListView>().Single();
                        Check(narrowList.BackColor.ToArgb() == expected.Surface.ToArgb(), "theme " + kind + " updates SchemaAsCode ListView Surface background");
                    }
                }
                finally
                {
                    XrmTools.UI.Theme.SetTheme(XrmTools.UI.ThemeKind.System, save: false);
                }
                host.Close();
            }
        }

        /// <summary>full.json with a column type change: a blocked update</summary>
        private static SchemaAsCode.AppCode.Model.SchemaModel WithBlock()
        {
            var schema = Env.Schema("full.json");
            schema.Tables.Single(t => t.LogicalName == "ft_request").Columns.Single(c => c.LogicalName == "ft_ratio").Type = "decimal";
            return schema;
        }
    }
}
