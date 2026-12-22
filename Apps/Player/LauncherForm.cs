using System.Diagnostics;

namespace LuoPlayer;

internal sealed class LauncherForm : Form
{
    private readonly TextBox path = new() { Dock = DockStyle.Fill };
    public LauncherForm(string? initialProject = null)
    {
        Text = "LuoEngine 项目启动器";
        ClientSize = new Size(640, 145);
        MinimumSize = new Size(500, 170);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "选择独立项目文件", AutoSize = true }, 0, 0);
        layout.Controls.Add(path, 0, 1);
        var browse = new Button { Text = "浏览…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "LuoEngine 项目 (*.luoproject)|*.luoproject|所有文件 (*.*)|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.FileName;
        };
        layout.Controls.Add(browse, 1, 1);
        var run = new Button { Text = "运行游戏", AutoSize = true };
        run.Click += (_, _) =>
        {
            try
            {
                string project = Path.GetFullPath(path.Text.Trim());
                if (!File.Exists(project)) throw new FileNotFoundException("项目文件不存在。", project);
                var start = new ProcessStartInfo { FileName = Environment.ProcessPath!, UseShellExecute = false };
                if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
                    start.ArgumentList.Add(typeof(LauncherForm).Assembly.Location);
                start.ArgumentList.Add("--from-launcher");
                start.ArgumentList.Add("--project"); start.ArgumentList.Add(project);
                Process.Start(start);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        layout.Controls.Add(run, 2, 1);
        Controls.Add(layout);
        AcceptButton = run;
        foreach (string candidate in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Games", "LUO", "LUO.luoproject"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "Games", "LUO", "LUO.luoproject")
        })
        {
            string defaultProject = Path.GetFullPath(candidate);
            if (File.Exists(defaultProject)) { path.Text = defaultProject; break; }
        }
        if (initialProject != null) path.Text = initialProject;
    }
}
