using System.Drawing;
using System.Windows.Forms;

// MenuForm
// 作者：林壽山
namespace MecchaEspCSharp;

/// <summary>
/// 浮動、可拖曳、永遠置頂的設定選單視窗，只包含 ESP（顯示人物）相關的設定項目。
///
/// 這個視窗本身不畫任何角色標記（那是 OverlayForm 的工作），純粹是讓使用者調整 <see cref="Config"/>
/// 內容用的控制面板；每次調整任何一個選項，都會立刻呼叫 <see cref="ConfigIni"/> 存檔一次，
/// 這樣設定值就不會因為程式關閉而遺失。
/// </summary>
public sealed class MenuForm : Form
{
    private readonly Config _config;

    /// <summary>設定檔存檔路徑，從 Program.cs 傳進來（預設是執行檔旁邊的 config.ini）。</summary>
    private readonly string _iniPath;

    /// <summary>是否正在拖曳這個視窗（因為視窗沒有標題列，拖曳要自己手動實作）。</summary>
    private bool _dragging;

    /// <summary>拖曳開始時，滑鼠相對於視窗左上角的偏移量。</summary>
    private Point _dragStart;

    /// <summary>版面配置用的「目前往下疊到哪個高度」游標，取代 Qt 版本裡 QVBoxLayout 自動排版的效果——
    /// 這裡改用手動指定每個控制項的 Y 座標，每加一個控制項就往下累加一段高度。</summary>
    private int _y;

    private static readonly Color PanelBg = Color.FromArgb(20, 20, 20);
    private static readonly Color TextColor = Color.FromArgb(238, 238, 238);
    private static readonly Color ControlBg = Color.FromArgb(51, 51, 51);
    private static readonly Color BorderColor = Color.FromArgb(85, 85, 85);
    private static readonly Color ExitBg = Color.FromArgb(120, 30, 30);
    private static readonly Font UiFont = new("Microsoft JhengHei", 9.5f);

    public MenuForm(Config config, string iniPath)
    {
        _config = config;
        _iniPath = iniPath;

        Text = "壽山躲喵喵 選單";
        FormBorderStyle = FormBorderStyle.None; // 無邊框視窗，配合下面的手動拖曳邏輯。
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(80, 80);
        ClientSize = new Size(300, 388);
        DoubleBuffered = true; // 開啟雙緩衝，避免每次重繪（例如拖曳移動視窗時）畫面閃爍。

        BuildUi();
    }

    /// <summary>把目前的設定內容存回 INI 檔。每個控制項的事件處理常式都會在改值之後呼叫這個方法。</summary>
    private void Save() => ConfigIni.Save(_config, _iniPath);

