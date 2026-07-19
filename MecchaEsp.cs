// MecchaEsp
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 整套工具的「開機啟動鏈（bootstrap chain）」核心類別。
///
/// 啟動流程（由上而下，一環扣一環）：
/// 1. 用特徵碼掃描找到遊戲主程式裡 GUObjectArray 這個全域變數的位址。
/// 2. 由 GUObjectArray 推算（或掃描備援）出 FNamePool 全域字串池的位址。
/// 3. 用 UObjectArray 走訪所有物件，靠 OffsetResolver 動態解析出每個需要用到的屬性偏移量。
/// 4. 提供 GetCamera()（取得目前鏡頭資訊）跟 IterPlayers()（列出場上每個角色）給疊加層畫面使用。
///
/// 這是 ESP-only（僅顯示，不含自瞄）的版本：這個類別從頭到尾只讀取遊戲記憶體，
/// 沒有任何一行程式碼會寫入遊戲的記憶體。
/// </summary>
public sealed class MecchaEsp
{
    /// <summary>遊戲的處理程序／主模組檔名。</summary>
    public const string ProcessName = "PenguinHotel-Win64-Shipping.exe";

    /// <summary>
    /// 用來定位 GUObjectArray 的特徵碼：對應組合語言指令
    /// `lea rax, [GUObjectArray]` 接著 `mov [rcx], rax` 再接著 `mov edx, r10d` 這幾行機器碼，
    /// 這是編譯器產生「取用某個全域變數位址」的典型模式，這段機器碼在遊戲裡幾乎每次更新都還在，
    /// 位置雖然會變，但這個「形狀」很穩定。
    /// </summary>
    private static readonly byte[] GuObjectSig =
    {
        0x48, 0x8D, 0x05, 0x00, 0x00, 0x00, 0x00,
        0x48, 0x89, 0x01, 0x45, 0x8B, 0xD1
    };

    /// <summary>
    /// 對應 GuObjectSig 的遮罩：true 的位置代表機器碼必須完全比對相符，
    /// false 的位置（第 4~7 個 byte）是 `lea` 指令裡的「相對位移量」欄位，每次組建都不同，不比對這幾個 byte。
    /// </summary>
    private static readonly bool[] GuObjectMask =
    {
        true, true, true, false, false, false, false, true, true, true, true, true, true
    };

    /// <summary>
    /// 用來定位 FNamePool 的備援特徵碼組合（可能同時有好幾種寫法出現在程式裡，所以列了好幾組候選）。
    /// 每一組都對應到「取用 FNamePool 位址」附近常見的組合語言寫法（lea 某個暫存器 + 呼叫 FName 建構子等）。
    /// 這些備援平常用不到——大多數情況下直接用下面的 FnamePoolDelta 位移量換算就成功了，
    /// 只有換算失敗時才會真的執行這裡的特徵碼掃描。
    /// </summary>
    private static readonly (byte[] Pattern, bool[] Mask)[] FnamePoolPatterns =
    {
        // lea rcx,[FNamePool]; call FName::FName; mov r8,rax
        (new byte[] { 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x4C, 0x8B, 0xC0 },
         new[] { true, true, true, false, false, false, false, true, false, false, false, false, true, true, true }),
        // lea rcx,[FNamePool]; call FName::FName; mov rax,[rbx+...]
        (new byte[] { 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B },
         new[] { true, true, true, false, false, false, false, true, false, false, false, false, true, true }),
        // lea rsi,[FNamePool]
        (new byte[] { 0x48, 0x8D, 0x35, 0x00, 0x00, 0x00, 0x00 },
         new[] { true, true, true, false, false, false, false }),
        // lea rdi,[FNamePool]
        (new byte[] { 0x48, 0x8D, 0x3D, 0x00, 0x00, 0x00, 0x00 },
         new[] { true, true, true, false, false, false, false }),
    };

    /// <summary>
    /// FNamePool 相對於 GUObjectArray 的固定位移量（記憶體位址差值）。這個數字是針對「這個遊戲的這個版本」
    /// 實際測量出來的，只要遊戲沒有大改版，這個差值通常很穩定，用減法就能直接算出 FNamePool 位址，
    /// 比每次都重新掃描特徵碼快很多。<see cref="ScanFnamePool"/> 會先驗證這樣算出來的位址對不對，
    /// 驗證失敗才退回去真的掃描特徵碼。
    /// </summary>
    private const ulong FnamePoolDelta = 0xE3B40;

