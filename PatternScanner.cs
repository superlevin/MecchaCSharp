// PatternScanner
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 在目標模組（遊戲主程式 .exe）的記憶體裡，用「特徵碼（byte pattern）+ 萬用字元遮罩（mask）」
/// 掃描比對，找出某段特定機器碼出現的位址。這是整個 bootstrap（開機啟動）流程的起點：
/// 靠這個掃描器找到 GUObjectArray 全域變數的位址，後面所有動態解析都是從這裡展開的。
/// 掃描時用 2 MiB 為一個區塊、且區塊之間互相重疊，避免一次配置過大的記憶體，
/// 也避免特徵碼剛好跨在兩個區塊交界處而漏掉。
/// </summary>
public sealed class PatternScanner
{
    /// <summary>每次讀取的區塊大小：2 MiB，在正式版（shipping）執行檔上掃描時避免單次配置過大記憶體。</summary>
    private const int ChunkSize = 0x200000;

    private readonly ProcessMemory _pm;

    public PatternScanner(ProcessMemory pm)
    {
        _pm = pm;
    }

    /// <summary>依序（由低位址到高位址）找出所有符合特徵碼的位址，一個一個 yield 回傳。</summary>
    /// <param name="pattern">要比對的位元組序列（某些位元組是佔位用的萬用字元，內容不重要）。</param>
    /// <param name="mask">跟 pattern 等長的遮罩：true 代表這個位置的位元組「必須」完全相符，false 代表這個位置可以是任意值（萬用字元）。</param>
    public IEnumerable<ulong> ScanAll(byte[] pattern, bool[] mask)
    {
        int patLen = pattern.Length;
        long size = _pm.ModuleSize;
        if (patLen == 0 || size == 0) yield break;

        for (long start = 0; start < size; start += ChunkSize)
        {
            // 讀取範圍要多讀 patLen 個 byte（往後重疊），這樣特徵碼剛好卡在兩個區塊交界處時才不會被漏掉。
            long end = Math.Min(start + ChunkSize + patLen, size);
            int readSize = (int)(end - start);
            if (!_pm.TryReadBytes((ulong)((long)_pm.ModuleBase + start), readSize, out var data))
                continue;

            int scanLen = data.Length - patLen;
            for (int i = 0; i < scanLen; i++)
            {
                if (MatchAt(data, i, pattern, mask))
                    yield return (ulong)((long)_pm.ModuleBase + start + i);
            }
        }
    }

    /// <summary>只找出第一個符合特徵碼的位址；找不到就回傳 0。</summary>
    public ulong Scan(byte[] pattern, bool[] mask)
    {
        foreach (var addr in ScanAll(pattern, mask)) return addr;
        return 0;
    }

    /// <summary>檢查 data 陣列裡從 offset 開始的那一段，是否符合 pattern（在 mask 標記為 true 的位置逐一比對）。</summary>
    private static bool MatchAt(byte[] data, int offset, byte[] pattern, bool[] mask)
    {
        for (int j = 0; j < pattern.Length; j++)
        {
            if (mask[j] && data[offset + j] != pattern[j]) return false;
        }
        return true;
    }
}
