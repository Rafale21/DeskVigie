using System.Drawing;

internal static class DiskColors
{
    private static readonly Color[] Palette={Color.FromArgb(95,220,244),Color.FromArgb(255,168,74),
        Color.FromArgb(153,241,161),Color.FromArgb(219,171,255),Color.FromArgb(255,76,80),Color.Gold,Color.DeepSkyBlue};

    public static Color ForLetter(char letter)
    {
        int index=char.ToUpperInvariant(letter)-'C';
        return Palette[(index%Palette.Length+Palette.Length)%Palette.Length];
    }
}