    /// <summary>對遊戲行程做記憶體讀取的底層物件。</summary>
    public ProcessMemory Pm { get; }

    /// <summary>GUObjectArray 全域變數的位址。</summary>
    public ulong GuObjectArray { get; }

    /// <summary>FNamePool 全域變數的位址。</summary>
    public ulong FnamePool { get; }

    /// <summary>物件陣列走訪／類別查詢工具。</summary>
    public UObjectArray Objects { get; }

    /// <summary>屬性偏移量動態解析器。</summary>
    public OffsetResolver Resolver { get; }

    /// <summary>所有已經解析出來、目前使用中的偏移量對照表（鍵是像 "UWorld::GameState" 這種「類別::屬性」字串）。</summary>
    public Dictionary<string, ulong> Offsets { get; }

    /// <summary>目前執行中的 GEngine 實體位址（整個引擎的全域進入點）。</summary>
    public ulong GEngine { get; }

    /// <summary>啟動時的健檢結果（GUObjectArray 的內部資料看起來合不合理），主要給診斷／除錯用，即使是 false 程式還是會繼續嘗試運作。</summary>
    public bool GlobalsOk { get; }

    /// <summary>最近一次呼叫 IterPlayers() 統計出來的除錯計數，給疊加層「顯示除錯計數」功能讀取。</summary>
    public IterStats LastIterStats { get; private set; } = new();

    public MecchaEsp()
    {
        Pm = new ProcessMemory(ProcessName);

        GuObjectArray = ScanGuObjectArray();
        if (GuObjectArray == 0)
            throw new InvalidOperationException("找不到 GUObjectArray（特徵碼掃描失敗）。");

        FnamePool = ScanFnamePool();
        if (FnamePool == 0)
            throw new InvalidOperationException("找不到 FNamePool（特徵碼掃描與位移備援皆失敗）。");

        Objects = new UObjectArray(Pm, GuObjectArray, FnamePool);
        // 健檢一下這兩個全域變數看起來對不對；就算檢查沒過，還是繼續往下試著開啟（呼叫端可以自行決定要不要警告使用者）。
        GlobalsOk = VerifyGlobals();

        Resolver = new OffsetResolver(Pm, Objects);
        // 這一批是「必要」偏移量，任何一個解析失敗就會直接拋例外，整個建構子（以及程式啟動）到此中止。
        Offsets = Resolver.ResolveMap(GameOffsets.OffsetMap);
        // 把幾個穩定的巢狀結構偏移量（攝影機／視角資訊）也一起塞進同一張表，方便後面統一用 Offsets[...] 取用。
        foreach (var key in new[]
                 {
                     "FCameraCacheEntry::POV", "FMinimalViewInfo::Location",
                     "FMinimalViewInfo::Rotation", "FMinimalViewInfo::FOV"
                 })
        {
            Offsets[key] = GameOffsets.Bootstrap[key];
        }

        // 以下兩個是「可選、非必要」偏移量，只有顯示玩家真實暱稱這個功能會用到：
        // 如果這個遊戲版本剛好把這些屬性改名了，解析會失敗，但不會擋住程式啟動，
        // 只是暱稱顯示功能會安靜地退回顯示「敵人 N」這種編號式標籤（見 GetPlayerName）。
        TryResolveOptional("Pawn", "Controller", "APawn::Controller");
        TryResolveOptional("PlayerState", "PlayerNamePrivate", "APlayerState::PlayerNamePrivate");

        GEngine = Objects.FindFirstInstance("GameEngine");
        if (GEngine == 0)
            throw new InvalidOperationException("找不到 GEngine 實例。");
    }

    /// <summary>嘗試解析一個「可選」偏移量，解析成功才寫入 Offsets 表，失敗就靜靜略過（不拋例外）。</summary>
    private void TryResolveOptional(string className, string propName, string key)
    {
        var val = Resolver.Resolve(className, propName);
        if (val != null) Offsets[key] = val.Value;
    }

    /// <summary>
    /// 用特徵碼掃描找到 GUObjectArray 的真正位址。
    /// 找到的機器碼裡有一段是 x64 常見的「RIP 相對定址」：指令本身佔 7 bytes（`lea rax, [rip+位移量]`），
    /// 第 4~7 個 byte 是一個 32 位元有號整數的相對位移量，真正的目標位址 = 指令結束位址（掃描到的位址 + 7）+ 這個位移量。
    /// </summary>
    private ulong ScanGuObjectArray()
    {
        var scanner = new PatternScanner(Pm);
        ulong addr = scanner.Scan(GuObjectSig, GuObjectMask);
        if (addr == 0) return 0;
        if (!Pm.TryReadBytes(addr + 3, 4, out var relBytes)) return 0;
        int rel = BitConverter.ToInt32(relBytes, 0);
        return (ulong)((long)addr + 7 + rel);
    }

