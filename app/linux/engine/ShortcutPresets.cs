using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TouchTypingStudio;

internal sealed partial class PracticeService
{
    private const int MaxPresetCommands = 60;
    private const int DefaultPresetLength = 100;
    private const int MinPresetLength = 50;
    private const int MaxPresetLength = 200;
    private const int PresetLengthStep = 10;
    private static readonly string[] PresetFrequencies = ["Редко", "Часто", "Очень часто"];
    private static int PresetFrequencyLevels => PresetFrequencies.Length;
    private static readonly string[] PresetGroupOrder =
    [
        "Редактирование", "VS Code", "Вкладки", "Окна и система", "Панель задач", "Терминал",
        "Проблемы с ⊞", "Модификаторы", "Отдельные клавиши", "Цифровой ряд", "Спецсимволы"
    ];
    private static object ShortcutPresetRules => new
        { capacity = MaxPresetCommands, frequencies = PresetFrequencies, groupOrder = PresetGroupOrder,
          categories = new[] { "VS Code", "Chrome", "Windows", "Терминал", "Общие" }, nameLimit = 80 };
    private const int DefaultPresetRepetitions = 6;
    private const string RecordedShortcutPrefix = "recorded/";
    private static readonly int[] PresetRepetitionOptions = [4, DefaultPresetRepetitions, 10];

    // VS Code default keybindings not already in the application's shortcut catalog.
    private static readonly Dictionary<string, string> CodePresetActions = new(StringComparer.Ordinal)
    {
        ["Ctrl+Shift+E"] = "Показать проводник или переключить фокус",
        ["Ctrl+L"] = "Выделить текущую строку",
        ["Ctrl+/"] = "Закомментировать или раскомментировать строку",
        ["Ctrl+`"] = "Показать или скрыть встроенный терминал",
        ["Ctrl+Q"] = "Быстро открыть представление"
    };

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

    private static bool ValidPresetLength(int length) =>
        length is >= MinPresetLength and <= MaxPresetLength && (length - MinPresetLength) % PresetLengthStep == 0;

    private int PresetLength => ValidPresetLength(profile.ShortcutPresetSessionLength)
        ? profile.ShortcutPresetSessionLength : DefaultPresetLength;

    // Keep the XML weight on its original 1–5 scale. This preserves existing
    // records and the legacy per-command repetition contract when downgrading.
    private static int PresetFrequency(int legacyWeight) => legacyWeight switch { <= 1 => 1, <= 3 => 2, _ => 3 };

    private object SaveShortcutPresetSettings(JsonElement message)
    {
        if (!message.TryGetProperty("sessionLength", out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out int length) || !ValidPresetLength(length))
            throw new ArgumentException($"Выберите от {MinPresetLength} до {MaxPresetLength} заданий с шагом {PresetLengthStep}.");
        UpdatePresetProfile(current => current.ShortcutPresetSessionLength = length);
        return ShortcutPresetSnapshot();
    }

