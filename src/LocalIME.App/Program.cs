using System.Threading;
using System.Windows.Forms;

namespace LocalIME.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "LocalIME.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("萌拼输入法已经在运行了。\n\n轻按一下 Shift 可以切换中/英文。", "萌拼输入法", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            string dataDir = AppPaths.FindDataDir();
            var tray = new TrayApp(dataDir);
            Application.Run(tray);
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动失败：" + ex.Message, "萌拼输入法", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}