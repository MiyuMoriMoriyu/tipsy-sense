using System;

static class Feel
{
    public const int Rows = 9;
    public const int WaveRow = 6;
    public const int WaveSwing = 10;
    public const int MaxSeconds = 30;
    public static readonly string[] Names = { "", "nothing", "very light", "light", "medium", "strong", "strong wave", "very strong", "full strength", "vomit" };
    public static readonly int[] Strength = { 0, 0, 15, 25, 45, 65, 65, 85, 100, 85 };
    public static readonly int[] Seconds = { 0, 0, 2, 3, 6, 8, 10, 15, 15, 10 };

    public static int RowFor(int abv)
    {
        if (abv <= 0) return 1;
        if (abv <= 2) return 2;
        if (abv <= 4) return 3;
        if (abv <= 7) return 4;
        if (abv <= 9) return 5;
        if (abv <= 14) return 6;
        if (abv <= 29) return 7;
        return 8;
    }
}

class Pattern
{
    const double FadeIn = 0.4;
    const double FadeOut = 0.6;
    const double WavePeriod = 2.5;

    public string Name;
    public int Row;
    public double Low;
    public double High;
    public double Seconds;
    public bool Test;
    public string Target;
    public double From;
    public DateTime Start;

    static Pattern Make(string name, int row, double low, double high, double seconds)
    {
        Pattern p = new Pattern();
        p.Name = name;
        p.Row = row;
        p.Low = low;
        p.High = high;
        p.Seconds = seconds;
        p.Start = DateTime.UtcNow;
        return p;
    }

    public static Pattern ForRow(int row, int strength, int seconds)
    {
        if (row < 2 || row > Feel.Rows || strength <= 0 || seconds <= 0) return null;
        double s = strength / 100.0;
        double swing = row == Feel.WaveRow ? Feel.WaveSwing / 100.0 : 0;
        return Make(Feel.Names[row], row, Math.Max(0.05, s - swing), Math.Min(1, s + swing), seconds);
    }

    public static Pattern TestBuzz(string target)
    {
        Pattern p = Make("test", 3, 0.25, 0.25, 3);
        p.Test = true;
        p.Target = target;
        return p;
    }

    public bool Done(DateTime now)
    {
        return (now - Start).TotalSeconds >= Seconds;
    }

    public double Level(DateTime now)
    {
        double t = Math.Max(0, (now - Start).TotalSeconds);
        if (t >= Seconds) return 0;
        double wave = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t / WavePeriod);
        double target = (Low + (High - Low) * wave) * Math.Min(1, (Seconds - t) / FadeOut);
        if (t >= FadeIn) return target;
        return From + (target - From) * t / FadeIn;
    }
}
