using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio
{
    internal sealed class ShortcutPresetDraft
    {
        public readonly Data Source;
        public readonly List<ShortcutPresetItem> Items;
        public readonly Dictionary<string, string> Recorded = new Dictionary<string, string>();
        public int RecordSequence;
        public string Title;
        public ShortcutPresetItem Selected;

        public ShortcutPresetDraft(Data preset)
        {
            Source = preset;
            Title = preset.S("title");
            Items = preset.Items("items").Select(item => new ShortcutPresetItem
            {
                Id = item.S("id"),
                Weight = item.I("weight", 1),
                CustomTitle = item.S("customTitle", null), Category = item.S("customCategory", null)
            }).ToList();
            Selected = Items.FirstOrDefault();
        }
    }

    internal sealed class ShortcutPresetChoice
    {
        public string Group { get; private set; }
        public string Caption { get; private set; }
        public readonly string Id;

        public ShortcutPresetChoice(Data skill, string keys)
        {
            Id = skill.S("id");
            Group = skill.S("group", "Другие сочетания");
            Caption = skill.S("title") + (keys.Length > 0 ? "  ·  " + keys : "");
        }

        public override string ToString() { return Caption; }
    }
}
