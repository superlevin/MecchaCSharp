// PlayerRecord
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// MecchaEsp.IterPlayers() 每次 yield 出來的一筆資料，代表畫面上要標記的一個角色。
/// </summary>
/// <param name="IsLocal">是不是本機玩家自己（用來決定要用 LocalColor 還是 EnemyColor 上色）。</param>
/// <param name="Pos">這個角色在世界座標系裡的位置。</param>
/// <param name="Idx">來源陣列（PlayerArray 或關卡 Actor 陣列）裡的索引編號，當真實暱稱解析不出來時，
/// 會拿這個編號組成「敵人 N」當作備援顯示文字。</param>
/// <param name="Name">解析出來的遊戲內真實暱稱；如果偏移量沒解析出來、指標是空的、或字串是空白，
/// 就會是 null，這時呼叫端（OverlayForm）要自動退回顯示「敵人 N」這種編號式標籤。</param>
public readonly record struct PlayerRecord(bool IsLocal, Vec3 Pos, int Idx, string? Name = null);
