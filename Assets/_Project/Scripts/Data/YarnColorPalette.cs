using System;
using System.Collections.Generic;
using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Cozy, high-contrast color palettes for yarn strands and their matching cat nodes.
    /// Reads active palettes from GameSettings when configured, falling back to built-in defaults.
    /// </summary>
    public static class YarnColorPalette
    {
        [Serializable]
        public struct PaletteEntry
        {
            public string Name;
            public Color YarnMain;
            public Color YarnOutline;
            public Color CatFur;
            public Color CatAccent;
        }

        private static readonly PaletteEntry[] DefaultEntries =
        {
            new PaletteEntry
            {
                Name = "Tangerine",
                YarnMain = Hex("#F59E0B"),
                YarnOutline = Hex("#B45309"),
                CatFur = Hex("#FBBF24"),
                CatAccent = Hex("#FDE68A")
            },
            new PaletteEntry
            {
                Name = "Aqua",
                YarnMain = Hex("#06B6D4"),
                YarnOutline = Hex("#0E7490"),
                CatFur = Hex("#22D3EE"),
                CatAccent = Hex("#CFFAFE")
            },
            new PaletteEntry
            {
                Name = "Berry",
                YarnMain = Hex("#EC4899"),
                YarnOutline = Hex("#9D174D"),
                CatFur = Hex("#F472B6"),
                CatAccent = Hex("#FCE7F3")
            },
            new PaletteEntry
            {
                Name = "Grape",
                YarnMain = Hex("#8B5CF6"),
                YarnOutline = Hex("#5B21B6"),
                CatFur = Hex("#A78BFA"),
                CatAccent = Hex("#EDE9FE")
            },
            new PaletteEntry
            {
                Name = "Coral",
                YarnMain = Hex("#F43F5E"),
                YarnOutline = Hex("#9F1239"),
                CatFur = Hex("#FB7185"),
                CatAccent = Hex("#FFE4E6")
            },
            new PaletteEntry
            {
                Name = "Mint",
                YarnMain = Hex("#10B981"),
                YarnOutline = Hex("#047857"),
                CatFur = Hex("#34D399"),
                CatAccent = Hex("#D1FAE5")
            },
            new PaletteEntry
            {
                Name = "SkyBlue",
                YarnMain = Hex("#3B82F6"),
                YarnOutline = Hex("#1D4ED8"),
                CatFur = Hex("#60A5FA"),
                CatAccent = Hex("#DBEAFE")
            },
            new PaletteEntry
            {
                Name = "Peach",
                YarnMain = Hex("#FB923C"),
                YarnOutline = Hex("#C2410C"),
                CatFur = Hex("#FDBA74"),
                CatAccent = Hex("#FFEDD5")
            },
            new PaletteEntry
            {
                Name = "Plum",
                YarnMain = Hex("#C026D3"),
                YarnOutline = Hex("#86198F"),
                CatFur = Hex("#E879F9"),
                CatAccent = Hex("#FAE8FF")
            },
            new PaletteEntry
            {
                Name = "Lime",
                YarnMain = Hex("#84CC16"),
                YarnOutline = Hex("#4D7C0F"),
                CatFur = Hex("#A3E635"),
                CatAccent = Hex("#ECFCCB")
            },
            new PaletteEntry
            {
                Name = "Cocoa",
                YarnMain = Hex("#A16207"),
                YarnOutline = Hex("#6E3F04"),
                CatFur = Hex("#B8771E"),
                CatAccent = Hex("#FDE68A")
            },
            new PaletteEntry
            {
                Name = "Slate",
                YarnMain = Hex("#64748B"),
                YarnOutline = Hex("#334155"),
                CatFur = Hex("#94A3B8"),
                CatAccent = Hex("#E2E8F0")
            }
        };

        private static readonly Color DefaultLockBadgeColor = new Color(0.22f, 0.14f, 0.08f, 0.96f);
        private static readonly Color LockRedColor = Hex("#E11D48");
        private static readonly Color LockGreenColor = Hex("#16A34A");
        private static readonly Color LockBlueColor = Hex("#2563EB");

        private static IReadOnlyList<PaletteEntry> _overrideEntries;

        public static IReadOnlyList<PaletteEntry> Defaults => DefaultEntries;

        public static int Count => (_overrideEntries != null && _overrideEntries.Count > 0)
            ? _overrideEntries.Count
            : DefaultEntries.Length;

        public static void SetActivePalettes(IReadOnlyList<PaletteEntry> palettes)
        {
            _overrideEntries = (palettes != null && palettes.Count > 0) ? palettes : null;
        }

        public static List<PaletteEntry> CreateDefaultList()
        {
            return new List<PaletteEntry>(DefaultEntries);
        }

        public static PaletteEntry Get(int index)
        {
            IReadOnlyList<PaletteEntry> source = (_overrideEntries != null && _overrideEntries.Count > 0)
                ? _overrideEntries
                : DefaultEntries;
            if (source.Count == 0) return default;
            int safe = ((index % source.Count) + source.Count) % source.Count;
            return source[safe];
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        public static Color ResolveModifierColor(string colorKey)
        {
            if (string.IsNullOrEmpty(colorKey)) return DefaultLockBadgeColor;

            string trimmed = colorKey.Trim().ToLowerInvariant();
            switch (trimmed)
            {
                case "red": return LockRedColor;
                case "green": return LockGreenColor;
                case "blue": return LockBlueColor;
                case "cyan": return Hex("#45B8D9");
                case "pink": return Hex("#EE6592");
                case "gold": return Hex("#EBB52D");
                case "lime": return Hex("#84CA3E");
                case "teal": return Hex("#28A99E");
                default:
                    if (trimmed.StartsWith("#", StringComparison.Ordinal) &&
                        ColorUtility.TryParseHtmlString(trimmed, out Color parsed))
                    {
                        return parsed;
                    }
                    return DefaultLockBadgeColor;
            }
        }
    }
}
