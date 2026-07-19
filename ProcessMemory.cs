// ProcessMemory
// 作者：林壽山
using System.Diagnostics;
using System.Linq;

namespace MecchaEspCSharp;

/// <summary>
/// 對遊戲行程做「外部、唯讀」的記憶體存取。
/// 每一個讀取方法讀取失敗時一律回傳 0 / 0.0 / Vec3.Zero，而不是拋出例外中斷程式。
/// 這麼設計是刻意的：偏移量算錯、遊戲版本更新、或指標剛好是空的時候，
/// 只會讓畫面上「安靜地」畫錯（例如角色都疊在原點、或整批角色消失），
/// 而不會讓整個 ESP 工具當掉，方便用「顯示除錯計數」之類的輔助資訊去分辨到底是哪裡壞了。
/// </summary>
public sealed class ProcessMemory : IDisposable
{
    /// <summary>用 OpenProcess 取得、指向遊戲行程的控制代碼（handle）。</summary>
    private readonly nint _handle;

    /// <summary>遊戲主模組（.exe）在該行程虛擬記憶體空間裡的起始位址，做特徵碼掃描時的基準點。</summary>
    public nint ModuleBase { get; }

    /// <summary>遊戲主模組在記憶體裡總共佔用的大小（bytes），掃描特徵碼時的搜尋範圍上限。</summary>
    public long ModuleSize { get; }

    /// <summary>
    /// 依處理程序名稱（例如 "PenguinHotel-Win64-Shipping.exe"）找到遊戲行程並開啟唯讀存取權限。
    /// 找不到行程、或開啟權限失敗（例如沒有用系統管理員身分執行）時會直接拋出例外，讓呼叫端知道要先處理什麼。
    /// </summary>
    public ProcessMemory(string processName)
    {
        // .NET 的 Process.GetProcessesByName 只吃「不含副檔名」的行程名稱，所以要先把 .exe 去掉。
        string baseName = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;

        var proc = Process.GetProcessesByName(baseName).FirstOrDefault()
            ?? throw new InvalidOperationException($"找不到處理程序 {processName}，請先啟動遊戲。");

        _handle = Native.OpenProcess(Native.PROCESS_VM_READ | Native.PROCESS_QUERY_INFORMATION, false, proc.Id);
        if (_handle == 0)
            throw new InvalidOperationException("無法開啟處理程序（權限不足？請嘗試以系統管理員身分執行）。");

        var module = proc.MainModule ?? throw new InvalidOperationException("無法取得主模組資訊。");
        ModuleBase = module.BaseAddress;
        ModuleSize = module.ModuleMemorySize;
    }

    /// <summary>
    /// 從指定位址讀出 size 個 byte，寫入 buffer。
    /// 位址是 0（代表上一步驟就已經讀取失敗、拿到空指標）或讀取失敗時回傳 false，不拋例外。
    /// 這是整個類別唯一實際呼叫 Win32 ReadProcessMemory 的地方，下面那些 ReadXxx 方法全部都疊在這上面。
    /// </summary>
    public bool TryReadBytes(ulong address, int size, out byte[] buffer)
    {
        buffer = new byte[size];
        if (address == 0) return false;
        try
        {
            return Native.ReadProcessMemory(_handle, (nint)address, buffer, size, out nint read) && (int)read == size;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>讀取一個 64 位元指標（8 bytes），讀取失敗回傳 0。</summary>
    public ulong ReadPtr(ulong addr) => TryReadBytes(addr, 8, out var buf) ? BitConverter.ToUInt64(buf, 0) : 0;

    /// <summary>讀取一個 32 位元無號整數（4 bytes），讀取失敗回傳 0。</summary>
    public uint ReadU32(ulong addr) => TryReadBytes(addr, 4, out var buf) ? BitConverter.ToUInt32(buf, 0) : 0;

    /// <summary>讀取一個 16 位元無號整數（2 bytes），讀取失敗回傳 0。常用來讀 FName 的長度／編碼標頭。</summary>
    public ushort ReadU16(ulong addr) => TryReadBytes(addr, 2, out var buf) ? BitConverter.ToUInt16(buf, 0) : (ushort)0;

    /// <summary>讀取一個單精度浮點數（4 bytes），讀取失敗回傳 0f。用來讀取 FOV 這類數值。</summary>
    public float ReadFloat(ulong addr) => TryReadBytes(addr, 4, out var buf) ? BitConverter.ToSingle(buf, 0) : 0f;

    /// <summary>
    /// 讀取一組三維向量（24 bytes = 3 個 double），讀取失敗回傳 Vec3.Zero。
    /// 注意這裡用的是 double 不是 float：UE5 的 LWC（大世界座標）系統裡，位置跟角色相關的旋轉都是雙精度。
    /// </summary>
    public Vec3 ReadVec3(ulong addr) =>
        TryReadBytes(addr, 24, out var buf)
            ? new Vec3(BitConverter.ToDouble(buf, 0), BitConverter.ToDouble(buf, 8), BitConverter.ToDouble(buf, 16))
            : Vec3.Zero;

    /// <summary>
    /// 讀取一個 UE 的 TArray 標頭：(資料指標 Data, 元素個數 Count, 容量 Cap)。
    /// TArray 在記憶體裡的排列固定是「指標(8 bytes) + 元素個數(4 bytes) + 容量(4 bytes)」，
    /// 這裡只讀取 Data 跟 Count 兩個欄位真正被使用，Cap 幾乎沒被用到（呼叫端通常直接丟棄）。
    /// </summary>
    public (ulong Data, uint Count, uint Cap) ReadArray(ulong addr) =>
        (ReadPtr(addr), ReadU32(addr + 8), ReadU32(addr + 0x10));

    /// <summary>釋放先前開啟的行程控制代碼。</summary>
    public void Dispose()
    {
        if (_handle != 0) Native.CloseHandle(_handle);
    }
}