    /// <summary>
    /// 建立整個選單畫面上所有的控制項。因為是無邊框視窗，這裡自己畫一個深色底、帶灰色邊框的
    /// 容器面板（模擬原本 Qt 版本裡 QFrame 加自訂樣式表的深色主題外觀）。
    /// </summary>
    private void BuildUi()
    {
        var container = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PanelBg,
        };
        // 手動畫一條 1px 邊框，模擬原本 Qt 版本裡 QFrame 的 border 樣式。
        container.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderColor);
            e.Graphics.DrawRectangle(pen, 0, 0, container.Width - 1, container.Height - 1);
        };
        // 這個面板同時也是「拖曳整個視窗」的感應區——因為視窗沒有標題列可以拖，只能靠面板本身的滑鼠事件手動實作。
        container.MouseDown += Drag_MouseDown;
        container.MouseMove += Drag_MouseMove;
        container.MouseUp += Drag_MouseUp;
        Controls.Add(container);

        _y = 12;

        var title = MakeLabel(container, "躲喵喵 壽山版", bold: true, size: 16f, color: Color.FromArgb(0, 255, 0));
        title.Location = new Point(12, _y);
        _y += 30;

        AddCheckbox(container, "啟用顯示人物", () => _config.Enabled, v => _config.Enabled = v);
        AddCheckbox(container, "圓點 ESP", () => _config.DotEsp, v => _config.DotEsp = v);
        AddCheckbox(container, "顯示本機玩家", () => _config.ShowLocal, v => _config.ShowLocal = v);
        AddCheckbox(container, "顯示名稱", () => _config.ShowNames, v => _config.ShowNames = v);
        AddCheckbox(container, "顯示距離", () => _config.ShowDistance, v => _config.ShowDistance = v);
        AddCheckbox(container, "連接線", () => _config.SnapLines, v => _config.SnapLines = v);
        AddCheckbox(container, "顯示除錯計數", () => _config.ShowDebug, v => _config.ShowDebug = v);

        AddSpinner(container, "圓點半徑：", 2, 32, _config.DotRadius, v => _config.DotRadius = v);
        AddColorButtons(container);
        AddSpinner(container, "Y 軸偏移：", -50, 50, _config.BoxYOffset, v => _config.BoxYOffset = v);
        AddExitButton(container);

        var hint = MakeLabel(container, "Insert / F1 切換選單", size: 9f, color: Color.FromArgb(136, 136, 136));
        hint.Location = new Point(12, _y);
        _y += 20;
    }

    /// <summary>建立一個文字標籤並加進容器裡（不含定位，呼叫端要自己設定 Location）。</summary>
    private Label MakeLabel(Panel container, string text, bool bold = false, float size = 10f, Color? color = null)
    {
        var lbl = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = color ?? TextColor,
            BackColor = Color.Transparent,
            Font = new Font("Microsoft JhengHei", size, bold ? FontStyle.Bold : FontStyle.Regular),
        };
        container.Controls.Add(lbl);
        return lbl;
    }

    /// <summary>
    /// 建立一個核取方塊，綁定到 Config 上某個布林欄位（透過 getter/setter 委派，不用寫死綁定哪個欄位），
    /// 使用者勾選／取消勾選時，除了更新設定值，也會立刻存檔。每加一個就往下累加固定高度，排到下一個控制項的位置。
    /// </summary>
    private void AddCheckbox(Panel container, string text, Func<bool> getter, Action<bool> setter)
    {
        var cb = new CheckBox
        {
            Text = text,
            ForeColor = TextColor,
            BackColor = Color.Transparent,
            Checked = getter(),
            AutoSize = true,
            Location = new Point(12, _y),
            Font = UiFont,
        };
        cb.CheckedChanged += (_, _) => { setter(cb.Checked); Save(); };
        container.Controls.Add(cb);
        _y += 24;
    }

    /// <summary>建立一個「文字標籤 + 數值調整器（NumericUpDown）」的橫排，用來調整整數型設定（圓點半徑、Y 軸偏移）。</summary>
    private void AddSpinner(Panel container, string labelText, int min, int max, int initial, Action<int> setter)
    {
        var label = MakeLabel(container, labelText);
        label.Location = new Point(12, _y + 3);

        var nud = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(initial, min, max),
            Location = new Point(150, _y),
            Width = 100,
            BackColor = ControlBg,
            ForeColor = TextColor,
            Font = UiFont,
        };
        nud.ValueChanged += (_, _) => { setter((int)nud.Value); Save(); };
        container.Controls.Add(nud);
        _y += 30;
    }

    /// <summary>建立「敵人顏色」「本機顏色」這兩個選色按鈕，點下去彈出標準的 Windows 選色對話框。</summary>
    private void AddColorButtons(Panel container)
    {
        var enemyBtn = new Button
        {
            Text = "敵人顏色",
            Location = new Point(12, _y),
            Width = 120,
            BackColor = ControlBg,
            ForeColor = TextColor,
            FlatStyle = FlatStyle.Flat,
            Font = UiFont,
        };
        enemyBtn.FlatAppearance.BorderColor = BorderColor;
        enemyBtn.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = _config.EnemyColor };
            if (dlg.ShowDialog(this) == DialogResult.OK) { _config.EnemyColor = dlg.Color; Save(); }
        };
        container.Controls.Add(enemyBtn);

        var localBtn = new Button
        {
            Text = "本機顏色",
            Location = new Point(148, _y),
            Width = 120,
            BackColor = ControlBg,
            ForeColor = TextColor,
            FlatStyle = FlatStyle.Flat,
            Font = UiFont,
        };
        localBtn.FlatAppearance.BorderColor = BorderColor;
        localBtn.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = _config.LocalColor };
            if (dlg.ShowDialog(this) == DialogResult.OK) { _config.LocalColor = dlg.Color; Save(); }
        };
        container.Controls.Add(localBtn);

        _y += 36;
    }

    /// <summary>
    /// 建立「結束程式」按鈕：點下去會先存檔，然後呼叫 Application.Exit() 結束整個程式
    /// （疊加層 Overlay 跟這個選單視窗都會一起關閉）。這是因為原本沒有邊框、沒有關閉鈕的視窗
    /// 沒辦法用一般方式（點右上角 X）結束程式，需要有個明確的按鈕讓使用者可以乾淨地退出整個工具。
    /// </summary>
    private void AddExitButton(Panel container)
    {
        var btn = new Button
        {
            Text = "結束程式",
            Location = new Point(12, _y),
            Width = 258,
            BackColor = ExitBg,
            ForeColor = TextColor,
            FlatStyle = FlatStyle.Flat,
            Font = UiFont,
        };
        btn.FlatAppearance.BorderColor = BorderColor;
        btn.Click += (_, _) =>
        {
            Save();
            Application.Exit();
        };
        container.Controls.Add(btn);
        _y += 34;
    }

    /// <summary>滑鼠在容器面板上按下左鍵時，記錄下拖曳的起始偏移量，開始拖曳模式。</summary>
    private void Drag_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragStart = e.Location;
    }

    /// <summary>拖曳模式中，滑鼠移動時同步移動整個視窗的位置，讓視窗跟著滑鼠走。</summary>
    private void Drag_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging || sender is not Control control) return;
        var screenPoint = control.PointToScreen(e.Location);
        Location = new Point(screenPoint.X - _dragStart.X, screenPoint.Y - _dragStart.Y);
    }

    /// <summary>放開滑鼠左鍵，結束拖曳模式。</summary>
    private void Drag_MouseUp(object? sender, MouseEventArgs e)
    {
        _dragging = false;
    }
}
