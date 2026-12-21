using System.Text;

namespace XvrAutoLogin;

/// <summary>DVR 清單中的一筆資料</summary>
public sealed class DvrEntry
{
    public string Floor { get; init; } = "";
    public string Ip { get; init; } = "";
    public string Location { get; init; } = "";
    public override string ToString() => Ip;
}

/// <summary>
/// DVR 清單檔：第一行為標題，各欄以全形空白（　）分隔。
/// 例：樓層位置　IP　DVR主機放置地點
/// </summary>
public sealed class DvrList
{
    public const char Separator = '\u3000'; // 全形空白

    public string[] Headers { get; private set; } = Array.Empty<string>();
    public List<DvrEntry> Entries { get; } = new();

    public string FloorHeader => Headers.Length > 0 ? Headers[0] : "樓層位置";
    public string IpHeader => Headers.Length > 1 ? Headers[1] : "IP";
    public string LocationHeader => Headers.Length > 2 ? Headers[2] : "位置";

    /// <summary>
    /// 檢查每一行的全形空白數量是否與標題列相同。
    /// 回傳有問題的行（說明文字）；fatal 不為 null 表示檔案完全無法使用。
    /// </summary>
    public static List<string> Validate(string path, out string fatal)
    {
        fatal = null;
        var problems = new List<string>();
        string[] lines = ReadLines(path);

        int headerIndex = Array.FindIndex(lines, l => l.Trim().Length > 0);
        if (headerIndex < 0)
        {
            fatal = "檔案是空的。";
            return problems;
        }

        int expected = CountSeparators(lines[headerIndex]);
        if (expected < 1)
        {
            fatal = "第一行（標題列）找不到全形空白，無法判斷欄位。\n請確認欄位之間是以全形空白（　）分隔。";
            return problems;
        }

        for (int i = headerIndex + 1; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0) continue;

            int count = CountSeparators(lines[i]);
            if (count > expected)
                problems.Add($"第 {i + 1} 行：全形空白 {count} 個，超出上限 {expected} 個");
            else if (count < expected)
                problems.Add($"第 {i + 1} 行：全形空白 {count} 個，少於 {expected} 個");
        }
        return problems;
    }

    /// <summary>讀取清單（容許多餘的全形空白，連續空白視為一個分隔）</summary>
    public static DvrList Load(string path)
    {
        var list = new DvrList();
        string[] lines = ReadLines(path);
        bool headerDone = false;

        foreach (string raw in lines)
        {
            if (raw.Trim().Length == 0) continue;

            string[] parts = raw
                .Split(Separator, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToArray();

            if (!headerDone)
            {
                list.Headers = parts;
                headerDone = true;
                continue;
            }

            if (parts.Length < 2) continue; // 至少要有樓層與 IP

            list.Entries.Add(new DvrEntry
            {
                Floor = parts[0],
                Ip = parts[1],
                Location = parts.Length > 2 ? string.Join(Separator, parts.Skip(2)) : ""
            });
        }
        return list;
    }

    private static int CountSeparators(string line) => line.Trim().Count(c => c == Separator);

    /// <summary>自動判斷編碼：UTF-16 (BOM) → UTF-8 → Big5</summary>
    private static string[] ReadLines(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string text;

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        else
        {
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                text = Encoding.GetEncoding(950).GetString(bytes); // Big5（記事本 ANSI）
            }
        }

        return text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }
}
