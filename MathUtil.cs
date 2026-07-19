// MathUtil
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 手刻的「世界座標 -&gt; 螢幕座標」投影計算（World-to-Screen，簡稱 w2s）。
/// 因為完全是外部讀記憶體、沒辦法呼叫遊戲引擎自己內部的
/// 投影函式，所以必須自己用鏡頭的位置、旋轉角度、視野角度（FOV），手動算出「某個世界座標點，
/// 換算到目前這一幀畫面上應該落在螢幕的哪個像素座標」。
/// </summary>
public static class MathUtil
{
    /// <summary>
    /// 把鏡頭的旋轉角度（Pitch 俯仰／Yaw 偏航／Roll 翻滾）換算成三個互相垂直的方向向量：
    /// 「前方（鏡頭正對的方向）」、「右方」、「上方」。這三個向量合起來就是鏡頭自己的座標系，
    /// 後面 WorldToScreen 就是靠這三個向量，把世界座標系的點換算到「以鏡頭為中心」的座標系裡。
    /// 這是標準的尤拉角（Euler angle）旋轉矩陣公式，跟 UE 引擎內部 FRotator 換算方向向量的邏輯等價。
    /// </summary>
    public static (Vec3 Forward, Vec3 Right, Vec3 Up) RotationToAxes(Vec3 rot)
    {
        // UE 引擎的角度單位是「度」，三角函數要用的是「弧度」，所以要先轉換。
        double pitch = rot.X * Math.PI / 180.0;
        double yaw = rot.Y * Math.PI / 180.0;
        double roll = rot.Z * Math.PI / 180.0;

        double sp = Math.Sin(pitch), cp = Math.Cos(pitch);
        double sy = Math.Sin(yaw), cy = Math.Cos(yaw);
        double sr = Math.Sin(roll), cr = Math.Cos(roll);

        var forward = new Vec3(cp * cy, cp * sy, sp);
        var right = new Vec3(sr * sp * cy - cr * sy, sr * sp * sy + cr * cy, -sr * cp);
        var up = new Vec3(-(cr * sp * cy + sr * sy), cy * sr - cr * sp * sy, cr * cp);
        return (forward, right, up);
    }

    /// <summary>
    /// 把某個世界座標系裡的點，投影換算成目前這一幀畫面上的螢幕像素座標 (X, Y)。
    /// 如果這個點在鏡頭「後面」（不在視野可視範圍內）或換算出來的座標落在螢幕範圍之外，回傳 null，
    /// 呼叫端（OverlayForm）看到 null 就代表這個角色目前不該被畫出來（畫面外或背對鏡頭）。
    /// </summary>
    public static (double X, double Y)? WorldToScreen(Vec3 worldPos, CameraInfo camera, double screenW, double screenH)
    {
        var (forward, right, up) = RotationToAxes(camera.Rotation);

        // 先把世界座標點，換算成「以鏡頭為原點」的相對座標。
        double dx = worldPos.X - camera.Location.X;
        double dy = worldPos.Y - camera.Location.Y;
        double dz = worldPos.Z - camera.Location.Z;

        // 再把這個相對座標，投影到鏡頭自己的座標系（前/右/上三個軸）上，得到「鏡頭視角空間座標」。
        double viewX = dx * forward.X + dy * forward.Y + dz * forward.Z;
        double viewY = dx * right.X + dy * right.Y + dz * right.Z;
        double viewZ = dx * up.X + dy * up.Y + dz * up.Z;

        // viewX 是「往前的距離」，小於等於 0（甚至趨近 0）就代表這個點在鏡頭後面或幾乎貼在鏡頭上，畫不出來。
        if (viewX <= 0.1) return null;

        double aspect = screenW / screenH;
        double tanHfov = Math.Tan(camera.Fov * Math.PI / 180.0 / 2.0);

        // 把視角空間座標換算成「標準化裝置座標」（NDC，範圍大約在 -1 ~ 1 之間，0 代表畫面正中央）。
        double ndcX = viewY / (viewX * tanHfov);
        double ndcY = viewZ / (viewX * tanHfov / aspect);

        // 再把 -1~1 的 NDC 座標換算成實際的螢幕像素座標（左上角是 (0,0)）。
        double screenX = (1.0 + ndcX) * screenW / 2.0;
        double screenY = (1.0 - ndcY) * screenH / 2.0;

        // 換算出來的座標如果超出螢幕範圍，代表這個點雖然在鏡頭前方，但落在視野之外（畫面邊緣以外），一樣不畫。
        if (screenX < 0 || screenX > screenW || screenY < 0 || screenY > screenH) return null;
        return (screenX, screenY);
    }

    /// <summary>計算兩個世界座標點之間的直線距離（UE 引擎的座標單位是公分，除以 100 才是公尺，見 OverlayForm 顯示距離的地方）。</summary>
    public static double Dist(Vec3 a, Vec3 b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
