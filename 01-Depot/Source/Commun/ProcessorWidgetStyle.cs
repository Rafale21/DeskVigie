using System.Drawing;

internal static class ProcessorWidgetStyle
{
    public const int LoadFontSize=17, ValueFontSize=12;
    public static readonly Color LoadTrace=Color.FromArgb(255,168,74);
    public static readonly Color Memory=Color.FromArgb(219,171,255);

    private static readonly Rectangle MemoryLabelArea=new Rectangle(4,38,37,10);
    private static readonly Rectangle MemoryArea=new Rectangle(42,38,108,10);

    internal static string MemoryText(double usedBytes,ulong totalBytes)
    {
        if(usedBytes<0 || double.IsNaN(usedBytes) || double.IsInfinity(usedBytes))return "—";
        const double bytesPerGo=1024.0*1024*1024;
        string used=(usedBytes/bytesPerGo).ToString("0.#");
        if(totalBytes==0)return used+" Go";
        string total=(totalBytes/bytesPerGo).ToString("0.#");
        float percent=(float)(100.0*usedBytes/totalBytes);
        return percent.ToString("0")+"%  "+used+" | "+total+" Go";
    }

    internal static void DrawMemory(Graphics g,string label,Font font,string value)
    {
        using(var brush=new SolidBrush(Memory))
        {
            WidgetTitle.FitLine(g,label,label,font,brush,MemoryLabelArea);
            WidgetTitle.FitLine(g,UiText.Display(value),"100%  1023,9 | 1024 Go",font,brush,MemoryArea,true);
        }
    }

    public static readonly Rectangle Frequency=new Rectangle(WidgetTitle.LeftInset,21,82,16);
    public static readonly Rectangle Load=new Rectangle(104,21,46,16);
    public static readonly Rectangle Temperature=new Rectangle(4,60,40,15);
    public static readonly Rectangle Duration=new Rectangle(47,60,38,15);
    public static readonly Rectangle Fan=new Rectangle(87,60,63,15);
}
