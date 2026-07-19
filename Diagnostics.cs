// Diagnostics
// 作者：林壽山
using System.IO;
using System.Text;

namespace MecchaEspCSharp;

/// <summary>
/// 用 `--diag-names` 這個命令列參數啟動時會執行的診斷模式，專門用來排查「玩家暱稱顯示不出來」這類問題。
/// 直接對著正在執行中的遊戲行程，把最原始的記憶體內容印出來核對，而不是憑空猜測偏移量對不對。
///
/// 這裡刻意把輸出「寫成 UTF-8 檔案」而不是只印到主控台（Console），原因有兩個：
/// 1. Console.OutputEncoding 在輸出被重新導向（例如透過管線、寫進檔案）時會直接拋出例外，沒辦法用。
/// 2. Windows 主控台預設的傳統編碼頁（codepage）常常沒辦法正確顯示非 ASCII 字元
///    （中文、韓文玩家名稱），直接印到主控台反而會看到亂碼，寫成 UTF-8 檔案才能保證內容正確無誤。
/// </summary>
internal static class Diagnostics
{
    /// <summary>
    /// 執行完整的名稱解析診斷：印出開機解析結果、PlayerState／Pawn 兩個類別完整的屬性清單
    /// （方便核對「暱稱到底叫什麼屬性名稱、在哪個偏移量」猜得對不對），
    /// 然後把目前場上 PlayerArray 裡每一位玩家的暱稱都實際讀出來看看解碼結果對不對。
    /// 結果會寫到執行檔旁邊的 diag-names.log。
    /// </summary>
    public static void RunNameDiagnostic()
    {
        // 先把所有輸出內容都收集到記憶體裡的 StringBuilder，最後一次性寫檔／印出，
        // 這樣就算中途因為某個步驟失敗要提前結束，之前收集到的內容也不會遺失。
        var sb = new StringBuilder();
        void Log(string line = "") => sb.AppendLine(line);

        Log("=== MECCHA ESP 名稱解析診斷 ===");

        MecchaEsp esp;
        try
        {
            esp = new MecchaEsp();
        }
        catch (Exception ex)
        {
            Log($"啟動失敗: {ex}");
            Flush(sb);
            return;
        }

        Log($"GUObjectArray = 0x{esp.GuObjectArray:X}");
        Log($"FnamePool     = 0x{esp.FnamePool:X}");
        Log($"GlobalsOk     = {esp.GlobalsOk}");
        Log($"GEngine       = 0x{esp.GEngine:X}");
        Log();

        // 先確認這兩個「可選」偏移量到底有沒有解析成功、解出來的數值是多少。
        bool hasController = esp.Offsets.TryGetValue("APawn::Controller", out var controllerOff);
        Log($"APawn::Controller 解析狀態 = {hasController} (offset=0x{controllerOff:X})");
        bool hasNameOff = esp.Offsets.TryGetValue("APlayerState::PlayerNamePrivate", out var nameOff);
        Log($"APlayerState::PlayerNamePrivate 解析狀態 = {hasNameOff} (offset=0x{nameOff:X})");
        Log();

        // 把 PlayerState、Pawn 這兩個類別完整的屬性清單印出來，拿來跟上面解析出來的偏移量互相核對，
        // 確認「解析出來的偏移量」跟「屬性清單裡實際列出來的偏移量」是不是同一個東西。
        DumpProperties(esp, "PlayerState", Log);
        DumpProperties(esp, "Pawn", Log);
        Log();

        // 手動重新走一遍 GetWorld()／PlayerArray 的路徑（沒有直接呼叫 MecchaEsp 的私有方法，
        // 因為這裡只是診斷用途，直接用公開的 Pm/Offsets/Objects 自己組出同樣的邏輯，順便也等於間接驗證了一次這條路徑本身有沒有問題）。
        ulong viewport = esp.Pm.ReadPtr(esp.GEngine + esp.Offsets["UEngine::GameViewport"]);
        ulong world = esp.Pm.ReadPtr(viewport + esp.Offsets["UGameViewportClient::World"]);
        Log($"World = 0x{world:X}");
        if (world == 0)
        {
            Log("World 解析失敗，中止。");
            Flush(sb);
            return;
        }

        ulong gi = esp.Pm.ReadPtr(world + esp.Offsets["UWorld::OwningGameInstance"]);
        var (lpData, lpCount, _) = esp.Pm.ReadArray(gi + esp.Offsets["UGameInstance::LocalPlayers"]);
        ulong localPlayer = lpData != 0 ? esp.Pm.ReadPtr(lpData) : 0;
        ulong pc = localPlayer != 0 ? esp.Pm.ReadPtr(localPlayer + esp.Offsets["UPlayer::PlayerController"]) : 0;
        Log($"LocalPlayerController = 0x{pc:X}");

        ulong gamestate = esp.Pm.ReadPtr(world + esp.Offsets["UWorld::GameState"]);
        var (paData, paCount, _) = esp.Pm.ReadArray(gamestate + esp.Offsets["AGameStateBase::PlayerArray"]);
        Log($"PlayerArray: data=0x{paData:X} count={paCount}");
        Log();

        // 逐一走訪 PlayerArray 裡每一筆，把每個玩家的 PlayerState／Pawn 位址、
        // 暱稱欄位讀出來的原始位元組（hex）跟解碼後的文字都印出來，方便肉眼核對。
        for (int i = 0; i < paCount; i++)
        {
            ulong ps = esp.Pm.ReadPtr(paData + (ulong)i * 8);
            if (ps == 0)
            {
                Log($"[{i}] ps=NULL");
                continue;
            }

            string psClass = esp.Objects.ObjName(esp.Objects.ObjClass(ps));
            ulong pawn = esp.Pm.ReadPtr(ps + esp.Offsets["APlayerState::PawnPrivate"]);
            string pawnClass = pawn != 0 ? esp.Objects.ObjName(esp.Objects.ObjClass(pawn)) : "";
            Log($"[{i}] ps=0x{ps:X} class={psClass} pawn=0x{pawn:X} pawnClass={pawnClass}");

            if (hasNameOff)
            {
                ulong nameAddr = ps + nameOff;
                var (dataPtr, count, cap) = esp.Pm.ReadArray(nameAddr);
                Log($"    PlayerNamePrivate @ 0x{nameAddr:X}: dataPtr=0x{dataPtr:X} count={count} cap={cap}");
                if (dataPtr != 0 && count > 0 && count < 200)
                {
                    if (esp.Pm.TryReadBytes(dataPtr, (int)count * 2, out var raw))
                    {
                        string hex = BitConverter.ToString(raw);
                        string decoded = Encoding.Unicode.GetString(raw).Replace("\0", "\\0");
                        Log($"    raw hex = {hex}");
                        Log($"    decoded = \"{decoded}\"");
                    }
                    else
                    {
                        Log("    讀取字串資料失敗");
                    }
                }
            }

            // 順便驗證一下「Pawn -> Controller -> PlayerState」反查回去，會不會剛好等於一開始的 ps
            // （驗證 GetPawnPlayerState 這條路徑，也就是第二輪關卡掃描用來反查暱稱的邏輯，是不是正確的）。
            if (hasController && pawn != 0)
            {
                ulong controller = esp.Pm.ReadPtr(pawn + controllerOff);
                Log($"    Pawn->Controller = 0x{controller:X}");
                if (controller != 0)
                {
                    ulong psViaController = esp.Pm.ReadPtr(controller + esp.Offsets["AController::PlayerState"]);
                    Log($"    Controller->PlayerState = 0x{psViaController:X} (matches ps directly? {psViaController == ps})");
                }
            }
        }

        Flush(sb);
    }

