using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Power
{
internal sealed class GadgetConso : SuitePanel
{
    private static readonly Rectangle Selector=new Rectangle(66,4,84,17);
    private static readonly Rectangle Chart=Rectangle.FromLTRB(4,38,150,94);
    private static readonly Rectangle DurationButton=new Rectangle(109,96,41,13);
    private const int Capacity=300;
    private static readonly int[] Durations={30,60,120,Capacity};
    private int duration=120;
    private sealed class History
    {
        public readonly double[] Watts=new double[Capacity];
        public int Count, Next;
        public bool Estimated;
    }
    private readonly Dictionary<string,History> histories=new Dictionary<string,History>();
    private readonly PowerMonitor monitor=new PowerMonitor();
    private Task<List<PowerValue>> task;
    private List<PowerValue> readings=new List<PowerValue>();
    private string selected="total";
    private double chargingWatts;

    public GadgetConso(WidgetInstance instance):base(instance,"Gadget Consommation",332)
    {
        Initialize(111,38);
    }

    protected override void UpdateSample()
    {
        if(task!=null && task.IsCompleted)
        {
            if(task.Status==TaskStatus.RanToCompletion)
            {
                readings=task.Result;
                chargingWatts=monitor.ChargeWatts;
                var absent=new List<string>(histories.Keys);
                foreach(PowerValue value in readings)
                {
                    absent.Remove(value.Id);
                    History h;
                    if(!histories.TryGetValue(value.Id,out h) || h.Estimated!=value.Estimated)
                        histories[value.Id]=h=new History {Estimated=value.Estimated};
                    h.Watts[h.Next]=value.Watts;
                    h.Next=(h.Next+1)%h.Watts.Length;
                    h.Count=Math.Min(h.Count+1,h.Watts.Length);
                }
                foreach(string id in absent)histories.Remove(id);
            }
            else if(task.IsFaulted)task.Exception.Handle(error=>true);
            task=null;
        }
        if(task==null)task=Task.Factory.StartNew<List<PowerValue>>(monitor.Read,
            System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
    }

    private static string Format(PowerValue value)
    {
        return value.Watts.ToString(value.Watts<10?"0.#":"0")+" W";
    }

    protected override void Draw(Graphics g)
    {
        PowerValue current=readings.Find(value=>value.Id==selected);
        Header(g,"CONSO",Selector.Left-2);
        string device=current==null?(selected=="total"?"Total":"Équipement absent"):current.Name;
        Label(g,device,Small,Muted,new Rectangle(Selector.Left,Selector.Top,Selector.Width-10,Selector.Height),true);
        Label(g,"▾",Small,Muted,new Rectangle(Selector.Right-10,Selector.Top,10,Selector.Height),true);

        DrawValues(g,current);
        if(!ChartVisible)return;
        if(!Transparent)using(var bg=new SolidBrush(GraphBackground()))g.FillRectangle(bg,Chart);
        using(var rail=new Pen(Color.FromArgb(130,123,142,163)))
        {
            for(int i=0;i<=4;i++)
            {
                int y=Chart.Top+Chart.Height*i/4,x=Chart.Left+Chart.Width*i/4;
                g.DrawLine(rail,Chart.Left,y,Chart.Right,y);
                g.DrawLine(rail,x,Chart.Top,x,Chart.Bottom);
            }
        }

        Label(g,WidgetChart.DurationLabel(duration)+" ▾",Small,Light,DurationButton,true);
        History h;
        if(!histories.TryGetValue(selected,out h))return;
        double max=5;
        int visible=Math.Min(h.Count,duration);
        int first=(h.Next+h.Watts.Length-visible)%h.Watts.Length;
        for(int i=0;i<visible;i++)max=Math.Max(max,h.Watts[(first+i)%h.Watts.Length]);
        double step=Math.Pow(10,Math.Floor(Math.Log10(max)));
        max=Math.Ceiling(max/step)*step;
        GraphicsState drawing=g.Save();
        g.SetClip(new Rectangle(Chart.Left-1,Chart.Top-1,Chart.Width+3,Chart.Height+3));
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var line=new Pen(h.Estimated?Orange:Green,1.7f))
        {
            PointF? before=null;
            for(int i=0;i<visible;i++)
            {
                var point=new PointF(Chart.Right-(visible-1-i)*Chart.Width/(float)(duration-1),
                    Chart.Bottom-Chart.Height*(float)Math.Min(1,h.Watts[(first+i)%h.Watts.Length]/max));
                if(before.HasValue) g.DrawLine(line,before.Value,point);
                before=point;
            }
        }
        g.Restore(drawing);
        Label(g,"Max "+max.ToString("0")+" W",Small,Muted,new Rectangle(4,96,57,13));
        Label(g,h.Estimated?"Estimé":"Capteur",Small,Muted,new Rectangle(62,96,45,13),true);
    }

    private static int Measure(Graphics g,string value,Font font)
    {
        if(value.Length==0)return 0;
        using(var format=StringFormat.GenericTypographic)
            return (int)Math.Ceiling(g.MeasureString(value,font,512,format).Width);
    }

    private static void DrawValue(Graphics g,string value,Font font,Color color,int x,int width)
    {
        if(width==0)return;
        using(var brush=new SolidBrush(color))
            WidgetTitle.TightLine(g,value,font,brush,new Rectangle(x,0,width,15),false);
    }

    private void DrawValues(Graphics g,PowerValue current)
    {
        const int left=4,top=21,available=146,gap=2;
        PowerStatus state=SystemInformation.PowerStatus;
        BatteryChargeStatus flags=state.BatteryChargeStatus;
        bool charging=(flags&BatteryChargeStatus.Charging)!=0;
        bool discharging=state.PowerLineStatus==PowerLineStatus.Offline;
        string watts=current==null?"— W":Format(current);
        string charge=chargingWatts>0&&charging?"−"+chargingWatts.ToString(chargingWatts<10?"0.#":"0")+" W":"";
        string battery="", remaining="";
        Color batteryColor=Muted;
        float level=state.BatteryLifePercent;
        if(flags!=BatteryChargeStatus.Unknown&&(flags&BatteryChargeStatus.NoSystemBattery)==0&&level>=0&&level<=1)
        {
            bool critical=(flags&BatteryChargeStatus.Critical)!=0||(discharging&&level<=0.10f);
            batteryColor=critical?Red:discharging?Color.Gold:charging?Cyan:
                state.PowerLineStatus==PowerLineStatus.Online?Green:Muted;
            battery="▣ "+level.ToString("0%");
            int seconds=state.BatteryLifeRemaining;
            if(discharging&&seconds>=0)
            {
                var time=TimeSpan.FromSeconds(seconds);
                remaining=((int)time.TotalHours)+"h"+time.Minutes.ToString("00");
            }
        }

        int wattsWidth=Measure(g,watts,Heading), chargeWidth=Measure(g,charge,Heading);
        int batteryWidth=Measure(g,battery,Normal), remainingWidth=Measure(g,remaining,Heading);
        int batteryGroup=batteryWidth+(remainingWidth>0?gap+remainingWidth:0);
        int minimum=wattsWidth+(chargeWidth>0?gap+chargeWidth:0)+(batteryGroup>0?gap+batteryGroup:0);
        float squeeze=Math.Min(1f,(float)available/minimum);
        int right=Math.Max(available,minimum);
        GraphicsState drawing=g.Save();
        g.TranslateTransform(left,top);
        g.ScaleTransform(squeeze,1);
        DrawValue(g,watts,Heading,current!=null&&current.Estimated?Orange:Green,0,wattsWidth);
        DrawValue(g,charge,Heading,Cyan,wattsWidth+gap,chargeWidth);
        DrawValue(g,battery,Normal,batteryColor,right-batteryGroup,batteryWidth);
        DrawValue(g,remaining,Heading,batteryColor,right-remainingWidth,remainingWidth);
        g.Restore(drawing);
    }

    private void Choices(ToolStripItemCollection items)
    {
        if(readings.Count==0)
            items.Add(new ToolStripMenuItem("Mesure en cours…") {Enabled=false});
        foreach(PowerValue value in readings)
        {
            PowerValue entry=value;
            Choice(items,entry.Name+" · "+Format(entry),selected==entry.Id,delegate { selected=entry.Id;RefreshPanel(); });
        }
    }

    private void FillDurations(ToolStripItemCollection items)
    {
        foreach(int seconds in Durations)
        {
            int value=seconds;
            Choice(items,WidgetChart.DurationLabel(value),value==duration,delegate
            {
                duration=value;
                RefreshPanel();
            });
        }
    }

    protected override bool IsButton(Point point)
    {
        return Selector.Contains(point)||(ChartVisible&&DurationButton.Contains(point));
    }

    protected override void ClickAt(Point point)
    {
        if(Selector.Contains(point))MenuAt(Selector,Choices);
        else if(ChartVisible&&DurationButton.Contains(point))MenuAt(DurationButton,FillDurations);
    }
    protected override void AddMenu(ToolStripItemCollection items)
    {
        var devices=new ToolStripMenuItem("Équipement affiché");
        Choices(devices.DropDownItems);
        items.Add(devices);
        if(ChartVisible)
        {
            var window=new ToolStripMenuItem("Durée du graphique…");
            FillDurations(window.DropDownItems);
            items.Add(window);
        }
    }

    protected override void LoadSettings(RegistryKey key)
    {
        selected=key.GetValue("Device") as string??"total";
        object saved=key.GetValue("Duration");
        if(saved is int&&Array.IndexOf(Durations,(int)saved)>=0)duration=(int)saved;
    }
    protected override void SaveSettings(RegistryKey key) {key.SetValue("Device",selected);}
}

}
