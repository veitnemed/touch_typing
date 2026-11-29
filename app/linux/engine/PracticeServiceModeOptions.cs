using System;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private object ModeOptions(JsonElement message)
    {
        string scope = Text(message, "scope");
        string mode = Bounded(Text(message, "mode"), 256, "Выберите упражнение или группу.");
        var max = scope switch
        {
            "typing" => (level: 2, length: 5, timer: 4, variant: 0),
            "shortcuts" => (level: 3, length: 2, timer: 0, variant: 2),
            "live" => (level: 2, length: 4, timer: 2, variant: 2),
            _ => throw new ArgumentException("Неизвестный раздел настроек.")
        };

        int? Choice(string field, int last)
        {
            if (!message.TryGetProperty(field, out var value)) return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int index) && index >= 0 && index <= last)
                return index;
            throw new ArgumentException("Проверьте параметр занятия: " + field);
        }
        int? level = Choice("level", max.level), length = Choice("length", max.length);
        int? timer = Choice("timer", max.timer), variant = Choice("variant", max.variant);
        string mission = null;
        if (message.TryGetProperty("mission", out _))
        {
            mission = Text(message, "mission");
            if (scope != "live" || mission.Length > 160) throw new ArgumentException("Проверьте выбранное поручение.");
        }

        PracticeModeOptions Find(StudioProfile p) => p.ModeOptions?.Find(o => o?.Scope == scope && o.Mode == mode);
        var defaults = new PracticeModeOptions { Scope = scope, Mode = mode, Mission = "" };
        if (scope == "live") { defaults.Length = 2; defaults.Variant = 2; }

        if (level.HasValue || length.HasValue || timer.HasValue || variant.HasValue || mission != null)
        {
            Save(p =>
            {
                var options = Find(p);
                if (options == null) (p.ModeOptions ??= []).Add(options = defaults);
                options.Level = level ?? options.Level;
                options.Length = length ?? options.Length;
                options.Timer = timer ?? options.Timer;
                options.Variant = variant ?? options.Variant;
                options.Mission = mission ?? options.Mission;
            });
        }
        else profile = store.Read();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        var stored = Find(profile);
        var result = stored ?? defaults;
        return new { configured = stored != null, result.Level, result.Length, result.Timer, result.Variant, mission = result.Mission ?? "" };
    }
}
