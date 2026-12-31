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
        new("navigation", "Печать и навигация", [NavigationPractice.WordsMode, NavigationPractice.FlowMode, NavigationPractice.SelectionMode])
    ];

    internal static readonly Band[] AccuracyBands =
    [
        new("untested", "Нет данных", -1),
        new("low", "< 70%", 0),
        new("developing", "70–84%", 70),
        new("steady", "85–94%", 85),
        new("strong", "95–100%", 95)
    ];
}
