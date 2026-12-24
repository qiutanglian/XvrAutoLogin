using System.Diagnostics;
using System.Text.Json;

namespace XvrAutoLogin;

public class MainForm : Form
{
    // ---- 一般模式：手動輸入 IP ----
    private readonly Label lblIp = new() { AutoSize = true };
    private readonly TextBox txtIp = new();

    // ---- DVR 清單模式：樓層 + IP 下拉選單 ----
    private readonly Label lblFloor = new() { AutoSize = true };
    private readonly ComboBox cboFloor = new();
    private readonly ComboBox cboIp = new();
    private readonly Label lblLocation = new() { AutoSize = false, ForeColor = Color.DimGray };

    private readonly Label lblUser = new() { Text = "帳號", AutoSize = true };
    private readonly TextBox txtUser = new();
    private readonly Label lblPassword = new() { Text = "密碼", AutoSize = true };
    private readonly TextBox txtPassword = new();
    private readonly CheckBox chkShowPassword = new();
    private readonly Label lblProtocol = new() { Text = "傳輸協定", AutoSize = true };
    private readonly ComboBox cboProtocol = new();
    private readonly Label lblWait = new() { Text = "等待載入 (ms)", AutoSize = true };
    private readonly NumericUpDown numWait = new();
    private readonly CheckBox chkAutoEnter = new();
    private readonly Button btnStart = new();
    private readonly Button btnSettings = new();
    private readonly Label lblStatus = new();
    private readonly ToolTip toolTip = new();
    private readonly ToolTip listTip = new();   // IP 下拉清單滑過時的說明

    private const string AllFloors = "（全部）";
    private const int LabelX = 20, InputX = 150, InputW = 260;

    /// <summary>瀏覽器執行檔路徑；空字串 = 系統預設瀏覽器</summary>
    private string browserPath = "";
    /// <summary>DVR 清單檔路徑；空字串 = 不使用</summary>
    private string dvrFilePath = "";
    private string lastDvrIp = "";
    private DvrList dvr;                         // null = 未載入清單
    private int lastTipIndex = -1;

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XvrAutoLogin", "settings.json");

    public MainForm(bool justUpdated = false)
    {
        Text = $"XVR 自動登入 v{Updater.DisplayVersion(Updater.CurrentVersion)}";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft JhengHei UI", 10F);

        txtIp.PlaceholderText = "例如 192.168.0.160";

        cboFloor.DropDownStyle = ComboBoxStyle.DropDownList;
        cboFloor.MaxDropDownItems = 20;
        cboFloor.SelectedIndexChanged += (_, _) => FillIpList();

        cboIp.DropDownStyle = ComboBoxStyle.DropDownList;
        cboIp.DrawMode = DrawMode.OwnerDrawFixed;
        cboIp.ItemHeight = 22;
        cboIp.MaxDropDownItems = 20;
        cboIp.DrawItem += CboIp_DrawItem;
        cboIp.DropDown += (_, _) => lastTipIndex = -1;
        cboIp.DropDownClosed += (_, _) => { listTip.Hide(cboIp); lastTipIndex = -1; };
        cboIp.SelectedIndexChanged += (_, _) => UpdateLocationLabel();

        txtPassword.UseSystemPasswordChar = true;

        chkShowPassword.Text = "顯示密碼";
        chkShowPassword.CheckedChanged += (_, _) => txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;

        // 下拉選單（目前僅預留，尚未參與登入流程）
        cboProtocol.DropDownStyle = ComboBoxStyle.DropDownList;
        cboProtocol.Items.AddRange(new object[] { "TCP", "UDP", "群播" });
        cboProtocol.SelectedIndex = 0;

        numWait.Minimum = 500;
        numWait.Maximum = 30000;
        numWait.Increment = 500;
        numWait.Value = 3000;

        chkAutoEnter.Text = "填完後自動按 Enter 登入";
        chkAutoEnter.Checked = true;

        btnStart.Text = "啟動";
        btnStart.Click += BtnStart_Click;
        AcceptButton = btnStart;

        // 左下角齒輪：開啟設定
        btnSettings.Text = "⚙";
        btnSettings.Font = new Font("Segoe UI Symbol", 14F);
        btnSettings.FlatStyle = FlatStyle.Flat;
        btnSettings.FlatAppearance.BorderSize = 0;
        btnSettings.Cursor = Cursors.Hand;
        btnSettings.TabStop = false;
        btnSettings.Click += BtnSettings_Click;
        toolTip.SetToolTip(btnSettings, "設定");

        lblStatus.ForeColor = Color.DimGray;

        Controls.AddRange(new Control[]
        {
            lblFloor, cboFloor, lblIp, txtIp, cboIp, lblLocation,
            lblUser, txtUser, lblPassword, txtPassword, chkShowPassword,
            lblProtocol, cboProtocol, lblWait, numWait, chkAutoEnter,
            btnStart, btnSettings, lblStatus
        });

        LoadSettings();
        LoadDvrList();
        LayoutControls();

        Shown += async (_, _) =>
        {
            if (dvr != null) cboIp.Focus();
            else (string.IsNullOrEmpty(txtIp.Text) ? txtIp : txtPassword).Focus();

            if (justUpdated)
                lblStatus.Text = $"已更新至 v{Updater.DisplayVersion(Updater.CurrentVersion)}";
            else
                await CheckForUpdateAsync();
        };
    }

