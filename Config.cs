// Config
// 作者：林壽山
using System.Drawing;

namespace MecchaEspCSharp;

/// <summary>
/// ESP（顯示人物）功能的所有可調設定。
///
/// 這個類別本身只是單純的資料容器，實際「讀取／寫入設定檔」的邏輯在 <see cref="ConfigIni"/>，
/// 「畫面上怎麼呈現、怎麼讓使用者調整」的邏輯在 <see cref="MenuForm"/>。
/// </summary>
public sealed class Config
{
    /// <summary>顯示人物功能總開關（選單裡標示為「啟用顯示人物」）。關閉時疊加層只會顯示一行提示文字，不畫任何角色。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>是否要畫出角色位置的圓點標記（目前版本只有圓點這一種畫法，沒有方框）。</summary>
    public bool DotEsp { get; set; } = true;

    /// <summary>是否連本機玩家（自己）也一起標記出來，通常拿來校正投影計算對不對。</summary>
    public bool ShowLocal { get; set; } = true;

    /// <summary>是否在圓點旁邊顯示名稱標籤（優先顯示解析出來的真實暱稱，解析不到才顯示「敵人 N」）。</summary>
    public bool ShowNames { get; set; } = true;

    /// <summary>是否顯示跟這個角色的距離（單位：公尺）。</summary>
    public bool ShowDistance { get; set; } = true;

    /// <summary>是否從螢幕下方畫一條線連到每個角色的圓點（俗稱「連線」）。</summary>
    public bool SnapLines { get; set; } = true;

    /// <summary>敵方角色圓點跟文字的顏色，預設紅色。</summary>
    public Color EnemyColor { get; set; } = Color.FromArgb(255, 0, 0);

    /// <summary>本機玩家（自己）圓點跟文字的顏色，預設綠色。</summary>
    public Color LocalColor { get; set; } = Color.FromArgb(0, 255, 0);

    /// <summary>圓點在螢幕上的垂直位置微調（像素），正值往下移、負值往上移。</summary>
    public int BoxYOffset { get; set; } = 0;

    /// <summary>圓點的半徑大小（像素）。</summary>
    public int DotRadius { get; set; } = 8;

    /// <summary>是否在畫面左上角顯示除錯計數（PlayerArray／關卡掃描各自的總筆數跟有效筆數），用來排查「找不到玩家」是真的沒人還是偏移量解析壞了。</summary>
    public bool ShowDebug { get; set; } = false;
}
