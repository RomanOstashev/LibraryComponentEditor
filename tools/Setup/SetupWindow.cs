using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LibraryComponentEditor.Setup
{
    internal sealed class SetupWindow : Form
    {
        private readonly TextBox location = new TextBox { Name = "RengaLocation", Dock = DockStyle.Fill };
        private readonly TextBox archive = new TextBox { Name = "SdkArchive", Dock = DockStyle.Fill };
        private readonly RadioButton offline = new RadioButton
        {
            Name = "OfflineMode", Text = "Офлайн - из локального ZIP-архива", AutoSize = true
        };
        private readonly RadioButton online = new RadioButton
        {
            Name = "OnlineMode", Text = "Онлайн - скачать SDK", AutoSize = true, Checked = true
        };
        private readonly TextBox url = new TextBox
        {
            Name = "SdkDownloadUrl", ReadOnly = true, Dock = DockStyle.Fill, Text = RengaSdkArchive.DownloadUrl
        };
        private readonly Button browseLocation = BrowseButton("BrowseLocation");
        private readonly Button browseArchive = BrowseButton("BrowseArchive");
        private readonly Button install = new Button { Name = "Install", Text = "Установить", AutoSize = true };
        private readonly Button cancel = new Button { Name = "Cancel", Text = "Отмена", AutoSize = true };
        private readonly Label status = new Label { Name = "InstallStatus", AutoSize = true };
        private readonly Button repositoryLink = new Button
        {
            Name = "RepositoryLink", Tag = SetupBrand.RepositoryUrl, AccessibleName = "Открыть репозиторий LCE на GitHub",
            AccessibleRole = AccessibleRole.Link, Size = new Size(32, 32), FlatStyle = FlatStyle.Flat,
            BackColor = SystemColors.Control, Cursor = Cursors.Hand, Anchor = AnchorStyles.Left
        };
        private readonly Bitmap repositoryLogo;
        private readonly ToolTip linkTooltip = new ToolTip();
        private bool installing;

        internal int ExitCode { get; private set; }

        internal SetupWindow(Icon icon)
        {
            Text = PluginInstaller.PluginName + " - установка";
            Icon = icon;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            MinimumSize = new Size(660, 0);

            var content = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 1
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            Controls.Add(content);

            content.Controls.Add(Description("Папка Renga (с файлом Renga.exe):"));
            content.Controls.Add(PathRow(location, browseLocation));
            location.Text = DefaultLocation();

            content.Controls.Add(CreateInstallationModes());
            content.Controls.Add(status);

            repositoryLogo = SetupBrand.LoadRepositoryLogo(repositoryLink.BackColor);
            repositoryLink.Image = repositoryLogo;
            repositoryLink.FlatAppearance.BorderSize = 0;
            linkTooltip.SetToolTip(repositoryLink, SetupBrand.RepositoryUrl);
            content.Controls.Add(CreateFooter());
            AcceptButton = install;
            CancelButton = cancel;

            BindEvents();
            RefreshControls();
        }

        private GroupBox CreateInstallationModes()
        {
            var mode = new GroupBox { Text = "Способ установки", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8) };
            var modes = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1 };
            modes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            modes.Controls.Add(online);
            modes.Controls.Add(Description("Загрузка официального SDK начнётся только после нажатия «Установить». Адрес:"));
            modes.Controls.Add(url);
            modes.Controls.Add(offline);
            modes.Controls.Add(Description("Выберите заранее скачанный официальный SDK. Интернет не требуется."));
            modes.Controls.Add(PathRow(archive, browseArchive));
            mode.Controls.Add(modes);
            return mode;
        }

        private TableLayoutPanel CreateFooter()
        {
            var actions = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, WrapContents = false
            };
            actions.Controls.Add(cancel);
            actions.Controls.Add(install);
            var footer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.Controls.Add(repositoryLink, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            return footer;
        }

        private void BindEvents()
        {
            browseLocation.Click += (_, __) => ChooseLocation();
            browseArchive.Click += (_, __) => ChooseArchive();
            location.TextChanged += (_, __) => RefreshControls();
            archive.TextChanged += (_, __) => RefreshControls();
            offline.CheckedChanged += (_, __) => RefreshControls();
            online.CheckedChanged += (_, __) => RefreshControls();
            install.Click += InstallClicked;
            cancel.Click += (_, __) => Close();
            repositoryLink.Click += (_, __) => OpenRepository();
        }

        private static Button BrowseButton(string name) =>
            new Button { Name = name, Text = "…", Width = 32, AutoSize = false, Height = 24, Margin = new Padding(4, 3, 0, 3) };

        private static Label Description(string text) => new Label
        {
            Text = text, AutoSize = true, Margin = new Padding(3, 5, 3, 3), MaximumSize = new Size(590, 0)
        };

        private static Control PathRow(TextBox path, Button browse)
        {
            var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(path, 0, 0);
            row.Controls.Add(browse, 1, 0);
            return row;
        }

        private static string DefaultLocation()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{AD5DA106-F1CF-453A-9E44-510164E2F932}"))
                return key?.GetValue("InstallLocation") as string ?? "";
        }

        private void ChooseLocation()
        {
            using (var dialog = new FolderBrowserDialog
            {
                Description = "Выберите папку установки Renga, в которой находится Renga.exe.",
                ShowNewFolderButton = false,
                SelectedPath = location.Text
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    location.Text = dialog.SelectedPath;
            }
        }

        private void ChooseArchive()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Выберите официальный ZIP-архив Renga SDK",
                Filter = "ZIP-архивы (*.zip)|*.zip",
                CheckFileExists = true,
                Multiselect = false
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    archive.Text = dialog.FileName;
            }
        }

        private void OpenRepository()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(SetupBrand.RepositoryUrl) { UseShellExecute = true })) { }
            }
            catch (Exception error)
            {
                SetupNotice.Show(this, Icon, "Не удалось открыть GitHub",
                    SetupBrand.RepositoryUrl + Environment.NewLine + error.Message);
            }
        }

        private void RefreshControls()
        {
            location.Enabled = browseLocation.Enabled = offline.Enabled = online.Enabled = !installing;
            archive.Enabled = browseArchive.Enabled = !installing && offline.Checked;
            cancel.Enabled = repositoryLink.Enabled = !installing;
            install.Enabled = !installing && !string.IsNullOrWhiteSpace(location.Text) &&
                (online.Checked || (offline.Checked && !string.IsNullOrWhiteSpace(archive.Text)));
        }

        private async void InstallClicked(object sender, EventArgs args)
        {
            if (installing || !install.Enabled)
                return;
            installing = true;
            RefreshControls();
            try
            {
                InstallRequest request = online.Checked
                    ? InstallRequest.FromOnline(location.Text.Trim())
                    : InstallRequest.FromArchive(location.Text.Trim(), archive.Text.Trim());
                status.Text = request.Online ? "Онлайн-установка: загрузка и проверка SDK…" : "Офлайн-установка: проверка SDK…";
                // Keep the COM importer on its own STA thread; never block the UI.
                var warning = await InstallOnStaThread(request);
                ExitCode = 0;
                status.Text = "Установка завершена.";
                var message = "Плагин установлен. Перезапустите Renga. Откройте проект и запустите LCE.";
                if (!string.IsNullOrEmpty(warning))
                    message += Environment.NewLine + warning;
                SetupNotice.Show(this, Icon, "Установка завершена", message);
            }
            catch (Exception error)
            {
                ExitCode = 1;
                status.Text = "Установка не завершена.";
                SetupNotice.Show(this, Icon, "Ошибка установки", error.Message);
                return;
            }
            finally
            {
                installing = false;
                RefreshControls();
            }
            Close();
        }

        private static Task<string> InstallOnStaThread(InstallRequest request)
        {
            var completion = new TaskCompletionSource<string>();
            var worker = new Thread(() =>
            {
                try { completion.SetResult(PluginInstaller.Install(request)); }
                catch (Exception error) { completion.SetException(error); }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return completion.Task;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (installing)
                e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                repositoryLogo?.Dispose();
                linkTooltip.Dispose();
            }
        }
    }
}