    // ================= 自動更新 =================

    private async Task CheckForUpdateAsync()
    {
        if (Updater.DisabledReason != null)
        {
            lblStatus.Text = Updater.DisabledReason;
            return;
        }

        lblStatus.Text = "檢查更新中…";
        Updater.UpdateInfo info;
        try
        {
            info = await Updater.CheckAsync();
        }
        catch (TaskCanceledException)
        {
            lblStatus.Text = "檢查更新逾時（連不上 GitHub）";
            return;
        }
        catch (HttpRequestException ex)
        {
            lblStatus.Text = "連不上 GitHub：" + ex.Message;
            toolTip.SetToolTip(lblStatus, ex.ToString());
            return;
        }
        catch (Exception ex)
        {
            lblStatus.Text = "檢查更新失敗：" + ex.Message;
            toolTip.SetToolTip(lblStatus, ex.ToString());
            return;
        }

        if (info == null)
        {
            lblStatus.Text = $"已是最新版（來源 {Updater.Source}）";
            return;
        }

        string newVer = "v" + Updater.DisplayVersion(info.Version);
        btnStart.Enabled = false;
        btnSettings.Enabled = false;
        lblStatus.Text = $"發現新版本 {newVer}，下載中…";
        var progress = new Progress<int>(p => lblStatus.Text = $"發現新版本 {newVer}，下載中… {p}%");

        try
        {
            var (newExe, oldFile) = await Updater.DownloadAndInstallAsync(info, progress);

            lblStatus.Text = "更新完成，重新啟動中…";
            SaveSettings();
            Updater.Restart(newExe, oldFile);
            Application.Exit();
        }
        catch (UnauthorizedAccessException)
        {
            lblStatus.Text = "沒有權限更新程式";
            var answer = MessageBox.Show(this,
                $"發現新版本 {newVer}，但程式所在的資料夾沒有寫入權限，無法自動更新。\n\n是否開啟下載頁面手動下載？",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(info.PageUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            lblStatus.Text = "自動更新失敗：" + ex.Message;
        }
        finally
        {
            btnStart.Enabled = true;
            btnSettings.Enabled = true;
        }
    }

    // ================= 版面 =================

    /// <summary>依是否載入 DVR 清單重新排列控制項</summary>
    private void LayoutControls()
    {
        bool dvrMode = dvr != null;
        int y = 20;
        const int rowH = 38;

        lblFloor.Visible = cboFloor.Visible = dvrMode;
        cboIp.Visible = lblLocation.Visible = dvrMode;
        txtIp.Visible = !dvrMode;

        if (dvrMode)
        {
            lblFloor.Text = dvr.FloorHeader;
            PlaceRow(lblFloor, cboFloor, ref y, InputW, rowH);

            lblIp.Text = dvr.IpHeader;
            PlaceRow(lblIp, cboIp, ref y, InputW, 30);

            lblLocation.SetBounds(InputX, y, InputW + 20, 22);
            y += 32;
        }
        else
        {
            lblIp.Text = "IP 位址";
            PlaceRow(lblIp, txtIp, ref y, InputW, rowH);
        }

        PlaceRow(lblUser, txtUser, ref y, InputW, rowH);
        PlaceRow(lblPassword, txtPassword, ref y, InputW, 30);

        chkShowPassword.SetBounds(InputX, y, 120, 24);
        y += rowH;

        PlaceRow(lblProtocol, cboProtocol, ref y, InputW, rowH);
        PlaceRow(lblWait, numWait, ref y, 100, rowH);

        chkAutoEnter.SetBounds(InputX, y - 3, InputW, 24);
        y += 34;

        btnStart.SetBounds(InputX, y, InputW, 34);
        y += 34;

        ClientSize = new Size(440, y + 52);
        btnSettings.SetBounds(10, ClientSize.Height - 42, 34, 34);
        lblStatus.SetBounds(50, ClientSize.Height - 33, 380, 22);
    }

    private static void PlaceRow(Label label, Control input, ref int y, int width, int advance)
    {
        label.Location = new Point(LabelX, y);
        input.SetBounds(InputX, y - 3, width, 27);
        y += advance;
    }

    // ================= DVR 清單 =================

    /// <summary>依 dvrFilePath 載入清單；失敗則回到手動輸入模式</summary>
    private void LoadDvrList()
    {
        dvr = null;
        cboFloor.Items.Clear();
        cboIp.Items.Clear();

        if (string.IsNullOrEmpty(dvrFilePath)) return;

        if (!File.Exists(dvrFilePath))
        {
            lblStatus.Text = "找不到 DVR 清單，改用手動輸入 IP";
            return;
        }

        try
        {
            var list = DvrList.Load(dvrFilePath);
            if (list.Entries.Count == 0)
            {
                lblStatus.Text = "DVR 清單沒有資料，改用手動輸入 IP";
                return;
            }
            dvr = list;
        }
        catch (Exception ex)
        {
            lblStatus.Text = "DVR 清單讀取失敗：" + ex.Message;
            return;
        }

        cboFloor.Items.Add(AllFloors);
        foreach (string floor in dvr.Entries.Select(x => x.Floor).Distinct())
            cboFloor.Items.Add(floor);

        // 還原上次選的 IP
        var last = dvr.Entries.FirstOrDefault(x => x.Ip == lastDvrIp);
        if (last != null)
        {
            cboFloor.SelectedItem = last.Floor;
            cboIp.SelectedItem = last;
        }
        else
        {
            cboFloor.SelectedIndex = 0;
        }
    }

    private bool ShowingAllFloors => (cboFloor.SelectedItem as string) == AllFloors;

    /// <summary>依選擇的樓層填入 IP 清單</summary>
    private void FillIpList()
    {
        if (dvr == null) return;

        string floor = cboFloor.SelectedItem as string;
        var entries = ShowingAllFloors ? dvr.Entries : dvr.Entries.Where(x => x.Floor == floor).ToList();

        cboIp.BeginUpdate();
        cboIp.Items.Clear();
        cboIp.Items.AddRange(entries.Cast<object>().ToArray());
        cboIp.EndUpdate();

        if (cboIp.Items.Count > 0) cboIp.SelectedIndex = 0;
        UpdateLocationLabel();
    }

    private string LocationText(DvrEntry entry) =>
        entry == null || string.IsNullOrEmpty(entry.Location) ? "" : $"{dvr.LocationHeader}：{entry.Location}";

    private void UpdateLocationLabel()
    {
        string text = LocationText(cboIp.SelectedItem as DvrEntry);
        lblLocation.Text = text;
        toolTip.SetToolTip(cboIp, text);
        toolTip.SetToolTip(lblLocation, text);
    }

    /// <summary>自繪 IP 清單；滑鼠移到某一項時，在旁邊顯示放置地點</summary>
    private void CboIp_DrawItem(object sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= cboIp.Items.Count) return;

        var entry = (DvrEntry)cboIp.Items[e.Index];
        string text = ShowingAllFloors ? $"{entry.Ip}　（{entry.Floor}）" : entry.Ip;

        TextRenderer.DrawText(e.Graphics, text, e.Font, e.Bounds, e.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();

        bool isEditPart = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool isHighlighted = (e.State & DrawItemState.Selected) != 0;

        if (!isEditPart && isHighlighted && cboIp.DroppedDown && e.Index != lastTipIndex)
        {
            lastTipIndex = e.Index;
            string tip = LocationText(entry);
            if (tip.Length > 0)
                listTip.Show(tip, cboIp, cboIp.Width + 4, cboIp.Height + e.Bounds.Y, 5000);
            else
                listTip.Hide(cboIp);
        }
    }

    // ================= 設定 =================

    private void BtnSettings_Click(object sender, EventArgs e)
    {
        if (cboIp.SelectedItem is DvrEntry current) lastDvrIp = current.Ip;

        using var dlg = new SettingsForm(browserPath, dvrFilePath);
        dlg.ShowDialog(this);           // 儲存 / 關閉 / X 都會儲存
        browserPath = dlg.BrowserPath;
        dvrFilePath = dlg.DvrFilePath;

        lblStatus.Text = "瀏覽器：" + (string.IsNullOrEmpty(browserPath)
            ? "系統預設"
            : Path.GetFileNameWithoutExtension(browserPath));

        LoadDvrList();                  // 每次都重新讀取，檔案內容有改也會更新
        LayoutControls();
        SaveSettings();
    }

    // ================= 啟動 =================

    private async void BtnStart_Click(object sender, EventArgs e)
    {
        string ip = dvr != null
            ? (cboIp.SelectedItem as DvrEntry)?.Ip ?? ""
            : txtIp.Text.Trim();
        string user = txtUser.Text;
        string pass = txtPassword.Text;

        if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
        {
            MessageBox.Show("請輸入 IP、帳號與密碼。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (dvr != null) lastDvrIp = ip;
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

    // ---- 記住 IP / 帳號 / 等待時間 / 瀏覽器 / DVR 清單（密碼不存） ----

    private record Settings(string Ip, string User, int WaitMs, bool AutoEnter,
                            string BrowserPath, string DvrFilePath, string LastDvrIp);

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
            if (s == null) return;
            txtIp.Text = s.Ip ?? "";
            txtUser.Text = s.User ?? "";
            if (s.WaitMs > 0)
                numWait.Value = Math.Clamp(s.WaitMs, (int)numWait.Minimum, (int)numWait.Maximum);
            chkAutoEnter.Checked = s.AutoEnter;
            browserPath = s.BrowserPath ?? "";
            dvrFilePath = s.DvrFilePath ?? "";
            lastDvrIp = s.LastDvrIp ?? "";
        }
        catch { /* 設定檔損毀就忽略 */ }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var s = new Settings(txtIp.Text.Trim(), txtUser.Text, (int)numWait.Value,
                                 chkAutoEnter.Checked, browserPath, dvrFilePath, lastDvrIp);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
        }
        catch { }
    }
}
