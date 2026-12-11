using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Cozy, high-contrast color palettes for yarn strands and their matching cat nodes.
    /// </summary>
    public static class YarnColorPalette
    {
        public struct PaletteEntry
        {
            public string Name;
            public Color YarnMain;
            public Color YarnOutline;
            public Color CatFur;
            public Color CatAccent;
        }

        private static readonly PaletteEntry[] Entries =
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
            }
        };

        public static int Count => Entries.Length;

        public static PaletteEntry Get(int index)
        {
            if (Entries.Length == 0) return default;
            int safe = ((index % Entries.Length) + Entries.Length) % Entries.Length;
            return Entries[safe];
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }
    }
}
