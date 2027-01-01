using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

internal sealed record Skill(string Id, string Group, string Title, string Keys, int Tier = 0,
    string Action = "keys", string Note = "", string Character = "", string Fingers = "", bool BuiltIn = true,
    bool Hidden = false)
{
    public bool Renamed { get; init; }
    public string CategoryOverride { get; init; }
    public string Category => CategoryOverride ?? CategoryFor(Group);
    internal static string CategoryFor(string group) => group switch
    {
        "VS Code" => "VS Code",
        "Вкладки" or "Браузер" or "Chrome" => "Chrome",
        "Окна и система" or "Панель задач" or "Проблемы с ⊞" or "Windows" => "Windows",
        "Терминал" => "Терминал",
        _ => group ?? "Мои сочетания"
    };
    internal static bool SafeCaption(string title) =>
        !Gesture.TryParse(title, out _) &&
        !System.Text.RegularExpressions.Regex.IsMatch(title,
            @"(?i)(?:\b[lr]?(?:ctrl|control|shift|alt|super|win|cmd|esc|del|print|enter|tab|space|шифт|альт|контрол|пробел|ввод|F(?:[1-9]|1[0-9]|2[0-4]))\b|[⊞⌘⌥⇧↑↓←→])");
    public bool CanRecall => (Keys.Length > 0 || Action == "reboot") && !string.IsNullOrWhiteSpace(Title) &&
        (BuiltIn && !Renamed || SafeCaption(Title));

    internal static bool RecallTogether(IEnumerable<Skill> skills)
    {
        var list = skills.ToArray();
        return list.Length > 0 && list.All(skill => skill.CanRecall) &&
            list.GroupBy(skill => (skill.Category.Trim().ToUpperInvariant(),
                ShortcutRun.ActionPrompt(skill).Trim().ToUpperInvariant()))
                .All(group => group.Select(skill => skill.Keys).Distinct(StringComparer.Ordinal).Count() == 1);
    }

    internal Gesture Gesture => Keys.Length == 0 ? null : Gesture.Parse(Keys);
}

internal sealed record GuideKey(string Token, string Key, int Finger);

internal static class ShortcutCatalog
{
    internal const string Terminal = "Терминал";
    internal const string Super = "Проблемы с ⊞";
    internal const string Tabs = "Вкладки";
    internal const string Desktop = "Окна и система";
    internal const string Modifiers = "Модификаторы";
    internal const string Digits = "Цифровой ряд";
    internal const string Symbols = "Спецсимволы";

