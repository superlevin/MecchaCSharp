// UObjectArray
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 走訪 UE 引擎的全域物件陣列 GUObjectArray，並依名稱找出「類別（Class）」或「該類別的第一個實體（Instance）」。
///
/// UE 引擎會把「目前存在的每一個物件」都登記進 GUObjectArray 這個全域陣列裡（包含所有 UObject
/// 衍生出來的東西：類別本身、Actor、Component…等等）。這個陣列因為物件數量可能非常龐大，
/// 所以不是一整塊連續記憶體，而是分成很多個「分塊（chunk）」，每個分塊裡再放固定數量的物件指標，
/// 這個類別負責把這種分塊結構「攤平」成一個可以逐一走訪的序列，並且提供「依名稱查類別」、
/// 「依類別找出場上第一個實體」這兩個最常用的查詢功能。
/// </summary>
public sealed class UObjectArray
{
    private readonly ProcessMemory _pm;

    /// <summary>GUObjectArray 全域變數在遊戲記憶體裡的位址。</summary>
    private readonly ulong _guObjectArray;

    /// <summary>快取住的「Class」這個 meta 類別（也就是「類別的類別」）位址，找到後不會重複搜尋。</summary>
    private ulong _metaClassAddr;

    /// <summary>類別名稱 -&gt; 類別位址的查詢快取，避免每次都要整個物件陣列重新掃一遍。</summary>
    private readonly Dictionary<string, ulong> _classCache = new();

    /// <summary>用來把物件名稱的 FName 編號換成真正字串的解析器。</summary>
    public FNameResolver FNames { get; }

    public UObjectArray(ProcessMemory pm, ulong guObjectArray, ulong fnamePool)
    {
        _pm = pm;
        _guObjectArray = guObjectArray;
        FNames = new FNameResolver(pm, fnamePool);
    }

    /// <summary>讀出某個物件的名稱字串（透過它的 FName 編號查表）；解析不出來就回傳空字串。</summary>
    public string ObjName(ulong obj) =>
        FNames.Resolve(_pm.ReadU32(obj + GameOffsets.Bootstrap["UObjectBase::NamePrivate"])) ?? "";

    /// <summary>讀出某個物件「屬於哪個類別」的類別物件位址。</summary>
    public ulong ObjClass(ulong obj) =>
        _pm.ReadPtr(obj + GameOffsets.Bootstrap["UObjectBase::ClassPrivate"]);

    /// <summary>
    /// 走訪 GUObjectArray 裡目前登記的每一個物件指標，逐一 yield 回傳。
    /// 陣列本身分成最多 64 個分塊（chunk），每個分塊裡最多放 0x10000（65536）個物件槽位，
    /// 槽位裡是空指標就代表那個位置目前沒有物件（跳過），分塊指標本身是空的就代表後面沒有更多分塊了（結束）。
    /// </summary>
    public IEnumerable<ulong> IterObjects()
    {
        // GUObjectArray + 0x10 是內部 TUObjectArray::Objects，也就是「分塊指標表」的位址。
        ulong objectsPtr = _pm.ReadPtr(_guObjectArray + 0x10);
        if (objectsPtr == 0) yield break;

        for (int chunkIdx = 0; chunkIdx < 64; chunkIdx++)
        {
            ulong chunk = _pm.ReadPtr(objectsPtr + (ulong)chunkIdx * 8);
            if (chunk == 0) break;

            for (int within = 0; within < 0x10000; within++)
            {
                // 每個物件槽位佔 0x18 bytes（FUObjectItem 結構），這裡只需要第一個欄位（物件指標本身）。
                ulong obj = _pm.ReadPtr(chunk + (ulong)within * 0x18);
                if (obj != 0) yield return obj;
            }
        }
    }

    /// <summary>
    /// 找出名叫 "Class" 的那個特殊物件——它是「類別的類別」（meta class）：
    /// 任何一個「類別物件」本身也是一個 UObject，而它的 ObjClass() 會指回這個 meta class。
    /// 拿到它之後，FindClass() 才能準確分辨「這個物件本身是不是一個類別」，而不是隨便一個同名的普通物件實體。
    /// 這裡故意不快取「找不到」的結果——遊戲剛啟動時物件陣列可能還在載入中，晚一點再查就找得到了。
    /// </summary>
    private ulong MetaClass()
    {
        if (_metaClassAddr == 0)
        {
            foreach (var obj in IterObjects())
            {
                if (ObjName(obj) == "Class")
                {
                    _metaClassAddr = obj;
                    break;
                }
            }
        }
        return _metaClassAddr;
    }

    /// <summary>
    /// 依名稱找出對應的「類別」物件位址（例如傳入 "PlayerState" 就會找到 APlayerState 這個類別本身）。
    /// 找到後會快取起來，下次呼叫直接命中；但每次使用快取前都會重新驗證一下這個位址目前是不是還叫這個名字
    /// （物件可能已經被銷毀、該記憶體位置被別的物件蓋掉了），驗證失敗就丟掉快取重新找一次，避免用到過期資料。
    /// </summary>
    public ulong FindClass(string name)
    {
        if (_classCache.TryGetValue(name, out var cached))
        {
            if (ObjName(cached) == name) return cached;
            _classCache.Remove(name);
        }

        ulong meta = MetaClass();
        if (meta == 0) return 0;

        foreach (var obj in IterObjects())
        {
            if (ObjClass(obj) == meta && ObjName(obj) == name)
            {
                _classCache[name] = obj;
                return obj;
            }
        }
        return 0;
    }

    /// <summary>
    /// 找出某個類別「目前存在的第一個實體」（例如傳入 "GameEngine" 就能找到目前執行中的 GEngine）。
    /// UE 引擎每個類別都會自動生成一個叫 "Default__類別名稱" 的預設樣板物件（CDO，Class Default Object），
    /// 它不是真正在跑的實體，只是拿來當初始值範本用的，預設會把它跳過（skipDefault=true），
    /// 這樣才不會誤把樣板物件當成真正在場上活動的物件。
    /// </summary>
    public ulong FindFirstInstance(string className, bool skipDefault = true)
    {
        ulong cls = FindClass(className);
        if (cls == 0) return 0;

        foreach (var obj in IterObjects())
        {
            if (ObjClass(obj) == cls)
            {
                var name = ObjName(obj);
                if (skipDefault && name.StartsWith("Default__")) continue;
                return obj;
            }
        }
        return 0;
    }
}
