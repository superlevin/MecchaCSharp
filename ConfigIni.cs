// ConfigIni
// 作者：林壽山
using System.Drawing;
using System.IO;

namespace MecchaEspCSharp;

/// <summary>
/// 負責把 <see cref="Config"/> 的內容讀寫成純文字的 INI 設定檔（放在執行檔旁邊），
/// 這樣使用者調整過的選項（顏色、圓點大小、開關狀態…）下次開啟程式時會自動還原，
/// 不用每次都重新設定一遍。格式很單純：一個 [ESP] 區段，底下是一行一個「鍵=值」。
///
/// 這裡沒有用 Windows 內建的 GetPrivateProfileString／WritePrivateProfileString 這組 API，
/// 而是自己手刻簡單的文字解析——因為設定項目不多、格式單純，用最直接的方式最容易維護跟除錯。
/// </summary>
public static class ConfigIni
{
    /// <summary>預設的設定檔路徑：跟執行檔（.exe）放在同一個資料夾底下的 config.ini。</summary>
    public static readonly string DefaultPath = Path.Combine(AppContext.BaseDirectory, "config.ini");

    /// <summary>
    /// 從指定路徑讀取設定檔。檔案不存在時（例如第一次執行）直接回傳一份全新的預設值，不會報錯。
    /// 逐行解析時，空白行、以 # 或 ; 開頭的註解行、以及 [區段名稱] 這種區段標頭行都會被跳過，
    /// 剩下的每一行照「鍵=值」的格式拆開，交給 Apply() 套用到對應欄位。
    /// </summary>
    public static Config Load(string path)
    {
        var config = new Config();
        if (!File.Exists(path)) return config;

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';') || line.StartsWith('['))
                continue;

            int eq = line.IndexOf('=');
            if (eq < 0) continue;

            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();
            Apply(config, key, value);
        }
        return config;
    }

    /// <summary>
    /// 把目前的設定內容整份寫成 INI 檔（每次呼叫都是整檔覆寫，不是局部更新）。
    /// MenuForm 裡每次使用者調整任何一個選項，都會立刻呼叫這個方法存檔一次，
    /// 所以正常關閉程式、或程式意外結束，設定都不會遺失。
    /// </summary>
    public static void Save(Config config, string path)
    {
        var lines = new[]
        {
            "[ESP]",
            $"Enabled={config.Enabled}",
            $"DotEsp={config.DotEsp}",
            $"ShowLocal={config.ShowLocal}",
            $"ShowNames={config.ShowNames}",
            $"ShowDistance={config.ShowDistance}",
            $"SnapLines={config.SnapLines}",
            $"ShowDebug={config.ShowDebug}",
            $"DotRadius={config.DotRadius}",
            $"BoxYOffset={config.BoxYOffset}",
            // 顏色存成「R,G,B」三個 0~255 的數字，逗號分隔，方便讀跟寫都不需要额外的顏色格式解析套件。
            $"EnemyColor={config.EnemyColor.R},{config.EnemyColor.G},{config.EnemyColor.B}",
            $"LocalColor={config.LocalColor.R},{config.LocalColor.G},{config.LocalColor.B}",
        };
        File.WriteAllLines(path, lines);
    }

    /// <summary>把讀到的「鍵=值」套用到 Config 物件對應的欄位上；鍵名對不上任何已知欄位就直接忽略。</summary>
    private static void Apply(Config config, string key, string value)
    {
        switch (key)
        {
            case "Enabled": config.Enabled = ParseBool(value, config.Enabled); break;
            case "DotEsp": config.DotEsp = ParseBool(value, config.DotEsp); break;
            case "ShowLocal": config.ShowLocal = ParseBool(value, config.ShowLocal); break;
            case "ShowNames": config.ShowNames = ParseBool(value, config.ShowNames); break;
            case "ShowDistance": config.ShowDistance = ParseBool(value, config.ShowDistance); break;
            case "SnapLines": config.SnapLines = ParseBool(value, config.SnapLines); break;
            case "ShowDebug": config.ShowDebug = ParseBool(value, config.ShowDebug); break;
            case "DotRadius": if (int.TryParse(value, out var dr)) config.DotRadius = dr; break;
            case "BoxYOffset": if (int.TryParse(value, out var yo)) config.BoxYOffset = yo; break;
            case "EnemyColor": config.EnemyColor = ParseColor(value, config.EnemyColor); break;
            case "LocalColor": config.LocalColor = ParseColor(value, config.LocalColor); break;
        }
    }

    /// <summary>解析布林值字串，格式不對（設定檔被手動改壞）時直接沿用原本的預設值，不會讓整個載入失敗。</summary>
    private static bool ParseBool(string value, bool fallback) => bool.TryParse(value, out var b) ? b : fallback;

    /// <summary>解析「R,G,B」格式的顏色字串，格式不對時沿用原本的預設值。</summary>
    private static Color ParseColor(string value, Color fallback)
    {
        var parts = value.Split(',');
        if (parts.Length == 3 &&
            byte.TryParse(parts[0], out var r) &&
            byte.TryParse(parts[1], out var g) &&
            byte.TryParse(parts[2], out var b))
        {
            return Color.FromArgb(r, g, b);
        }
        return fallback;
    }
}
