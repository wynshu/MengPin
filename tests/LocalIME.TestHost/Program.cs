using System.Text;

namespace LocalIME.TestHost;

/// <summary>
/// 端到端测试用的最小宿主：一个带多行文本框的窗口，标题固定为 "LocalIME TestHost"，
/// 文本框内容变化时实时写入命令行指定的文件（UTF-8），供自动化脚本读取，不依赖剪贴板。
/// </summary>
internal static class Program
{
    public const string HostTitle = "LocalIME TestHost";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string outFile = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "localime_host.txt");

        var form = new Form
        {
            Text = HostTitle,
            Width = 720,
            Height = 380,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(260, 180),
            TopMost = true,
        };
        var box = new TextBox
        {
            Multiline = true,
            Dock = DockStyle.Fill,
            Font = new Font("Microsoft YaHei UI", 14f),
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            AcceptsTab = true,
        };
        box.TextChanged += (_, _) =>
        {
            try
            {
                File.WriteAllText(outFile, box.Text, new UTF8Encoding(false));
            }
            catch
            {
                // 测试宿主忽略写文件失败
            }
        };
        form.Controls.Add(box);
        form.Shown += (_, _) =>
        {
            File.WriteAllText(outFile, box.Text, new UTF8Encoding(false));
            box.Focus();
        };
        Application.Run(form);
    }
}