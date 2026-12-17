using System.Diagnostics;
using System.Text.Json;

namespace XvrAutoLogin;

public class MainForm : Form
{
    private readonly TextBox txtIp = new();
    private readonly TextBox txtUser = new();
    private readonly TextBox txtPassword = new();
    private readonly CheckBox chkShowPassword = new();
    private readonly ComboBox cboProtocol = new();
    private readonly NumericUpDown numWait = new();
    private readonly CheckBox chkAutoEnter = new();
    private readonly Button btnStart = new();
    private readonly Button btnSettings = new();
    private readonly Label lblStatus = new();
    private readonly ToolTip toolTip = new();

    /// <summary>瀏覽器執行檔路徑；空字串 = 系統預設瀏覽器</summary>
    private string browserPath = "";

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XvrAutoLogin", "settings.json");

    public MainForm()
    {
        Text = "XVR 自動登入";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 360);
        Font = new Font("Microsoft JhengHei UI", 10F);

        int labelX = 20, inputX = 150, inputW = 260, y = 20, rowH = 38;

        AddLabel("IP 位址", labelX, y);
        txtIp.SetBounds(inputX, y - 3, inputW, 27);
        txtIp.PlaceholderText = "例如 192.168.0.160";
        Controls.Add(txtIp);
        y += rowH;

        AddLabel("帳號", labelX, y);
        txtUser.SetBounds(inputX, y - 3, inputW, 27);
        Controls.Add(txtUser);
        y += rowH;

        AddLabel("密碼", labelX, y);
        txtPassword.SetBounds(inputX, y - 3, inputW, 27);
        txtPassword.UseSystemPasswordChar = true;
        Controls.Add(txtPassword);
        y += 30;

        chkShowPassword.Text = "顯示密碼";
        chkShowPassword.SetBounds(inputX, y, 120, 24);
        chkShowPassword.CheckedChanged += (_, _) => txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;
        Controls.Add(chkShowPassword);
        y += rowH;

        // 下拉選單（目前僅預留，尚未參與登入流程）
        AddLabel("傳輸協定", labelX, y);
        cboProtocol.SetBounds(inputX, y - 3, inputW, 27);
        cboProtocol.DropDownStyle = ComboBoxStyle.DropDownList;
        cboProtocol.Items.AddRange(new object[] { "TCP", "UDP", "群播" });
        cboProtocol.SelectedIndex = 0;
        Controls.Add(cboProtocol);
        y += rowH;

        AddLabel("等待載入 (ms)", labelX, y);
        numWait.SetBounds(inputX, y - 3, 100, 27);
        numWait.Minimum = 500;
        numWait.Maximum = 30000;
        numWait.Increment = 500;
        numWait.Value = 3000;
        Controls.Add(numWait);
        y += rowH;

        chkAutoEnter.Text = "填完後自動按 Enter 登入";
        chkAutoEnter.SetBounds(inputX, y - 3, inputW, 24);
        chkAutoEnter.Checked = true;
        Controls.Add(chkAutoEnter);
        y += 34;

        btnStart.Text = "啟動";
        btnStart.SetBounds(inputX, y, inputW, 34);
        btnStart.Click += BtnStart_Click;
        Controls.Add(btnStart);
        AcceptButton = btnStart;

        // 左下角齒輪：開啟設定
        btnSettings.Text = "⚙";
        btnSettings.Font = new Font("Segoe UI Symbol", 14F);
        btnSettings.SetBounds(10, ClientSize.Height - 42, 34, 34);
        btnSettings.FlatStyle = FlatStyle.Flat;
        btnSettings.FlatAppearance.BorderSize = 0;
        btnSettings.Cursor = Cursors.Hand;
        btnSettings.TabStop = false;
        btnSettings.Click += BtnSettings_Click;
        toolTip.SetToolTip(btnSettings, "設定");
        Controls.Add(btnSettings);

        // 狀態列放在齒輪右邊
        lblStatus.SetBounds(50, ClientSize.Height - 33, 380, 22);
        lblStatus.ForeColor = Color.DimGray;
        Controls.Add(lblStatus);

