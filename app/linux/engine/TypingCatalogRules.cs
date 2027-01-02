namespace TouchTypingStudio;

internal static class TypingCatalogRules
{
    internal sealed record Group(string Id, string Title, string[] Modes);
    internal sealed record Band(string Id, string Title, int Minimum);

    internal static readonly Group[] PracticeGroups =
    [
        new("code", "Код", ["Project", CodeAssist.Mode, PythonTypingMaterial.MixedMode]),
        new("terminal", "Терминал", [GitTypingMaterial.BasicsMode, GitTypingMaterial.AdvancedMode]),
        new("combining", "Комбинирование", [BilingualPractice.Mode, BilingualPractice.DigitsMode, BilingualPractice.SymbolsMode]),
        new("navigation", "Печать и навигация", [NavigationPractice.WordsMode, NavigationPractice.FlowMode])
    ];

    internal const int MinimumGreen = 90, MaximumGreen = 100;

    internal static Band[] AccuracyBands(int green) =>
        BuildBands(green is >= MinimumGreen and <= MaximumGreen ? green : 95);

    private static Band[] BuildBands(int green) =>
    [
        new("untested", "Нет данных", -1),
        new("low", "< 70%", 0),
        new("developing", "70–84%", 70),
        new("steady", $"85–{green - 1}%", 85),
        new("strong", green == 100 ? "100%" : $"{green}–100%", green)
    ];
}