    internal static Skill[] All(StudioProfile profile, string layout, string forward, string backward)
    {
        var builtins = new List<Skill>
        {
            new("edit-copy", "Редактирование", "Скопировать выделение", "Ctrl+C", Action: "copy"),
            new("edit-paste", "Редактирование", "Вставить из буфера", "Ctrl+V", Action: "paste"),
            new("edit-cut", "Редактирование", "Вырезать выделение", "Ctrl+X", Action: "cut"),
            new("edit-undo", "Редактирование", "Отменить последнее изменение", "Ctrl+Z", Action: "undo"),
            new("code-new", "VS Code", "Создать новую вкладку с файлом", "Ctrl+N"),
            new("code-open", "VS Code", "Открыть файл с диска", "Ctrl+O"),
            new("code-quick-open", "VS Code", "Быстро перейти к файлу", "Ctrl+P"),
            new("code-palette", "VS Code", "Открыть палитру команд", "Ctrl+Shift+P"),
            new("code-help", "VS Code", "Открыть палитру клавишей F1", "F1"),
            new("code-rename", "VS Code", "Переименовать символ", "F2"),
            new("code-find-next", "VS Code", "Найти следующее совпадение в тексте", "F3"),
            new("code-chord", "VS Code", "Начать двухшаговую команду", "Ctrl+K", Note: "Ctrl+K — первый шаг многих команд VS Code."),
            new("code-open-folder", "VS Code", "Открыть папку проекта", "Ctrl+K → Ctrl+O", 1),
            new("code-sidebar", "VS Code", "Переключить правую боковую панель", "Ctrl+Alt+B", 1),
            new("code-panel", "VS Code", "Показать или скрыть нижнюю панель", "Ctrl+J"),
            new("code-symbol", "VS Code", "Перейти к символу в проекте", "Ctrl+T"),
            new("chord-alt-j", "Отдельные клавиши", "Отработать сочетание с J", "Ctrl+Alt+J", 1),
            new("window-down", Desktop, "Восстановить развёрнутое окно", "Super+Down", 1),
            new("window-left", Desktop, "Закрепить окно слева", "Super+Left", 1),
            new("window-right", Desktop, "Закрепить окно справа", "Super+Right", 1),
            new("window-layout", Desktop, "Нажать Win + Пробел", "Super+Space", 1, Note: "Привязка смены языка в Windows. Здесь проверяется сочетание."),
            new("window-switch", Desktop, "Переключиться на предыдущее окно", "Alt+Tab", 1, "window-switch"),
            new("terminal-paste", Terminal, "Вставить в терминал", "Ctrl+Shift+V", 0, "paste",
                "Удерживайте Ctrl и Shift и нажмите физическую V (М). Для повтора можно отпускать только V."),
            new("terminal-copy", Terminal, "Скопировать из терминала", "Ctrl+Shift+C", 0, "copy"),
            new("terminal-cut", Terminal, "Вырезать выделение", "Ctrl+Shift+X", 0, "cut", "Работает в учебной сцене."),
            new("terminal-right-paste", Terminal, "Вставить правым Ctrl", "RCtrl+Shift+V", 1, "paste"),
            new("terminal-right-copy", Terminal, "Скопировать правым Ctrl", "RCtrl+Shift+C", 1, "copy"),
            new("terminal-right-cut", Terminal, "Вырезать правым Ctrl", "RCtrl+Shift+X", 1, "cut"),
            new("terminal-transfer", Terminal, "Перенести строку", "Ctrl+Shift+X → Ctrl+Shift+V", 2, "transfer"),
            new("super-left", Super, "Нащупать ⊞ слева", "LSuper", 0, "keys",
                "Отличайте ⊞ от Alt и Z по положению в нижнем ряду. Попробуйте разные пальцы и сохраните удобный вариант."),
            new("layout-forward", Super, "Сменить раскладку", forward, 0, "layout",
                "Дважды нажмите физическую A: до и после системного переключения. Тренажёр сравнит символы."),
            new("layout-back", Super, "Сменить раскладку назад", backward, 1, "layout-back",
                "Начните с физической A, переключите раскладку и снова нажмите A. Набор останется в приложении."),
            new("ctrl-right", Modifiers, "Правый Ctrl", "RCtrl", 0, "keys",
                "Попробуйте правый мизинец или безымянный. В личной копии можно выбрать палец."),
            new("ctrl-left", Modifiers, "Левый Ctrl", "LCtrl", 0, "keys"),
            new("shift-left", Modifiers, "Левый Shift", "LShift", 0, "keys"),
            new("shift-right", Modifiers, "Правый Shift", "RShift", 0, "keys"),
            new("alt-left", Modifiers, "Левый Alt", "LAlt", 0, "keys"),
            new("alt-right", Modifiers, "Правый Alt", "RAlt", 0, "keys", "На некоторых раскладках обозначается AltGr."),
            new("modifiers-pair", Modifiers, "Удержать два модификатора", "RCtrl+LShift", 1, "keys"),
            new("tab-new", Tabs, "Открыть вкладку", "Ctrl+T", 0, "tab-new"),
            new("tab-close", Tabs, "Закрыть вкладку", "Ctrl+W", 0, "tab-close"),
            new("tab-next", Tabs, "Следующая вкладка", "Ctrl+Tab", 0, "tab-next"),
            new("tab-prev", Tabs, "Предыдущая вкладка", "Ctrl+Shift+Tab", 1, "tab-prev"),
            new("tab-cycle", Tabs, "Открыть вкладку и вернуться", "Ctrl+T → Ctrl+Shift+Tab", 2, "tab-cycle"),
            new("browser-address", "Браузер", "Выделить адрес страницы", "Ctrl+L"),
            new("browser-restore-tab", "Браузер", "Восстановить закрытую вкладку", "Ctrl+Shift+T", 1, "tab-restore"),
            new("browser-find", "Браузер", "Открыть поиск на странице", "Ctrl+F"),
            new("browser-reload", "Браузер", "Обновить страницу", "Ctrl+R"),
            new("window-close", Desktop, "Закрыть учебное окно", "Alt+F4", 1, "window-close",
                "Если F4 управляет яркостью или звуком, используйте Fn + F4."),
            new("window-max", Desktop, "Развернуть учебное окно", "Super+Up", 1, "window-max"),
            new("window-full", Desktop, "Полноэкранный режим", "F11", 0, "window-full",
                "Если F11 выполняет мультимедийное действие, используйте Fn + F11."),
            new Skill("terminal-open", Desktop, "Открыть учебный терминал", "Ctrl+Alt+T", 1, "terminal-open") { CategoryOverride = Terminal },
            new("screenshot", Desktop, "Сделать учебный снимок", "Print", 1, "screenshot",
                "Print может называться PrtSc. На части ноутбуков требуется Fn."),
            new("screenshot-copy", Desktop, "Снимок и буфер обмена", "Print → Ctrl+C", 2, "screenshot-copy",
                "Захватите учебную область и скопируйте изображение. Тренажёр сверит свежий снимок в учебном буфере."),
            new("reboot", Desktop, "Ввести команду reboot", "", 1, "reboot",
                "Наберите reboot и нажмите Enter в учебной консоли.")
        };
        foreach (char digit in "1234567890")
            builtins.Add(new($"dock-{digit}", "Панель задач",
                $"Перейти к приложению №{(digit == '0' ? "10" : digit.ToString())}", $"Super+{digit}",
                Note: "Позиция приложения на панели задач Windows. Win + 0 соответствует десятой позиции."));
        foreach (var (key, title) in new[] { ("Up", "Стрелка вверх"), ("Down", "Стрелка вниз"),
            ("Left", "Стрелка влево"), ("Right", "Стрелка вправо"), ("Space", "Пробел"), ("J", "Клавиша J"), ("T", "Клавиша T") })
            builtins.Add(new($"key-{key.ToLowerInvariant()}", "Отдельные клавиши", title, key));
        string digitOrder = "3478562910";
        foreach (char digit in digitOrder)
            builtins.Add(new($"digit-{digit}", Digits, $"Цифра {digit}", digit.ToString(), 0, "digit"));
        foreach (string digits in new[] { "40", "93", "26", "15", "87", "907", "382", "145", "0692", "3758" })
            builtins.Add(new($"digits-{digits}", Digits, $"Число {digits}", string.Join(" → ", digits.Select(c => c.ToString())),
                digits.Length == 2 ? 1 : 2, "digits"));

        string desired = layout == "RU" ? "!\"№;%:?*()-_+=/\\,." : "!@#$%^&*()-_+=[]{}/\\|:;\"',.<>?`~";
        for (int index = 0; index < desired.Length; index++)
        {
            char item = desired[index];
            var hint = TypingKeyboard.Hint(item, layout == "RU" ? Layout.Russian : Layout.English);
            if (hint == null || CodeText.LanguageName(hint.Layout) != layout) continue;
            string keys = KeyName(hint.Cap);
            if (hint.Modifier != LinuxKey.None) keys = "Shift+" + keys;
            builtins.Add(new($"symbol-{layout}-{(int)item}", Symbols, item.ToString(), keys, index < 12 ? 0 : 1,
                "symbol", $"Печатайте в раскладке {layout}.", item.ToString()));
        }

        var saved = profile.Shortcuts.ToDictionary(item => item.Id, StringComparer.Ordinal);
        return builtins.Select(skill => saved.TryGetValue(skill.Id, out var item) ? skill with {
                Hidden = item.Hidden, Renamed = !string.IsNullOrWhiteSpace(item.Title),
                Title = string.IsNullOrWhiteSpace(item.Title) ? skill.Title : item.Title
            } : skill)
            .Concat(profile.Shortcuts.Where(item => item.Id.StartsWith("own/"))
                .Select(item => new Skill(item.Id, item.Group, item.Title, item.Gesture, Fingers: item.Fingers,
                    BuiltIn: false, Hidden: item.Hidden))).ToArray();
    }