    /// <summary>
    /// 找出 FNamePool 的位址。優先直接用固定位移量（FnamePoolDelta）相減算出來，
    /// 算完之後用 VerifyFnamePool 驗證一下算出來的位址看起來合不合理（讀得出來 0 號名稱 "None" 之類），
    /// 驗證通過就直接採用，省掉整個模組重新掃描的時間；驗證失敗才退而求其次，真的跑特徵碼掃描找備援位址。
    /// 就算所有備援都驗證失敗，最後還是會回傳「用固定位移量算出來的位址」讓程式繼續嘗試開啟——
    /// 名稱解析萬一還是有問題，FNameResolver 自己內部的重新偵測機制之後還有機會自己修正回來。
    /// </summary>
    private ulong ScanFnamePool()
    {
        ulong deltaCandidate = GuObjectArray - FnamePoolDelta;
        if (VerifyFnamePool(deltaCandidate)) return deltaCandidate;

        var scanner = new PatternScanner(Pm);
        foreach (var (sig, mask) in FnamePoolPatterns)
        {
            foreach (var addr in scanner.ScanAll(sig, mask))
            {
                if (!Pm.TryReadBytes(addr + 3, 4, out var relBytes)) continue;
                int rel = BitConverter.ToInt32(relBytes, 0);
                ulong candidate = (ulong)((long)addr + 7 + rel);
                if (VerifyFnamePool(candidate)) return candidate;
            }
        }

        return deltaCandidate;
    }

    /// <summary>
    /// 驗證某個候選位址「看起來」真的是 FNamePool：用它建一個暫時的 FNameResolver 試著讀 0 號名稱，
    /// 照 UE 引擎慣例應該要是字串 "None"；如果不是，退而求其次，試著讀 0~5 號看有沒有任何一個
    /// 讀出來是「長度合理、且沒有不可見控制字元」的字串——某些客製化建置不見得把 "None" 放在 0 號位置。
    /// </summary>
    private bool VerifyFnamePool(ulong poolAddr)
    {
        var resolver = new FNameResolver(Pm, poolAddr);
        if (resolver.Resolve(0) == "None") return true;
        for (uint probe = 0; probe <= 5; probe++)
        {
            var name = resolver.Resolve(probe);
            if (!string.IsNullOrEmpty(name) && name.Length <= 128 && IsPrintable(name)) return true;
        }
        return false;
    }

    /// <summary>檢查字串裡有沒有控制字元（例如亂讀到的垃圾資料常常會混著不可見字元），用來判斷「這是不是一個像樣的名稱字串」。</summary>
    private static bool IsPrintable(string s)
    {
        foreach (var c in s)
        {
            if (char.IsControl(c)) return false;
        }
        return true;
    }

    /// <summary>
    /// 對 GUObjectArray 做基本的合理性檢查：物件總數跟分塊數量的數值要落在合理範圍內，
    /// 而且要能順利找到 "Class" 這個 meta 類別。任何一項不合理都代表 GUObjectArray 位址算錯了。
    /// </summary>
    private bool VerifyGlobals()
    {
        // GUObjectArray + 0x10 是內部 TUObjectArray::Objects，讀出它的標頭資訊來檢查。
        ulong objArray = GuObjectArray + 0x10;
        uint num = Pm.ReadU32(objArray + 0x14);
        uint maxChunks = Pm.ReadU32(objArray + 0x18);
        if (num == 0 || num > 10_000_000 || maxChunks == 0 || maxChunks > 64) return false;
        return Objects.FindClass("Class") != 0;
    }

    /// <summary>取得目前的 UWorld（遊戲世界物件），是透過 GEngine -&gt; GameViewport -&gt; World 這條路徑拿到的。</summary>
    private ulong GetWorld()
    {
        ulong viewport = Pm.ReadPtr(GEngine + Offsets["UEngine::GameViewport"]);
        if (viewport == 0) return 0;
        return Pm.ReadPtr(viewport + Offsets["UGameViewportClient::World"]);
    }

