namespace FuzzyParking.Core;

/// <summary>車子的姿態：車尾中心 (X, Y) 與車尾方向 Phi（度）</summary>
public readonly record struct Pose(double X, double Y, double Phi);

/// <summary>
/// 停車格：(X, Y) 為停妥時車尾的目標點，Angle 為倒車進入的方向（度）。題目的設定是 (50, 100, 90°)。
/// 模糊系統固定以「停車格在正上方」的座標計算，因此用旋轉加平移，在場地座標與停車格座標之間轉換。
/// </summary>
public sealed record Garage(double X, double Y, double Angle)
{
    // 停車格座標中的停車格範圍：x = 50 ± Width / 2，y = Front ~ Back（Back 比目標點多留 2，因為最後一步可能略超過 100）
    public const double Width = 7, Front = 88, Back = 102;
    public static readonly Garage Default = new(50, 100, 90);

    private double Rotation => (Angle - 90) * Math.PI / 180;

    /// <summary>場地座標 → 停車格座標（停車格位於 x = 50、y = 100、朝正上方）</summary>
    public Pose ToLocal(Pose p)
    {
        double c = Math.Cos(Rotation), s = Math.Sin(Rotation), dx = p.X - X, dy = p.Y - Y;
        return new Pose(50 + dx * c + dy * s, 100 - dx * s + dy * c, p.Phi - (Angle - 90));
    }

    /// <summary>停車格座標 → 場地座標</summary>
    public Pose ToWorld(Pose p)
    {
        double c = Math.Cos(Rotation), s = Math.Sin(Rotation), dx = p.X - 50, dy = p.Y - 100;
        return new Pose(X + dx * c - dy * s, Y + dx * s + dy * c, p.Phi + (Angle - 90));
    }
}

/// <summary>隨機產生停車格與車子；倒不進去的組合會重新抽。</summary>
public static class RandomScene
{
    public static (Garage Garage, Pose Car) Create(Random rng)
    {
        while (true)
        {
            var garage = new Garage(rng.Next(5, 96), rng.Next(5, 96), rng.Next(0, 360));
            var car = new Pose(rng.Next(5, 96), rng.Next(5, 96), rng.Next(-90, 270));
            if (CanPark(garage, car)) return (garage, car);
        }
    }

    /// <summary>先試跑一次，確認車子不會開出場地，而且能對正進入停車格。</summary>
    public static bool CanPark(Garage garage, Pose car)
    {
        var start = garage.ToLocal(car);
        if (start.Y > 75) return false; // 太靠近停車格或在停車格後方

        var sim = new ParkingSimulator(start.X, start.Y, start.Phi);
        while (true)
        {
            var p = garage.ToWorld(new Pose(sim.X, sim.Y, sim.Phi));
            double rad = p.Phi * Math.PI / 180;
            if (!InField(p.X, p.Y) || !InField(p.X - ParkingSimulator.CarLength * Math.Cos(rad),
                                               p.Y - ParkingSimulator.CarLength * Math.Sin(rad))) return false;
            // 車尾進入停車格後必須保持對正，才不會碰到牆
            if (sim.Y > Garage.Front && (Math.Abs(sim.X - 50) > 0.5 || Math.Abs(sim.Phi - 90) > 3)) return false;
            if (sim.Finished) return sim.Success;
            sim.Step();
        }
    }

    private static bool InField(double x, double y) => x is >= 3 and <= 97 && y is >= 3 and <= 97;
}
