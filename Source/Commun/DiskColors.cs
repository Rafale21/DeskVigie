using System;
using System.Drawing;

internal static class DiskColors
{
    private static readonly Color[] Gradient={
        Color.FromArgb(110,239,171),Color.FromArgb(94,213,255),Color.FromArgb(137,160,255),
        Color.FromArgb(217,150,255),Color.FromArgb(255,144,177),Color.FromArgb(255,218,122)
    };
    private static readonly Color[] Palette=BuildPalette();

    private static Color[] BuildPalette()
    {
        var colors=new Color[26];
        for(int i=0;i<colors.Length;i++)
        {
            double position=(double)i*(Gradient.Length-1)/(colors.Length-1);
            int start=Math.Min((int)position,Gradient.Length-2);
            double t=position-start;
            Color a=Gradient[start], b=Gradient[start+1];
            colors[i]=Color.FromArgb((int)Math.Round(a.R+(b.R-a.R)*t),
                (int)Math.Round(a.G+(b.G-a.G)*t),(int)Math.Round(a.B+(b.B-a.B)*t));
        }
        return colors;
    }

    public static Color ForLetter(char letter)
    {
        int index=char.ToUpperInvariant(letter)-'A';
        return (uint)index<(uint)Palette.Length?Palette[index]:Palette['C'-'A'];
    }
}
