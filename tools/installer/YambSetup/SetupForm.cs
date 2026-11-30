namespace YambSetup;

internal sealed class SetupForm : Form
{
    private readonly Action<string, bool, bool> _install;
    private readonly Action _uninstall;
    private readonly TextBox _pathBox = new()
    {
        ReadOnly = true,
        Dock = DockStyle.Fill,
        Padding = new Padding(4)
    };
    private readonly CheckBox _desktopShortcut = new()
    {
        Text = "Prečica na Desktopu",
        AutoSize = true,
        Checked = true
    };

    public SetupForm(Action<string, bool, bool> installAction, Action uninstallAction, string defaultDirectory)
    {
        _install = installAction;
        _uninstall = uninstallAction;
        _pathBox.Text = defaultDirectory;

        Text = "Yamb – instalacija";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(540, 250);
        Padding = new Padding(18);
        Font = new Font("Segoe UI", 9F);

        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Icon is cosmetic.
        }

        var header = new Label
        {
            Text = "Instalacija Yamb-a",
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 14)
        };

        var info = new Label
        {
            Text = "Izaberi direktorijum u koji će biti instalirana igra.\n" +
                   "Instalacija ne zahteva administratora i ne briše sačuvane partije.",
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 12)
        };

        var pathRow = new Panel { Dock = DockStyle.Top, Height = 34 };
        var browse = new Button { Text = "Promeni...", Dock = DockStyle.Right, Width = 96 };
        browse.Click += (_, _) => Browse();
        pathRow.Controls.Add(_pathBox);
        pathRow.Controls.Add(browse);

        var options = new Panel { Dock = DockStyle.Top, Height = 34 };
        _desktopShortcut.Dock = DockStyle.Left;
        options.Controls.Add(_desktopShortcut);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 40,
            Padding = new Padding(0)
        };
        var close = new Button { Text = "Zatvori", DialogResult = DialogResult.Cancel, Width = 90 };
        var uninstallButton = new Button { Text = "Ukloni", Width = 90 };
        var installButton = new Button { Text = "Instaliraj", Width = 110 };
        installButton.Click += (_, _) => _install(_pathBox.Text, _desktopShortcut.Checked, false);
        uninstallButton.Click += (_, _) => _uninstall();
        buttons.Controls.Add(close);
        buttons.Controls.Add(uninstallButton);
        buttons.Controls.Add(installButton);

        Controls.Add(buttons);
        Controls.Add(options);
        Controls.Add(pathRow);
        Controls.Add(info);
        Controls.Add(header);
    }

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Izaberi direktorijum za instalaciju Yamb-a",
            SelectedPath = _pathBox.Text,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _pathBox.Text = dialog.SelectedPath;
    }
}
