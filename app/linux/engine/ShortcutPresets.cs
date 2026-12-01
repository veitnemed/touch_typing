using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private const int MaxPresetCommands = 60;
    private const int DefaultPresetRepetitions = 6;
    private static readonly int[] PresetRepetitionOptions = [4, DefaultPresetRepetitions, 10];

    private sealed record PresetDefinition(string Id, string Title, string Description, string[] Commands)
    {
        internal SavedShortcutPreset Default => new()
        {
            Id = Id, Title = Title, Items = Commands.Select(id => new ShortcutPresetItem { Id = id }).ToList()
        };
    }

    private static readonly PresetDefinition[] ShortcutPresetDefaults =
    [
        new("editing", "Редактирование", "Копируйте, вырезайте, вставляйте и отменяйте правки.",
            ["edit-copy", "edit-cut", "edit-paste", "edit-undo"]),
        new("vscode", "VS Code", "Открывайте файлы, запускайте команды и управляйте панелями редактора.",
            ["code-new", "code-open", "code-quick-open", "code-palette", "code-help", "code-rename", "code-find-next",
             "code-chord", "code-open-folder", "code-sidebar", "code-panel", "code-symbol"]),
        new("browser", "Браузер", "Переключайтесь между вкладками, ищите на странице и возвращайте закрытые вкладки.",
            ["tab-new", "tab-next", "tab-prev", "tab-close", "browser-restore-tab", "browser-address",
             "browser-find", "browser-reload", "tab-cycle"]),
        new("desktop", "Окна и рабочий стол", "Переключайте и закрывайте окна, меняйте их размер и положение.",
            ["window-switch", "window-close", "window-max", "window-down", "window-left", "window-right",
             "window-full", "window-layout"]),
        new("terminal", "Терминал", "Открывайте терминал и переносите строки с помощью буфера обмена.",
            ["terminal-open", "terminal-copy", "terminal-paste", "terminal-cut", "terminal-transfer",
             "terminal-right-copy", "terminal-right-paste", "terminal-right-cut"]),
        new("taskbar", "Панель задач", "Переходите к закреплённым приложениям по клавише Win и цифре.",
            "1234567890".Select(digit => "dock-" + digit).ToArray()),
        new("navigation", "Клавиши навигации", "Отработайте стрелки, пробел и клавиши J и T.",
            ["key-up", "key-down", "key-left", "key-right", "key-space", "key-j", "key-t", "chord-alt-j"]),
        new("digits", "Цифровой ряд", "Нажимайте цифры от 0 до 9 в случайном порядке.",
            "1234567890".Select(digit => "digit-" + digit).ToArray())
    ];

    private IEnumerable<(SavedShortcutPreset Preset, PresetDefinition Definition)> CurrentPresets()
    {
        var customizations = profile.ShortcutPresets.ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var builtin in ShortcutPresetDefaults)
            yield return (customizations.GetValueOrDefault(builtin.Id) ?? builtin.Default, builtin);
        foreach (var preset in profile.ShortcutPresets.Where(item => item.Id.StartsWith("preset/")))
            yield return (preset, null);
    }

    private Dictionary<string, Skill> PresetSkills(StudioProfile current)
    {
        var skills = ShortcutCatalog.All(current, layout, forward, backward);
        var otherLayout = ShortcutCatalog.All(current, layout == "RU" ? "EN" : "RU", forward, backward);
        return skills.Concat(otherLayout).DistinctBy(skill => skill.Id).ToDictionary(skill => skill.Id, StringComparer.Ordinal);
    }

    private object ShortcutPresets()
    {
        ReloadPresetProfile();
        return ShortcutPresetSnapshot();
    }

    private void ReloadPresetProfile()
    {
        var saved = store.Read();
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        profile = saved;
    }

    private object ShortcutPresetSnapshot(string selectedId = "")
    {
        var skills = PresetSkills(profile);
        var active = Skills().Where(skill => !skill.Hidden).Select(skill => skill.Id).ToHashSet();
        var presets = CurrentPresets().Select(row =>
        {
            var (preset, definition) = row;
            var items = preset.Items.Select(item =>
            {
                var skill = skills.GetValueOrDefault(item.Id);
                return new { item.Id, item.Weight, title = skill?.Title ?? "Недоступная команда", keys = skill?.Keys ?? "",
                    available = active.Contains(item.Id) };
            }).ToArray();
            return new
            {
                preset.Id, preset.Title, items, builtin = definition != null,
                description = definition?.Description ?? "",
                modified = definition != null && (preset.Title != definition.Title || items.Any(item => item.Weight != 1) ||
                    !items.Select(item => item.Id).SequenceEqual(definition.Commands)),
                count = items.Count(item => item.available),
                sessionLengths = PresetRepetitionOptions.ToDictionary(
                    repetitions => repetitions,
                    repetitions => items.Where(item => item.available).Sum(item => RepetitionCount(repetitions, item.Weight))),
                needsSystem = items.Where(item => item.available).Any(item =>
                {
                    var skill = skills[item.Id];
                    return skill.Action is not ("layout" or "layout-back") &&
                        skill.Gesture?.Chords.Any(chord => chord.UsesSystem) == true;
                })
            };
        }).ToArray();
        return new { presets, selectedId };
    }

    private object SaveShortcutPreset(JsonElement message)
    {
        string id = Text(message, "id");
        string title = Bounded(Text(message, "title"), 80, "Введите название тренировки до 80 символов.");
        if (!message.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() > MaxPresetCommands)
            throw new ArgumentException($"В тренировке может быть до {MaxPresetCommands} команд.");

        var preset = new SavedShortcutPreset { Id = id.Length == 0 ? "preset/" + Guid.NewGuid().ToString("N") : id, Title = title };
        var seen = new HashSet<string>();
        foreach (var row in items.EnumerateArray())
        {
            string skillId = Text(row, "id");
            if (!seen.Add(skillId)) throw new ArgumentException("Каждая команда может входить в набор один раз.");
            if (!row.TryGetProperty("weight", out var weight) || weight.ValueKind != JsonValueKind.Number ||
                !weight.TryGetInt32(out int frequency) || frequency is < 1 or > 5)
                throw new ArgumentException("Укажите частоту от 1 до 5.");
            preset.Items.Add(new ShortcutPresetItem { Id = skillId, Weight = frequency });
        }

        UpdatePresetProfile(current =>
        {
            int index = current.ShortcutPresets.FindIndex(item => item.Id == preset.Id);
            if (id.Length > 0 && index < 0 && !ShortcutPresetDefaults.Any(item => item.Id == id))
                throw new ArgumentException("Тренировка не найдена.");
            var skills = PresetSkills(current);
            if (preset.Items.Any(item => !skills.ContainsKey(item.Id)))
                throw new ArgumentException("Одна из команд больше не доступна. Обновите набор.");
            if (index < 0) current.ShortcutPresets.Add(preset);
            else current.ShortcutPresets[index] = preset;
        });
        return ShortcutPresetSnapshot(preset.Id);
    }

    private object ClearShortcutPreset(string id, bool reset)
    {
        bool builtin = ShortcutPresetDefaults.Any(item => item.Id == id);
        if (reset != builtin || id.Length == 0)
            throw new ArgumentException(reset ? "Можно восстановить встроенную тренировку." : "Можно удалить личную тренировку.");
        UpdatePresetProfile(current =>
        {
            if (current.ShortcutPresets.RemoveAll(item => item.Id == id) == 0 && !reset)
                throw new ArgumentException("Тренировка не найдена.");
        });
        return ShortcutPresetSnapshot(reset ? id : "");
    }

    private void UpdatePresetProfile(Action<StudioProfile> update)
    {
        var previous = profile;
        Save(update);
        if (store.Error == null) return;
        profile = previous;
        throw new InvalidOperationException(store.Error);
    }

    private object StartShortcutPreset(JsonElement message, string id)
    {
        ReloadPresetProfile();
        var preset = CurrentPresets().Select(row => row.Preset).FirstOrDefault(row => row.Id == id);
        if (preset == null) throw new ArgumentException("Тренировка не найдена.");

        var skills = Skills().Where(skill => !skill.Hidden).ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var selection = preset.Items.Where(item => skills.ContainsKey(item.Id))
            .Select(item => (Skill: skills[item.Id], Weight: item.Weight)).ToArray();
        if (selection.Length == 0)
            throw new ArgumentException("Добавьте в тренировку хотя бы одну доступную команду.");
        var random = verifyInputs && message.TryGetProperty("seed", out _) ? new Random(Number(message, "seed")) : Random.Shared;
        int[] quota;
        if (!message.TryGetProperty("repetitions", out _) && message.TryGetProperty("limit", out _))
        {
            // Older clients send a total task count.
            quota = PresetQuotaForLimit(selection, Number(message, "limit"), random);
        }
        else
        {
            int repetitions = Number(message, "repetitions", DefaultPresetRepetitions);
            if (!PresetRepetitionOptions.Contains(repetitions))
                throw new ArgumentException("Выберите 4, 6 или 10 повторов каждой команды.");
            quota = selection.Select(item => RepetitionCount(repetitions, item.Weight)).ToArray();
        }
        string rotationScope = ReferenceEquals(random, Random.Shared) ? "shortcut-preset/" + preset.Id : null;
        var route = InterleavePreset(selection, quota, random, rotationScope);
        run = new ShortcutRun(route, 0, false, false, route.Length, () => profile.ShortcutHistory,
            random: random, preset: preset.Id, presetTitle: preset.Title, examMode: Flag(message, "examMode"));
        shortcutReplay = new ShortcutReplayRecord { Preset = preset.Id, Limit = run.Limit,
            Repetitions = Number(message, "repetitions", DefaultPresetRepetitions), ExamMode = run.ExamMode };
        run.PhysicalHands = Flag(message, "physicalHands");
        return ShortcutState();
    }

    private static int RepetitionCount(int repetitions, int weight) => repetitions + weight - 1;

    private static int[] PresetQuotaForLimit((Skill Skill, int Weight)[] selection, int requested, Random random)
    {
        int count = selection.Length;
        bool mixedWeights = selection.Any(item => item.Weight != selection[0].Weight);
        int minimum = mixedWeights ? Math.Min(MaxPresetCommands, count + Math.Max(2, count / 3)) : count;
        int length = Math.Clamp(requested, Math.Max(3, minimum), MaxPresetCommands);
        var order = Enumerable.Range(0, count).ToArray();
        random.Shuffle(order);
        var quota = Enumerable.Repeat(1, count).ToArray();
        int totalWeight = selection.Sum(item => item.Weight);
        for (int extra = count; extra < length; extra++)
        {
            int next = order.MaxBy(index => length * selection[index].Weight - quota[index] * totalWeight);
            quota[next]++;
        }
        return quota;
    }

    private static Skill[] InterleavePreset((Skill Skill, int Weight)[] selection, int[] quota, Random random, string rotationScope)
    {
        int length = quota.Sum();
        var order = Enumerable.Range(0, selection.Length).ToArray();
        var used = new int[selection.Length];
        var route = new Skill[length];
        int previous = -1;
        for (int step = 0; step < length; step++)
        {
            random.Shuffle(order);
            var candidates = order.Where(index => used[index] < quota[index]);
            if (step == 0 && rotationScope != null)
                candidates = PracticeSetRotation.PreferFresh(rotationScope, candidates.ToArray(), index => selection[index].Skill.Id);
            int next = candidates
                .MaxBy(index => ((step + 1) * quota[index] - used[index] * length, index != previous));
            route[step] = selection[next].Skill;
            if (step == 0 && rotationScope != null)
                PracticeSetRotation.Remember(rotationScope, route[step].Id);
            used[next]++;
            previous = next;
        }
        return route;
    }
}
