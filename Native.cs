// Native
// 作者：林壽山
using System.Runtime.InteropServices;

namespace MecchaEspCSharp;

/// <summary>
/// 這裡集中放所有跟 Windows API（Win32）互動用的 P/Invoke 宣告。
/// 整個工具「完全外部」運作：不做 DLL 注入、不掛 hook、也不修改遊戲，
/// 只用 Windows 提供的標準 API 從外部讀取遊戲行程的記憶體、找視窗位置、偵測按鍵狀態，
/// 全部都是唯讀操作，沒有任何寫入遊戲記憶體的功能。
/// </summary>
internal static class Native
{
    /// <summary>OpenProcess 用的權限旗標：允許讀取行程記憶體。</summary>
    public const uint PROCESS_VM_READ = 0x0010;

    /// <summary>OpenProcess 用的權限旗標：允許查詢行程的基本資訊（例如模組資訊）。</summary>
    public const uint PROCESS_QUERY_INFORMATION = 0x0400;

    /// <summary>依照行程 ID 開啟一個可以讀取記憶體的控制代碼（handle）。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    /// <summary>從目標行程的記憶體位址讀出一段位元組資料，寫入 lpBuffer。讀取失敗時回傳 false（不會拋例外）。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool ReadProcessMemory(nint hProcess, nint lpBaseAddress, byte[] lpBuffer, int dwSize, out nint lpNumberOfBytesRead);

    /// <summary>關閉先前用 OpenProcess 取得的控制代碼，釋放資源。</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(nint hObject);

    /// <summary>依視窗標題（可搭配類別名稱）找出視窗控制代碼；用來定位遊戲主視窗以便疊加層對齊。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern nint FindWindow(string? lpClassName, string lpWindowName);

    /// <summary>取得視窗「用戶端區域」（不含標題列、邊框）的矩形範圍，座標是相對於該視窗本身的。</summary>
    [DllImport("user32.dll")]
    public static extern bool GetClientRect(nint hWnd, out RECT lpRect);

    /// <summary>把某個視窗座標系下的點，換算成整個螢幕座標系下的點。</summary>
    [DllImport("user32.dll")]
    public static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);

    /// <summary>查詢某個按鍵目前是否被按住（非同步讀取全域鍵盤狀態，不需要視窗有焦點）。</summary>
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    /// <summary>對應 Win32 的 RECT 結構：左上右下四個邊界座標。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>對應 Win32 的 POINT 結構：單一座標點 (X, Y)。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X, Y;
    }
}