        LoadSettings();
        Shown += (_, _) => (string.IsNullOrEmpty(txtIp.Text) ? txtIp : txtPassword).Focus();
    }

    private void AddLabel(string text, int x, int y)
    {
        Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true });
    }

    private void BtnSettings_Click(object sender, EventArgs e)
    {
        using var dlg = new SettingsForm(browserPath);
        dlg.ShowDialog(this);           // 儲存 / 關閉 / X 都會儲存
        browserPath = dlg.BrowserPath;
        SaveSettings();
        lblStatus.Text = "瀏覽器：" + (string.IsNullOrEmpty(browserPath)
            ? "系統預設"
            : Path.GetFileNameWithoutExtension(browserPath));
    }

    private async void BtnStart_Click(object sender, EventArgs e)
    {
        string ip = txtIp.Text.Trim();
        string user = txtUser.Text;
        string pass = txtPassword.Text;

        if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
        {
            MessageBox.Show("請輸入 IP、帳號與密碼。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SaveSettings();

        string url = ip.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? ip : "http://" + ip;
        int waitMs = (int)numWait.Value;
        bool autoEnter = chkAutoEnter.Checked;
        bool useCustomBrowser = !string.IsNullOrEmpty(browserPath) && File.Exists(browserPath);

        btnStart.Enabled = false;
        lblStatus.Text = "開啟瀏覽器中…";

        try
        {
            // 先縮小本視窗，確保鍵盤輸入會送到瀏覽器
            WindowState = FormWindowState.Minimized;

            Process.Start(CreateBrowserStartInfo(url));

            await Task.Run(() =>
            {
                Thread.Sleep(waitMs);

                if (useCustomBrowser)
                {
                    // 關閉瀏覽器可能跳出的提示（例如 Firefox「設為主要瀏覽器」），Esc = 「現在不要」
                    NativeInput.Press(NativeInput.VK_ESCAPE);
                    Thread.Sleep(300);

                    // Esc 後焦點位置不確定 → 從網址列重新載入頁面，讓登入頁把游標放回帳號欄
                    NativeInput.Ctrl(NativeInput.VK_L);       // 焦點移到網址列
                    Thread.Sleep(200);
                    NativeInput.TypeText(url);
                    Thread.Sleep(100);
                    NativeInput.Press(NativeInput.VK_DELETE); // 清掉網址列自動補完的多餘文字
                    Thread.Sleep(50);
                    NativeInput.Press(NativeInput.VK_RETURN);
                    Thread.Sleep(waitMs);
                }

                // 頁面載入後游標已在帳號欄，直接覆蓋
                NativeInput.ReplaceFieldText(user, 80);
                Thread.Sleep(150);

                NativeInput.Press(NativeInput.VK_TAB);    // Tab → 密碼欄
                Thread.Sleep(150);
                NativeInput.ReplaceFieldText(pass, 80);
                Thread.Sleep(150);

                if (autoEnter)
                    NativeInput.Press(NativeInput.VK_RETURN);
            });

            lblStatus.Text = autoEnter ? "已送出登入。" : "已填入帳密（未按 Enter）。";
        }
        catch (Exception ex)
        {
            WindowState = FormWindowState.Normal;
            lblStatus.Text = "發生錯誤";
            MessageBox.Show("執行失敗：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            btnStart.Enabled = true;
        }
    }

    /// <summary>依設定決定用哪個瀏覽器開網址；指定的瀏覽器不存在時改用系統預設</summary>
    private ProcessStartInfo CreateBrowserStartInfo(string url)
    {
        if (!string.IsNullOrEmpty(browserPath) && File.Exists(browserPath))
        {
            // Chromium 系瀏覽器：本次啟動不顯示「設為預設瀏覽器」與首次執行提示（不會改動任何設定）
            string exe = Path.GetFileNameWithoutExtension(browserPath).ToLowerInvariant();
            string args = exe is "chrome" or "msedge" or "brave"
                ? "--no-default-browser-check --no-first-run "
                : "";

            return new ProcessStartInfo(browserPath, args + "\"" + url + "\"") { UseShellExecute = false };
        }

        return new ProcessStartInfo(url) { UseShellExecute = true };
    }

    // ---- 記住 IP / 帳號 / 等待時間 / 瀏覽器（密碼不存） ----

    private record Settings(string Ip, string User, int WaitMs, bool AutoEnter, string BrowserPath);

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
            if (s == null) return;
            txtIp.Text = s.Ip ?? "";
            txtUser.Text = s.User ?? "";
            numWait.Value = Math.Clamp(s.WaitMs, (int)numWait.Minimum, (int)numWait.Maximum);
            chkAutoEnter.Checked = s.AutoEnter;
            browserPath = s.BrowserPath ?? "";
        }
        catch { /* 設定檔損毀就忽略 */ }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var s = new Settings(txtIp.Text.Trim(), txtUser.Text, (int)numWait.Value,
                                 chkAutoEnter.Checked, browserPath);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
        }
        catch { }
    }
}