    private object ShortcutPresetSnapshot(string selectedId = "")
    {
        var skills = PresetSkills(profile);
        var active = Skills().Where(skill => !skill.Hidden).ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var presets = CurrentPresets().Select(row =>
        {
            var (preset, definition) = row;
            bool editorContext = IsCodePreset(preset.Id, preset.Title);
            var items = preset.Items.Select(item =>
            {
                var skill = skills.GetValueOrDefault(item.Id);
                return new { item.Id, item.CustomTitle, customCategory = item.Category,
                    category = item.Category ?? skill?.Category ?? "Мои сочетания", group = skill?.Group ?? "Мои сочетания",
                    builtIn = skill?.BuiltIn ?? false, weight = PresetFrequency(item.Weight), legacyWeight = item.Weight,
                    title = skill == null ? "Недоступная команда" : PresetActionTitle(skill, editorContext, active.Values),
                    keys = skill?.Keys ?? "",
                    available = active.ContainsKey(item.Id) };
            }).ToArray();
            var selection = items.Where(item => item.available)
                .Select(item => (Skill: active[item.Id], Weight: item.legacyWeight)).ToArray();
            string signature = selection.Length > 0 ? PresetRecordSignature(selection) : null;
            var record = profile.ShortcutPresetBests.FirstOrDefault(best =>
                best.Preset == preset.Id && best.Signature == signature && best.Length == PresetLength);
            return new
            {
                preset.Id, preset.Title, items, builtin = definition != null,
                description = definition?.Description ?? "",
                modified = definition != null && (preset.Title != definition.Title ||
                    items.Any(item => item.weight != 1 || item.CustomTitle != null || item.customCategory != null) ||
                    !items.Select(item => item.Id).SequenceEqual(definition.Commands)),
                canRecall = Skill.RecallTogether(PresetSelection(preset, active).Select(item => item.Skill)),
                count = selection.Length, fixedLength = PresetLength,
                record = record == null ? null : new { record.Accuracy, record.Seconds },
                sessionLengths = PresetRepetitionOptions.ToDictionary(
                    repetitions => repetitions,
                    repetitions => selection.Sum(item => RepetitionCount(repetitions, item.Weight))),
                needsSystem = selection.Any(item => item.Skill.Action is not ("layout" or "layout-back") &&
                    item.Skill.Gesture?.Chords.Any(chord => chord.UsesSystem) == true)
            };
        }).ToArray();
        return new { presets, selectedId, sessionLength = PresetLength,
            minimumLength = MinPresetLength, maximumLength = MaxPresetLength, lengthStep = PresetLengthStep,
            defaultLength = DefaultPresetLength, frequencyLevels = PresetFrequencyLevels };
    }

    private object SaveShortcutPreset(JsonElement message)
    {
        string id = Text(message, "id");
        string title = Bounded(Text(message, "title"), 80, "Введите название тренировки до 80 символов.");
        if (!message.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() > MaxPresetCommands)
            throw new ArgumentException($"В тренировке может быть до {MaxPresetCommands} команд.");

