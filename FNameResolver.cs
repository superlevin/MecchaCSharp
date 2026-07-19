// FNameResolver
// 作者：林壽山
using System.Text;

namespace MecchaEspCSharp;

/// <summary>
/// 負責把 UE 引擎裡的 FName「編號（entry id）」解碼成真正的字串（例如類別名稱、屬性名稱）。
///
/// UE 引擎為了效能，不會把每個名稱都存成獨立字串，而是把所有出現過的名稱集中放進一個叫做
/// FNamePool 的全域字串池（string pool）裡，每個名稱只存一份，程式裡其他地方要用名稱時，
/// 只需要存一個 32 位元的「編號」，需要顯示或比對文字時才回頭去字串池裡查表換成真正的字串。
/// 這個類別做的事情就是「拿到編號 -&gt; 查表換回字串」。
///
/// 麻煩的地方在於：FNamePool 內部「字串池的分塊索引表在哪個偏移量」以及「每個字串前面的標頭
/// （記錄字串長度、是否為寬字元）怎麼編碼」，在不同的 UE5 版本、甚至不同遊戲的客製化建置裡都可能不一樣。
/// 所以這裡採用「執行期自動偵測」的策略：程式啟動時先用一系列已知的候選組合去試讀 0 號名稱
/// （UE 引擎的慣例是 0 號名稱固定是字串 "None"），哪一組候選讀出來剛好是 "None"，就代表猜對了，
/// 之後就固定用那一組設定；如果之後某次查詢忽然讀失敗（可能是猜錯、或記憶體結構跟預期不同），
/// 也會重新整套候選組合再試一次，絕不會死板地永遠相信第一次猜到的設定。
/// </summary>
public sealed class FNameResolver
{
    /// <summary>
    /// FNamePool 結構裡，「分塊指標表」（Block Table，每一塊字串資料的起始位址陣列）可能出現的偏移量候選清單。
    /// 不同 UE5 版本這個表格前面欄位的數量／大小不完全一樣，所以列出多組常見候選值輪流嘗試。
    /// </summary>
    private static readonly int[] BlockTableOffsets =
    {
        0x8, 0x10, 0x18, 0x20, 0x28, 0x30, 0x38,
        0x40, 0x48, 0x50, 0x58, 0x60, 0x68, 0x70
    };

    /// <summary>
    /// 每個字串前面 2 個 byte 的「標頭」要怎麼解讀（見 ReadEntry 裡三種 case 的說明），
    /// "custom" 是這款遊戲（MECCHA CHAMELEON）客製化建置專用的編碼方式，優先嘗試。
    /// </summary>
    private static readonly string[] Styles = { "custom", "ue5", "ue4" };

    private readonly ProcessMemory _pm;

    /// <summary>FNamePool 全域變數在遊戲記憶體裡的位址（由 MecchaEsp 掃描／推算後傳進來）。</summary>
    private readonly ulong _fnamePool;

    /// <summary>目前認定正確的「分塊指標表」偏移量，會在建構子跟每次查詢失敗重新偵測時被更新。</summary>
    private int _blockTableOff = 0x10;

    /// <summary>目前認定正確的標頭編碼風格。</summary>
    private string _headerStyle = "ue5";

    public FNameResolver(ProcessMemory pm, ulong fnamePool)
    {
        _pm = pm;
        _fnamePool = fnamePool;
        DetectLayout();
    }

