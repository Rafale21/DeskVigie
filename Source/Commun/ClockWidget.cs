using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class ClockWidget : SuitePanel
{
    private static readonly string[] Regions={"fr-FR","en-GB","en-US","en-CA","de-DE","es-ES",
        "pt-BR","zh-CN","hi-IN","ar-SA","bn-BD","ru-RU","ur-PK"};
    private static readonly string[] KlingonDays={"jaj wa'","DaSjaj","povjaj","ghItlhjaj","loghjaj","buqjaj","ghInjaj"};
    private readonly Font timeFont=new Font("Segoe UI",26,FontStyle.Regular,GraphicsUnit.Pixel);
    private static readonly Rectangle CompactTime=new Rectangle(100,4,50,17);
    private static readonly Color HandColor=Color.FromArgb(220,224,230);
    private int mode;
    private string region="";
    private DateTime now=DateTime.Now;
    private Rectangle Face { get {return mode==0?CompactTime:new Rectangle(4,21,146,mode==2?76:31);} }
    private Rectangle DateRow { get { return new Rectangle(4,Face.Bottom+1,146,15); } }

    public ClockWidget(WidgetInstance instance):base(instance,"Gadget Horloge",498)
    {
        Initialize(0);
        ResizeClock();
    }

    private void ResizeClock(){ChangeHeight(DateRow.Bottom+2);}
    protected override void UpdateSample(){now=DateTime.Now;}

    protected override void Draw(Graphics g)
    {
        Header(g,"HORLOGE",mode==0?98:150);
        CultureInfo weekCulture=region==""||region=="iso"?CultureInfo.CurrentCulture:CultureInfo.GetCultureInfo(region);
        if(mode==2)DrawAnalog(g);
        else if(mode==0)
            Label(g,now.ToString("HH:mm",CultureInfo.InvariantCulture),Heading,Light,CompactTime,true);
        else
            Center(g,now.ToString("h:mm",CultureInfo.InvariantCulture)+(now.Hour<12?" AM":" PM"),timeFont,Light,Face);

        string week=WeekLabel(weekCulture);
        Rectangle weekArea=WeekArea;
        Label(g,week,Normal,Muted,weekArea,true);
        var dateArea=Rectangle.FromLTRB(DateRow.Left,DateRow.Top,weekArea.Left-2,DateRow.Bottom);
        using(var brush=new SolidBrush(Light))
            WidgetTitle.Draw(g,DateLabel(now,UiText.Language,CultureInfo.CurrentCulture),Normal,brush,dateArea);
    }

    internal static string DateLabel(DateTime date,int language,CultureInfo systemCulture)
    {
        string code=UiLanguages.CultureName(language);
        if(code=="tlh")
            return KlingonDays[(int)date.DayOfWeek]+" "+date.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
        CultureInfo culture=systemCulture.TwoLetterISOLanguageName==code
            ?systemCulture:CultureInfo.GetCultureInfo(code);
        return date.ToString("dddd d MMM yyyy",culture);
    }

    private Rectangle WeekArea { get { return Rectangle.FromLTRB(122,DateRow.Top,DateRow.Right,DateRow.Bottom); } }

    private string WeekLabel(CultureInfo culture)
    {
        string localized=UiText.T("Semaine");
        string initial=StringInfo.GetNextTextElement(localized).ToLowerInvariant();
        return initial+WeekNumber(now,culture,region=="iso").ToString(CultureInfo.InvariantCulture);
    }

    private static void Center(Graphics g,string text,Font font,Color color,Rectangle area)
    {
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            g.DrawString(text,font,brush,area,format);
    }

    internal static int WeekNumber(DateTime date,CultureInfo culture,bool iso)
    {
        DateTimeFormatInfo format=culture.DateTimeFormat;
        if(iso || (format.Calendar is GregorianCalendar && format.CalendarWeekRule==CalendarWeekRule.FirstFourDayWeek &&
            format.FirstDayOfWeek==DayOfWeek.Monday))
        {
            DateTime thursday=date.AddDays(3-((int)date.DayOfWeek+6)%7);
            return 1+(thursday.DayOfYear-1)/7;
        }
        Calendar calendar=format.Calendar;
        if(format.CalendarWeekRule==CalendarWeekRule.FirstDay)
        {
            int untilWeekEnd=((int)format.FirstDayOfWeek+6-(int)date.DayOfWeek+7)%7;
            if(calendar.GetYear(date.AddDays(untilWeekEnd))!=calendar.GetYear(date))return 1;
        }
        return calendar.GetWeekOfYear(date,format.CalendarWeekRule,format.FirstDayOfWeek);
    }

    private void DrawAnalog(Graphics g)
    {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color accent=AccentColor();
        Color detail=accent.GetBrightness()<0.20f?Light:accent;
        const int x=77,y=59,r=33;
        using(var rim=new Pen(detail,1.3f))
        using(var marks=new Pen(Muted,1f))
        using(var hour=new Pen(HandColor,2.4f){EndCap=LineCap.Round})
        using(var minute=new Pen(HandColor,1.8f){EndCap=LineCap.Round})
        using(var second=new Pen(HandColor,1.0f))
        using(var center=new SolidBrush(HandColor))
        {
            g.DrawEllipse(rim,x-r,y-r,2*r,2*r);
            for(int i=0;i<12;i++)
                g.DrawLine(marks,PointOnFace(x,y,i/12d,i%3==0?25:28),PointOnFace(x,y,i/12d,30));
            g.DrawLine(hour,new PointF(x,y),PointOnFace(x,y,(now.Hour%12+now.Minute/60d)/12,17));
            g.DrawLine(minute,new PointF(x,y),PointOnFace(x,y,(now.Minute+now.Second/60d)/60,24));
            g.DrawLine(second,new PointF(x,y),PointOnFace(x,y,now.Second/60d,28));
            g.FillEllipse(center,x-2,y-2,4,4);
        }
        g.Restore(state);
    }

    private static PointF PointOnFace(int x,int y,double fraction,int length)
    {
        double angle=2*Math.PI*fraction;
        return new PointF(x+(float)Math.Sin(angle)*length,y-(float)Math.Cos(angle)*length);
    }

    protected override bool IsButton(Point p){return Face.Contains(p)||WeekArea.Contains(p);}
    protected override void ClickAt(Point p)
    {
        if(Face.Contains(p)){mode=(mode+1)%3;SaveCurrentSettings();ResizeClock();RefreshPanel();}
        else if(WeekArea.Contains(p))MenuAt(WeekArea,WeekOptions);
    }

    private void WeekOptions(ToolStripItemCollection items)
    {
        AddRegion(items,"","Automatique");
        AddRegion(items,"iso","ISO 8601");
        items.Add(new ToolStripSeparator());
        foreach(string code in Regions)AddRegion(items,code,CultureInfo.GetCultureInfo(code).NativeName);
    }

    private void AddRegion(ToolStripItemCollection items,string code,string label)
    {
        Choice(items,label,region==code,delegate {region=code;RefreshPanel();});
    }

    protected override void LoadSettings(RegistryKey key)
    {
        mode=Math.Max(0,Math.Min(2,Convert.ToInt32(key.GetValue("ClockMode",0))));
        region=key.GetValue("WeekRegion") as string??"";
        if(region!="iso"&&Array.IndexOf(Regions,region)<0)region="";
    }

    protected override void SaveSettings(RegistryKey key)
    {
        key.SetValue("ClockMode",mode);
        key.SetValue("WeekRegion",region);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)timeFont.Dispose();
        base.Dispose(disposing);
    }
}
