namespace SonyHub.Logic;

public static class UiFormatting
{
    public static string FormatSingleBattery(int level, bool charging)
    {
        if (level < 0) return "Battery --";
        return charging ? $"Battery {level}% · Charging" : $"Battery {level}%";
    }

    public static bool AreBandsEqual(int[]? a, int[]? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}
