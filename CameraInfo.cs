// CameraInfo
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 目前鏡頭（攝影機）的快照資料，內容對應到遊戲引擎裡的 FMinimalViewInfo，
/// 是從 APlayerCameraManager::CameraCachePrivate 底下的 POV 欄位讀出來的。
/// 這三個值合在一起就能算出「世界座標 -&gt; 螢幕座標」的投影（見 MathUtil.WorldToScreen）。
/// </summary>
public sealed class CameraInfo
{
    /// <summary>鏡頭在世界座標系裡的位置。</summary>
    public Vec3 Location { get; init; }

    /// <summary>鏡頭的旋轉角度（Pitch 俯仰／Yaw 偏航／Roll 翻滾，單位為角度）。</summary>
    public Vec3 Rotation { get; init; }

    /// <summary>鏡頭的視野角度（Field of View，單位為角度），數值越大代表視野越廣。</summary>
    public float Fov { get; init; }
}
