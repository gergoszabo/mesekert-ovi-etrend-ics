namespace OviEtrend.Parsing;

/// <summary>One kindergarten day: the date plus the three meal lists.</summary>
public sealed record MenuDay
{
    public required DateOnly Date { get; init; }
    public required IReadOnlyList<string> Tizorai { get; init; }
    public required IReadOnlyList<string> Ebed { get; init; }
    public required IReadOnlyList<string> Uzsonna { get; init; }

    public bool IsEmpty => Tizorai.Count == 0 && Ebed.Count == 0 && Uzsonna.Count == 0;
}

/// <summary>A parsed PDF: the week range from its header plus every day it covers.</summary>
public sealed record MenuDocument
{
    public required DateOnly WeekStart { get; init; }
    public required DateOnly WeekEnd { get; init; }
    public required IReadOnlyList<MenuDay> Days { get; init; }
}