    /// <summary>
    /// 依照指定的「分塊表偏移量」與「標頭風格」，嘗試把一個 FName 編號解碼成字串。
    /// 讀取或解碼過程中任何一步不合理（例如字串長度離譜）都視為這組猜測不成立，回傳 null。
    /// </summary>
    private string? ReadEntry(uint entryId, int tableOff, string style)
    {
        // FName 編號的高 16 位元是「第幾個分塊」，低 16 位元是「這個字串在分塊內的位置（以 2 bytes 為單位）」。
        uint blockIdx = entryId >> 16;
        uint within = (entryId & 0xFFFF) << 1;

        // 先從分塊指標表裡，依分塊編號取出這一塊字串資料實際存放的位址。
        ulong blockAddr = _pm.ReadPtr(_fnamePool + (ulong)tableOff + blockIdx * 8);
        if (blockAddr == 0) return null;

        // 每個字串前面固定有 2 bytes 的標頭，裡面用不同的位元 (bit) 塞了「字串長度」跟
        // 「是不是寬字元（UTF-16）編碼」這兩個資訊，三種 style 差別只在於這些位元擺放的位置不同：
        ushort hdr = _pm.ReadU16(blockAddr + within);
        bool isWide;
        int length;
        switch (style)
        {
            case "ue4":
                // UE4 標準版：第 0 位元是 bIsWide，其餘 15 位元是字串長度。
                isWide = (hdr & 1) != 0;
                length = hdr >> 1;
                break;
            case "custom":
                // MECCHA CHAMELEON 這款遊戲客製化建置專用：第 0 位元是 bIsWide，第 6~15 位元（共 10 位元）才是長度。
                isWide = (hdr & 1) != 0;
                length = (hdr >> 6) & 0x3FF;
                break;
            default:
                // 標準 UE5 版：低 10 位元是長度，第 10 位元是 bIsWide，其餘（第 11~15 位元）是小寫比對用的雜湊值（這裡用不到）。
                length = hdr & 0x3FF;
                isWide = ((hdr >> 10) & 1) != 0;
                break;
        }
        // 長度是 0，或大到不合理（超過 512 個字元），代表這組偏移量／風格猜錯了，不是真正的字串資料。
        if (length == 0 || length > 512) return null;

        if (isWide)
        {
            // 寬字元：UTF-16，每個字元佔 2 bytes。
            if (!_pm.TryReadBytes(blockAddr + within + 2, length * 2, out var raw)) return null;
            return Encoding.Unicode.GetString(raw);
        }
        else
        {
            // 窄字元：純 ASCII／Latin-1，每個字元佔 1 byte。
            if (!_pm.TryReadBytes(blockAddr + within + 2, length, out var raw)) return null;
            return Encoding.Latin1.GetString(raw);
        }
    }

    /// <summary>
    /// 依序嘗試每一組「分塊表偏移量 x 標頭風格」的候選組合，直到某一組把 0 號名稱解出來剛好是
    /// "None"（UE 引擎的慣例：0 號名稱必定是 "None"）。猜對的那組設定就記下來，之後優先使用。
    /// 如果全部候選都試過還是猜不到，就維持預設值，讓 Resolve() 之後每次查詢失敗時再重新整套嘗試。
    /// </summary>
    private void DetectLayout()
    {
        foreach (var off in BlockTableOffsets)
        {
            foreach (var style in Styles)
            {
                try
                {
                    if (ReadEntry(0, off, style) == "None")
                    {
                        _blockTableOff = off;
                        _headerStyle = style;
                        return;
                    }
                }
                catch
                {
                    // 這組猜測失敗，換下一組繼續試。
                }
            }
        }
    }

    /// <summary>
    /// 把一個 FName 編號解析成字串。先用目前記住的設定嘗試（大多數情況下一次就成功，效能較好），
    /// 如果失敗，就整套候選組合重新試一輪，找到能用的就更新記住的設定；如果連這樣都解不出來就回傳 null，
    /// 由呼叫端自行決定要怎麼降級處理（通常是當作空字串或跳過）。
    /// </summary>
    public string? Resolve(uint entryId)
    {
        try
        {
            var name = ReadEntry(entryId, _blockTableOff, _headerStyle);
            if (name != null) return name;
        }
        catch
        {
            // 忽略，往下走重新整套偵測。
        }

        // 目前記住的設定失效了（可能是猜錯，或遊戲的記憶體結構跟先前不同），重新整套候選再試一次，
        // 但跳過已經確認失敗的那組，避免做白工。
        foreach (var off in BlockTableOffsets)
        {
            foreach (var style in Styles)
            {
                if (off == _blockTableOff && style == _headerStyle) continue;
                try
                {
                    var name = ReadEntry(entryId, off, style);
                    if (name != null)
                    {
                        _blockTableOff = off;
                        _headerStyle = style;
                        return name;
                    }
                }
                catch
                {
                    // 換下一組繼續試。
                }
            }
        }
        return null;
    }
}
