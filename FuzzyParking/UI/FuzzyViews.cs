using System.ComponentModel;
using System.Drawing.Drawing2D;
using FuzzyParking.Core;

namespace FuzzyParking.UI;

public class DoubleBufferedPanel : Panel
{
    public DoubleBufferedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }
}

internal static class Palette
{
    public static readonly Color[] Sets =
    [
        Color.FromArgb(31, 119, 180), Color.FromArgb(255, 127, 14), Color.FromArgb(44, 160, 44),
        Color.FromArgb(214, 39, 40), Color.FromArgb(148, 103, 189), Color.FromArgb(140, 86, 75),
        Color.FromArgb(227, 119, 194), Color.FromArgb(127, 127, 127), Color.FromArgb(188, 189, 34),
        Color.FromArgb(23, 190, 207), Color.FromArgb(57, 59, 121),
    ];
    public static readonly Color Input = Color.FromArgb(220, 30, 60);
    public static readonly Color Agg = Color.FromArgb(120, 255, 140, 0);
}

/// <summary>畫出某個模糊推論系統的三個語意變數（兩個輸入、一個輸出）的歸屬函數與目前推論狀態。</summary>
public sealed class FuzzySetsView : DoubleBufferedPanel
{
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MamdaniSystem? Fis { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public InferenceResult? Result { get; set; }

    private readonly Font _title = new("Microsoft JhengHei UI", 9.5f, FontStyle.Bold);
    private readonly Font _small = new("Microsoft JhengHei UI", 8f);

    public FuzzySetsView() { BackColor = Color.White; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Fis is null) return;

        float h = ClientSize.Height / 3f;
        var w = ClientSize.Width;
        DrawVar(g, new RectangleF(0, 0, w, h), Fis.In1, "輸入 1", Result?.Input1, Result?.Mu1, null);
        DrawVar(g, new RectangleF(0, h, w, h), Fis.In2, "輸入 2", Result?.Input2, Result?.Mu2, null);
        DrawVar(g, new RectangleF(0, 2 * h, w, h), Fis.Out, "輸出", Result?.Output, null, Result);
    }

    private void DrawVar(Graphics g, RectangleF r, FuzzyVariable v, string role, double? x, double[]? mu, InferenceResult? outRes)
    {
        string unit = string.IsNullOrEmpty(v.Unit) ? "" : $" ({v.Unit})";
        string val = x.HasValue ? $" = {x.Value:0.00}" : "";
        g.DrawString($"{role}：{v.Name} {v.Symbol}{unit}{val}", _title, Brushes.Black, r.X + 6, r.Y + 3);

        var plot = new RectangleF(r.X + 34, r.Y + 50, r.Width - 48, r.Height - 72);
        float X(double t) => plot.X + (float)((t - v.Min) / (v.Max - v.Min)) * plot.Width;
        float Y(double m) => plot.Bottom - (float)m * plot.Height;

        using (var axis = new Pen(Color.FromArgb(120, 120, 120)))
        {
            g.DrawLine(axis, plot.X, plot.Bottom, plot.Right, plot.Bottom);
            g.DrawLine(axis, plot.X, plot.Y, plot.X, plot.Bottom);
        }
        g.DrawString("1", _small, Brushes.Gray, plot.X - 14, plot.Y - 7);
        g.DrawString("0", _small, Brushes.Gray, plot.X - 14, plot.Bottom - 7);

        // 輸出：畫出聚合後的模糊集合（著色）與重心
        if (outRes is not null && outRes.SampleX.Length > 0)
        {
            var poly = new List<PointF> { new(X(outRes.SampleX[0]), Y(0)) };
            for (int k = 0; k < outRes.SampleX.Length; k++)
                poly.Add(new PointF(X(outRes.SampleX[k]), Y(outRes.Aggregated[k])));
            poly.Add(new PointF(X(outRes.SampleX[^1]), Y(0)));
            using var br = new SolidBrush(Palette.Agg);
            g.FillPolygon(br, poly.ToArray());
        }

        for (int i = 0; i < v.Sets.Count; i++)
        {
            var s = v.Sets[i];
            var col = Palette.Sets[i % Palette.Sets.Length];
            double a = Math.Max(s.A, v.Min), d = Math.Min(s.D, v.Max);
            PointF[] pts =
            [
                new(X(a), Y(s.Mu(a))), new(X(s.B), Y(1)), new(X(s.C), Y(1)), new(X(d), Y(s.Mu(d))),
            ];
            bool active = mu is not null && mu[i] > 0;
            using var pen = new Pen(col, active ? 2.4f : 1.3f);
            g.DrawLines(pen, pts);

            string label = s.Name;
            if (mu is not null && mu[i] > 0) label += $" {mu[i]:0.00}";
            var sz = g.MeasureString(label, _small);
            float lx = Math.Clamp(X(s.Peak) - sz.Width / 2, plot.X, plot.Right - sz.Width);
            using var tb = new SolidBrush(col);
            g.DrawString(label, _small, tb, lx, plot.Y - 29 + (i % 2) * 13); // 標籤交錯兩行，避免重疊
        }

        // 刻度
        foreach (double t in new[] { v.Min, (v.Min + v.Max) / 2, v.Max })
        {
            string s = t.ToString("0.##");
            var sz = g.MeasureString(s, _small);
            g.DrawString(s, _small, Brushes.Gray, Math.Clamp(X(t) - sz.Width / 2, r.X, r.Right - sz.Width), plot.Bottom + 2);
        }

        if (x.HasValue)
        {
            using var pen = new Pen(outRes is null ? Palette.Input : Color.FromArgb(200, 90, 0), 2f) { DashStyle = DashStyle.Dash };
            float px = X(v.Clamp(x.Value));
            g.DrawLine(pen, px, plot.Y - 2, px, plot.Bottom);
            if (outRes is not null)
                g.DrawString("重心", _small, Brushes.SaddleBrown, Math.Min(px + 2, plot.Right - 24), plot.Bottom - 16);
        }
    }
}