        var recorded = ReadRecordedShortcutPresetCommands(message);
        bool newFrequency = Number(message, "frequencyLevels", 5) == PresetFrequencyLevels;
        int maxFrequency = newFrequency ? PresetFrequencyLevels : 5;
        var preset = new SavedShortcutPreset { Id = id.Length == 0 ? "preset/" + Guid.NewGuid().ToString("N") : id, Title = title };
        var seen = new HashSet<string>();
        var explicitTitles = new HashSet<ShortcutPresetItem>();
        var explicitCategories = new HashSet<ShortcutPresetItem>();
        foreach (var row in items.EnumerateArray())
        {
            string skillId = Text(row, "id");
            if (!seen.Add(skillId)) throw new ArgumentException("Каждая команда может входить в набор один раз.");
            if (!row.TryGetProperty("weight", out var weight) || weight.ValueKind != JsonValueKind.Number ||
                !weight.TryGetInt32(out int frequency) || frequency < 1 || frequency > maxFrequency)
                throw new ArgumentException($"Укажите частоту от 1 до {maxFrequency}.");
            string customTitle = null;
            bool titleSupplied = row.TryGetProperty("customTitle", out var suppliedTitle);
            if (titleSupplied)
            {
                if (suppliedTitle.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new ArgumentException("Введите название действия до 80 символов.");
                if (!string.IsNullOrWhiteSpace(suppliedTitle.GetString()))
                    customTitle = Bounded(suppliedTitle.GetString(), 80, "Введите название действия до 80 символов.");
            }
            var item = new ShortcutPresetItem { Id = skillId, Weight = newFrequency ? 2 * frequency - 1 : frequency,
                CustomTitle = customTitle };
            if (customTitle != null && !Skill.SafeCaption(customTitle))
                throw new ArgumentException("Опишите действие без названий клавиш и сочетаний.");
            if (titleSupplied) explicitTitles.Add(item);
            if (row.TryGetProperty("customCategory", out var category))
            {
                if (category.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new ArgumentException("Укажите категорию команды.");
                if (!string.IsNullOrWhiteSpace(category.GetString()))
                    item.Category = Bounded(category.GetString(), 50, "Введите категорию до 50 символов.");
                explicitCategories.Add(item);
            }
            preset.Items.Add(item);
        }

        UpdatePresetProfile(current =>
        {
            int index = current.ShortcutPresets.FindIndex(item => item.Id == preset.Id);
            if (id.Length > 0 && index < 0 && !ShortcutPresetDefaults.Any(item => item.Id == id))
                throw new ArgumentException("Тренировка не найдена.");
            var skills = PresetSkills(current);
            var added = ResolveRecordedShortcutPresetCommands(preset, skills, recorded);
            current.Shortcuts.AddRange(added);
            var previousIds = index < 0 ? new HashSet<string>() : current.ShortcutPresets[index].Items.Select(item => item.Id).ToHashSet();
            // Old unnamed recordings remain usable in ordinary practice. New members must have an action name.
            foreach (var item in preset.Items.Where(item => !previousIds.Contains(item.Id)))
            {
                if (skills.TryGetValue(item.Id, out var skill))
                {
                    string caption = item.CustomTitle ?? PresetActionTitle(skill, IsCodePreset(preset.Id, preset.Title), skills.Values);
                    if (!(skill with { Title = caption, Renamed = skill.Renamed || item.CustomTitle != null || caption != skill.Title }).CanRecall)
                        throw new ArgumentException("Укажите название действия для всех добавляемых сочетаний.");
                }
            }
            if (index < 0) current.ShortcutPresets.Add(preset);
            else
            {
                var previous = current.ShortcutPresets[index].Items.ToDictionary(item => item.Id);
                foreach (var item in preset.Items)
                {
                    if (!previous.TryGetValue(item.Id, out var saved)) continue;
                    if (newFrequency && PresetFrequency(saved.Weight) == PresetFrequency(item.Weight)) item.Weight = saved.Weight;
                    if (!explicitTitles.Contains(item)) item.CustomTitle = saved.CustomTitle;
                    if (!explicitCategories.Contains(item)) item.Category = saved.Category;
                }
                current.ShortcutPresets[index] = preset;
            }
        });
        return ShortcutPresetSnapshot(preset.Id);
    }

    private object InspectPresetShortcut(JsonElement message)
    {
        var gesture = Gesture.Parse(Text(message, "keys"));
        bool editorContext = IsCodePreset(Text(message, "preset"), Text(message, "title"));
        var (id, title) = RecognizePresetAction(gesture, editorContext, Skills());
        return new { keys = gesture.Label, id, title };
    }

    private static bool IsCodePreset(string id, string title) => id == "vscode" ||
        Regex.IsMatch(title, @"\b(?:VS\s*Code|Visual\s+Studio\s+Code)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private string PresetActionTitle(Skill skill, bool editorContext, IEnumerable<Skill> candidates)
    {
        if (skill.BuiltIn || skill.Keys.Length == 0 || skill.Title != skill.Keys) return skill.Title;
        var named = RecognizePresetAction(skill.Gesture, editorContext, candidates);
        return named.Title.Length > 0 ? named.Title : skill.Title;
    }

    private (string Id, string Title) RecognizePresetAction(Gesture gesture, bool editorContext, IEnumerable<Skill> skills)
    {
        var normalized = string.Join(" → ", gesture.Chords.Select(chord => string.Join("+", chord.Tokens.Select(KeyChord.Family))));
        if (editorContext && (normalized != "Ctrl+Q" || windows) && CodePresetActions.TryGetValue(normalized, out string editorAction))
            return ("", editorAction);

        var candidates = skills.Where(skill => !skill.Hidden && skill.Keys.Length > 0 && (skill.BuiltIn || skill.Title != skill.Keys));
        var matches = candidates.Where(skill =>
        {
            var chords = skill.Gesture.Chords;
            return chords.Length == gesture.Chords.Length && chords.Zip(gesture.Chords).All(pair =>
                pair.First.Trigger == pair.Second.Trigger && pair.First.Modifiers.Length == pair.Second.Modifiers.Length &&
                pair.First.Modifiers.Zip(pair.Second.Modifiers).All(keys => KeyChord.Fits(keys.First, keys.Second)));
        }).ToArray();
        if (editorContext && matches.Any(skill => skill.Group == "VS Code"))
            matches = matches.Where(skill => skill.Group == "VS Code").ToArray();
        var exact = matches.Where(skill => skill.Keys == gesture.Label).ToArray();
        if (exact.Length > 0) matches = exact;
        if (matches.Length == 0 || matches.Any(skill => skill.Title != matches[0].Title)) return ("", "");
        var match = matches[0];
        // A generic catalog command supplies a name while the recording retains its exact keys.
        return (match.Keys == gesture.Label ? match.Id : "", match.Title);
    }

    private static Dictionary<string, (string Keys, string Title, string Category)> ReadRecordedShortcutPresetCommands(JsonElement message)
    {
        var commands = new Dictionary<string, (string Keys, string Title, string Category)>(StringComparer.Ordinal);
        if (!message.TryGetProperty("recorded", out var recorded)) return commands;
        if (recorded.ValueKind != JsonValueKind.Array || recorded.GetArrayLength() > MaxPresetCommands)
            throw new ArgumentException($"Можно записать до {MaxPresetCommands} команд.");
        foreach (var row in recorded.EnumerateArray())
        {
            string id = Text(row, "id");
            string keys = Gesture.Parse(Text(row, "keys")).Label;
            string title = Text(row, "title");
            if (!string.IsNullOrWhiteSpace(title)) title = Bounded(title, 80, "Введите название до 80 символов.");
            string category = Text(row, "category");
            if (!string.IsNullOrWhiteSpace(category)) category = Bounded(category, 50, "Введите категорию до 50 символов.");
            if (!id.StartsWith(RecordedShortcutPrefix, StringComparison.Ordinal) ||
                id.Length == RecordedShortcutPrefix.Length || id.Length > 80 ||
                !commands.TryAdd(id, (keys, title, category)))
                throw new ArgumentException("Не удалось распознать записанные команды. Запишите их снова.");
        }
        return commands;
    }

    private static List<SavedShortcut> ResolveRecordedShortcutPresetCommands(SavedShortcutPreset preset,
        Dictionary<string, Skill> skills, Dictionary<string, (string Keys, string Title, string Category)> recorded)
    {
        var added = new List<SavedShortcut>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in preset.Items)
        {
            if (recorded.TryGetValue(item.Id, out var command))
            {
                // Reuse a catalog command only when no new semantic identity was supplied.
                // A gesture is not an identity: two applications can bind it differently.
                var existing = skills.Values.Where(skill => !skill.Hidden && skill.Keys == command.Keys && skill.CanRecall).ToArray();
                string title = item.CustomTitle ?? command.Title;
                string category = item.Category ?? command.Category;
                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(category) && existing.Length == 1)
                    item.Id = existing[0].Id;
                else
                {
                    title = Bounded(title, 80, "Укажите название действия для записанного сочетания (до 80 символов).");
                    if (!Skill.SafeCaption(title)) throw new ArgumentException("Опишите действие без названий клавиш и сочетаний.");
                    category = Bounded(string.IsNullOrWhiteSpace(category) ? "Мои сочетания" : category, 50,
                        "Введите категорию до 50 символов.");
                    item.Id = "own/" + Guid.NewGuid().ToString("N");
                    added.Add(new SavedShortcut { Id = item.Id, Title = title, Group = category, Gesture = command.Keys });
                }
            }
            else if (!skills.ContainsKey(item.Id))
                throw new ArgumentException("Одна из команд больше не доступна. Обновите набор.");

            if (!seen.Add(item.Id)) throw new ArgumentException("Каждая команда может входить в набор один раз.");
        }
        return added;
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
            if (!reset) current.ShortcutPresetBests.RemoveAll(item => item.Preset == id);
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

    private (Skill Skill, int Weight)[] PresetSelection(SavedShortcutPreset preset, Dictionary<string, Skill> skills)
    {
        bool editorContext = IsCodePreset(preset.Id, preset.Title);
        return preset.Items.Where(item => skills.ContainsKey(item.Id))
            .Select(item =>
            {
                var skill = skills[item.Id];
                string title = item.CustomTitle ?? PresetActionTitle(skill, editorContext, skills.Values);
                return (Skill: skill with { Title = title, Renamed = skill.Renamed || title != skill.Title || item.CustomTitle != null,
                    CategoryOverride = item.Category ?? skill.CategoryOverride }, Weight: item.Weight);
            }).ToArray();
    }

    private object StartShortcutPreset(JsonElement message, string id)
    {
        ReloadPresetProfile();
        var preset = CurrentPresets().Select(row => row.Preset).FirstOrDefault(row => row.Id == id);
        if (preset == null) throw new ArgumentException("Тренировка не найдена.");

        var skills = Skills().Where(skill => !skill.Hidden).ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var selection = PresetSelection(preset, skills);
        if (selection.Length == 0)
            throw new ArgumentException("Добавьте в тренировку хотя бы одну доступную команду.");
        if (Flag(message, "namesOnly") && !Skill.RecallTogether(selection.Select(item => item.Skill)))
            throw new ArgumentException("Укажите различимые названия действий для разных сочетаний в наборе.");
        var random = verifyInputs && message.TryGetProperty("seed", out _) ? new Random(Number(message, "seed")) : Random.Shared;
        bool fixedLength = Flag(message, "fixedLength");
        string rotationScope = ReferenceEquals(random, Random.Shared) ? "shortcut-preset/" + preset.Id : null;
        Skill[] route;
        if (fixedLength)
        {
            int requested = Number(message, "limit");
            int length = ValidPresetLength(requested) ? requested : PresetLength;
            var frequencies = selection.Select(item => (item.Skill, Weight: PresetFrequency(item.Weight))).ToArray();
            route = DrawPresetRoute(frequencies, length, random, rotationScope);
        }
        else if (!message.TryGetProperty("repetitions", out _) && message.TryGetProperty("limit", out _))
        {
            // Older clients send a total task count.
            int[] quota = LegacyPresetQuota(selection, Number(message, "limit"), random);
            route = InterleaveLegacyPreset(selection, quota, random, rotationScope);
        }
        else
        {
            int repetitions = Number(message, "repetitions", DefaultPresetRepetitions);
            if (!PresetRepetitionOptions.Contains(repetitions))
                throw new ArgumentException("Выберите 4, 6 или 10 повторов каждой команды.");
            int[] quota = selection.Select(item => RepetitionCount(repetitions, item.Weight)).ToArray();
            route = InterleaveLegacyPreset(selection, quota, random, rotationScope);
        }
        run = new ShortcutRun(route, 0, false, false, route.Length, () => profile.ShortcutHistory,
            random: random, preset: preset.Id, presetTitle: preset.Title, examMode: Flag(message, "examMode"),
            presetRecordSignature: fixedLength ? PresetRecordSignature(selection) : null);
        shortcutReplay = new ShortcutReplayRecord { Preset = preset.Id, Limit = run.Limit,
            Repetitions = fixedLength ? 0 : Number(message, "repetitions", DefaultPresetRepetitions),
            ExamMode = run.ExamMode, FixedLength = fixedLength, NamesOnly = Flag(message, "namesOnly") };
        run.NamesOnly = Flag(message, "namesOnly");
        run.PhysicalHands = Flag(message, "physicalHands");
        return ShortcutState();
    }

    private string PresetRecordSignature((Skill Skill, int Weight)[] selection)
    {
        var items = selection.OrderBy(item => item.Skill.Id, StringComparer.Ordinal)
            .Select(item => new { item.Skill.Id, item.Skill.Keys, item.Skill.Fingers, item.Weight });
        var content = JsonSerializer.SerializeToUtf8Bytes(new { windows, layout, items });
        return Convert.ToHexString(SHA256.HashData(content));
    }

    private void SaveShortcutPresetRecord(StudioProfile current)
    {
        if (run is not { Finished: true, ExamMode: false, PresetRecordSignature: string signature } ||
            run.Solved != run.Limit || run.Attempts.Any(attempt => attempt.IsSubstitute)) return;
        if (run.Preset.StartsWith("preset/", StringComparison.Ordinal) &&
            !current.ShortcutPresets.Any(preset => preset.Id == run.Preset)) return;

        var previous = current.ShortcutPresetBests.FirstOrDefault(item =>
            item.Preset == run.Preset && item.Signature == signature && item.Length == run.Limit);
        double accuracy = ShortcutScore.AccuracyOf(run.Attempts);
        int seconds = run.Seconds;
        if (previous != null && (previous.Accuracy > accuracy || previous.Accuracy == accuracy && previous.Seconds <= seconds))
            return;
        if (previous != null) current.ShortcutPresetBests.Remove(previous);
        current.ShortcutPresetBests.Add(new ShortcutPresetBest
        {
            Preset = run.Preset, Signature = signature, Length = run.Limit,
            Accuracy = accuracy, Seconds = seconds, Date = run.Attempts[^1].Date
        });
        if (current.ShortcutPresetBests.Count > 200)
            current.ShortcutPresetBests = current.ShortcutPresetBests.OrderByDescending(item => item.Date).Take(200).ToList();
    }

    private static int RepetitionCount(int repetitions, int weight) => repetitions + weight - 1;

    private static int[] LegacyPresetQuota((Skill Skill, int Weight)[] selection, int requested, Random random)
    {
        int count = selection.Length;
        bool mixedWeights = selection.Any(item => item.Weight != selection[0].Weight);
        int minimum = mixedWeights ? Math.Min(MaxPresetCommands, count + Math.Max(2, count / 3)) : count;
        int length = Math.Clamp(requested, Math.Max(3, minimum), MaxPresetCommands);
        return DistributePresetQuota(selection, length, random);
    }

    private static int[] DistributePresetQuota((Skill Skill, int Weight)[] selection, int length, Random random)
    {
        int count = selection.Length;
        if (length < count)
        {
            // Sample without replacement when the deck is larger than the run.
            // Every command is eligible and a higher weight improves its chance.
            var selected = Enumerable.Range(0, count)
                .OrderBy(index => -Math.Log(1 - random.NextDouble()) / selection[index].Weight)
                .Take(length).ToHashSet();
            return Enumerable.Range(0, count).Select(index => selected.Contains(index) ? 1 : 0).ToArray();
        }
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

    internal static Skill[] DrawPresetRoute((Skill Skill, int Weight)[] selection, int length,
        Random random, string rotationScope = null)
    {
        int[] remaining = DistributePresetQuota(selection, length, random);
        int[] indices = Enumerable.Range(0, selection.Length).ToArray();
        var route = new Skill[length];
        int previous = -1;
        for (int step = 0; step < route.Length; step++)
        {
            int left = route.Length - step;
            int[] pool = indices.Where(index => remaining[index] > 0).ToArray();
            if (previous >= 0 && 2 * remaining[previous] <= left)
                pool = pool.Where(index => index != previous).ToArray();

            // A balanced deck can always avoid repeats if its one dominant
            // command is placed when an odd-length suffix leaves no slack.
            int dominant = pool.FirstOrDefault(index => 2 * remaining[index] == left + 1, -1);
            int next;
            if (dominant >= 0) next = dominant;
            else
            {
                if (step == 0 && rotationScope != null)
                    pool = PracticeSetRotation.PreferFresh(rotationScope, pool, index => selection[index].Skill.Id);
                int ticket = random.Next(pool.Sum(index => remaining[index]));
                next = pool[0];
                foreach (int candidate in pool)
                {
                    ticket -= remaining[candidate];
                    if (ticket >= 0) continue;
                    next = candidate;
                    break;
                }
            }
            route[step] = selection[next].Skill;
            if (step == 0 && rotationScope != null)
                PracticeSetRotation.Remember(rotationScope, route[step].Id);
            remaining[next]--;
            previous = next;
        }
        return route;
    }

    private static Skill[] InterleaveLegacyPreset((Skill Skill, int Weight)[] selection, int[] quota,
        Random random, string rotationScope)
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
            int next = candidates.MaxBy(index =>
                ((step + 1) * quota[index] - used[index] * length, index != previous));
            route[step] = selection[next].Skill;
            if (step == 0 && rotationScope != null)
                PracticeSetRotation.Remember(rotationScope, route[step].Id);
            used[next]++;
            previous = next;
        }
        return route;
    }
}
