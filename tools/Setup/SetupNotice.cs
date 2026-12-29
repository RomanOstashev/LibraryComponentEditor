using System.Drawing;
using System.Windows.Forms;

namespace LibraryComponentEditor.Setup
{
    internal static class SetupNotice
    {
        internal static void Show(Form owner, Icon icon, string title, string message)
        {
            using (var logo = icon.ToBitmap())
            using (var dialog = new Form
            {
                Text = title,
                Icon = icon,
                Font = SystemFonts.MessageBoxFont,
                AutoScaleDimensions = new SizeF(96F, 96F),
                AutoScaleMode = AutoScaleMode.Dpi,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
                TopMost = true,
                ShowInTaskbar = owner == null,
                MaximizeBox = false,
                MinimizeBox = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(400, 0)
            })
            {
                var layout = new TableLayoutPanel
                {
                    AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                layout.Controls.Add(new PictureBox { Image = logo, Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.CenterImage }, 0, 0);
                layout.Controls.Add(new Label { Text = message, AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(8, 3, 3, 10) }, 1, 0);
                var ok = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right };
                layout.Controls.Add(ok, 1, 1);
                dialog.AcceptButton = dialog.CancelButton = ok;
                dialog.Controls.Add(layout);
                if (owner == null)
                    dialog.ShowDialog();
                else
                    dialog.ShowDialog(owner);
            }
        }
    }
}
