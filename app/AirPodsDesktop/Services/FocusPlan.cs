namespace AirPodsDesktop.Services;

internal readonly record struct FocusPlan(int Work, int Rounds, int Rest)
{
    public static FocusPlan Create(int minutes, int rounds, int rest) =>
        new(Math.Clamp(minutes, 1, 180), Math.Clamp(rounds, 1, 12), Math.Clamp(rest, 0, 60));

    public int WorkTotal => Work * Rounds;
    public int RestTotal => Rest * (Rounds - 1);
    public int Minutes => WorkTotal + RestTotal;
}
