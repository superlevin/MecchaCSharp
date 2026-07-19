using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// OverlayForm
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 疊加在遊戲視窗上方、透明且滑鼠可以直接「穿透」的畫面層，只負責 ESP（顯示人物）繪製。
/// 每一幀的渲染流程就是：GetCamera() 拿鏡頭資訊 -&gt; IterPlayers() 列出角色清單 -&gt;
/// WorldToScreen() 投影成螢幕座標 -&gt; 畫圓點／連線／文字標籤，大約每 16 毫秒（約 60 Hz）跑一次。
/// </summary>
public sealed class OverlayForm : Form
{
    /// <summary>
    /// 拿來當「去背色」（Transparency Key）用的顏色，故意選一個幾乎不可能被使用者選成 ESP 顏色的怪異深色。
    /// 整個視窗背景會先填滿這個顏色，Windows 會把畫面上跟這個顏色完全相同的像素變成穿透看不見，
    /// 只有真正畫上去的圓點／連線／文字（顏色不等於這個 KeyColor）才會保持不透明、疊在遊戲畫面上方。
    /// </summary>
    private static readonly Color KeyColor = Color.FromArgb(2, 3, 2);

    private static readonly Font UiFont = new("Microsoft JhengHei", 10f);

    private readonly MecchaEsp _esp;
    private readonly Config _config;
    private readonly System.Windows.Forms.Timer _timer;

    /// <summary>遊戲主視窗的控制代碼（handle），用來讓疊加層跟著遊戲視窗對齊、跟著移動或改變大小。</summary>
    private nint _gameHwnd;

    public OverlayForm(MecchaEsp esp, Config config)
    {
        _esp = esp;
        _config = config;

        FormBorderStyle = FormBorderStyle.None; // 沒有標題列、邊框，看起來完全融入遊戲畫面。
        TopMost = true; // 永遠疊在最上層，蓋在遊戲畫面之上。
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = KeyColor;
        TransparencyKey = KeyColor; // 開啟去背色透明效果的關鍵設定。
        Text = "躲喵喵 壽山版";
        DoubleBuffered = true;
        // 開啟雙緩衝相關的繪圖旗標，避免每秒重繪 60 次時畫面閃爍。
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        _gameHwnd = FindGameWindow();
        ResizeToGame();

        // 用一個 60Hz 左右（16ms 間隔）的計時器，每一幀都重新對齊遊戲視窗位置、然後要求重繪。
        _timer = new System.Windows.Forms.Timer { Interval = 16 };
        _timer.Tick += (_, _) =>
        {
            ResizeToGame();
            Invalidate();
        };
        _timer.Start();
    }

    /// <summary>
    /// 覆寫視窗建立參數，加上幾個特殊的擴充視窗樣式（Extended Window Style）：
    /// WS_EX_TRANSPARENT 讓滑鼠點擊「穿透」這個視窗，直接點到底下的遊戲畫面（疊加層本身完全不接收滑鼠事件）；
    /// WS_EX_TOOLWINDOW 讓這個視窗不會出現在 Alt+Tab 的視窗切換清單裡；
    /// WS_EX_NOACTIVATE 讓這個視窗永遠不會被使用者點擊而搶走焦點（焦點應該永遠留在遊戲本身）。
    /// </summary>
    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TRANSPARENT = 0x20;
            const int WS_EX_TOOLWINDOW = 0x80;
            const int WS_EX_NOACTIVATE = 0x08000000;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    /// <summary>依視窗標題找出遊戲主視窗。</summary>
    private static nint FindGameWindow()
    {
        // 標題必須完全比對，包含結尾那兩個空白字元。這是遊戲視窗標題實際上的樣子；
        // 如果哪次更新把標題改掉了，這裡會靜靜地找不到視窗，退回去下面 else 分支的 1920x1080 預設尺寸，
        // 不會直接報錯，但疊加層的位置就會對不準遊戲畫面，需要留意。
        return Native.FindWindow(null, "Chameleon  ");
    }

    /// <summary>
    /// 讓疊加層視窗的位置跟大小，對齊遊戲主視窗的「用戶端區域」（不含標題列、邊框的實際遊戲畫面範圍）。
    /// 每一幀都重新對齊一次，這樣遊戲視窗被移動或改變大小時，疊加層也會跟著同步調整。
    /// </summary>
    private void ResizeToGame()
    {
        if (_gameHwnd == 0) _gameHwnd = FindGameWindow();

        if (_gameHwnd != 0 && Native.GetClientRect(_gameHwnd, out var rect))
        {
            var tl = new Native.POINT { X = rect.Left, Y = rect.Top };
            var br = new Native.POINT { X = rect.Right, Y = rect.Bottom };
            // GetClientRect 拿到的座標是「相對於遊戲視窗自己」的，要用 ClientToScreen 換算成整個螢幕座標系。
            Native.ClientToScreen(_gameHwnd, ref tl);
            Native.ClientToScreen(_gameHwnd, ref br);
            SetBounds(tl.X, tl.Y, br.X - tl.X, br.Y - tl.Y);
        }
        else
        {
            // 找不到遊戲視窗時的保底行為：直接蓋滿主螢幕左上角 1920x1080 的範圍。
            SetBounds(0, 0, 1920, 1080);
        }
    }

