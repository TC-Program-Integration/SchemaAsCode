using System;
using System.Drawing;
using System.Windows.Forms;
using SchemaAsCode.UI.Guided;

namespace SchemaAsCode.Forms
{
    /// <summary>
    /// Shows what is about to happen and asks to go ahead. With <c>typeToConfirm</c>, the button
    /// stays off until that text (the environment's name) is typed: used before deletes and
    /// changes that can't be undone
    /// </summary>
    public class ConfirmDialog : Form
    {
        public ConfirmDialog(string title, string header, string text, string button, string typeToConfirm = null)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(900), Look.Px(560));
            MinimumSize = new Size(Look.Px(540), Look.Px(340));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            var top = new VStack
            {
                Dock = DockStyle.Top,
                Inset = new Padding(Look.Px(20), Look.Px(16), Look.Px(20), Look.Px(10)),
                Gap = Look.Px(6),
                BackColor = Look.Page
            };
            top.Controls.Add(Ui.Heading(header));

            var txt = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = Look.Mono,
                Text = text,
                BorderStyle = BorderStyle.None,
                BackColor = Look.Surface,
                ForeColor = Look.Ink
            };
            var bodyPad = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Look.Px(20), 0, Look.Px(20), Look.Px(12)),
                BackColor = Look.Page
            };
            var bodyFrame = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(1),
                BackColor = Look.Line
            };
            var bodyInner = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Look.Px(10)),
                BackColor = Look.Surface
            };
            bodyInner.Controls.Add(txt);
            bodyFrame.Controls.Add(bodyInner);
            bodyPad.Controls.Add(bodyFrame);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = Look.Px(68),
                BackColor = Look.Surface,
                Tag = "surface"
            };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Look.Line))
                {
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                }
            };

            var btnOk = Ui.Primary(button);
            btnOk.DialogResult = DialogResult.OK;
            var btnCancel = Ui.Secondary("Cancel");
            btnCancel.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnOk);

            TextBox typed = null;
            Label prompt = null;
            if (!string.IsNullOrEmpty(typeToConfirm))
            {
                prompt = new Label
                {
                    AutoSize = true,
                    UseMnemonic = false,
                    Font = Look.Body,
                    ForeColor = Look.Ink,
                    Text = $"Type {typeToConfirm} to confirm:"
                };
                typed = new TextBox
                {
                    Width = Look.Px(240),
                    Font = Look.Body,
                    BackColor = Look.Surface,
                    ForeColor = Look.Ink
                };
                Native.StyleInput(typed);
                btnOk.Enabled = false;
                btnOk.Apply();
                typed.TextChanged += (s, e) =>
                {
                    btnOk.Enabled = string.Equals(typed.Text.Trim(), typeToConfirm, StringComparison.OrdinalIgnoreCase);
                    btnOk.Apply();
                };
                footer.Controls.Add(prompt);
                footer.Controls.Add(typed);
            }

            footer.Layout += (s, e) =>
            {
                var edge = Look.Px(20);
                btnCancel.Location = new Point(footer.Width - edge - btnCancel.Width, (footer.Height - btnCancel.Height) / 2);
                btnOk.Location = new Point(btnCancel.Left - Look.Px(8) - btnOk.Width, (footer.Height - btnOk.Height) / 2);
                if (typed != null && prompt != null)
                {
                    prompt.Location = new Point(edge, (footer.Height - prompt.Height) / 2);
                    typed.Location = new Point(prompt.Right + Look.Px(10), (footer.Height - typed.Height) / 2);
                }
            };

            Controls.Add(bodyPad);
            Controls.Add(top);
            Controls.Add(footer);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            if (typed != null)
            {
                Shown += (s, e) => typed.Focus();
            }

            Native.WatchTheme(this);
        }
    }
}