    internal static string KeyName(Cap cap) => cap.PhysicalName;

    // Keep authored sides, while presenting a concrete, physically available
    // example for unsided modifiers. Either thumb can type Space; many laptops
    // have a single Super key, so those keys have no mandatory opposite side.
    internal static KeyChord PracticeChord(KeyChord chord, bool rightAltAvailable, Dictionary<string, int> overrides = null,
        bool paired = true)
    {
        if (chord.Modifiers.Length == 0 || chord.Trigger == null && chord.Modifiers.Length == 1) return chord;
        bool left = chord.Trigger != null && LeftHand(Finger(chord.Trigger));
        string Choose(string token)
        {
            if (!KeyChord.Families.Contains(token)) return token;
            string preferred = token == "Super" || token == "Alt" && !rightAltAvailable ? "L" :
                left && chord.Trigger != "Space" ? "R" : "L";
            if (token == "Shift" && !paired && chord.Trigger is ("C" or "V" or "X") &&
                chord.Modifiers.Any(m => KeyChord.Family(m) == "Ctrl")) preferred = "L";
            if (overrides != null && overrides.ContainsKey("L" + token) != overrides.ContainsKey("R" + token))
                preferred = overrides.ContainsKey("L" + token) || token == "Alt" && !rightAltAvailable ? "L" : "R";
            return preferred + token;
        }
        var sides = chord.Modifiers.Select(Choose).ToArray();
        if (chord.Trigger == null && sides.All(k => k[0] == sides[0][0]))
        {
            // Anchor one modifier on its chosen side. Move another generic
            // modifier when both sides exist and no personal side was set.
            int movable = Array.FindLastIndex(chord.Modifiers, token =>
                (token is "Ctrl" or "Shift" || token == "Alt" && rightAltAvailable) &&
                (overrides == null || overrides.ContainsKey("L" + token) == overrides.ContainsKey("R" + token)));
            if (movable >= 0) sides[movable] = (sides[0][0] == 'L' ? "R" : "L") + chord.Modifiers[movable];
        }
        return new KeyChord(sides, chord.Trigger);
    }

