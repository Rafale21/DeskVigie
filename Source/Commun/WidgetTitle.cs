using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static class WidgetTitle
{
    public static Font Create(){return new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);}

    public const int LeftInset=2;

    public static void DrawHeader(Graphics g,string value,Font font,Brush brush,int right)
    {
        Draw(g,value,font,brush,Rectangle.FromLTRB(LeftInset,3,right,20));
    }

    public static void Draw(Graphics g,string value,Font font,Brush brush,Rectangle area)
    {
        value=UiText.T(value);
        FitLine(g,value,value,font,brush,area);
    }

    public static void FitLine(Graphics g,string value,string widthReference,Font font,Brush brush,Rectangle area,bool right=false)
    {
        using(var format=StringFormat.GenericTypographic)
        {
            format.FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
            format.LineAlignment=StringAlignment.Center;
            format.Alignment=right?StringAlignment.Far:StringAlignment.Near;
            float width=g.MeasureString(value,font,512,format).Width;
            if(widthReference!=value)
                width=Math.Max(width,g.MeasureString(widthReference,font,512,format).Width);
            float factor=Math.Min(1,area.Width/Math.Max(1f,width));
            GraphicsState state=g.Save();
            g.TranslateTransform(area.Left,area.Top);
            g.ScaleTransform(factor,1);
            g.DrawString(value,font,brush,new RectangleF(0,0,area.Width/factor,area.Height),format);
            g.Restore(state);
        }
    }

    public static void TightLine(Graphics g,string value,Font font,Brush brush,Rectangle area,bool ellipsis,bool right=false)
    {
        using(var format=StringFormat.GenericTypographic)
        {
            format.FormatFlags=StringFormatFlags.NoWrap;
            format.LineAlignment=StringAlignment.Center;
            if(right)format.Alignment=StringAlignment.Far;
            if(ellipsis)format.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(value,font,brush,area,format);
        }
    }
}
