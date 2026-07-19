// GameOffsets
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 整個工具的「偏移量（offset）」總共分成三個層級來管理，這裡只保留 ESP（顯示人物）
/// 用得到的部分，完全不會寫入遊戲記憶體，只做讀取顯示。
///
/// 三個層級分別是：
/// 1. 本檔案的 <see cref="Bootstrap"/>：寫死的「開機用」偏移量，UObject/UStruct/FField 這幾個引擎最底層
///    結構的欄位位置。因為後面所有「動態解析」都要靠這幾個欄位才能運作，這幾個是先有雞還是先有蛋的起點，
///    沒辦法反過來用動態解析去找它們自己，所以只能寫死；好在這幾個欄位在 UE5 引擎裡非常穩定，幾乎不會變。
/// 2. 本檔案的 <see cref="OffsetMap"/>：程式啟動時透過 OffsetResolver 動態解析出來的必要偏移量。
///    這些屬性名稱是直接對應遊戲原始碼裡的 C++ 屬性名稱，只要遊戲更新後這個屬性還在（即使記憶體位置換了），
///    程式一樣能自動找到正確位置；但如果引擎方把屬性整個改名或刪掉，這裡就會解析失敗，直接丟例外讓程式無法啟動
///    （比起悄悄用錯的偏移量继续跑、之後莫名其妙顯示錯誤位置，直接讓程式啟動失敗更容易發現問題）。
/// 3. 沒有列在這裡、而是在 MecchaEsp.cs 裡用 Offsets.TryGetValue(...) 搭配寫死預設值取用的「延遲、可選」
///    偏移量（例如 UWorld::PersistentLevel、ULevel::Actors，以及本次新增的玩家真實暱稱相關偏移量）：
///    這些即使解析失敗也不會擋住程式啟動，只是該項功能會安靜地降級（例如暱稱顯示不出來就退回顯示編號）。
/// </summary>
public static class GameOffsets
{
    /// <summary>
    /// 開機用的固定偏移量：UObject/UStruct/FField 的欄位位置，還有幾個常用巢狀結構
    /// （攝影機、視角資訊）的欄位位置。這些寫死是刻意的、「非常穩定」，不要嘗試把它們改成動態解析——
    /// 動態解析本身就是靠走訪這幾個欄位才能運作，把它們也改成動態解析會變成邏輯上的雞生蛋、蛋生雞問題。
    /// </summary>
    public static readonly Dictionary<string, ulong> Bootstrap = new()
    {
        // UObjectBase：所有 UE 物件的最基礎欄位（屬於哪個 Class、叫什麼名字、外層物件是誰）。
        ["UObjectBase::ClassPrivate"] = 0x10,
        ["UObjectBase::NamePrivate"] = 0x18,
        ["UObjectBase::OuterPrivate"] = 0x20,

        // UStruct：類別繼承鏈（父類別是誰）、以及這個類別底下第一個屬性欄位（屬性是用鏈結串列串起來的）。
        ["UStruct::SuperStruct"] = 0x40,
        ["UStruct::ChildProperties"] = 0x50,

        // FField：屬性鏈結串列本身的節點欄位（下一個屬性節點、這個屬性叫什麼名字）。
        ["FField::Next"] = 0x18,
        ["FField::NamePrivate"] = 0x20,
        // FProperty：這個屬性實際存放在物件裡的偏移量——這是 OffsetResolver 動態解析「其他一切」的關鍵欄位。
        ["FProperty::Offset_Internal"] = 0x44,

        // 以下是巢狀結構欄位，非常穩定，直接寫死當備援：
        ["FCameraCacheEntry::POV"] = 0x10,
        ["FMinimalViewInfo::Location"] = 0x0,
        ["FMinimalViewInfo::Rotation"] = 0x18,
        ["FMinimalViewInfo::FOV"] = 0x30,
    };

    /// <summary>
    /// 程式啟動時，透過 OffsetResolver.ResolveMap 動態解析的「必要」偏移量清單，
    /// 格式是 (Key識別字, 類別名稱, 屬性名稱)。這些屬性只要有任何一個解析失敗（找不到類別或屬性被改名），
    /// 就會直接拋例外，整個工具無法啟動——因為這些都是「顯示人物」核心功能運作所必需的欄位，
    /// 缺一個都無法正常運作，所以選擇讓啟動失敗、明確告知使用者，而不是悄悄帶著錯誤資料繼續跑。
    /// </summary>
    public static readonly (string Key, string ClassName, string PropName)[] OffsetMap =
    {
        ("UWorld::GameState", "World", "GameState"),
        ("UWorld::OwningGameInstance", "World", "OwningGameInstance"),
        ("UGameInstance::LocalPlayers", "GameInstance", "LocalPlayers"),
        ("UPlayer::PlayerController", "Player", "PlayerController"),
        ("UEngine::GameViewport", "Engine", "GameViewport"),
        ("UGameViewportClient::World", "GameViewportClient", "World"),
        ("AGameStateBase::PlayerArray", "GameStateBase", "PlayerArray"),
        ("APlayerState::PawnPrivate", "PlayerState", "PawnPrivate"),
        ("AController::PlayerState", "Controller", "PlayerState"),
        ("APlayerController::AcknowledgedPawn", "PlayerController", "AcknowledgedPawn"),
        ("APlayerController::PlayerCameraManager", "PlayerController", "PlayerCameraManager"),
        ("APlayerCameraManager::CameraCachePrivate", "PlayerCameraManager", "CameraCachePrivate"),
        ("AActor::RootComponent", "Actor", "RootComponent"),
        ("USceneComponent::RelativeLocation", "SceneComponent", "RelativeLocation"),
        // 注意：UWorld::PersistentLevel、ULevel::Actors 這兩個屬於「關卡 Actor 掃描」這個備援路徑用的，
        // 還有玩家真實暱稱用到的 APawn::Controller / APlayerState::PlayerNamePrivate，
        // 都刻意不放在這裡——它們是「可選、非必要」的偏移量，用 MecchaEsp.cs 裡的
        // TryResolveOptional／Offsets.TryGetValue(...) 搭配寫死預設值延遲解析，解析失敗也不會擋住程式啟動。
    };
}
