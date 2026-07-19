// Vec3
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 世界座標系的三維向量。
/// UE5 的 LWC（Large World Coordinates，大世界座標）系統中，位置與旋轉都是用
/// double（雙精度浮點數）儲存，對應到遊戲引擎裡的 TVector&lt;double&gt;，
/// 所以這裡也用 double 而不是一般常見的 float，讀取記憶體時位元組數才會對齊正確（每個分量佔 8 bytes）。
/// </summary>
public readonly struct Vec3
{
    /// <summary>X／Y／Z 三個分量（唯讀）。</summary>
    public readonly double X, Y, Z;

    public Vec3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    /// <summary>座標原點 (0,0,0)，常用來當作「讀取失敗」或「尚未初始化」時的預設值。</summary>
    public static readonly Vec3 Zero = new(0, 0, 0);

    /// <summary>
    /// 判斷這個向量是否幾乎等於原點。
    /// 遊戲記憶體裡，尚未被引擎初始化、或讀取失敗時常常會是全 0，
    /// 這種情況下的座標沒有意義（不是玩家真正站的位置），呼叫端應該把它當成「讀取失敗」處理。
    /// </summary>
    /// <param name="eps">容許誤差，預設 0.01，避免因為極小的浮點誤差誤判。</param>
    public bool IsNearOrigin(double eps = 0.01) =>
        Math.Abs(X) < eps && Math.Abs(Y) < eps && Math.Abs(Z) < eps;
}
