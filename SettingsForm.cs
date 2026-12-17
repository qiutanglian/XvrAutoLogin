using Microsoft.Win32;

namespace XvrAutoLogin;

/// <summary>
/// 設定視窗：選擇要使用的瀏覽器。
/// 按「儲存」、「關閉」或右上角 X 都會儲存目前的選擇。
/// </summary>
public class SettingsForm : Form
{
    private readonly ComboBox cboBrowser = new();
    private readonly TextBox txtCustomPath = new();
    private readonly Button btnBrowse = new();
    private readonly Button btnSave = new();
    private readonly Button btnClose = new();

    /// <summary>選擇的瀏覽器執行檔路徑；空字串代表使用系統預設瀏覽器。</summary>
    public string BrowserPath { get; private set; }

    private sealed class BrowserItem
    {
        public string Name;
        public string Path;          // "" = 系統預設；null = 自訂路徑
        public override string ToString() => Name;
    }

    // 常見瀏覽器：名稱、執行檔名稱、找不到 App Paths 時的備用位置
    private static readonly (string Name, string Exe, string[] Fallbacks)[] KnownBrowsers =
    {
        ("Google Chrome", "chrome.exe", new[] { @"Google\Chrome\Application\chrome.exe" }),
        ("Microsoft Edge", "msedge.exe", new[] { @"Microsoft\Edge\Application\msedge.exe" }),
        ("Mozilla Firefox", "firefox.exe", new[] { @"Mozilla Firefox\firefox.exe" }),
        ("Brave", "brave.exe", new[] { @"BraveSoftware\Brave-Browser\Application\brave.exe" }),
        ("Opera", "opera.exe", new[] { @"Opera\opera.exe" }),
    };

    public SettingsForm(string currentBrowserPath)
    {
        BrowserPath = currentBrowserPath ?? "";

        Text = "設定";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 160);
        Font = new Font("Microsoft JhengHei UI", 10F);

        Controls.Add(new Label { Text = "使用瀏覽器", Location = new Point(20, 22), AutoSize = true });

        cboBrowser.SetBounds(120, 19, 320, 27);
        cboBrowser.DropDownStyle = ComboBoxStyle.DropDownList;
        Controls.Add(cboBrowser);

        txtCustomPath.SetBounds(120, 58, 236, 27);
        txtCustomPath.PlaceholderText = "瀏覽器執行檔 (.exe) 路徑";
        Controls.Add(txtCustomPath);

        btnBrowse.Text = "瀏覽…";
        btnBrowse.SetBounds(362, 57, 78, 29);
        btnBrowse.Click += BtnBrowse_Click;
        Controls.Add(btnBrowse);

        btnSave.Text = "儲存";
        btnSave.SetBounds(260, 112, 85, 32);
        btnSave.Click += (_, _) => Close();
        Controls.Add(btnSave);

        btnClose.Text = "關閉";
        btnClose.SetBounds(355, 112, 85, 32);
        btnClose.Click += (_, _) => Close();
        Controls.Add(btnClose);

        AcceptButton = btnSave;
        CancelButton = btnClose;

        FillBrowserList();
        cboBrowser.SelectedIndexChanged += (_, _) => UpdateCustomState();
        UpdateCustomState();

        // 不論按儲存、關閉或 X，都在關閉時儲存
        FormClosing += SettingsForm_FormClosing;
    }

    private void FillBrowserList()
    {
        cboBrowser.Items.Add(new BrowserItem { Name = "系統預設瀏覽器", Path = "" });

        foreach (var (name, exe, fallbacks) in KnownBrowsers)
        {
            string path = FindBrowser(exe, fallbacks);
            if (path != null)
                cboBrowser.Items.Add(new BrowserItem { Name = name, Path = path });
        }

        var customItem = new BrowserItem { Name = "自訂路徑…", Path = null };
        cboBrowser.Items.Add(customItem);

        // 還原目前設定
        if (string.IsNullOrEmpty(BrowserPath))
        {
            cboBrowser.SelectedIndex = 0;
            return;
        }

        foreach (BrowserItem item in cboBrowser.Items)
        {
            if (item.Path != null && item.Path.Equals(BrowserPath, StringComparison.OrdinalIgnoreCase))
            {
                cboBrowser.SelectedItem = item;
                return;
            }
        }

        cboBrowser.SelectedItem = customItem;
        txtCustomPath.Text = BrowserPath;
    }

    private void UpdateCustomState()
    {
        bool isCustom = (cboBrowser.SelectedItem as BrowserItem)?.Path == null;
        txtCustomPath.Enabled = isCustom;
        btnBrowse.Enabled = isCustom;
    }

    private void BtnBrowse_Click(object sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog
        {
            Title = "選擇瀏覽器執行檔",
            Filter = "執行檔 (*.exe)|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            txtCustomPath.Text = dlg.FileName;
    }

    private void SettingsForm_FormClosing(object sender, FormClosingEventArgs e)
    {
        if (cboBrowser.SelectedItem is not BrowserItem item) return;

        if (item.Path == null) // 自訂路徑
        {
            string path = txtCustomPath.Text.Trim().Trim('"');
            if (!File.Exists(path))
            {
                MessageBox.Show(this, "找不到指定的瀏覽器執行檔，請重新選擇，或改用其他選項。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                e.Cancel = true;
                return;
            }
            BrowserPath = path;
        }
        else
        {
            BrowserPath = item.Path;
        }
    }

    /// <summary>從登錄檔 App Paths 及常見安裝位置尋找瀏覽器</summary>
    private static string FindBrowser(string exe, string[] fallbacks)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe);
                if (key?.GetValue(null) is string p)
                {
                    p = p.Trim().Trim('"');
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
        }

        var baseDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        };

        foreach (var dir in baseDirs)
        {
            if (string.IsNullOrEmpty(dir)) continue;
            foreach (var rel in fallbacks)
            {
                string p = Path.Combine(dir, rel);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }
}
