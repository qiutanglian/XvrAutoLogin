namespace XvrAutoLogin;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // 單一執行個體（對應 AHK 的 #SingleInstance Force）
        using var mutex = new Mutex(true, "XvrAutoLogin_SingleInstance", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("程式已經在執行中。", "XVR 自動登入", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
