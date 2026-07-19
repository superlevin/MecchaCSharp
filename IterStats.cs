// IterStats
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 除錯用的統計計數器，對應選單裡「顯示除錯計數」這個選項打開時、疊加層左上角顯示的數字。
/// 用來分辨「場上真的沒有玩家」還是「偏移量解析壞掉了讀不到東西」這兩種完全不同的狀況。
/// 每次呼叫 MecchaEsp.IterPlayers() 都會重新計算一次。
/// </summary>
public sealed class IterStats
{
    /// <summary>GameState-&gt;PlayerArray 陣列裡總共有幾筆（包含本機玩家跟已經離線但還沒被移除的）。</summary>
    public int PaTotal;

    /// <summary>PlayerArray 裡通過有效性檢查（有 Pawn、是 Character、位置正常）的筆數。</summary>
    public int PaValid;

    /// <summary>目前關卡（PersistentLevel）的 Actor 陣列總筆數，第二輪掃描用來補漏。</summary>
    public int LevelTotal;

    /// <summary>關卡 Actor 陣列裡通過有效性檢查的筆數。</summary>
    public int LevelValid;

    /// <summary>這一輪總共畫出來的角色數（含本機玩家、PlayerArray 命中、關卡掃描命中）。</summary>
    public int Rendered;
}
