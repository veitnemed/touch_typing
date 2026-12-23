using System;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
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
            if (kind is not ("typing" or "command" or "preset"))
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
                    else
                    {
                        pin.TrueType = Flag(message, "trueType");
                        pin.Exam = !pin.TrueType && Flag(message, "exam");
                        // The engine always runs one cycle for an unlimited exam request.
                        if (pin.Exam && pin.Volume == 5) pin.Volume = 0;
                    }
                }
                else if (kind == "command") { pin.Level = level; pin.Volume = count; }
                else pin.Volume = ValidPresetLength(p.ShortcutPresetSessionLength)
                    ? p.ShortcutPresetSessionLength : DefaultPresetLength;
                // The sequence distinguishes variants while ignoring translated/edited labels.
                pin.Key = JsonSerializer.Serialize(new object[] { kind, mode, pin.Layout, pin.Level,
                    pin.Volume, pin.Seconds, pin.TrueType, pin.Exam, pin.CodeLibrary });
                var list = p.TrainingPlan ??= [];
                if (!list.Exists(x => x.Key == pin.Key)) list.Add(pin);
            });
        }
        else if (action is "up" or "down" or "remove")
        {
            string key = Text(message, "key");
            Save(p =>
            {
                var list = p.TrainingPlan ??= [];
                int index = list.FindIndex(x => x.Key == key);
                if (index < 0) return;
                if (action == "remove") { list.RemoveAt(index); return; }
                int to = index + (action == "up" ? -1 : 1);
                if (to >= 0 && to < list.Count) (list[index], list[to]) = (list[to], list[index]);
            });
        }
        else throw new ArgumentException("Неизвестное действие с планом.");
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        return new { pins = profile.TrainingPlan };
    }
}
