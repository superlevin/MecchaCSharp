// Program
// 作者：林壽山
using System.Linq;
using System.Windows.Forms;

namespace MecchaEspCSharp;

/// <summary>整個工具的進入點：載入設定、連上遊戲行程、建立選單跟疊加層兩個視窗、處理全域按鍵切換選單顯示。</summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // 帶 --diag-names 這個命令列參數啟動時，只跑診斷模式（見 Diagnostics.cs），不會開啟一般的 GUI 畫面。
        if (args.Contains("--diag-names"))
        {
            Diagnostics.RunNameDiagnostic();
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // 先讀取上次存檔的設定（沒有存檔時會拿到一份全新的預設值）。
        string iniPath = ConfigIni.DefaultPath;
        var config = ConfigIni.Load(iniPath);

        MecchaEsp esp;
        try
        {
            esp = new MecchaEsp();
        }
        catch (Exception ex)
        {
            // 開機啟動鏈裡任何一步失敗（例如遊戲沒開、特徵碼掃描失敗、某個必要偏移量解析不出來）都會在這裡被攔下來，
            // 用一個訊息框告訴使用者原因，而不是讓整個程式無聲無息地當掉或閃退。
            MessageBox.Show($"啟動失敗：{ex.Message}", "壽山躲喵喵", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var menu = new MenuForm(config, iniPath);
        var overlay = new OverlayForm(esp, config);
        // 不管使用者關閉的是選單還是疊加層，都要把設定存檔、然後結束整個程式（兩個視窗要一起消失，不能只關掉一半）。
        menu.FormClosed += (_, _) => { ConfigIni.Save(config, iniPath); Application.Exit(); };
        overlay.FormClosed += (_, _) => { ConfigIni.Save(config, iniPath); Application.Exit(); };

        overlay.Show();
        menu.Show();

        // 全域輪詢 Insert 跟 F1 這兩個按鍵（不需要視窗有焦點也偵測得到），按下其中一個就切換選單視窗的顯示／隱藏。
        const int VK_INSERT = 0x2D;
        const int VK_F1 = 0x70;
        bool insertWasDown = false;
        bool f1WasDown = false;

        var keyTimer = new System.Windows.Forms.Timer { Interval = 50 };
        keyTimer.Tick += (_, _) =>
        {
            // 這裡要記錄「上一次是否按著」，只在「這一次按下、上一次沒按」的那個瞬間切換一次，
            // 避免按著不放的時候，因為計時器每 50ms 都偵測到「按著」而瘋狂連續切換。
            bool insertDown = (Native.GetAsyncKeyState(VK_INSERT) & 0x8000) != 0;
            if (insertDown && !insertWasDown) menu.Visible = !menu.Visible;
            insertWasDown = insertDown;

            bool f1Down = (Native.GetAsyncKeyState(VK_F1) & 0x8000) != 0;
            if (f1Down && !f1WasDown) menu.Visible = !menu.Visible;
            f1WasDown = f1Down;
        };
        keyTimer.Start();

        Application.Run();
    }
}