    /// <summary>
    /// 取得本機玩家的 PlayerController（用來分辨畫面裡哪一個是「自己」）。
    /// 路徑是：World -&gt; OwningGameInstance -&gt; LocalPlayers 陣列的第一筆 -&gt; PlayerController。
    /// </summary>
    private ulong GetLocalController(ulong world)
    {
        if (world == 0) return 0;
        ulong gi = Pm.ReadPtr(world + Offsets["UWorld::OwningGameInstance"]);
        if (gi == 0) return 0;
        var (lpData, lpCount, _) = Pm.ReadArray(gi + Offsets["UGameInstance::LocalPlayers"]);
        if (lpData == 0 || lpCount == 0) return 0;
        ulong localPlayer = Pm.ReadPtr(lpData);
        if (localPlayer == 0) return 0;
        return Pm.ReadPtr(localPlayer + Offsets["UPlayer::PlayerController"]);
    }

    /// <summary>從指定位址讀出一份 FMinimalViewInfo（位置、旋轉、視野角度）。</summary>
    private CameraInfo ReadPov(ulong povAddr) => new()
    {
        Location = Pm.ReadVec3(povAddr + Offsets["FMinimalViewInfo::Location"]),
        Rotation = Pm.ReadVec3(povAddr + Offsets["FMinimalViewInfo::Rotation"]),
        Fov = Pm.ReadFloat(povAddr + Offsets["FMinimalViewInfo::FOV"]),
    };

    /// <summary>
    /// 取得目前鏡頭的資訊。讀的是 PlayerCameraManager -&gt; CameraCachePrivate -&gt; POV，
    /// 這個欄位不管玩家目前是第一人稱、第三人稱、瞄準鏡……等任何情況，永遠反映「目前實際看到的畫面」，
    /// 是最穩定可靠的來源。讀取過程中任何一步失敗（World／Controller／CameraManager 任何一個環節拿不到），
    /// 或視野角度是不合理的 0 或負值，就回傳 null，代表這一幀暫時不該畫任何東西。
    /// </summary>
    public CameraInfo? GetCamera()
    {
        ulong world = GetWorld();
        if (world == 0) return null;
        ulong pc = GetLocalController(world);
        if (pc == 0) return null;
        ulong cam = Pm.ReadPtr(pc + Offsets["APlayerController::PlayerCameraManager"]);
        if (cam == 0) return null;

        ulong cc = cam + Offsets["APlayerCameraManager::CameraCachePrivate"];
        ulong pov = cc + Offsets["FCameraCacheEntry::POV"];

        CameraInfo? camera;
        try
        {
            camera = ReadPov(pov);
        }
        catch
        {
            camera = null;
        }

        // 這裡沒有做「觀戰／自由視角」模式的備援讀取（對應 APlayerCameraManager::ViewTarget /
        // FTViewTarget::POV 這條路徑）：因為這兩個偏移量沒有被列進 OffsetMap 裡解析，是保留路徑。

        if (camera == null || camera.Fov <= 0.0f) return null;
        return camera;
    }

    /// <summary>讀出某個物件所屬的類別名稱字串（例如 "BP_FirstPersonCharacter_..._C"）。</summary>
    private string ClassName(ulong obj)
    {
        if (obj == 0) return "";
        ulong cls = Pm.ReadPtr(obj + GameOffsets.Bootstrap["UObjectBase::ClassPrivate"]);
        return cls != 0 ? Objects.ObjName(cls) : "";
    }

    /// <summary>
    /// 取得某個 Actor 目前最可靠的世界座標位置。
    /// 主要讀 RootComponent 底下的 RelativeLocation（這條路徑在這款遊戲上實測是準確可用的），
    /// 如果讀出來的座標幾乎是原點 (0,0,0)，通常代表這個元件根本還沒被引擎初始化，這種情況視為讀取失敗
    /// （回傳 null），而不是真的把角色畫在地圖正中央。ComponentToWorld／角色模型網格 (Mesh)
    /// 這兩條備援路徑，因為對應的偏移量沒有被列進 OffsetMap 動態解析，是保留路徑。
    /// </summary>
    private Vec3? ActorPosition(ulong actor)
    {
        if (actor == 0) return null;
        ulong root = Pm.ReadPtr(actor + Offsets["AActor::RootComponent"]);
        if (root == 0) return null;

        var pos = Pm.ReadVec3(root + Offsets["USceneComponent::RelativeLocation"]);
        return pos.IsNearOrigin() ? null : pos;
    }

