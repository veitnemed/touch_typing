using System;
using System.Text.Json;
using System.Linq;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    // True Type is a launch choice on the same card. Keep the first position
    // when an older profile contains both variants with identical settings.
    private static string CardKey(TrainingPin pin) => JsonSerializer.Serialize(new object[] {
        pin.Kind, pin.Mode, pin.Layout, pin.Level, pin.Volume, pin.Seconds, false, pin.Exam, pin.CodeLibrary });

    private static void NormalizeCards(StudioProfile p)
    {
        p.TrainingPlan ??= [];
        foreach (var pin in p.TrainingPlan)
        {
            pin.TrueType = false;
            if (pin.Kind == "typing" && pin.Mode is NavigationPractice.EditMode or NavigationPractice.SelectionMode)
            {
                pin.Mode = NavigationPractice.FlowMode;
                pin.Title = NavigationPractice.FlowTitle;
                pin.Exam = false;
            }
            // Older language-less navigation pins had an English opening. Give them a stable default.
            if (pin.Kind == "navigation") pin.Layout = NavigationTextProject.LayoutOrEnglish(pin.Layout);
            pin.Key = CardKey(pin);
        }
        p.TrainingPlan = p.TrainingPlan.DistinctBy(pin => pin.Key).ToList();
    }

    // All edits run under the profile lock. A stale window can never remove a different row.
    private object TrainingPlan(JsonElement message)
    {
        string action = Text(message, "action");
        if (action == "") profile = store.Read();
        else if (action == "pin")
        {
            string kind = Text(message, "kind");
            string mode = Bounded(Text(message, "mode"), 256, "Выберите упражнение.");
            string title = Bounded(Text(message, "title"), 512, "Укажите название.");
            if (kind is not ("typing" or "command" or "preset" or "navigation") || kind == "navigation" && !NavigationTextProject.Owns(mode))
                throw new ArgumentException("Неизвестный вид тренировки.");
            int level = Number(message, "level"), count = Number(message, "count");
            if (kind == "command" && (level is < 0 or > 3 || count is not (10 or 20 or 30 or 40)))
                throw new ArgumentException("Проверьте сложность и объём.");
            Save(p =>
            {
                var pin = new TrainingPin { Kind = kind, Mode = mode, Title = title };
                if (kind == "typing")
                {
                    var options = p.ModeOptions?.Find(x => x.Scope == "typing" && x.Mode == mode);
                    pin.Level = Math.Clamp(options?.Level ?? 0, 0, 2);
                    pin.Volume = Math.Clamp(options?.Length ?? 0, 0, 5);
                    pin.Seconds = new[] { 0, 60, 180, 300, 600, 30 }[Math.Clamp(options?.Timer ?? 0, 0, 5)];
                    pin.Layout = mode switch
                    {
                        "Russian" or "WordsRU" or "WeakRU" => "RU",
                        "English" or "WordsEN" or "WeakEN" or "Project" or CodeAssist.Mode
                            or PythonTypingMaterial.MixedMode or GitTypingMaterial.BasicsMode
                            or GitTypingMaterial.AdvancedMode => "EN",
                        _ => Text(message, "layout") == "EN" ? "EN" : "RU"
                    };
                    if (mode == "CodeAssist") pin.CodeLibrary = PythonCompletion.Library(p.TypingCodeLibrary);
                    else if (!NavigationPractice.IsMode(mode))
                    {
                        pin.TrueType = Flag(message, "trueType");
                        pin.Exam = !pin.TrueType && Flag(message, "exam");
                        // The engine always runs one cycle for an unlimited exam request.
                        if (pin.Exam && pin.Volume == 5) pin.Volume = 0;
                    }
                }
                else if (kind == "command") { pin.Level = level; pin.Volume = count; }
                else if (kind == "navigation")
                {
                    string chosen = message.TryGetProperty("layout", out var requested) ?
                        (requested.ValueKind == JsonValueKind.String ? requested.GetString() : "") :
                        NavigationTextProject.LayoutOrEnglish(p.TypingPracticeLayout);
                    if (chosen is not ("EN" or "RU")) throw new ArgumentException("Выберите раскладку практики: RU или EN.");
                    pin.Layout = chosen;
                    pin.Volume = EditorProject.Total;
                }
                else pin.Volume = ValidPresetLength(p.ShortcutPresetSessionLength)
                    ? p.ShortcutPresetSessionLength : DefaultPresetLength;
                (p.TrainingPlan ??= []).Add(pin);
                NormalizeCards(p);
            });
        }
        else if (action is "up" or "down" or "remove" or "level")
        {
            string key = Text(message, "key");
            Save(p =>
            {
                NormalizeCards(p);
                var list = p.TrainingPlan;
                int index = list.FindIndex(x => x.Key == key);
                if (index < 0) return;
                if (action == "level")
                {
                    var pin = list[index];
                    int value = Number(message, "level", -1);
                    if (pin.Kind is "preset" or "navigation" || value < 0 || value > (pin.Kind == "command" ? 3 : 2))
                        throw new ArgumentException("Недоступная сложность.");
                    pin.Level = value;
                    pin.Key = CardKey(pin);
                    if (list.Any(other => other != pin && other.Key == pin.Key))
                        throw new ArgumentException("Такой вариант уже есть в плане.");
                    return;
                }
                if (action == "remove") { list.RemoveAt(index); return; }
                int to = index + (action == "up" ? -1 : 1);
                if (to >= 0 && to < list.Count) (list[index], list[to]) = (list[to], list[index]);
            });
        }
        else throw new ArgumentException("Неизвестное действие с планом.");
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        NormalizeCards(profile);
        return new { pins = profile.TrainingPlan };
    }
}