    /// <summary>把收集到的診斷文字寫成 UTF-8 檔案（authoritative，一定看得到正確內容），並盡量也印到主控台（失敗就算了，不影響檔案內容）。</summary>
    private static void Flush(StringBuilder sb)
    {
        string outPath = Path.Combine(AppContext.BaseDirectory, "diag-names.log");
        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        try
        {
            Console.WriteLine(sb.ToString());
            Console.WriteLine($"(已寫入 {outPath})");
        }
        catch
        {
            // 主控台輸出可能被重新導向、或根本沒有附加主控台視窗，這種情況下印不出來也無妨，檔案內容才是最終依據。
        }
    }

    /// <summary>
    /// 把某個類別（以及它一路往上的父類別，最多往上追 maxDepth 層）底下宣告的每一個屬性都列出來，
    /// 包含屬性名稱跟它的偏移量。這是拿來「用肉眼核對動態解析出來的偏移量對不對」最直接的方法——
    /// 如果解析出來的數字，跟這裡印出來的清單裡同名屬性的偏移量吻合，就代表解析邏輯是正確的。
    /// </summary>
    private static void DumpProperties(MecchaEsp esp, string className, Action<string> log, int maxDepth = 4)
    {
        ulong cls = esp.Objects.FindClass(className);
        log($"--- '{className}' 的屬性列表 (class=0x{cls:X}) ---");
        if (cls == 0)
        {
            log("  找不到此類別。");
            return;
        }

        var seenClasses = new HashSet<ulong>();
        int depth = 0;
        while (cls != 0 && depth < maxDepth && seenClasses.Add(cls))
        {
            string clsName = esp.Objects.ObjName(cls);
            log($"  [class {clsName} @ 0x{cls:X}]");

            ulong prop = esp.Pm.ReadPtr(cls + GameOffsets.Bootstrap["UStruct::ChildProperties"]);
            int i = 0;
            while (prop != 0 && i < 300)
            {
                uint nameId = esp.Pm.ReadU32(prop + GameOffsets.Bootstrap["FField::NamePrivate"]);
                string fieldName = esp.Objects.FNames.Resolve(nameId) ?? "?";
                uint offset = esp.Pm.ReadU32(prop + GameOffsets.Bootstrap["FProperty::Offset_Internal"]);
                log($"    {fieldName} @ offset 0x{offset:X}");
                prop = esp.Pm.ReadPtr(prop + GameOffsets.Bootstrap["FField::Next"]);
                i++;
            }

            // 往父類別（SuperStruct）繼續走，這裡是真的沿著繼承鏈一路往上追（跟 OffsetResolver.Resolve
            // 裡「只往上追一層」的行為不同——這裡純粹是列出清單給人看，不影響任何實際解析邏輯，可以放心一路往上列完整。
            cls = esp.Pm.ReadPtr(cls + GameOffsets.Bootstrap["UStruct::SuperStruct"]);
            depth++;
        }
    }
}
