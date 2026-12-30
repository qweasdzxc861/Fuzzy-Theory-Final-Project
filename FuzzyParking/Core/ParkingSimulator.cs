namespace FuzzyParking.Core;

/// <summary>
/// 倒車入庫模擬。以停車格為基準的座標計算：停車格在正上方 (x = 50, y = 100)。
/// (X, Y) 為車尾中心，Phi 為車尾方向（90° = 朝正上方）。
/// </summary>
public sealed class ParkingSimulator
{
    public const double R = 1.6;          // 每一步倒車的距離 r
    public const double GoalX = 50, GoalY = 100, GoalPhi = 90;
    public const double TolX = 3, TolPhi = 10; // 入庫成功的容許誤差
    public const int MaxSteps = 500;
    public const double CarLength = 11;

    public MamdaniSystem Fis { get; } = CreateFis();
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Phi { get; private set; }
    public int Steps { get; private set; }
    public bool Finished { get; private set; }
    public InferenceResult Last { get; private set; }

    public bool Success => Finished && Y >= GoalY
        && Math.Abs(X - GoalX) <= TolX && Math.Abs(Phi - GoalPhi) <= TolPhi;

    public ParkingSimulator(double x, double y, double phi)
    {
        X = x; Y = y; Phi = Normalize(phi);
        Last = Fis.Infer(Phi, X);
    }

    /// <summary>倒車一步：先由模糊推論得到 θ，再更新車子的位置與角度。</summary>
    public void Step()
    {
        if (Finished) return;

        Last = Fis.Infer(Phi, X);
        double theta = Last.Output;

        Phi = Normalize(Phi + theta);             // φ' = φ + θ
        X += R * Math.Cos(Phi * Math.PI / 180);   // x' = x + r cos(φ')
        Y += R * Math.Sin(Phi * Math.PI / 180);   // y' = y + r sin(φ')

        Steps++;
        Finished = Y >= GoalY || Steps >= MaxSteps;
    }

    /// <summary>把角度換算到 φ 的論域 [-90, 270)</summary>
    private static double Normalize(double deg)
    {
        deg %= 360;
        if (deg >= 270) deg -= 360;
        if (deg < -90) deg += 360;
        return deg;
    }

    /// <summary>建立模糊集合與規則表（依題目簡報）</summary>
    private static MamdaniSystem CreateFis()
    {
        // 輸入 1：車身角度 φ
        var phi = new FuzzyVariable("車身角度", "φ", "°", -90, 270,
            FuzzySet.Tri("RB", "右下", -100, -45, 15),
            FuzzySet.Tri("RU", "右上", -15, 15, 45),
            FuzzySet.Tri("RV", "右垂直", 30, 60, 90),
            FuzzySet.Tri("VE", "垂直", 80, 90, 100),
            FuzzySet.Tri("LV", "左垂直", 90, 120, 150),
            FuzzySet.Tri("LU", "左上", 130, 160, 190),
            FuzzySet.Tri("LB", "左下", 165, 225, 270));

        // 輸入 2：水平位置 x
        var x = new FuzzyVariable("水平位置", "x", "", 0, 100,
            FuzzySet.Trap("LE", "左", 0, 0, 10, 35),
            FuzzySet.Tri("LC", "中左", 30, 40, 50),
            FuzzySet.Tri("CE", "中央", 45, 50, 55),
            FuzzySet.Tri("RC", "中右", 50, 60, 70),
            FuzzySet.Trap("RI", "右", 65, 90, 100, 100));

        // 輸出：轉向角 θ
        var theta = new FuzzyVariable("轉向角", "θ", "°", -30, 30,
            FuzzySet.Tri("NB", "負大", -30, -30, -15),
            FuzzySet.Tri("NM", "負中", -22.5, -15, -7.5),
            FuzzySet.Tri("NS", "負小", -12.5, -7.5, 0),
            FuzzySet.Tri("ZE", "零", -7.5, 0, 7.5),
            FuzzySet.Tri("PS", "正小", 0, 7.5, 12.5),
            FuzzySet.Tri("PM", "正中", 7.5, 15, 22.5),
            FuzzySet.Tri("PB", "正大", 15, 30, 30));

        // IF φ is <列> AND x is <行> THEN θ is <格>
        string[,] rules =
        {
            //     x:  LE    LC    CE    RC    RI
            /*RB*/ {"PS", "PM", "PM", "PB", "PB"},
            /*RU*/ {"NS", "PS", "PM", "PB", "PB"},
            /*RV*/ {"NM", "NS", "PS", "PM", "PB"},
            /*VE*/ {"NM", "NM", "ZE", "PM", "PM"},
            /*LV*/ {"NB", "NM", "NS", "PS", "PM"},
            /*LU*/ {"NB", "NB", "NM", "NS", "PS"},
            /*LB*/ {"NB", "NB", "NM", "NM", "NS"},
        };
        return new MamdaniSystem("轉向控制", phi, x, theta, rules);
    }
}