    internal static bool FitsPracticeModifiers(KeyChord chord, IEnumerable<string> held, bool rightAltAvailable,
        Dictionary<string, int> overrides = null, bool paired = true)
    {
        var modifiers = held.Where(KeyChord.IsModifier).ToArray();
        if (!chord.FitsModifiers(modifiers)) return false;
        if (modifiers.Length == 0 || chord.Trigger == null && modifiers.Length == 1) return true;
        if (!rightAltAvailable && modifiers.Contains("RAlt")) return false;
        if (chord.Trigger == "Space") return true;
        if (chord.Trigger == null)
        {
            if (modifiers.Any(m => m[0] != modifiers[0][0])) return true;
        }
        else if (modifiers.Any(m => (m[0] == 'L') != LeftHand(Finger(chord.Trigger)))) return true;
        var recommended = PracticeChord(chord, rightAltAvailable, overrides, paired);
        return recommended.FitsModifiers(modifiers);
    }

    internal static string SideHint(KeyChord practiceChord)
    {
        string[] sides = practiceChord.Modifiers.Where(KeyChord.IsModifier)
            .Select(k => (k[0] == 'L' ? "левый " : "правый ") + KeyChord.Family(k)).ToArray();
        if (sides.Length == 0) return "";
        return "Нажмите " + string.Join(" + ", sides.Append(practiceChord.Trigger).Where(k => k != null)) + ".";
    }

