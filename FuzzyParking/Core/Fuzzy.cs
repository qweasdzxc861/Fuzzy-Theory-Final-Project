namespace FuzzyParking.Core;

/// <summary>
/// 模糊集合：以梯形 (a,b,c,d) 表示的歸屬函數。
/// 三角形為 b == c 的特例；左右肩形 (shoulder) 以 a == b 或 c == d 表示。
/// </summary>
public sealed class FuzzySet
{
    public string Name { get; }   // 例如 NB、PS
    public string Label { get; }  // 中文名稱，例如 負大
    public double A { get; }
    public double B { get; }
    public double C { get; }
    public double D { get; }

    public FuzzySet(string name, string label, double a, double b, double c, double d)
    {
        Name = name; Label = label; A = a; B = b; C = c; D = d;
    }

    public static FuzzySet Tri(string name, string label, double a, double b, double c)
        => new(name, label, a, b, b, c);

    public static FuzzySet Trap(string name, string label, double a, double b, double c, double d)
        => new(name, label, a, b, c, d);

    /// <summary>歸屬度 μ(x)</summary>
    public double Mu(double x)
    {
        if (x < A || x > D) return 0;
        if (x >= B && x <= C) return 1;
        if (x < B) return (x - A) / (B - A);
        return (D - x) / (D - C);
    }

    public double Peak => (B + C) / 2;
}

/// <summary>語意變數：論域 [Min, Max] 與其上的模糊集合。</summary>
public sealed class FuzzyVariable
{
    public string Name { get; }
    public string Symbol { get; }
    public string Unit { get; }
    public double Min { get; }
    public double Max { get; }
    public IReadOnlyList<FuzzySet> Sets { get; }

    public FuzzyVariable(string name, string symbol, string unit, double min, double max, params FuzzySet[] sets)
    {
        Name = name; Symbol = symbol; Unit = unit; Min = min; Max = max; Sets = sets;
    }

    public double Clamp(double x) => Math.Clamp(x, Min, Max);

    /// <summary>模糊化：回傳明確值對每個模糊集合的歸屬度。</summary>
    public double[] Fuzzify(double x)
    {
        x = Clamp(x);
        var mu = new double[Sets.Count];
        for (int i = 0; i < mu.Length; i++) mu[i] = Sets[i].Mu(x);
        return mu;
    }

    public int IndexOf(string setName)
    {
        for (int i = 0; i < Sets.Count; i++)
            if (Sets[i].Name == setName) return i;
        throw new ArgumentException($"變數 {Name} 沒有模糊集合 {setName}");
    }
}

/// <summary>一次推論的完整結果（供畫面顯示用）。</summary>
public sealed class InferenceResult
{
    public double Input1 { get; init; }
    public double Input2 { get; init; }
    public double[] Mu1 { get; init; } = [];
    public double[] Mu2 { get; init; } = [];
    /// <summary>每條規則的激發強度 [in1 集合, in2 集合]</summary>
    public double[,] Strength { get; init; } = new double[0, 0];
    /// <summary>每個輸出模糊集合被截斷的高度（相同後件規則取 max）</summary>
    public double[] OutputClip { get; init; } = [];
    public double[] SampleX { get; init; } = [];
    public double[] Aggregated { get; init; } = [];
    public double Output { get; init; }
}

/// <summary>
/// 雙輸入單輸出 Mamdani 模糊推論系統：
/// 規則前件以 min (AND)、規則聚合以 max、解模糊以重心法 (Centroid)。
/// </summary>
public sealed class MamdaniSystem
{
    public string Name { get; }
    public FuzzyVariable In1 { get; }
    public FuzzyVariable In2 { get; }
    public FuzzyVariable Out { get; }
    /// <summary>規則表：Rules[i, j] = 輸出集合索引 (IF in1 is i AND in2 is j THEN out is Rules[i,j])</summary>
    public int[,] Rules { get; }

    private readonly double[] _sampleX;
    private readonly double[,] _outMu; // 預先計算輸出集合在取樣點上的歸屬度

    public MamdaniSystem(string name, FuzzyVariable in1, FuzzyVariable in2, FuzzyVariable output,
                         string[,] ruleTable, int samples = 141)
    {
        Name = name; In1 = in1; In2 = in2; Out = output;
        if (ruleTable.GetLength(0) != in1.Sets.Count || ruleTable.GetLength(1) != in2.Sets.Count)
            throw new ArgumentException("規則表大小與輸入模糊集合數不符");

        Rules = new int[in1.Sets.Count, in2.Sets.Count];
        for (int i = 0; i < in1.Sets.Count; i++)
            for (int j = 0; j < in2.Sets.Count; j++)
                Rules[i, j] = output.IndexOf(ruleTable[i, j]);

        _sampleX = new double[samples];
        _outMu = new double[output.Sets.Count, samples];
        for (int k = 0; k < samples; k++)
        {
            double x = output.Min + (output.Max - output.Min) * k / (samples - 1);
            _sampleX[k] = x;
            for (int s = 0; s < output.Sets.Count; s++) _outMu[s, k] = output.Sets[s].Mu(x);
        }
    }

    public InferenceResult Infer(double x1, double x2)
    {
        // 1. 模糊化
        double[] mu1 = In1.Fuzzify(x1);
        double[] mu2 = In2.Fuzzify(x2);

        // 2. 規則評估 (min) 與 3. 同後件聚合 (max)
        int n1 = mu1.Length, n2 = mu2.Length, no = Out.Sets.Count;
        var strength = new double[n1, n2];
        var clip = new double[no];
        for (int i = 0; i < n1; i++)
        {
            if (mu1[i] <= 0) continue;
            for (int j = 0; j < n2; j++)
            {
                double w = Math.Min(mu1[i], mu2[j]);
                strength[i, j] = w;
                int o = Rules[i, j];
                if (w > clip[o]) clip[o] = w;
            }
        }

        // 4. 輸出聚合：μ(y) = max_o min(clip_o, μ_o(y))；5. 重心法解模糊
        int ns = _sampleX.Length;
        var agg = new double[ns];
        double num = 0, den = 0;
        for (int k = 0; k < ns; k++)
        {
            double m = 0;
            for (int o = 0; o < no; o++)
            {
                if (clip[o] <= 0) continue;
                double v = Math.Min(clip[o], _outMu[o, k]);
                if (v > m) m = v;
            }
            agg[k] = m;
            num += m * _sampleX[k];
            den += m;
        }
        double y = den > 1e-12 ? num / den : (Out.Min + Out.Max) / 2;

        return new InferenceResult
        {
            Input1 = In1.Clamp(x1), Input2 = In2.Clamp(x2),
            Mu1 = mu1, Mu2 = mu2, Strength = strength, OutputClip = clip,
            SampleX = _sampleX, Aggregated = agg, Output = y,
        };
    }
}