    /// <summary>
    /// 每一幀實際畫面渲染的地方。流程是：檢查總開關 -&gt; 拿鏡頭資訊 -&gt; 列出角色清單逐一投影繪製 -&gt;
    /// 畫左上角的統計文字（玩家數、除錯計數）。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias; // 開啟反鋸齒，圓點邊緣比較平滑。
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        int w = ClientSize.Width;
        int h = ClientSize.Height;

        if (!_config.Enabled)
        {
            g.DrawString("顯示人物已關閉", UiFont, Brushes.White, 10, 4);
            return;
        }

        var cam = _esp.GetCamera();
        if (cam == null)
        {
            // 鏡頭資訊拿不到，通常代表玩家還在讀取畫面、選單、或角色還沒重生，這種情況下不畫任何東西，只顯示提示文字。
            g.DrawString("無相機資料", UiFont, Brushes.White, 10, 4);
            return;
        }

        int count = 0;
        foreach (var record in _esp.IterPlayers(includeLocal: _config.ShowLocal))
        {
            var screenInfo = ProjectDot(record.Pos, cam, w, h);
            if (screenInfo == null) continue; // 這個角色目前不在畫面可視範圍內（背對鏡頭或在螢幕外），跳過不畫。
            var (sx, sy) = screenInfo.Value;
            var color = record.IsLocal ? _config.LocalColor : _config.EnemyColor;

            if (_config.DotEsp) DrawDot(g, sx, sy, color);

            if (_config.SnapLines)
            {
                // 從螢幕正下方中央拉一條線連到這個角色的圓點位置，俗稱「連線」，方便快速掃視場上每個角色的方向。
                using var pen = new Pen(color, 1);
                g.DrawLine(pen, w / 2f, h, (float)sx, (float)sy);
            }

            var labelParts = new List<string>();
            if (_config.ShowNames)
                // 優先顯示解析出來的真實暱稱，解析不到（record.Name 是 null）才退回顯示「敵人 N」這種編號標籤。
                labelParts.Add(record.IsLocal ? "自己" : record.Name ?? $"敵人 {record.Idx}");
            if (_config.ShowDistance)
            {
                // 除以 100：UE 引擎的座標單位是公分，換算成公尺比較符合玩家的直覺。
                int d = (int)(MathUtil.Dist(record.Pos, cam.Location) / 100);
                labelParts.Add($"{d}m");
            }
            if (labelParts.Count > 0)
            {
                using var brush = new SolidBrush(color);
                string text = string.Join(" | ", labelParts);
                g.DrawString(text, UiFont, brush, (float)(sx + _config.DotRadius + 4), (float)sy);
            }

            count++;
        }

        g.DrawString($"玩家：{count}", UiFont, Brushes.White, 10, 4);
        if (_config.ShowDebug)
        {
            var stats = _esp.LastIterStats;
            string line = $"PA:{stats.PaTotal}/{stats.PaValid} LA:{stats.LevelTotal}/{stats.LevelValid}";
            g.DrawString(line, UiFont, Brushes.White, 10, 22);
        }
    }

    /// <summary>把角色的世界座標投影成螢幕座標，並套用使用者設定的垂直微調（BoxYOffset）。</summary>
    private (double X, double Y)? ProjectDot(Vec3 centerPos, CameraInfo camera, int screenW, int screenH)
    {
        // Actor 的 RootComponent 相對位置本來就已經是角色膠囊體（capsule）的中心點，
        // 所以這裡直接拿這個位置投影就好，不需要另外用腳底／頭頂位置去猜測中心點在哪裡。
        var s = MathUtil.WorldToScreen(centerPos, camera, screenW, screenH);
        if (s == null) return null;
        return (s.Value.X, s.Value.Y + _config.BoxYOffset);
    }

    /// <summary>在指定的螢幕座標畫一個實心圓點，半徑跟顏色都取自目前的設定值。</summary>
    private void DrawDot(Graphics g, double cx, double cy, Color color)
    {
        int r = _config.DotRadius;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, (float)(cx - r), (float)(cy - r), r * 2, r * 2);
    }
}
