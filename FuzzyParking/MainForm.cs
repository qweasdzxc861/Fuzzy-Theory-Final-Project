using System.Drawing.Drawing2D;
using FuzzyParking.Core;
using FuzzyParking.UI;
using Timer = System.Windows.Forms.Timer;

namespace FuzzyParking;

/// <summary>主視窗：輸入起點、播放倒車過程，並顯示座標與模糊推論狀態。</summary>
public sealed class MainForm : Form
{
    private readonly NumericUpDown _inX = NewInput(0, 100, 10);
    private readonly NumericUpDown _inY = NewInput(0, 100, 30);
    private readonly NumericUpDown _inPhi = NewInput(-90, 270, 15);
    private readonly Button _btnRun = new() { Text = "RUN", Width = 80, Height = 30 };
    private readonly Button _btnRandom = new() { Text = "隨機產生", Width = 90, Height = 30 };
    private readonly Button _btnDefault = new() { Text = "題目設定", Width = 90, Height = 30 };
    private readonly Label _status = new() { AutoSize = true, Margin = new Padding(12, 9, 0, 0) };
    private readonly DoubleBufferedPanel _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(34, 38, 46) };
    private readonly ListBox _log = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly FuzzySetsView _setsView = new() { Dock = DockStyle.Fill };
    private readonly RuleTableView _rulesView = new() { Dock = DockStyle.Fill };
    private readonly Timer _timer = new() { Interval = 40 };
    private readonly Random _rng = new();

    private readonly List<PointF> _trail = [];
    private Garage _garage = Garage.Default;
    private ParkingSimulator _sim = null!; // 以停車格為基準的座標

    public MainForm()
    {
        Text = "倒車入庫";
        Font = new Font("Microsoft JhengHei UI", 9.5f);
        ClientSize = new Size(1240, 720);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BuildLayout();

        _canvas.Paint += (_, e) => DrawScene(e.Graphics);
        _timer.Tick += (_, _) => NextStep();
        _btnRun.Click += (_, _) => { ResetCar(); _timer.Start(); };
        _btnRandom.Click += (_, _) =>
        {
            var (garage, car) = RandomScene.Create(_rng);
            SetScene(garage, car);
        };
        _btnDefault.Click += (_, _) => SetScene(Garage.Default, new Pose(10, 30, 15));
        foreach (var input in new[] { _inX, _inY, _inPhi }) input.ValueChanged += (_, _) => ResetCar();
        ResetCar();
    }

    private static NumericUpDown NewInput(int min, int max, int value)
        => new() { Minimum = min, Maximum = max, Value = value, Width = 64, Margin = new Padding(3, 5, 12, 3) };

    private void BuildLayout()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, WrapContents = false };
        foreach (var (text, input) in new[] { ("X 軸", _inX), ("Y 軸", _inY), ("角度 φ", _inPhi) })
        {
            bar.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(8, 9, 0, 0) });
            bar.Controls.Add(input);
        }
        bar.Controls.AddRange([_btnRun, _btnRandom, _btnDefault, _status]);

        var setsPage = new TabPage("模糊集合");
        setsPage.Controls.Add(_setsView);
        var rulesPage = new TabPage("規則表");
        rulesPage.Controls.Add(_rulesView);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([setsPage, rulesPage]);

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 430));
        grid.Controls.Add(_canvas, 0, 0);
        grid.Controls.Add(_log, 1, 0);
        grid.Controls.Add(tabs, 2, 0);

        Controls.Add(grid);
        Controls.Add(bar);
    }

    // ---------------------------------------------------------------- 模擬流程

    private void SetScene(Garage garage, Pose car)
    {
        _garage = garage;
        _inX.Value = (decimal)car.X;
        _inY.Value = (decimal)car.Y;
        _inPhi.Value = (decimal)car.Phi;
        ResetCar();
    }

    private void ResetCar()
    {
        _timer.Stop();
        var start = _garage.ToLocal(new Pose((double)_inX.Value, (double)_inY.Value, (double)_inPhi.Value));
        _sim = new ParkingSimulator(start.X, start.Y, start.Phi);
        _trail.Clear();
        _log.Items.Clear();
        _status.Text = "按 RUN 開始倒車";
        _status.ForeColor = Color.Black;
        Record();
    }

    private void NextStep()
    {
        _sim.Step();
        _status.Text = $"第 {_sim.Steps} 步　φ = {_sim.Phi:0.0}°　θ = {_sim.Last.Output:0.0}°";
        if (_sim.Finished)
        {
            _timer.Stop();
            _status.Text = (_sim.Success ? "入庫成功" : "入庫失敗") + $"：x = {_sim.X:0.00}，φ = {_sim.Phi:0.0}°，共 {_sim.Steps} 步";
            _status.ForeColor = _sim.Success ? Color.ForestGreen : Color.Firebrick;
        }
        Record();
    }

    /// <summary>記錄目前座標並更新畫面</summary>
    private void Record()
    {
        var car = _garage.ToWorld(new Pose(_sim.X, _sim.Y, _sim.Phi));
        _trail.Add(new PointF((float)car.X, (float)car.Y));
        _log.Items.Add($"X={car.X:0.000}, Y={car.Y:0.000}");
        _log.TopIndex = _log.Items.Count - 1;

        _setsView.Fis = _rulesView.Fis = _sim.Fis;
        _setsView.Result = _rulesView.Result = _sim.Last;
        _setsView.Invalidate();
        _rulesView.Invalidate();
        _canvas.Invalidate();
    }

    // ---------------------------------------------------------------- 繪圖

    private float _scale, _left, _bottom;

    /// <summary>場地座標 → 畫面座標（y 軸向上）</summary>
    private PointF P(double x, double y) => new(_left + (float)x * _scale, _bottom - (float)y * _scale);

    /// <summary>停車格座標 → 畫面座標</summary>
    private PointF L(double x, double y)
    {
        var w = _garage.ToWorld(new Pose(x, y, 0));
        return P(w.X, w.Y);
    }

    private void DrawScene(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const float border = 4; // 地面比 0~100 的範圍多畫一圈
        _scale = Math.Min(_canvas.Width - 60, _canvas.Height - 50) / (100 + 2 * border);
        _left = (_canvas.Width - 100 * _scale) / 2 + 10;
        _bottom = (_canvas.Height + 100 * _scale) / 2 - 8;

        // 地面與格線
        var corner = P(-border, 100 + border);
        float size = (100 + 2 * border) * _scale;
        using (var ground = new SolidBrush(Color.FromArgb(70, 74, 82))) g.FillRectangle(ground, corner.X, corner.Y, size, size);
        using (var line = new Pen(Color.FromArgb(88, 94, 104)))
            for (int t = 0; t <= 100; t += 10)
            {
                g.DrawLine(line, P(t, 0), P(t, 100));
                g.DrawLine(line, P(0, t), P(100, t));
            }
        using (var edge = new Pen(Color.FromArgb(230, 200, 60), 3)) g.DrawRectangle(edge, corner.X, corner.Y, size, size);
        for (int t = 0; t <= 100; t += 20)
        {
            string s = t.ToString();
            var sz = g.MeasureString(s, Font);
            g.DrawString(s, Font, Brushes.Gainsboro, P(t, 0).X - sz.Width / 2, corner.Y + size + 3);
            g.DrawString(s, Font, Brushes.Gainsboro, corner.X - sz.Width - 3, P(0, t).Y - sz.Height / 2);
        }

        DrawSlot(g);
        DrawCar(g, new Pose((double)_inX.Value, (double)_inY.Value, (double)_inPhi.Value), 0, ghost: true); // 起點

        if (_trail.Count > 1)
            using (var pen = new Pen(Color.FromArgb(255, 150, 40), 2.5f))
                g.DrawLines(pen, _trail.Select(p => P(p.X, p.Y)).ToArray());

        double steer = _sim.Steps > 0 && !_sim.Finished ? _sim.Last.Output : 0;
        DrawCar(g, _garage.ToWorld(new Pose(_sim.X, _sim.Y, _sim.Phi)), steer, ghost: false);
    }

    private void DrawSlot(Graphics g)
    {
        const double hw = Garage.Width / 2;
        PointF frontL = L(50 - hw, Garage.Front), backL = L(50 - hw, Garage.Back);
        PointF frontR = L(50 + hw, Garage.Front), backR = L(50 + hw, Garage.Back);

        using (var fill = new SolidBrush(Color.FromArgb(70, 60, 200, 110))) g.FillPolygon(fill, new[] { frontL, backL, backR, frontR });
        using (var wall = new Pen(Color.White, Math.Max(2f, 0.4f * _scale))) g.DrawLines(wall, new[] { frontL, backL, backR, frontR });
        using (var entrance = new Pen(Color.FromArgb(255, 220, 60), 2f) { DashStyle = DashStyle.Dash }) g.DrawLine(entrance, frontL, frontR);

        using var font = new Font("Arial", Math.Max(10f, 3.4f * _scale), FontStyle.Bold, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var text = new SolidBrush(Color.FromArgb(150, 255, 255, 255));
        g.DrawString("P", font, text, L(50, Garage.Back - 4), center);
    }

    /// <summary>畫車：pose 為車尾中心與車尾方向，車身往反方向延伸。ghost = true 時只畫虛線外框。</summary>
    private void DrawCar(Graphics g, Pose pose, double steer, bool ghost)
    {
        // 以下圖形以車長 4.5、車寬 1.8 繪製（車尾在 x = 0，車頭朝 +x），再縮放成模擬中的車長
        const float len = 4.5f, w = 1.8f;
        float k = _scale * (float)ParkingSimulator.CarLength / len;
        var state = g.Save();
        var rear = P(pose.X, pose.Y);
        g.TranslateTransform(rear.X, rear.Y);
        g.RotateTransform((float)(180 - pose.Phi));
        g.ScaleTransform(k, k);
        using var body = Rounded(new RectangleF(0, -w / 2, len, w), 0.35f);

        if (ghost)
        {
            using var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 0.06f) { DashStyle = DashStyle.Dash };
            g.DrawPath(pen, body);
            g.Restore(state);
            return;
        }

        // 輪胎（前輪依轉向角轉動）
        using (var tire = new SolidBrush(Color.FromArgb(25, 25, 25)))
            foreach (float side in new[] { -0.8f, 0.8f })
            {
                g.FillRectangle(tire, 0.54f, side - 0.13f, 0.72f, 0.26f);
                var front = g.Save();
                g.TranslateTransform(3.6f, side);
                g.RotateTransform((float)steer);
                g.FillRectangle(tire, -0.36f, -0.13f, 0.72f, 0.26f);
                g.Restore(front);
            }
        // 車身
        using (var paint = new LinearGradientBrush(new RectangleF(0, -w / 2, len, w), Color.FromArgb(220, 50, 60), Color.FromArgb(170, 25, 35), LinearGradientMode.Vertical))
        using (var edge = new Pen(Color.FromArgb(90, 10, 15), 0.05f))
        {
            g.FillPath(paint, body);
            g.DrawPath(edge, body);
        }
        // 車窗與車頂
        using (var glass = new SolidBrush(Color.FromArgb(140, 190, 230)))
        {
            g.FillPolygon(glass, new PointF[] { new(3.05f, -0.72f), new(3.65f, -0.62f), new(3.65f, 0.62f), new(3.05f, 0.72f) });
            g.FillPolygon(glass, new PointF[] { new(0.75f, -0.68f), new(1.2f, -0.72f), new(1.2f, 0.72f), new(0.75f, 0.68f) });
        }
        using (var roof = new SolidBrush(Color.FromArgb(150, 20, 30))) g.FillRectangle(roof, 1.2f, -0.72f, 1.85f, 1.44f);
        // 車燈：前方黃色、後方紅色與白色倒車燈
        foreach (float y in new[] { -0.8f, 0.45f }) g.FillRectangle(Brushes.Khaki, len - 0.12f, y, 0.12f, 0.35f);
        foreach (float y in new[] { -0.82f, 0.42f }) g.FillRectangle(Brushes.OrangeRed, 0, y, 0.1f, 0.4f);
        foreach (float y in new[] { -0.42f, 0.22f }) g.FillRectangle(Brushes.White, 0, y, 0.08f, 0.2f);
        // (x, y) 參考點
        g.FillEllipse(Brushes.Yellow, -0.12f, -0.12f, 0.24f, 0.24f);
        g.Restore(state);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
