using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Gpu
{
internal sealed class GadgetGpu : SuitePanel
{
    private static readonly Rectangle CardButton=new Rectangle(37,4,113,16);
    private static readonly Rectangle TempButton=ProcessorWidgetStyle.Temperature;
    private static readonly Rectangle DurationButton=ProcessorWidgetStyle.Duration;
    private static readonly Rectangle FanButton=ProcessorWidgetStyle.Fan;
    private static readonly Rectangle FrequencyArea=ProcessorWidgetStyle.Frequency;
    private static readonly Rectangle LoadArea=ProcessorWidgetStyle.Load;
    private const int HistoryCapacity=300;
    private static readonly int[] Durations={30,60,120,HistoryCapacity};
    private readonly Font sensorFont=new Font("Segoe UI",ProcessorWidgetStyle.ValueFontSize,FontStyle.Regular,GraphicsUnit.Pixel);
    private readonly Font loadFont=new Font("Segoe UI",ProcessorWidgetStyle.LoadFontSize,FontStyle.Regular,GraphicsUnit.Pixel);
    private int duration=120;
    private static readonly Rectangle Chart=Rectangle.FromLTRB(4,77,150,129);
    private readonly Dictionary<string,string> sensorChoices=new Dictionary<string,string>();
    private List<GpuReading> cards=new List<GpuReading>();
    private GpuSensors sensors=new GpuSensors();
    private Task<List<GpuReading>> sample;
    private Task<GpuSensors> sensorSample;
    private GpuReading active;
    private string cardKey="";
    private SensorReading temperature,fan,frequency;
    private readonly double[] load=new double[HistoryCapacity], memory=new double[HistoryCapacity], heat=new double[HistoryCapacity];
    private int count,next,tick;

    public GadgetGpu(WidgetInstance instance) : base(instance,"Gadget GPU",166)
    {
        Initialize(134,77);
    }

    protected override void UpdateSample()
    {
        if(sample!=null && sample.IsCompleted)
        {
            if(sample.Status==TaskStatus.RanToCompletion)
            {
                cards=sample.Result;
                RefreshAdapter();
                Record();
            }
            else if(sample.IsFaulted)sample.Exception.Handle(error=>true);
            sample=null;
        }
        if(sensorSample!=null && sensorSample.IsCompleted)
        {
            if(sensorSample.Status==TaskStatus.RanToCompletion) sensors=sensorSample.Result;
            else if(sensorSample.IsFaulted)sensorSample.Exception.Handle(error=>true);
            sensorSample=null;
        }
        RefreshSensors();
        if(sample==null)
            sample=Task.Factory.StartNew<List<GpuReading>>(GpuMonitor.Read,
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        if(sensorSample==null && tick++%3==0)
            sensorSample=Task.Factory.StartNew<GpuSensors>(GpuSensors.Read,
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
    }

    private void RefreshAdapter()
    {
        GpuReading selection=cards.Find(gpu=>gpu.Key==cardKey);
        if(selection==null && cards.Count>0 && cardKey.Length==0)selection=cards[0];
        if((active==null?null:active.Key)!=(selection==null?null:selection.Key))
        {
            count=next=0;
            temperature=null;
        }
        active=selection;
        RefreshSensors();
    }

    private void Record()
    {
        load[next]=active==null?-1:active.Load;
        memory[next]=active==null || active.Capacity==0 || active.Dedicated<0 ? -1 : 100*active.Dedicated/active.Capacity;
        heat[next]=temperature==null?-1:temperature.Value;
        next=(next+1)%load.Length;
        count=Math.Min(count+1,load.Length);
    }

    private void RefreshSensors()
    {
        SensorReading picked=SelectSensor(sensors.Temperatures,"temp");
        if ((temperature==null?null:temperature.Id)!=(picked==null?null:picked.Id))
            for(int i=0;i<heat.Length;i++)heat[i]=-1;
        temperature=picked;
        fan=SelectSensor(sensors.Fans,"fan");
        frequency=SelectSensor(sensors.Clocks,"clock");
    }

    private SensorReading SelectSensor(List<SensorReading> readings,string type)
    {
        if(active==null)return null;
        string chosen;
        if(sensorChoices.TryGetValue(active.Key+"/"+type,out chosen))
        {
            return SensorPreference.Find(readings,entry=>entry.Id,chosen);
        }

        var matches=new List<SensorReading>();
        string model=GpuName(active.Name);
        foreach(SensorReading entry in readings)
        {
            string label=GpuName(entry.Device);
            int score=ModelScore(model,label);
            if(score==0) continue;
            bool ambiguous=cards.Exists(card=>card.Key!=active.Key && ModelScore(GpuName(card.Name),label)>=score);
            if(!ambiguous)matches.Add(entry);
        }
        if(matches.Count>0)
        {
            int best=0;
            SensorReading selectedReading=null;
            foreach(SensorReading entry in matches)
            {
                int score=ModelScore(model,GpuName(entry.Device));
                if(score>best){best=score;selectedReading=entry;}
            }
            return selectedReading;
        }
        foreach(string alternate in new[]{"temp","fan","clock"})
        {
            if(alternate==type)continue;
            string manual;
            if(!sensorChoices.TryGetValue(active.Key+"/"+alternate,out manual))continue;
            List<SensorReading> probes=alternate=="temp"?sensors.Temperatures:alternate=="fan"?sensors.Fans:sensors.Clocks;
            SensorReading related=SensorPreference.Find(probes,entry=>entry.Id,manual);
            if(related==null)continue;
            SensorReading same=readings.Find(entry=>entry.DeviceId==related.DeviceId);
            if(same!=null)return same;
        }
        if(cards.Count==1 && readings.Count>0)return readings[0];

        string vendor=GpuVendor(active.Name);
        var candidates=new List<SensorReading>();
        foreach(SensorReading entry in readings)
        {
            string known=GpuVendor(entry.Device), label=GpuName(entry.Device);
            if(vendor.Length>0 && known.Length>0 && known!=vendor)continue;
            int own=ModelScore(model,label);
            if(cards.Exists(other=>other.Key!=active.Key && ModelScore(GpuName(other.Name),label)>own))continue;
            if(temperature!=null && type!="temp" && entry.DeviceId==temperature.DeviceId)return entry;
            candidates.Add(entry);
        }
        if(candidates.Count==0)return null;

        // Multiple temperature or fan probes can all belong to one published GPU.
        string only=candidates[0].DeviceId;
        if(candidates.TrueForAll(entry=>entry.DeviceId==only))return candidates[0];

        string onlyModel=GpuName(candidates[0].Device);
        if(onlyModel.Length>=4 && candidates.TrueForAll(entry=>GpuName(entry.Device)==onlyModel) &&
            cards.FindAll(card=>GpuName(card.Name)==model).Count==1 &&
            candidates.FindAll(entry=>entry.Id.StartsWith("HW:",StringComparison.Ordinal)).TrueForAll(
                entry=>entry.Device==candidates.Find(probe=>probe.Id.StartsWith("HW:",StringComparison.Ordinal)).Device))
            return candidates[0];

        return null;
    }

    private static int ModelScore(string first,string second)
    {
        if(first.Length<4 || second.Length<4)return 0;
        if(first==second)return 300+first.Length;
        if(first.Contains(second)||second.Contains(first))return 100+Math.Min(first.Length,second.Length);
        foreach(Match token in Regex.Matches(first,@"[0-9]{3,5}"))
            if(second.Contains(token.Value))return 10;
        return 0;
    }

    private static string GpuVendor(string name)
    {
        if(Regex.IsMatch(name,"NVIDIA|GeForce|Quadro",RegexOptions.IgnoreCase))return "nvidia";
        if(Regex.IsMatch(name,"AMD|Radeon",RegexOptions.IgnoreCase))return "amd";
        if(Regex.IsMatch(name,"Intel|Iris|UHD|Arc",RegexOptions.IgnoreCase))return "intel";
        return "";
    }

    private static string GpuName(string value)
    {
        string normalized=Regex.Replace(value.ToLowerInvariant(),@"(?:nvidia|advanced micro devices|amd|intel|graphics|gpu\s*\[.*?\])","");
        return Regex.Replace(normalized,@"[^a-z0-9]","");
    }

    protected override void Draw(Graphics g)
    {
        Header(g,"GPU",CardButton.Left);
        Label(g,(active==null?(cardKey.Length>0?"GPU absent":"Aucun GPU"):active.Name)+" ▾",Small,Light,CardButton,true);
        string activity=active==null || active.Load<0?"—":active.Load.ToString("0")+" %";
        string displayedClock=frequency==null?"— MHz":frequency.Format("MHz");
        Value(g,displayedClock,"10000 MHz",sensorFont,ProcessorWidgetStyle.LoadTrace,FrequencyArea);
        Value(g,activity,"100 %",loadFont,ProcessorWidgetStyle.LoadTrace,LoadArea,true);
        string dedicated=active==null?"—":Bytes(active.Dedicated)+(active.Capacity>0?" / "+Bytes(active.Capacity):"");
        if(active!=null && active.Capacity>0 && active.Dedicated>=0)
        {
            int usedPercent=(int)Math.Round(100.0*active.Dedicated/active.Capacity);
            dedicated=usedPercent.ToString()+"%"+"  "+dedicated;
        }
        Value(g,"VRAM","VRAM",sensorFont,ProcessorWidgetStyle.Memory,new Rectangle(4,38,37,10));
        Value(g,UiText.Display(dedicated),UiText.Display(dedicated),sensorFont,ProcessorWidgetStyle.Memory,new Rectangle(42,38,108,10),true);
        Label(g,"Partagée",Small,Muted,new Rectangle(4,49,58,10));
        Value(g,active==null?"—":UiText.Display(Bytes(active.Shared)),"100,0 Go",sensorFont,Muted,new Rectangle(62,49,88,10),true);
        Value(g,temperature==null?UiText.T("Temp. — ▾"):temperature.Format("°C")+" ▾",
            "110 °C ▾",sensorFont,Red,TempButton);
        Value(g,fan==null?UiText.T("Vent. — ▾"):fan.Format("tr/min")+" ▾",
            "10000 tr/min ▾",sensorFont,Green,FanButton,true);
        if(!ChartVisible)return;
        Value(g,WidgetChart.DurationLabel(duration)+" ▾","5 min ▾",sensorFont,Light,DurationButton);
        using(var rail=new Pen(Transparent?Color.FromArgb(142,178,191,207):Color.FromArgb(47,54,64)))
        {
            if(!Transparent)using(var bg=new SolidBrush(GraphBackground()))g.FillRectangle(bg,Chart);
            for(int i=0;i<=4;i++)
            {
                int y=Chart.Top+Chart.Height*i/4, x=Chart.Left+Chart.Width*i/4;
                g.DrawLine(rail,Chart.Left,y,Chart.Right,y);
                g.DrawLine(rail,x,Chart.Top,x,Chart.Bottom);
            }
        }
        GraphicsState drawing=g.Save();
        g.SetClip(new Rectangle(Chart.Left-1,Chart.Top-1,Chart.Width+3,Chart.Height+3));
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Curve(g,load,ProcessorWidgetStyle.LoadTrace);
        Curve(g,memory,ProcessorWidgetStyle.Memory);
        Curve(g,heat,Red);
        g.Restore(drawing);
    }

    private static void Value(Graphics g,string value,string widthReference,Font font,Color color,Rectangle area,bool right=false)
    {
        using(var brush=new SolidBrush(color))
            WidgetTitle.FitLine(g,value,widthReference,font,brush,area,right);
    }

    private void Curve(Graphics g,double[] values,Color color)
    {
        using(var pen=new Pen(color,1.35f))
        {
            PointF? prior=null;
            int visible=Math.Min(count,duration);
            int first=(next+values.Length-visible)%values.Length;
            for(int i=0;i<visible;i++)
            {
                double value=values[(first+i)%values.Length];
                if(value<0) { prior=null; continue; }
                var point=new PointF(Chart.Right-(visible-1-i)*Chart.Width/(float)(duration-1),
                    Chart.Bottom-Chart.Height*(float)Math.Min(100,value)/100);
                if(prior.HasValue)g.DrawLine(pen,prior.Value,point);
                prior=point;
            }
        }
    }

    protected override bool IsButton(Point p)
    {
        return CardButton.Contains(p)||TempButton.Contains(p)||FanButton.Contains(p)||
            (ChartVisible && DurationButton.Contains(p));
    }

    protected override void ClickAt(Point p)
    {
        if(CardButton.Contains(p))MenuAt(CardButton,FillCards);
        else if(ChartVisible && DurationButton.Contains(p))MenuAt(DurationButton,FillDurations);
        else if(TempButton.Contains(p)) MenuAt(TempButton,items=>FillSensors(items,false));
        else if(FanButton.Contains(p)) MenuAt(FanButton,items=>FillSensors(items,true));
    }

    protected override void AddMenu(ToolStripItemCollection items)
    {
        var card=new ToolStripMenuItem("Carte graphique");
        var temp=new ToolStripMenuItem("Température");
        var speed=new ToolStripMenuItem("Ventilateur");
        FillCards(card.DropDownItems);
        FillSensors(temp.DropDownItems,false);
        FillSensors(speed.DropDownItems,true);
        items.Add(card); items.Add(temp); items.Add(speed);
        if(ChartVisible)
        {
            var time=new ToolStripMenuItem("Durée du graphique…");
            FillDurations(time.DropDownItems);
            items.Add(time);
        }
    }

    private void FillDurations(ToolStripItemCollection items)
    {
        foreach(int seconds in Durations)
        {
            int choice=seconds;
            Choice(items,WidgetChart.DurationLabel(choice),duration==choice,delegate
            {
                duration=choice;
                RefreshPanel();
            });
        }
    }

    private void FillCards(ToolStripItemCollection items)
    {
        Choice(items,"Automatique",cardKey.Length==0,delegate { cardKey=""; RefreshAdapter(); RefreshPanel(); });
        for(int i=0;i<cards.Count;i++)
        {
            GpuReading gpu=cards[i];
            Choice(items,"GPU "+(i+1)+" · "+gpu.Name,gpu.Key==cardKey,delegate
            {
                cardKey=gpu.Key; RefreshAdapter(); RefreshPanel();
            });
        }
    }

    private void FillSensors(ToolStripItemCollection items,bool isFan)
    {
        if(active==null)return;
        string key=active.Key+(isFan?"/fan":"/temp");
        Choice(items,"Automatique",!sensorChoices.ContainsKey(key),delegate
        {
            sensorChoices.Remove(key); RefreshSensors(); RefreshPanel();
        });
        List<SensorReading> available=isFan?sensors.Fans:sensors.Temperatures;
        if(available.Count==0)
        {
            items.Add(new ToolStripMenuItem("Capteurs : activer HWiNFO ou Libre Hardware Monitor") { Enabled=false });
            return;
        }
        SensorReading picked=isFan?fan:temperature;
        foreach(SensorReading entry in available)
        {
            SensorReading option=entry;
            string display=entry.Device+" · "+entry.Name+" · "+entry.Format(isFan?"tr/min":"°C");
            Choice(items,display,sensorChoices.ContainsKey(key)&&picked!=null&&picked.Id==entry.Id,delegate
            {
                sensorChoices[key]=option.Id; RefreshSensors(); RefreshPanel();
            });
        }
    }

    protected override void LoadSettings(RegistryKey key)
    {
        cardKey=key.GetValue("Card") as string ?? "";
        object savedDuration=key.GetValue("Duration");
        if(savedDuration is int && Array.IndexOf(Durations,(int)savedDuration)>=0)
            duration=(int)savedDuration;
        foreach(string value in key.GetValueNames())
            if(value.StartsWith("Sensor:",StringComparison.Ordinal) && key.GetValue(value) is string)
                sensorChoices[value.Substring(7)]=(string)key.GetValue(value);
    }

    protected override void SaveSettings(RegistryKey key)
    {
        key.SetValue("Card",cardKey);
        foreach(string value in key.GetValueNames())
            if(value.StartsWith("Sensor:",StringComparison.Ordinal) && !sensorChoices.ContainsKey(value.Substring(7)))
                key.DeleteValue(value,false);
        foreach(KeyValuePair<string,string> item in sensorChoices)key.SetValue("Sensor:"+item.Key,item.Value);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            sensorFont.Dispose();
            loadFont.Dispose();
        }
        base.Dispose(disposing);
    }

}

}
