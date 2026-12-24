namespace XvrAutoLogin;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // 更新後重新啟動時的參數：--updated "舊檔路徑"
        int idx = Array.IndexOf(args, Updater.UpdatedArg);
        bool justUpdated = idx >= 0;
        string oldFile = justUpdated && idx + 1 < args.Length ? args[idx + 1] : null;

        // 單一執行個體（對應 AHK 的 #SingleInstance Force）
        using var mutex = new Mutex(true, "XvrAutoLogin_SingleInstance", out bool isNew);
        if (!isNew)
        {
            bool acquired = false;

            // 剛更新完：舊版可能還在結束中，等它釋放
            if (justUpdated)
            {
                try { acquired = mutex.WaitOne(10000); }
                catch (AbandonedMutexException) { acquired = true; }
            }

            if (!acquired)
            {
                MessageBox.Show("程式已經在執行中。", "XVR 自動登入", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        // 清掉更新留下的舊版檔案（背景執行，不影響開啟速度）
        Task.Run(() => Updater.CleanupOldVersion(oldFile));

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(justUpdated));
    }
}
