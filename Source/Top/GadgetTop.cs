using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Top
{
internal sealed class TopController : IDisposable
{
    private readonly List<TopTile> tiles=new List<TopTile>();
    private readonly List<NetworkInterface> adapters=new List<NetworkInterface>();
    private readonly TopSampler sampler=new TopSampler();
    private readonly Timer timer=new Timer { Interval=1000 };
    private NetworkTrace trace;
    private DiskTrace diskTrace;
    private Task retiringDisk;
    private Task<RankEntry[]> diskTask;
    private RankEntry[] diskRank=new RankEntry[0];
    private Task retiring;
    private Task<TopSampler.ProcessSample> processTask;
    private Task<Dictionary<int,double>> vramTask,gpuTask;
    private TopSampler.ProcessSample processes=new TopSampler.ProcessSample();
    private Dictionary<int,double> vram,gpuUsage;
    private bool vramSampled,gpuSampled;
    private int tick;

    public TopController(){timer.Tick+=delegate { Refresh(); };}

    public TopTile Create(Metric metric,WidgetInstance instance,bool max,Action elevate)
    {
        var tile=new TopTile(metric,Screen.PrimaryScreen.WorkingArea,(int)metric,elevate,instance,adapters,max);
        tiles.Add(tile);
        tile.Disposed+=delegate { tiles.Remove(tile); UpdateScheduling(); };
        tile.VisibleChanged+=delegate { UpdateScheduling(); };
        return tile;
    }

    private void UpdateScheduling()
    {
        bool any=false,net=false,disk=false;
        foreach(TopTile tile in tiles)
        {
            if(!tile.Visible)continue;
            any=true;
            net|=tile.Kind==Metric.NET;
            disk|=tile.Kind==Metric.DISK;
        }
        if(any)timer.Start();
        else timer.Stop();
        if(!net)RetireTrace();
        if(!disk && diskTrace!=null)
        {
            DiskTrace old=diskTrace;
            diskTrace=null;
            diskRank=new RankEntry[0];
            if(diskTask!=null)diskTask.ContinueWith(task=>{var ignored=task.Exception;},
                TaskContinuationOptions.OnlyOnFaulted);
            diskTask=null;
            retiringDisk=Task.Factory.StartNew(old.Dispose,System.Threading.CancellationToken.None,
                TaskCreationOptions.None,TaskScheduler.Default);
        }
    }

    private void RetireTrace()
    {
        if(trace==null)return;
        NetworkTrace old=trace;
        trace=null;
        retiring=Task.Factory.StartNew(old.Dispose,System.Threading.CancellationToken.None,
            TaskCreationOptions.None,TaskScheduler.Default);
    }

    private void Refresh()
    {
        bool cpu=false,ram=false,gpu=false,gpuLoad=false,net=false,disk=false;
        foreach(TopTile tile in tiles)
        {
            if(!tile.Visible)continue;
            cpu|=tile.Kind==Metric.CPU;ram|=tile.Kind==Metric.RAM;
            gpu|=tile.Kind==Metric.VRAM;gpuLoad|=tile.Kind==Metric.GPU;net|=tile.Kind==Metric.NET;disk|=tile.Kind==Metric.DISK;
        }
        if(!cpu&&!ram&&!gpu&&!gpuLoad&&!net&&!disk)return;
        if(disk&&diskTrace==null&&(retiringDisk==null||retiringDisk.IsCompleted))diskTrace=new DiskTrace();
        else if(diskTrace!=null&&tick%8==0)diskTrace.RefreshDevices();
        if(net&&trace==null&&(retiring==null||retiring.IsCompleted))trace=new NetworkTrace(1);
        if(processTask!=null&&processTask.IsCompleted)
        {
            if(processTask.Status==TaskStatus.RanToCompletion)processes=processTask.Result;
            else if(processTask.IsFaulted)processTask.Exception.Handle(error=>true);
            processTask=null;
        }
        if(vramTask!=null&&vramTask.IsCompleted)
        {
            vram=vramTask.Status==TaskStatus.RanToCompletion?vramTask.Result:null;
            if(vramTask.IsFaulted)vramTask.Exception.Handle(error=>true);
            vramSampled=true;
            vramTask=null;
        }

        if(gpuTask!=null&&gpuTask.IsCompleted)
        {
            gpuUsage=gpuTask.Status==TaskStatus.RanToCompletion?gpuTask.Result:null;
            if(gpuTask.IsFaulted)gpuTask.Exception.Handle(error=>true);
            gpuSampled=true;
            gpuTask=null;
        }

        if(trace!=null&&(tick%3==0||adapters.Count==0))
        {
            trace.RefreshInterfaces();
            adapters.Clear();
            adapters.AddRange(trace.Interfaces);
        }
        bool networkAvailable=trace!=null&&trace.Available;
        var traffic=networkAvailable?trace.TakeRates():null;
        RankEntry[] cpuRank=cpu?TopSampler.Highest(processes.Cpu):null;
        RankEntry[] ramRank=ram?TopSampler.Highest(TopSampler.GroupRam(processes.Ram)):null;
        RankEntry[] gpuRank=gpu&&vram!=null?TopSampler.Highest(TopSampler.ByProcess(vram,processes.Names)):new RankEntry[0];
        RankEntry[] usageRank=gpuLoad&&gpuUsage!=null?
            TopSampler.Highest(TopSampler.ByProcess(gpuUsage,processes.Names)):new RankEntry[0];
        if(diskTask!=null&&diskTask.IsCompleted)
        {
            diskRank=diskTask.Status==TaskStatus.RanToCompletion?diskTask.Result:new RankEntry[0];
            if(diskTask.IsFaulted)diskTask.Exception.Handle(error=>true);
            diskTask=null;
        }
        var networkRanks=new Dictionary<string,RankEntry[]>();
        foreach(TopTile tile in tiles)
        {
            if(!tile.Visible)continue;
            switch(tile.Kind)
            {
                case Metric.CPU:
                    tile.UpdateItems(cpuRank,tick<2?"Mesure…":"Au repos");break;
                case Metric.RAM:
                    tile.UpdateItems(ramRank,"Mesure…");break;
                case Metric.VRAM:
                    tile.UpdateItems(gpuRank,!vramSampled?"Mesure…":vram==null?"Indisponible":"Aucune VRAM");break;
                case Metric.GPU:
                    tile.UpdateItems(usageRank,!gpuSampled?"Mesure…":gpuUsage==null?"Indisponible":"Au repos");break;
                case Metric.DISK:
                    tile.UpdateItems(diskRank,diskTrace==null?"Mesure…":diskTrace.Status);break;
                case Metric.NET:
                    string key=tile.Adapter+"|"+tile.Direction;
                    RankEntry[] rank;
                    if(!networkRanks.TryGetValue(key,out rank))
                    {
                        rank=networkAvailable?TopSampler.Highest(TopSampler.ByProcess(traffic(tile.Adapter,tile.Direction),
                            processes.Names)):new RankEntry[0];
                        networkRanks.Add(key,rank);
                    }
                    tile.UpdateItems(rank,networkAvailable?"Au repos":trace==null?"Mesure…":trace.Status);
                    break;
            }
        }
        if(diskTrace!=null&&diskTask==null)
        {
            DiskTrace current=diskTrace;
            var names=processes.Names;
            diskTask=Task.Factory.StartNew(()=>TopSampler.Highest(current.TakeRanks(names)),
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        }
        if(processTask==null)
            processTask=Task.Factory.StartNew<TopSampler.ProcessSample>(()=>sampler.ReadProcesses(cpu,ram),
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        if(gpuLoad&&gpuTask==null)
            gpuTask=Task.Factory.StartNew<Dictionary<int,double>>(GpuMonitor.ReadProcessUsage,
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        if(gpu&&vramTask==null&&(tick%3==0||!vramSampled))
            vramTask=Task.Factory.StartNew<Dictionary<int,double>>(TopSampler.ReadVram,
                System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        tick++;
    }

    public static bool IsAdministrator()
    {
        using(WindowsIdentity identity=WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public void Dispose()
    {
        timer.Dispose();
        if(trace!=null)trace.Dispose();
        if(diskTrace!=null)diskTrace.Dispose();
    }
}

internal sealed class TopTile : Form, IWidgetSettings
{
    private const int WidgetWidth = 80, BodyWidth = WidgetWidth - 2 * LayeredWidget.HaloRadius, BodyHeight = 89;
    private const int RowTop = 18, RowHeight = 13;
    private const int WmMoving = 0x0216, WmNonClientLeftDown = 0x00A1, CaptionHit = 2;
    private static readonly string[] ThemeNames = { "Orange", "Bleu", "Vert", "Violet", "Rouge", "Noir", "Gris foncé", "Gris", "Blanc" };
    private static readonly Color[] ThemeColors = { Color.FromArgb(255, 128, 0), Color.Blue, Color.Lime,
        Color.FromArgb(128, 0, 255), Color.Red, Color.Black, Color.FromArgb(64, 64, 64), Color.Gray, Color.White };
    private static readonly Color[] MetricColors = { Color.FromArgb(255, 168, 74),
        Color.FromArgb(95, 220, 244), Color.FromArgb(219, 171, 255), Color.FromArgb(153, 241, 161),Color.FromArgb(241,245,249),ProcessorWidgetStyle.LoadTrace };
    private readonly Font tiny = new Font("Segoe UI",8,FontStyle.Regular,GraphicsUnit.Pixel);
    private readonly Font small = new Font("Segoe UI", 10, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font title = WidgetTitle.Create();
    private readonly ToolTip tip = new ToolTip();
    private WidgetAppearance appearance;
    private readonly ToolStripMenuItem themeMenu = new ToolStripMenuItem("Thème");
    private readonly ToolStripMenuItem transparentItem = new ToolStripMenuItem("Transparent") { CheckOnClick = true };
    private readonly WidgetInstance instance;
    private readonly Action requestElevation;
    private readonly bool canRequestElevation;
    private static readonly Rectangle StatusArea=new Rectangle(3,20,BodyWidth-6,14);
    private bool ElevationRequired { get {return canRequestElevation && status=="Admin requis";} }
    private readonly List<NetworkInterface> interfaces;
    private readonly ContextMenuStrip filterMenu = new ContextMenuStrip();
    private readonly Rectangle netButton = new Rectangle(3, 3, 35, 15);
    private readonly Rectangle directionButton = new Rectangle(40, 3, BodyWidth - 43, 15);
    private Point pressedPoint;
    private RankEntry pressedEntry;
    private readonly bool maxMode;
    private readonly Rectangle resetButton = new Rectangle(63, 3, 9, 15);
    private readonly PopupClickGuard popupGuard=new PopupClickGuard();
    private Rectangle activeFilter;
    private readonly Dictionary<string,RankEntry> peaks=new Dictionary<string,RankEntry>(StringComparer.OrdinalIgnoreCase);
    public string Adapter { get; private set; }
    public NetDirection Direction { get; private set; }
    private string Settings { get { return instance.SettingsKey; } }
    private readonly float scale;
    private int PaddingPx { get { return (int)Math.Round(LayeredWidget.HaloRadius * scale); } }
    private int theme;
    private bool transparent, snap = true, pressed;
    private IntPtr snapHandle;
    private Rectangle dragBounds;
    private RankEntry[] items = new RankEntry[0];
    private string status = "Mesure…";

    public readonly Metric Kind;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);

    public TopTile(Metric kind, Rectangle work, int slot, Action elevate, WidgetInstance instance, List<NetworkInterface> interfaces, bool maxMode)
    {
        Kind = kind;
        this.instance = instance;
        this.interfaces = interfaces;
        this.maxMode = maxMode;
        requestElevation = elevate;
        canRequestElevation = (kind==Metric.NET||kind==Metric.DISK) && !TopController.IsAdministrator();
        Adapter = "";
        Text = (maxMode ? "Top Max " : "Top ") + Kind;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = instance.ReadTopMost();
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(18, 21, 26);
        using (Graphics graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
        ClientSize = new Size((int)Math.Ceiling(WidgetWidth * scale),
            (int)Math.Ceiling(BodyHeight * scale) + 2 * PaddingPx);
        int margin = (int)Math.Round(18 * scale);
        // Place the half-width cards in two columns.
        int top = Math.Max(work.Top, Math.Min(work.Top + margin + (int)Math.Round(380 * scale),
            work.Bottom - 3 * Height - margin));
        Location = new Point(work.Right - Width * (2 - (slot % 2)) - margin, top + slot / 2 * Height + 12 * (instance.Slot - 1));
        Restore();
        Rectangle area = Screen.FromPoint(Location).WorkingArea;
        Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)),
            Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        BuildMenu();
        popupGuard.Bind(filterMenu,this,()=>activeFilter,LogicalPoint);
        WidgetFlash.Register(this,RefreshDisplay);
    }

    private void BuildMenu()
    {
        ContextMenuStrip = new ContextMenuStrip();
        var pin = instance.TopMostMenu(this);
        ContextMenuStrip.Opening+=delegate { pin.Checked=TopMost; };
        ContextMenuStrip.Items.Add(pin);
        var magnet = new ToolStripMenuItem("Aimantation aux bords") { CheckOnClick = true, Checked = snap };
        magnet.CheckedChanged += delegate { snap = magnet.Checked; SaveCurrentSettings(); };
        ContextMenuStrip.Items.Add(magnet);
        for (int i = 0; i < ThemeNames.Length; i++)
        {
            var choice = new ToolStripMenuItem(ThemeNames[i]) { Checked = i == theme, Tag = i };
            choice.Click += delegate(object sender, EventArgs e)
            {
                theme = (int)((ToolStripMenuItem)sender).Tag;
                UpdateChecks();
                appearance.Publish();
                SaveCurrentSettings();
                RefreshDisplay();
            };
            themeMenu.DropDownItems.Add(choice);
        }
        transparentItem.Checked = transparent;
        transparentItem.Click += delegate
        {
            transparent = transparentItem.Checked;
            appearance.Publish();
            SaveCurrentSettings();
            RefreshDisplay();
        };
        themeMenu.DropDownItems.Add(new ToolStripSeparator());
        themeMenu.DropDownItems.Add(transparentItem);
        appearance=new WidgetAppearance(this,Settings,()=>theme,()=>transparent,(index,alpha)=>
        {
            theme=index;transparent=alpha;UpdateChecks();transparentItem.Checked=alpha;
        },RefreshDisplay);
        appearance.AddTheme(themeMenu);
        ContextMenuStrip.Items.Add(themeMenu);
        appearance.AddHelpAndLanguage(ContextMenuStrip.Items);
        ContextMenuStrip.Opening+=delegate { UiText.Localize(ContextMenuStrip.Items); };
        if (canRequestElevation)
            ContextMenuStrip.Items.Add("Relancer les widgets en administrateur", null,
                delegate { BeginInvoke(new MethodInvoker(requestElevation)); });
        ContextMenuStrip.Items.Add(new ToolStripSeparator());
        if(maxMode)ContextMenuStrip.Items.Add("Réinitialiser les maxima",null,delegate { ResetPeaks(); });
        ContextMenuStrip.Items.Add("Quitter", null, delegate { Close(); });
    }

    private void UpdateChecks()
    {
        for (int i = 0; i < ThemeNames.Length; i++)
            ((ToolStripMenuItem)themeMenu.DropDownItems[i]).Checked = i == theme;
    }

    public void UpdateItems(RankEntry[] ranked, string emptyStatus)
    {
        if(maxMode)
        {
            foreach(RankEntry entry in ranked)
            {
                string key=PeakKey(entry);
                RankEntry prior;
                if(!peaks.TryGetValue(key,out prior)||entry.Value>prior.Value)peaks[key]=entry;
            }
            items=TopSampler.Highest(peaks.Values);
            // Once displaced, a past peak cannot return unless a new sample reaches the ranking.
            peaks.Clear();
            foreach(RankEntry entry in items)peaks.Add(PeakKey(entry),entry);
        }
        else items = ranked;
        status = emptyStatus;
        RefreshDisplay();
    }

    private string PeakKey(RankEntry entry)
    {
        return Kind==Metric.RAM?entry.Name:entry.Pid+":"+entry.Name+":"+entry.Drive;
    }

    private void ResetPeaks()
    {
        peaks.Clear();
        items=new RankEntry[0];
        status="Réinitialisé";
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (!IsHandleCreated || !Visible) return;
        if(appearance!=null)appearance.Poll(ThemeColors[theme]);
        try
        {
            LayeredWidget.SetLayered(Handle, transparent);
            if (transparent) LayeredWidget.Draw(Handle, ClientSize, Render);
            else Invalidate();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            if (!transparent) throw;
            transparent = false;
            transparentItem.Checked = false;
            LayeredWidget.SetLayered(Handle, false);
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!transparent) Render(e.Graphics);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshDisplay();
    }

    private string Format(double value)
    {
        if(Kind==Metric.DISK && value<1)return value.ToString("0.##")+"%";
        if(Kind==Metric.CPU||Kind==Metric.DISK||Kind==Metric.GPU)return value.ToString(value<10?"0.#":"0")+"%";
        double step = Kind == Metric.NET ? 1000 : 1024;
        string[] units = { "", " K", " M", " G", " T" };
        int index = 0;
        while (value >= step && index < units.Length - 1) { value /= step; index++; }
        return value.ToString(index > 0 && value < 10 ? "0.#" : "0") + units[index];
    }

    private void Render(Graphics g)
    {
        g.TranslateTransform(PaddingPx, PaddingPx);
        g.ScaleTransform(scale, scale);
        g.TextRenderingHint = transparent ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
        using (var bar = new SolidBrush(appearance.Bar(ThemeColors[theme])))
        using (var light = new SolidBrush(Color.FromArgb(241, 245, 249)))
        using (var muted = new SolidBrush(Color.FromArgb(171, 183, 197)))
        using (var metric = new SolidBrush(MetricColors[(int)Kind]))
        using (var outline = new Pen(Color.FromArgb(47, 54, 64)))
        using (var label = new StringFormat
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
            LineAlignment = StringAlignment.Center
        })
        using (var right = new StringFormat(label) { Alignment = StringAlignment.Far, Trimming = StringTrimming.None })
        {
            if (!transparent) g.DrawRectangle(outline, 0, 0, BodyWidth - 1, BodyHeight - 1);
            g.FillRectangle(bar, 1, 1, BodyWidth - 2, 2);
            WidgetTitle.DrawHeader(g,Kind==Metric.DISK?"DISQ":Kind.ToString(),title,light,maxMode && Kind==Metric.NET?27:43);
            if(maxMode)
            {
                g.DrawString("Max",small,muted,new Rectangle(44,3,19,15),right);
                g.DrawString("↻",small,metric,resetButton,label);
            }
            string unit = Kind == Metric.NET ? (Direction == NetDirection.Total ? "Tot ▾" :
                Direction == NetDirection.Emission ? "UP ▾" : "DL ▾") : (Kind == Metric.CPU||Kind==Metric.GPU) ? "%" : "";
            if(!maxMode || Kind==Metric.NET)
            {
                Rectangle modeArea=maxMode?DirectionArea:directionButton;
                string displayedMode=maxMode?unit.Replace(" ▾",""):unit;
                g.DrawString(displayedMode,maxMode?tiny:small,muted,modeArea,right);
            }
            if(ElevationRequired)
            {
                using(var link=new Font(small,FontStyle.Underline))
                    g.DrawString(UiText.T(status),link,metric,StatusArea,label);
            }
            else if(items.Length==0)
                g.DrawString(UiText.T(status),small,muted,StatusArea,label);
            for (int i = 0; !ElevationRequired && i < items.Length; i++)
            {
                int y = RowTop + i * RowHeight;
                RankEntry entry=items[i];
                string value=Format(entry.Value);
                using(var measure=StringFormat.GenericTypographic)
                {
                    const int left=1, rightEdge=BodyWidth-2, columnGap=4;
                    int valueRight=rightEdge;
                    if(entry.Drive!='\0')
                    {
                        string drive=entry.Drive.ToString();
                        int width=(int)Math.Ceiling(g.MeasureString(drive,small,256,measure).Width)+1;
                        valueRight=rightEdge-width-1;
                        using(var ink=new SolidBrush(DiskColors.ForLetter(entry.Drive)))
                            WidgetTitle.TightLine(g,drive,small,ink,new Rectangle(valueRight+1,y,width,RowHeight),false,true);
                    }
                    int valueWidth=(int)Math.Ceiling(g.MeasureString(value,small,256,measure).Width)+1;
                    int valueLeft=valueRight-valueWidth;
                    int nameWidth=Math.Max(0,Math.Min(42,valueLeft-left-columnGap));
                    if(nameWidth>0)
                        DrawProcessName(g,entry.Name.TrimStart(),light,new Rectangle(left,y,nameWidth,RowHeight));
                    WidgetTitle.TightLine(g,value,small,metric,new Rectangle(valueLeft,y,valueWidth,RowHeight),false,true);
                }
            }
        }
        WidgetFlash.Paint(this,g,new Rectangle(0,0,BodyWidth,BodyHeight));
    }

    private void DrawProcessName(Graphics g,string name,Brush ink,Rectangle area)
    {
        using(var format=StringFormat.GenericTypographic)
        {
            format.Alignment=StringAlignment.Near;
            format.LineAlignment=StringAlignment.Center;
            format.FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
            if(g.MeasureString(name,small,512,format).Width>area.Width)
            {
                const string ellipsis="…";
                int[] boundaries=System.Globalization.StringInfo.ParseCombiningCharacters(name);
                int kept=0;
                foreach(int boundary in boundaries)
                {
                    if(g.MeasureString(name.Substring(0,boundary)+ellipsis,small,512,format).Width>area.Width)break;
                    kept=boundary;
                }
                name=name.Substring(0,kept)+ellipsis;
            }
            var state=g.Save();
            g.SetClip(area,CombineMode.Intersect);
            g.DrawString(name,small,ink,new PointF(area.Left,area.Top+area.Height/2f),format);
            g.Restore(state);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Size tolerance = SystemInformation.DragSize;
        dragBounds = new Rectangle(e.X - tolerance.Width / 2, e.Y - tolerance.Height / 2, tolerance.Width, tolerance.Height);
        pressedPoint = LogicalPoint(e.Location);
        if(popupGuard.Consumes(pressedPoint))pressedPoint=new Point(-1,-1);
        pressedEntry=EntryAt(pressedPoint);
        Capture = true;
        pressed = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (pressed && (e.Button & MouseButtons.Left) != 0 && !dragBounds.Contains(e.Location))
        {
            pressed = false;
            Capture = false;
            Point screen = System.Windows.Forms.Cursor.Position;
            int coordinates = unchecked((int)((uint)(ushort)screen.X | ((uint)(ushort)screen.Y << 16)));
            SendMessage(Handle, WmNonClientLeftDown, (IntPtr)CaptionHit, (IntPtr)coordinates);
            return;
        }

        Point point = LogicalPoint(e.Location);
        Cursor = (Kind == Metric.NET && (AdapterArea.Contains(point) || DirectionArea.Contains(point))) ||
            (maxMode && resetButton.Contains(point)) || IsElevationLink(point) || EntryAt(point)!=null ? Cursors.Hand : Cursors.Default;
        int y = point.Y - RowTop;
        int index = y < 0 ? -1 : y / RowHeight;
        string text = "";
        if (!ElevationRequired && index >= 0 && index < items.Length)
        {
            RankEntry item = items[index];
            string amount = Kind == Metric.DISK ? item.Value.ToString("0.#")+" % · "+item.Drive+":" :
                (Kind == Metric.CPU||Kind==Metric.GPU) ? item.Value.ToString("0.#") + " %" :
                item.Value.ToString("N0") + (Kind == Metric.NET ? " o/s" : " octets");
            text = item.Name + (Kind == Metric.RAM ? " · " + item.Count + " processus" : " (PID " + item.Pid + ")") + "\n" + amount;
        }
        else if (Kind == Metric.NET && AdapterArea.Contains(point))
        {
            NetworkInterface nic = interfaces.Find(entry => entry.Id == Adapter);
            text = Adapter.Length == 0 ? "Toutes les interfaces" : nic == null ? "Interface absente" : nic.Name;
        }
        else if(maxMode && resetButton.Contains(point))text="Réinitialiser les maxima";
        else if (IsElevationLink(point))
            text = Kind==Metric.DISK ? "Relancer les widgets en administrateur" : "Lancer les Top en administrateur pour mesurer les débits par processus.";
        if (tip.GetToolTip(this) != UiText.T(text)) tip.SetToolTip(this, UiText.T(text));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !pressed) return;
        pressed = false;
        Capture = false;
        if (!dragBounds.Contains(e.Location)) return;
        Point point = LogicalPoint(e.Location);
        if(IsElevationLink(point) && IsElevationLink(pressedPoint))requestElevation();
        else if(maxMode && resetButton.Contains(point) && resetButton.Contains(pressedPoint))ResetPeaks();
        else if(Kind==Metric.NET && AdapterArea.Contains(point) && AdapterArea.Contains(pressedPoint))OpenFilter(true);
        else if(Kind==Metric.NET && DirectionArea.Contains(point) && DirectionArea.Contains(pressedPoint))OpenFilter(false);
        else if(pressedEntry!=null && point.Y>=RowTop &&
            (point.Y-RowTop)/RowHeight==(pressedPoint.Y-RowTop)/RowHeight) TaskManagerLink.Open(pressedEntry);
    }

    private Point LogicalPoint(Point point)
    {
        return new Point((int)Math.Floor((point.X - PaddingPx) / scale),
            (int)Math.Floor((point.Y - PaddingPx) / scale));
    }

    private Rectangle AdapterArea { get {return maxMode?Rectangle.FromLTRB(3,3,27,18):netButton;} }
    private Rectangle DirectionArea { get {return maxMode?Rectangle.FromLTRB(27,3,44,18):directionButton;} }

    private bool IsElevationLink(Point point){return ElevationRequired && StatusArea.Contains(point);}

    private RankEntry EntryAt(Point point)
    {
        if(ElevationRequired || point.Y<RowTop || point.X<2 || point.X>=BodyWidth-2)return null;
        int row=(point.Y-RowTop)/RowHeight;
        return row<items.Length?items[row]:null;
    }

    private void OpenFilter(bool selectAdapter)
    {
        if (filterMenu.Visible) { filterMenu.Close(); return; }
        while (filterMenu.Items.Count > 0)
        {
            ToolStripItem item = filterMenu.Items[0];
            filterMenu.Items.RemoveAt(0);
            item.Dispose();
        }
        if (selectAdapter)
        {
            AddFilter("Toutes les interfaces", Adapter.Length == 0, delegate { Adapter = ""; });
            foreach (NetworkInterface nic in interfaces)
            {
                string id = nic.Id;
                AddFilter(nic.Name, id == Adapter, delegate { Adapter = id; });
            }
        }
        else
        {
            AddFilter("Total", Direction == NetDirection.Total, delegate { Direction = NetDirection.Total; });
            AddFilter("Envoi (UP)", Direction == NetDirection.Emission, delegate { Direction = NetDirection.Emission; });
            AddFilter("Réception (DL)", Direction == NetDirection.Reception, delegate { Direction = NetDirection.Reception; });
        }
        Rectangle area = selectAdapter ? AdapterArea : DirectionArea;
        activeFilter=area;
        UiText.Localize(filterMenu.Items);
        filterMenu.Show(this, new Point((int)(area.Left * scale) + PaddingPx, (int)(area.Bottom * scale) + PaddingPx));
    }

    private void AddFilter(string label, bool active, Action choose)
    {
        var option = new ToolStripMenuItem(label.Replace("&", "&&")) { Checked = active };
        option.Click += delegate { choose(); SaveCurrentSettings(); peaks.Clear(); items = new RankEntry[0]; status = "Mesure…"; RefreshDisplay(); };
        filterMenu.Items.Add(option);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) pressed = false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        snapHandle = Handle;
        WidgetSnap.Register(snapHandle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        WidgetSnap.Unregister(snapHandle);
        snapHandle = IntPtr.Zero;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmMoving && snap)
        {
            WidgetSnap.Adjust(Handle, message.LParam, (int)Math.Round(12 * scale));
            message.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref message);
        if(message.Msg==WidgetInstance.WmExitSizeMove)instance.SavePosition(Location);
    }

    private void Restore()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Settings))
            {
                if (key == null) return;
                Adapter = key.GetValue("Adapter") as string ?? "";
                object mode = key.GetValue("Direction");
                if (mode is int && Enum.IsDefined(typeof(NetDirection), (int)mode)) Direction = (NetDirection)(int)mode;
                object color = key.GetValue("Theme");
                if (color is int && (int)color >= 0 && (int)color < ThemeNames.Length) theme = (int)color;
                transparent = Equals(key.GetValue("Transparent"), 1);
                snap = !Equals(key.GetValue("Snap"), 0);
                Location = WidgetInstance.LoadPosition(key,Location);
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SaveCurrentSettings();
        base.OnFormClosed(e);
    }

    public void SaveCurrentSettings()
    {
        if(appearance!=null)appearance.Remember();
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Settings))
            {
                if (key != null)
                {
                    key.SetValue("Theme", theme);
                    key.SetValue("Adapter", Adapter);
                    key.SetValue("Direction", (int)Direction);
                    key.SetValue("Transparent", transparent ? 1 : 0);
                    key.SetValue("Snap", snap ? 1 : 0);

                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tip.Dispose();
            filterMenu.Dispose();
            small.Dispose();
            tiny.Dispose();
            title.Dispose();
            if (ContextMenuStrip != null) ContextMenuStrip.Dispose();
        }
        base.Dispose(disposing);
    }
}

}
