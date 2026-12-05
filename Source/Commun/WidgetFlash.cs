using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

internal static class WidgetFlash
{
    private sealed class Painter
    {
        public Action Redraw;
    }
    private static readonly ConditionalWeakTable<Form,Painter> painters=new ConditionalWeakTable<Form,Painter>();
    private static Timer timer;
    private static Form target;
    private static Stopwatch duration;
    private static bool highlighted;

    public static void Register(Form form,Action redraw)
    {
        painters.Add(form,new Painter{Redraw=redraw});
    }

    public static void Start(Form form)
    {
        Stop();
        target=form;
        duration=Stopwatch.StartNew();
        highlighted=true;
        timer=new Timer{Interval=125};
        timer.Tick+=delegate
        {
            long elapsed=duration.ElapsedMilliseconds;
            if(elapsed>=2000||target.IsDisposed||!target.Visible){Stop();return;}
            bool phase=elapsed/330%2==0;
            if(phase==highlighted)return;
            highlighted=phase;
            Redraw(target);
        };
        timer.Start();
        Redraw(target);
    }

    public static void Stop()
    {
        if(timer!=null){timer.Dispose();timer=null;}
        Form previous=target;
        target=null;
        highlighted=false;
        Redraw(previous);
    }

    internal static void Redraw(Form form)
    {
        Painter painter;
        if(form!=null&&!form.IsDisposed&&form.Visible&&painters.TryGetValue(form,out painter))
            painter.Redraw();
    }

    public static void Paint(Form form,Graphics graphics,Rectangle area)
    {
        if(!highlighted||form!=target||area.Width<4||area.Height<4)return;
        using(var fill=new SolidBrush(Color.FromArgb(86,255,170,38)))graphics.FillRectangle(fill,area);
        using(var outline=new Pen(Color.FromArgb(255,230,151),2))
            graphics.DrawRectangle(outline,area.Left+1,area.Top+1,area.Width-3,area.Height-3);
    }
}
