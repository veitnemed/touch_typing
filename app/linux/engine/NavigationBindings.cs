using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace TouchTypingStudio;

internal static class NavigationBindings
{
    private static readonly (string Id, string Name, string Label, string Event)[] Defaults =
    [
        ("up", "Вверх", "Caps + I", "Up"),
        ("down", "Вниз", "Caps + K", "Down"),
        ("left", "Влево", "Caps + J", "Left"),
        ("right", "Вправо", "Caps + L", "Right"),
        ("word-left", "Предыдущее слово", "Caps + R", "Ctrl+Left"),
        ("word-right", "Следующее слово", "Caps + T", "Ctrl+Right"),
        ("select-left", "Выделить слово слева", "Caps + F", "Ctrl+Shift+Left"),
        ("select-right", "Выделить слово справа", "Caps + G", "Ctrl+Shift+Right"),
        ("home", "Начало строки", "Caps + U", "Home"),
        ("end", "Конец строки", "Caps + O", "End")
    ];

    internal static NavigationBinding[] Read(StudioProfile p) => Defaults.Select(d =>
    {
        var saved = p.NavigationBindings?.FirstOrDefault(b => b != null && b.Id == d.Id);
        return new NavigationBinding { Id = d.Id, Name = saved?.Name ?? d.Name,
            Label = saved?.Label ?? d.Label, Event = saved?.Event ?? d.Event };
    }).ToArray();

    private static string Canonical(string input)
    {
        if (!KeyChord.TryParse(input, out var chord) || chord.Trigger == null || chord.UsesSystem ||
            chord.Trigger is "Esc" or "Tab" or "Enter" or "Backspace" or "Delete" or "F1" or "F7" or "CapsLock" or "Space" ||
            (chord.Modifiers.Length == 0 && !EditorKey.IsMotion(chord.Trigger)) ||
            chord.Modifiers.Any(k => KeyChord.Family(k) == "Super") ||
            chord.Modifiers.All(k => KeyChord.Family(k) == "Shift") && !EditorKey.IsMotion(chord.Trigger))
            throw new ArgumentException("Укажите фактически поступающее сочетание, например Ctrl+Left. Не используйте ввод текста, Esc, Enter или системные комбинации.");
        return string.Join("+", chord.Modifiers.Select(KeyChord.Family).Append(chord.Trigger));
    }

    internal static NavigationBinding[] Update(StudioProfile p, string id, string name, string label, string key)
    {
        var items = Read(p);
        var item = items.FirstOrDefault(b => b.Id == id) ?? throw new ArgumentException("Неизвестная команда.");
        name = name.Trim(); label = label.Trim();
        if (name.Length is < 1 or > 80 || label.Length is < 1 or > 40)
            throw new ArgumentException("Название: 1–80, обозначение: 1–40 символов.");
        key = Canonical(key);
        if (items.Any(b => b.Id != id && b.Event == key) ||
            Defaults.Any(d => d.Id != id && d.Event == key) || key is "Shift+Left" or "Shift+Right" || key == "Shift+Up" || key == "Shift+Down")
            throw new ArgumentException("Сочетание уже используется другой командой.");
        item.Name = name; item.Label = label; item.Event = key;
        return items;
    }

    internal static EditorKey Resolve(EditorKey raw, NavigationBinding[] settings)
    {
        string logical = raw.Label.Replace(" ", "");
        var match = settings.FirstOrDefault(b => b.Event == logical);
        if (match == null) return raw;
        var original = Defaults.First(d => d.Id == match.Id).Event;
        KeyChord.TryParse(original, out var chord);
        return new EditorKey(chord.Trigger, chord.Modifiers.Contains("Ctrl"), chord.Modifiers.Contains("Shift"), false);
    }

    internal static string FormatHint(string hint, NavigationBinding[] settings) =>
        string.Join(" · ", hint.Split(',').Select(id => id switch
        {
            "select-char-left" => "Shift + " + settings.First(b => b.Id == "left").Label + " — выделить символ слева",
            "select-char-right" => "Shift + " + settings.First(b => b.Id == "right").Label + " — выделить символ справа",
            _ => settings.FirstOrDefault(b => b.Id == id) is { } b ? b.Label + " — " + b.Name : ""
        }).Where(x => x.Length != 0));
}

internal sealed partial class PracticeService
{
    private object NavigationSettings(JsonElement message)
    {
        var action = Text(message, "action");
        if (action == "save")
            Save(p => p.NavigationBindings = NavigationBindings.Update(p, Text(message, "id"),
                Text(message, "name"), Text(message, "label"), Text(message, "event")).ToList());
        else if (action == "reset") Save(p => p.NavigationBindings = []);
        else if (action != "") throw new ArgumentException("Неизвестная настройка.");
        if (store.Error != null) throw new InvalidOperationException(store.Error);
        profile = store.Read();
        return new { bindings = NavigationBindings.Read(profile) };
    }
}