    /// <summary>
    /// 讀取一個 UE 的 FString 並轉成 .NET 字串。
    /// FString 本質上就是一個 TArray&lt;TCHAR&gt;：8 bytes 的資料指標（Data）加上 4 bytes 的元素個數（Count），
    /// 這裡的元素個數「包含」結尾那個 null 終止字元，所以讀出原始位元組後，要找第一個 \0 把它截斷，
    /// 才是玩家真正看到的暱稱文字（否則字串結尾會多一個看不見的空字元）。
    /// 這裡用 count &gt; 1024 當作防呆上限：正常暱稱不可能這麼長，超過就代表位址或偏移量算錯了，直接當作讀取失敗。
    /// </summary>
    private string? ReadFString(ulong addr)
    {
        var (data, count, _) = Pm.ReadArray(addr);
        if (data == 0 || count == 0 || count > 1024) return null;
        if (!Pm.TryReadBytes(data, (int)count * 2, out var raw)) return null;
        string s = System.Text.Encoding.Unicode.GetString(raw);
        int nullIdx = s.IndexOf('\0');
        return nullIdx >= 0 ? s[..nullIdx] : s;
    }

    /// <summary>
    /// 從一個 PlayerState 物件讀出玩家真實暱稱（APlayerState::PlayerNamePrivate 這個 FString 屬性）。
    /// 如果這個「可選」偏移量在啟動時沒解析成功、或讀出來是空字串／全空白，就回傳 null，
    /// 讓呼叫端（IterPlayers）自動退回顯示編號式的「敵人 N」標籤，而不是顯示空白。
    /// </summary>
    private string? GetPlayerName(ulong ps)
    {
        if (ps == 0 || !Offsets.TryGetValue("APlayerState::PlayerNamePrivate", out var off)) return null;
        var name = ReadFString(ps + off);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    /// <summary>
    /// 從一個 Pawn（角色本體）反推出它的 PlayerState。
    /// 這是專門給「第二輪：關卡 Actor 掃描」用的——那一輪掃描到的只有 Pawn 本身，手上沒有現成的
    /// PlayerState 可以直接拿來查暱稱，所以要多繞一步：Pawn -&gt; Controller -&gt; PlayerState。
    /// （第一輪：PlayerArray 掃描，本來就是從 PlayerState 開始找起，不需要繞這一圈。）
    /// </summary>
    private ulong GetPawnPlayerState(ulong pawn)
    {
        if (pawn == 0 || !Offsets.TryGetValue("APawn::Controller", out var controllerOff)) return 0;
        ulong controller = Pm.ReadPtr(pawn + controllerOff);
        if (controller == 0) return 0;
        return Pm.ReadPtr(controller + Offsets["AController::PlayerState"]);
    }

    /// <summary>
    /// 判斷某個 Pawn 是否為「值得顯示」的目標：只要是存活中的 Character（角色類別名稱裡含有
    /// "Character"）、而且不是觀戰用的假人（類別名稱含有 "Spectate"）就算數。
    /// 這裡刻意不做任何隊伍／陣營篩選——之前試過加隊伍篩選，結果在自由視角、觀戰模式、
    /// 以及某些角色類別在不同遊戲模式下重疊使用的情況下，會誤篩掉原本該顯示的真人玩家，
    /// 所以維持「只要是活著的角色就顯示」這個最簡單、最不會漏掉人的邏輯。
    /// </summary>
    private bool IsValidTarget(ulong pawn)
    {
        if (pawn == 0) return false;
        string clsName = ClassName(pawn);
        if (string.IsNullOrEmpty(clsName)) return false;
        return clsName.Contains("Character") && !clsName.Contains("Spectate");
    }

    /// <summary>
    /// 列出目前場上所有值得顯示的角色，分成兩輪掃描：
    ///
    /// 第一輪（權威來源）：GameState-&gt;PlayerArray——這是伺服器同步過來、正式登記在案的玩家清單，
    /// 資料最準確可靠。
    ///
    /// 第二輪（補漏用）：目前關卡（PersistentLevel）底下的 Actor 陣列整個掃一遍——用來抓住
    /// 「剛加入遊戲、伺服器端 PlayerArray 資料還沒同步過來」的玩家，讓角色出現的時機更即時；
    /// 缺點是這個陣列裡除了真人玩家，也可能混著 NPC、假人之類的東西，所以只在 playersOnly=false
    /// （也就是「顯示模式」而不是「純粹列出玩家」模式）時才會執行第二輪。
    ///
    /// 兩輪掃描共用同一個 seen 集合，避免同一個角色（第一輪已經列出來的）在第二輪又重複列一次。
    /// </summary>
    public IEnumerable<PlayerRecord> IterPlayers(bool includeLocal = false, bool playersOnly = false)
    {
        ulong world = GetWorld();
        if (world == 0)
        {
            LastIterStats = new IterStats();
            yield break;
        }

        ulong gamestate = Pm.ReadPtr(world + Offsets["UWorld::GameState"]);
        ulong pc = GetLocalController(world);
        ulong localPawn = pc != 0 ? Pm.ReadPtr(pc + Offsets["APlayerController::AcknowledgedPawn"]) : 0;
        ulong localPs = pc != 0 ? Pm.ReadPtr(pc + Offsets["AController::PlayerState"]) : 0;

        var stats = new IterStats();
        var seen = new HashSet<ulong>();

        // 本機玩家自己的標記（校正用）：只有 includeLocal（對應「顯示本機玩家」這個選項）打開時才輸出。
        if (includeLocal && localPawn != 0)
        {
            var localPos = ActorPosition(localPawn);
            if (localPos != null)
            {
                stats.Rendered++;
                yield return new PlayerRecord(true, localPos.Value, 0);
            }
        }

        // 第一輪：GameState -> PlayerArray。
        if (gamestate != 0)
        {
            var (paData, paCount, _) = Pm.ReadArray(gamestate + Offsets["AGameStateBase::PlayerArray"]);
            stats.PaTotal = (int)paCount;
            if (paData != 0 && paCount > 0)
            {
                for (int i = 0; i < paCount; i++)
                {
                    ulong ps = Pm.ReadPtr(paData + (ulong)i * 8);
                    // 跳過空指標，以及剛好是「自己」的 PlayerState。
                    if (ps == 0 || ps == localPs) continue;
                    ulong pawn = Pm.ReadPtr(ps + Offsets["APlayerState::PawnPrivate"]);
                    // 跳過還沒有角色本體（可能還在載入中）、是自己的 Pawn、或這一輪已經處理過的。
                    if (pawn == 0 || pawn == localPawn || seen.Contains(pawn)) continue;
                    string pawnCls = ClassName(pawn);
                    if (string.IsNullOrEmpty(pawnCls)) continue;
                    seen.Add(pawn);
                    if (!IsValidTarget(pawn)) continue;

                    var pos = ActorPosition(pawn);
                    if (pos == null) continue;
                    stats.PaValid++;
                    stats.Rendered++;
                    // 這一輪手上剛好就有現成的 PlayerState（ps），直接拿去解暱稱，不用繞路。
                    yield return new PlayerRecord(false, pos.Value, i, GetPlayerName(ps));
                }
            }
        }

        // 第二輪：關卡 Actor 掃描（補漏／合併用）。只有顯示模式才做，純粹列出玩家清單（playersOnly=true）時跳過。
        if (!playersOnly)
        {
            // UWorld::PersistentLevel、ULevel::Actors 這兩個是「可選」偏移量，沒解析成功就用寫死的預設值頂著。
            ulong persistentLevelOff = Offsets.TryGetValue("UWorld::PersistentLevel", out var plo) ? plo : 0x30;
            ulong level = Pm.ReadPtr(world + persistentLevelOff);
            if (level != 0)
            {
                ulong actorsOff = Offsets.TryGetValue("ULevel::Actors", out var ao) ? ao : 0xA0;
                var (actorsData, actorsCount, _) = Pm.ReadArray(level + actorsOff);
                stats.LevelTotal = (int)actorsCount;
                // 數量上限 10000 純粹防呆：陣列標頭萬一讀到垃圾數字，避免跑出離譜的迴圈次數。
                if (actorsData != 0 && actorsCount > 0 && actorsCount < 10000)
                {
                    for (int i = 0; i < actorsCount; i++)
                    {
                        ulong actor = Pm.ReadPtr(actorsData + (ulong)i * 8);
                        if (actor == 0 || actor == localPawn || seen.Contains(actor)) continue;
                        string clsName = ClassName(actor);
                        if (string.IsNullOrEmpty(clsName) || !clsName.Contains("Character")) continue;
                        seen.Add(actor);
                        if (!IsValidTarget(actor)) continue;

                        var pos = ActorPosition(actor);
                        if (pos == null) continue;
                        stats.LevelValid++;
                        stats.Rendered++;
                        // 這一輪手上只有 Pawn，沒有現成的 PlayerState，要先繞 Pawn->Controller->PlayerState 找出來才能解暱稱。
                        yield return new PlayerRecord(false, pos.Value, i, GetPlayerName(GetPawnPlayerState(actor)));
                    }
                }
            }
        }

        LastIterStats = stats;
    }
}