    // Choose fingers for the entire chord together. The authored token and
    // its visible physical key are separate so a saved gesture stays portable.
    internal static GuideKey[] Guide(KeyChord chord, Dictionary<string, int> overrides, bool paired, bool rightAltAvailable, bool physicalHands = false)
    {
        overrides ??= [];
        var tokens = chord.Tokens.ToArray();
        int triggerFinger = chord.Trigger == null ? 3 : overrides.GetValueOrDefault(chord.Trigger, Finger(chord.Trigger));
        bool onRight = PairOnRight(chord, overrides, paired);
        var physical = physicalHands ? PracticeChord(chord, rightAltAvailable, overrides, paired) : chord;
        var choices = tokens.Select(token => Options(token).ToArray()).ToArray();
        var chosen = new GuideKey[tokens.Length];
        GuideKey[] winner = null;
        int best = int.MaxValue;
        // First reserve the main key's normal typing finger, then choose fingers
        // and sides for modifiers. A fallback finger is only needed on conflict.
        int[] order = chord.Trigger == null ? Enumerable.Range(0, tokens.Length).ToArray() :
            [tokens.Length - 1, .. Enumerable.Range(0, tokens.Length - 1)];
        Pick(0, 0, 0);
        return winner;

        void Pick(int at, int used, int cost)
        {
            if (cost >= best) return;
            if (at == order.Length) { best = cost; winner = (GuideKey[])chosen.Clone(); return; }
            int slot = order[at];
            foreach (var (key, finger, penalty) in choices[slot])
            {
                int bit = finger < 0 ? 0 : (1 << finger);
                if ((used & bit) != 0) continue;
                chosen[slot] = new(tokens[slot], key, finger);
                Pick(at + 1, used | bit, cost + penalty);
            }
        }

        IEnumerable<(string Key, int Finger, int Cost)> Options(string token)
        {
            string[] sides;
            int modifierIndex = Array.IndexOf(chord.Modifiers, token);
            if (modifierIndex >= 0 && KeyChord.IsModifier(physical.Modifiers[modifierIndex]))
                sides = [physical.Modifiers[modifierIndex]];
            else if (!KeyChord.Families.Contains(token)) sides = [token];
            else
            {
                sides = KeyChord.ModifierFamilies.Where(pair => pair.Value == token &&
                    (pair.Key != "RAlt" || rightAltAvailable)).Select(pair => pair.Key).ToArray();
                string preferred = token switch
                {
                    "Ctrl" when triggerFinger == 0 || chord.Modifiers.Any(item => KeyChord.Family(item) == "Shift") && LeftHand(triggerFinger) => "RCtrl",
                    "Alt" when rightAltAvailable && chord.Trigger != null && LeftHand(triggerFinger) => "RAlt",
                    "Shift" when chord.Modifiers.Any(item => KeyChord.Family(item) == "Ctrl") && LeftHand(triggerFinger) => onRight ? "RShift" : "LShift",
                    "Shift" => LeftHand(triggerFinger) ? "RShift" : "LShift",
                    _ => sides[0]
                };
                // A custom side remains explicit whenever it is physically possible.
                if (sides.Count(overrides.ContainsKey) == 1) preferred = sides.Single(overrides.ContainsKey);
                sides = sides.OrderBy(side => side == preferred ? 0 : 1).ToArray();
                if (token == "Super" && sides[0] != "RSuper") sides = [sides[0]];
            }
            int sidePenalty = 0;
            foreach (string key in sides)
            {
                int primary = key == "RCtrl" && onRight ? 6 : Finger(key);
                // Space has no fixed side. Use the free hand for the thumb
                // when the entire modifier group is on the left.
                if (key == "Space" && physical.Modifiers.Length > 0 && physical.Modifiers.All(m => m[0] == 'L'))
                    primary = 9;
                int[] alternate = key switch {
                    "LCtrl" or "LShift" => [0, 1, 2], "RCtrl" or "RShift" => [7, 6, 5],
                    "LSuper" => [8, 1, 0], "RSuper" => [7, 9, 6], "Space" => [8, 9], _ => [primary]
                };
                int[] fingers = [overrides.GetValueOrDefault(key, primary), primary, .. alternate];
                int fingerPenalty = 0;
                foreach (int finger in fingers.Distinct())
                {
                    if (KeyChord.Family(key) != "Alt" || finger == primary)
                        yield return (key, finger, sidePenalty + fingerPenalty);
                    fingerPenalty += overrides.ContainsKey(key) ? 10 : 3;
                }
                sidePenalty += 2;
            }
            // An overconstrained custom chord may still be rehearsed, but it
            // must not display two assignments for an impossible finger.
            yield return (sides[0], -1, chord.Trigger == token ? 2000 : 1000);
        }
    }

    private static bool LeftHand(int finger) => finger < 4 || finger == 8;
    internal static string AltGuideNote(KeyChord chord, string rightAltMode) =>
        rightAltMode == "alt" || !chord.Modifiers.Any(token => KeyChord.Family(token) == "Alt") ? "" :
        chord.Modifiers.Contains("RAlt") ? chord.Trigger == null ?
            "Здесь проверяется только физическое положение. Правый Alt может быть подписан AltGr." :
            "Правый Alt не подтверждён как обычный Alt. Для этого сочетания выберите раскладку с обычным правым Alt." :
        chord.Modifiers.Contains("Alt") ? rightAltMode == "altgr" ?
            "Справа AltGr: он вводит дополнительные символы, а не заменяет Alt. Для команды используйте левый Alt." :
            "Роль правого Alt в этой раскладке не подтверждена. Для команды используйте левый Alt." : "";

    internal static bool PairOnRight(KeyChord chord, Dictionary<string, int> overrides, bool paired) =>
        paired && chord.Trigger is ("C" or "V" or "X") && chord.Modifiers.Contains("Shift") &&
        chord.Modifiers.Any(token => token == "RCtrl" || token == "Ctrl" && !overrides.ContainsKey("LCtrl")) &&
        !overrides.ContainsKey("LShift");

    internal static int Finger(string key)
    {
        if (key == "RSuper") return 7;
        if (key is "LSuper" or "LAlt" or "Space") return 8;
        if (key == "RAlt") return 9;
        var cap = TypingKeyboard.Rows.SelectMany(row => row).FirstOrDefault(candidate => KeyName(candidate) == key);
        if (cap != null) return cap.Finger;
        return key switch
        {
            "Esc" or "F1" or "Tab" or "CapsLock" => 0,
            "F2" => 1,
            "F3" => 2,
            "F4" or "F5" or "F6" => 3,
            "F7" or "F8" => 4,
            "F9" => 5,
            "F10" => 6,
            _ => 7
        };
    }
}
