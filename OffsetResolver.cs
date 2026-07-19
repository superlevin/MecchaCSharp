// OffsetResolver
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 動態解析「某個類別的某個屬性，實際存放在物件記憶體裡的偏移量」。
///
/// 做法是走訪該類別的 ChildProperties 鏈結串列——UE 引擎會把一個類別底下宣告的每個屬性
/// （UPROPERTY）都串成一個鏈結串列，每個節點（FField/FProperty）裡都紀錄了「這個屬性叫什麼名字」
/// 跟「這個屬性距離物件起始位址多遠（Offset_Internal）」。所以只要知道類別名稱跟屬性名稱這兩個字串，
/// 就能在執行期直接從遊戲記憶體裡把正確的偏移量「讀」出來，不需要事先寫死任何數字。
///
/// 這正是這套工具能撐過大部分遊戲更新的原因：遊戲更新後，就算欄位在記憶體裡的實際位置換了，
/// 只要這個屬性的名字沒被改掉，程式一樣能自動找到新的正確位置；反過來說，
/// 如果某次更新把屬性整個改名或刪除了，這裡就會解析失敗（見 <see cref="ResolveMap"/>）。
/// </summary>
public sealed class OffsetResolver
{
    private readonly ProcessMemory _pm;
    private readonly UObjectArray _objects;

    /// <summary>
    /// 「類別::屬性」-&gt; 偏移量的快取，一開始就先塞入 GameOffsets.Bootstrap 裡那些開機用的固定偏移量
    /// （因為走訪 ChildProperties 鏈結串列這個動作本身，就需要先知道 UStruct::ChildProperties、
    /// FField::Next……這些底層欄位在哪裡，這些是雞生蛋問題，只能先寫死）。
    /// </summary>
    private readonly Dictionary<string, ulong> _cache;

    public OffsetResolver(ProcessMemory pm, UObjectArray objects)
    {
        _pm = pm;
        _objects = objects;
        _cache = new Dictionary<string, ulong>(GameOffsets.Bootstrap);
    }

    /// <summary>讀出某個屬性節點（FField）自己的名字。</summary>
    private string FieldName(ulong field) =>
        _objects.FNames.Resolve(_pm.ReadU32(field + _cache["FField::NamePrivate"])) ?? "";

    /// <summary>
    /// 只在「這一個類別自己宣告的屬性」裡面找（不含父類別繼承來的），從 ChildProperties
    /// 這個鏈結串列的頭開始，一路往 Next 走，比對名字，找到就回傳它的 Offset_Internal。
    /// 有設一個 512 層的走訪上限，純粹是防呆（避免鏈結串列資料異常時無窮迴圈），正常情況下不會走到那麼深。
    /// </summary>
    private ulong? ResolveOnClass(ulong cls, string propName)
    {
        ulong prop = _pm.ReadPtr(cls + _cache["UStruct::ChildProperties"]);
        int depth = 0;
        while (prop != 0 && depth < 512)
        {
            if (FieldName(prop) == propName)
                return _pm.ReadU32(prop + _cache["FProperty::Offset_Internal"]);
            prop = _pm.ReadPtr(prop + _cache["FField::Next"]);
            depth++;
        }
        return null;
    }

    /// <summary>
    /// 解析「類別.屬性」的偏移量，有快取，重複查詢同一組不會重新掃描。
    ///
    /// 找法：先在這個類別自己身上找，找不到的話再往父類別（SuperStruct）找一層。
    /// 注意：這裡刻意只往上找「一層」父類別，不會沿著繼承鏈一路往上找到底——
    /// 因為迴圈裡 superCls 每次都是從最原始傳入的 cls 去讀 SuperStruct，並不會把 cls 本身
    /// 換成 superCls 繼續往上疊代，所以第二輪一定會算出跟第一輪一樣的 superCls，
    /// 因為已經記錄在 seen 裡而立刻跳出迴圈。實務上目前用到的屬性都在類別本身或直屬父類別上就能找到，
    /// 所以這個限制目前沒有造成問題，但如果未來新增的屬性剛好是在「祖父類別」才有宣告，
    /// 這裡會解析失敗，屆時需要調整成真正沿著 SuperStruct 一路往上追（把 cls 也一起更新成 superCls）。
    /// </summary>
    public ulong? Resolve(string className, string propName)
    {
        string key = $"{className}::{propName}";
        if (_cache.TryGetValue(key, out var cachedVal)) return cachedVal;

        ulong cls = _objects.FindClass(className);
        if (cls == 0) return null;

        ulong? offset = ResolveOnClass(cls, propName);
        var seen = new HashSet<ulong> { cls };
        while (offset == null)
        {
            ulong superCls = _pm.ReadPtr(cls + _cache["UStruct::SuperStruct"]);
            if (superCls == 0 || seen.Contains(superCls)) break;
            seen.Add(superCls);
            offset = ResolveOnClass(superCls, propName);
        }

        if (offset != null) _cache[key] = offset.Value;
        return offset;
    }

    /// <summary>
    /// 批次解析一整批「必要」的類別／屬性偏移量（見 GameOffsets.OffsetMap）。
    /// 任何一個解析失敗，就直接拋出例外中止——這些都是核心顯示功能運作必需的欄位，
    /// 缺一個就無法正常運作，讓程式啟動失敗總比帶著錯誤資料悄悄跑起來更容易排查問題。
    /// </summary>
    public Dictionary<string, ulong> ResolveMap((string Key, string ClassName, string PropName)[] mapping)
    {
        var outMap = new Dictionary<string, ulong>();
        foreach (var (key, cls, prop) in mapping)
        {
            var val = Resolve(cls, prop)
                ?? throw new InvalidOperationException($"無法解析偏移 {key} ({cls}.{prop})");
            outMap[key] = val;
        }
        return outMap;
    }
}