/// <summary>以熱度圖顯示規則庫：每一格是一條規則，顏色深淺代表激發強度。</summary>
public sealed class RuleTableView : DoubleBufferedPanel
{
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MamdaniSystem? Fis { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public InferenceResult? Result { get; set; }

    private readonly Font _f = new("Microsoft JhengHei UI", 9f);
    private readonly Font _fb = new("Microsoft JhengHei UI", 9f, FontStyle.Bold);
    private readonly Font _small = new("Microsoft JhengHei UI", 8f);

    public RuleTableView() { BackColor = Color.White; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Fis is null) return;

        var sys = Fis;
        int rows = sys.In1.Sets.Count, cols = sys.In2.Sets.Count;
        g.DrawString($"{sys.Name} 規則庫（{rows} × {cols} = {rows * cols} 條）", _fb, Brushes.Black, 8, 6);
        g.DrawString($"IF {sys.In1.Symbol} is 〈列〉 AND {sys.In2.Symbol} is 〈行〉 THEN {sys.Out.Symbol} is 〈格〉",
                     _small, Brushes.DimGray, 8, 26);

        float left = 70, top = 70;
        float cw = Math.Min(70, (ClientSize.Width - left - 10) / cols);
        float ch = Math.Min(44, (ClientSize.Height - top - 110) / rows);

        g.DrawString($"{sys.In1.Symbol} ＼ {sys.In2.Symbol}", _fb, Brushes.Black, 6, top - 22);
        for (int j = 0; j < cols; j++)
        {
            var s = sys.In2.Sets[j];
            DrawCentered(g, $"{s.Name}\n{s.Label}", _small, Brushes.Black, new RectangleF(left + j * cw, top - 34, cw, 32));
        }

        (int i, int j, double w) best = (-1, -1, 0);
        for (int i = 0; i < rows; i++)
        {
            var s = sys.In1.Sets[i];
            DrawCentered(g, $"{s.Name} {s.Label}", _small, Brushes.Black, new RectangleF(0, top + i * ch, left - 4, ch));
            for (int j = 0; j < cols; j++)
            {
                double w = Result?.Strength[i, j] ?? 0;
                if (w > best.w) best = (i, j, w);
                var cell = new RectangleF(left + j * cw, top + i * ch, cw - 2, ch - 2);
                int a = (int)(w * 255);
                using (var bg = new SolidBrush(Color.FromArgb(255, 255 - a / 3, 255 - (int)(a * 0.75), 255 - a)))
                    g.FillRectangle(bg, cell);
                g.DrawRectangle(Pens.LightGray, cell.X, cell.Y, cell.Width, cell.Height);
                var o = sys.Out.Sets[sys.Rules[i, j]];
                string txt = w > 0 ? $"{o.Name}\n{w:0.00}" : o.Name;
                DrawCentered(g, txt, w > 0 ? _fb : _f, w > 0 ? Brushes.Black : Brushes.Gray, cell);
            }
        }

        float y = top + rows * ch + 12;
        if (best.i >= 0)
        {
            var o = sys.Out.Sets[sys.Rules[best.i, best.j]];
            g.DrawString($"最強規則：IF {sys.In1.Symbol} is {sys.In1.Sets[best.i].Label} AND {sys.In2.Symbol} is {sys.In2.Sets[best.j].Label}\n" +
                         $"            THEN {sys.Out.Symbol} is {o.Label}（強度 {best.w:0.00}）",
                         _f, Brushes.DarkRed, 8, y);
            y += 40;
        }
        g.DrawString("推論方法：Mamdani（AND = min，聚合 = max），解模糊：重心法 (Centroid)", _small, Brushes.DimGray, 8, y);
        if (Result is not null)
            g.DrawString($"解模糊結果 {sys.Out.Symbol} = {Result.Output:0.000} {sys.Out.Unit}", _fb, Brushes.Black, 8, y + 18);
    }

    private static void DrawCentered(Graphics g, string s, Font f, Brush b, RectangleF r)
    {
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(s, f, b, r, sf);
    }
}
