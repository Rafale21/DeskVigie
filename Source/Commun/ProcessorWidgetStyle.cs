using System.Drawing;

internal static class ProcessorWidgetStyle
{
    public const int LoadFontSize=17, ValueFontSize=12;
    public static readonly Color LoadTrace=Color.FromArgb(255,168,74);
    public static readonly Color Memory=Color.FromArgb(219,171,255);

    public static readonly Rectangle Frequency=new Rectangle(WidgetTitle.LeftInset,21,82,16);
    public static readonly Rectangle Load=new Rectangle(104,21,46,16);
    public static readonly Rectangle Temperature=new Rectangle(4,60,40,15);
    public static readonly Rectangle Duration=new Rectangle(47,60,38,15);
    public static readonly Rectangle Fan=new Rectangle(87,60,63,15);
}
