using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Cpu
{
internal sealed class CpuMonitor : IDisposable
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int level,IntPtr input,uint inputBytes,
        [Out] uint[] output,uint outputBytes);

    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
        public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    public const int Capacity = 300;
    public readonly float[] TotalHistory = new float[Capacity];
    public readonly float[] Ram = new float[Capacity];
    public readonly float[] Paging = new float[Capacity];
    public readonly List<float[]> History = new List<float[]>();
    public readonly CpuTopology Topology;
    private readonly List<IntPtr> counters = new List<IntPtr>();
    private IntPtr query, totalCounter, pagingCounter, frequencyCounter;
    private uint[] powerInformation;
    public float FrequencyMhz { get; private set; }
    public int Next { get; private set; }
    public int Count { get; private set; }
    public float Total { get; private set; }
    public ulong UsedMemory { get; private set; }
    public ulong TotalMemory { get; private set; }

    public CpuMonitor()
    {
        Total = -1;
        FrequencyMhz=-1;
        uint result = PdhOpenQuery(null, IntPtr.Zero, out query);
        if (result != 0)
            throw new InvalidOperationException("Impossible d’ouvrir les compteurs CPU (0x" + result.ToString("X8") + ").");

        try
        {
            totalCounter = Add(@"\Processor Information(_Total)\% Processor Time");
            frequencyCounter=Add(@"\Processor Information(_Total)\Processor Frequency");
            pagingCounter = Add(@"\Paging File(_Total)\% Usage");
            var processors=new List<int>();
            bool available = false;
            ushort groups = GetActiveProcessorGroupCount();
            for (ushort group = 0; group < groups; group++)
            {
                uint count = GetActiveProcessorCount(group);
                if (count > 64) continue;
                for (int cpu = 0; cpu < count; cpu++)
                {
                    IntPtr counter = Add(@"\Processor Information(" + group + "," + cpu + @")\% Processor Time");
                    available |= counter != IntPtr.Zero;
                    counters.Add(counter);
                    processors.Add(group*64+cpu);
                    History.Add(new float[Capacity]);
                }
            }
            if (!available)
                throw new InvalidOperationException("Les compteurs Windows par processeur logique sont indisponibles.");
            Topology=CpuTopology.Read(processors);
            PdhCollectQueryData(query);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private IntPtr Add(string path)
    {
        IntPtr counter;
        return PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) == 0 ? counter : IntPtr.Zero;
    }

    private static float Read(IntPtr counter,float maximum=100)
    {
        if (counter == IntPtr.Zero) return -1;
        CounterValue value;
        if (PdhGetFormattedCounterValue(counter, 0x200 | 0x8000, IntPtr.Zero, out value) != 0 ||
            value.Status > 1 || double.IsNaN(value.Value))
            return -1;
        return (float)Math.Max(0, Math.Min(maximum, value.Value));
    }

    private float ReadPowerFrequency()
    {
        const int fieldsPerProcessor=6, currentMhzField=2, processorInformation=11;
        if(powerInformation==null)
        {
            uint processors=GetActiveProcessorCount(ushort.MaxValue);
            if(processors==0)return -1;
            powerInformation=new uint[checked((int)processors*fieldsPerProcessor)];
        }
        if(CallNtPowerInformation(processorInformation,IntPtr.Zero,0,powerInformation,
            (uint)powerInformation.Length*sizeof(uint))!=0)return -1;
        double total=0;
        int valid=0;
        for(int i=currentMhzField;i<powerInformation.Length;i+=fieldsPerProcessor)
        {
            if(powerInformation[i]==0)continue;
            total+=powerInformation[i];
            valid++;
        }
        return valid==0?-1:(float)(total/valid);
    }

    public void Sample()
    {
        bool ok = PdhCollectQueryData(query) == 0;
        FrequencyMhz=ok?Read(frequencyCounter,100000):-1;
        if(FrequencyMhz<=0)FrequencyMhz=ReadPowerFrequency();
        float sum = 0;
        int valid = 0;
        for (int i = 0; i < counters.Count; i++)
        {
            float value = ok ? Read(counters[i]) : -1;
            History[i][Next] = value;
            if (value >= 0)
            {
                sum += value;
                valid++;
            }
        }
        Total = ok ? Read(totalCounter) : -1;
        if (Total < 0 && valid > 0) Total = sum / valid;
        TotalHistory[Next] = Total;
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        bool memoryAvailable = GlobalMemoryStatusEx(ref memory) && memory.TotalPhysical > 0;
        TotalMemory = memoryAvailable ? memory.TotalPhysical : 0;
        UsedMemory = TotalMemory - Math.Min(memory.AvailablePhysical, TotalMemory);
        Ram[Next] = memoryAvailable ? (float)(100.0 * UsedMemory / TotalMemory) : -1;
        Paging[Next] = ok ? Read(pagingCounter) : -1;
        Next = (Next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    public float Latest(int core)
    {
        return Latest(History[core]);
    }

    public float Latest(float[] history)
    {
        return Count == 0 ? -1 : history[(Next + Capacity - 1) % Capacity];
    }

    public void Dispose()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        query = IntPtr.Zero;
    }
}

internal sealed class Gadget : Form, IWidgetSettings
{
    private const int WidgetWidth = 160, PanelWidth = WidgetWidth - 2 * LayeredWidget.HaloRadius;
    private const int PageSize = 24, LegendTop = 139;
    private const int ThreadLeft=2, TrackLeft=22, TrackRight=92, TemperatureRight=125;
    private const int ThreadFooterHeight=12;
    private const int ChartLeft = 4, ChartRight = PanelWidth - 4, ChartTop = 77, ChartBottom = 137;
    private const int WmMoving = 0x0216, WmNonClientLeftDown = 0x00A1, CaptionHit = 2;
    private readonly WidgetInstance instance;
    private string SettingsKey { get { return instance.SettingsKey; } }
    private readonly Font titleFont=WidgetTitle.Create();
    private static readonly Rectangle ProcessorNameArea=new Rectangle(37,4,113,16);
    private static readonly Rectangle TotalButton=ProcessorWidgetStyle.Load;
    private static readonly Rectangle TemperatureButton=ProcessorWidgetStyle.Temperature;
    private static readonly Rectangle DurationButton=ProcessorWidgetStyle.Duration;
    private static readonly Rectangle FanButton=ProcessorWidgetStyle.Fan;
    private static readonly Rectangle MemoryLabelArea=new Rectangle(4,38,37,10);
    private static readonly Rectangle MemoryArea=new Rectangle(42,38,108,10);
    private static readonly Rectangle PagingLabelArea=new Rectangle(4,49,57,10);
    private static readonly Rectangle PagingArea=new Rectangle(62,49,88,10);
    private static readonly int[] Durations = { 30, 60, 120, CpuMonitor.Capacity };

    private static readonly Color Bg = Color.FromArgb(18, 21, 26);
    private static readonly Color Grid = Color.FromArgb(47, 54, 64);
    private static readonly Color Muted = Color.FromArgb(171, 183, 197);
    private static readonly Color Light = Color.FromArgb(241, 245, 249);
    private static readonly string[] ThemeNames =
        { "Orange", "Bleu", "Vert", "Violet", "Rouge", "Noir", "Gris foncé", "Gris", "Blanc" };
    private static readonly Color[] ThemeColors =
    {
        Color.FromArgb(255, 128, 0), Color.Blue, Color.Lime,
        Color.FromArgb(128, 0, 255), Color.Red, Color.Black,
        Color.FromArgb(64, 64, 64), Color.Gray, Color.White
    };
    private const int LegacyTransparentTheme = 5, WhiteTheme = 8;
    private WidgetAppearance appearance;
    private readonly ToolStripMenuItem themeMenu = new ToolStripMenuItem("Thème");
    private readonly ToolStripMenuItem transparencyItem = new ToolStripMenuItem("Transparent") { CheckOnClick = true };
    private int theme;
    private bool transparent;
    private int[] layeredPixels;
    private Size layeredSize;
    private int ContentPadding { get { return (int)Math.Round(LayeredWidget.HaloRadius * scale); } }
    private readonly CpuMonitor cpu;
    private readonly string processorName = ReadProcessorName();
    private readonly Pen[] curves;
    private readonly Pen totalCurve = new Pen(ProcessorWidgetStyle.LoadTrace, 1.65f);
    private readonly Pen ramCurve = new Pen(ProcessorWidgetStyle.Memory, 1.5f);
    private readonly Pen pagingCurve = new Pen(Color.FromArgb(95, 220, 244), 1.5f)
        { DashStyle = DashStyle.Dash };
    private HardwareSensors sensors = new HardwareSensors();
    private readonly SensorTrace temperatureTrace = new SensorTrace();
    private readonly SensorTrace fanTrace = new SensorTrace();
    private Task<HardwareSensors> sensorRead;
    private int sensorTicks;
    private readonly int rowHeight, threadTextHeight;
    private readonly string[] threadNumbers, threadSensorIds, threadHeat;
    private static readonly Color[] ThreadGradient=
    {
        Color.FromArgb(99,229,255), Color.FromArgb(128,161,255), Color.FromArgb(214,157,255),
        Color.FromArgb(255,144,191), Color.FromArgb(255,175,122), Color.FromArgb(255,231,141)
    };
    private int rows;
    private int FirstThread { get {return paginateThreads?page*rows:scrollRow;} }
    private int LastThread { get {return Math.Min(curves.Length,FirstThread+rows);} }
    private bool ThreadFooter { get {return showCoreRows&&curves.Length>rows;} }
    private readonly WidgetChart chartVisibility;
    private bool ChartVisible { get {return chartVisibility.Visible;} }
    private int GraphOffset { get {return ChartVisible?0:LegendTop-ChartTop;} }
    private int LegendStart { get {return LegendTop-GraphOffset;} }
    private bool showCoreRows, paginateThreads;
    private int PanelHeight { get {return LegendStart+3+
        (showCoreRows?rowHeight*(LastThread-FirstThread)+(ThreadFooter?ThreadFooterHeight:0):0);} }
    private readonly Pen temperatureCurve = new Pen(Color.FromArgb(255, 76, 80), 1.6f);
    private readonly Pen fanCurve = new Pen(Color.FromArgb(153, 241, 161), 1.6f)
        { DashStyle = DashStyle.Dash };
    private readonly Timer timer = new Timer { Interval = 1000 };
    private readonly Font compact = new Font("Segoe UI", 9, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font small = new Font("Segoe UI",ProcessorWidgetStyle.ValueFontSize,FontStyle.Regular,GraphicsUnit.Pixel);
    private readonly Font large = new Font("Segoe UI",ProcessorWidgetStyle.LoadFontSize,FontStyle.Regular,GraphicsUnit.Pixel);
    private readonly ContextMenuStrip durationMenu = new ContextMenuStrip();
    private readonly ContextMenuStrip sensorMenu = new ContextMenuStrip();
    private Rectangle activeSensorButton;
    private readonly PopupClickGuard popupGuard = new PopupClickGuard();
    private bool leftPressed;
    private Rectangle dragBounds;
    private Point pressedControl;
    private int pressedCore, pressedThreadTemperature;
    private int duration = 120;
    private int selected = -1, page, scrollRow;
    private bool showTotal, snap = true;
    private float scale = 1;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);

    public static Gadget Create(WidgetInstance instance)
    {
        var monitor=new CpuMonitor();
        try { return new Gadget(monitor,instance); }
        catch { monitor.Dispose(); throw; }
    }

    public Gadget(CpuMonitor monitor, WidgetInstance instance)
    {
        this.instance = instance;
        chartVisibility=new WidgetChart(SettingsKey);
        showCoreRows=WidgetAppearance.Read(SettingsKey,"ShowCoreRows",1)!=0;
        paginateThreads=WidgetAppearance.Read(SettingsKey,"PaginateThreads",0)!=0;
        cpu = monitor;
        curves = new Pen[cpu.History.Count];
        threadNumbers=new string[curves.Length];
        threadSensorIds=new string[curves.Length];
        threadHeat=new string[curves.Length];
        for (int i = 0; i < curves.Length; i++)
        {
            curves[i]=new Pen(TraceColor(i,curves.Length));
            threadNumbers[i]=(i+1).ToString();
        }
        Text = "Gadget CPU";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = instance.ReadTopMost();
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Bg;
        using (Graphics graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
        threadTextHeight=(int)Math.Ceiling(compact.GetHeight(96f));
        rowHeight=threadTextHeight-2;
        ResizeToTheme();
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        int margin = (int)Math.Round(18 * scale);
        Location = new Point(Math.Max(work.Left, work.Right - Width - margin), work.Top + margin + 18 * (instance.Slot - 1));
        RestorePlacement();
        ResizeToTheme();
        FitToScreen(Location);
        foreach (int seconds in Durations)
        {
            var item = new ToolStripMenuItem(WidgetChart.DurationLabel(seconds)) { Tag = seconds };
            item.Click += delegate(object sender, EventArgs e)
            {
                duration = (int)((ToolStripMenuItem)sender).Tag;
                SaveCurrentSettings();
                RefreshDisplay();
            };
            durationMenu.Items.Add(item);
        }

        popupGuard.Bind(sensorMenu, this, () => activeSensorButton, LogicalPoint);
        popupGuard.Bind(durationMenu, this, () => DurationButton, LogicalPoint);
        ContextMenuStrip = new ContextMenuStrip();
        var pin = instance.TopMostMenu(this);
        ContextMenuStrip.Opening+=delegate { pin.Checked=TopMost; };
        ContextMenuStrip.Items.Add(pin);
        var magnet = new ToolStripMenuItem("Aimantation aux bords") { CheckOnClick = true, Checked = snap };
        magnet.CheckedChanged += delegate { snap = magnet.Checked; SaveCurrentSettings(); };
        ContextMenuStrip.Items.Add(magnet);
        for (int i = 0; i < ThemeNames.Length; i++)
        {
            var choice = new ToolStripMenuItem(ThemeNames[i]) { Tag = i, Checked = i == theme };
            choice.Click += delegate(object sender, EventArgs e)
            {
                int index = (int)((ToolStripMenuItem)sender).Tag;
                BeginInvoke(new MethodInvoker(delegate { SelectTheme(index, transparent); }));
            };
            themeMenu.DropDownItems.Add(choice);
        }
        transparencyItem.Checked = transparent;
        transparencyItem.Click += delegate
        {
            bool enabled = transparencyItem.Checked;
            BeginInvoke(new MethodInvoker(delegate { SelectTheme(theme, enabled); }));
        };
        themeMenu.DropDownItems.Add(new ToolStripSeparator());
        themeMenu.DropDownItems.Add(transparencyItem);
        appearance=new WidgetAppearance(this,SettingsKey,()=>theme,()=>transparent,(index,alpha)=>
            ApplyTheme(index,alpha),RefreshDisplay);
        appearance.AddTheme(themeMenu);
        ContextMenuStrip.Items.Add(themeMenu);
        appearance.AddHelpAndLanguage(ContextMenuStrip.Items);
        ContextMenuStrip.Opening+=delegate { UiText.Localize(ContextMenuStrip.Items); };
        chartVisibility.AddMenu(ContextMenuStrip.Items,delegate { ResizeToTheme();FitToScreen(Location);RefreshDisplay(); });
        var threadRows=new ToolStripMenuItem("Afficher les lignes des threads") { Checked=showCoreRows };
        threadRows.Click+=delegate
        {
            showCoreRows=!showCoreRows;
            threadRows.Checked=showCoreRows;
            WidgetAppearance.Write(SettingsKey,"ShowCoreRows",showCoreRows?1:0);
            if(!showCoreRows)selected=-1;
            SaveCurrentSettings();
            ResizeToTheme();
            FitToScreen(Location);
            RefreshDisplay();
        };
        ContextMenuStrip.Items.Add(threadRows);
        var pagination=new ToolStripMenuItem("Répartir les threads sur plusieurs pages") {Checked=paginateThreads};
        pagination.Click+=delegate
        {
            int first=FirstThread;
            paginateThreads=!paginateThreads;
            pagination.Checked=paginateThreads;
            ResizeToTheme(first);
            SaveCurrentSettings();
            FitToScreen(Location);
            RefreshDisplay();
        };
        ContextMenuStrip.Items.Add(pagination);
        var allCurves=ContextMenuStrip.Items.Add("Afficher toutes les courbes CPU", null, delegate
        {
            showTotal = false;
            selected = -1;
            SaveCurrentSettings();
            RefreshDisplay();
        });
        ContextMenuStrip.Opening+=delegate { allCurves.Visible=ChartVisible; };
        ContextMenuStrip.Items.Add("Capteurs : détails", null, delegate {
            MessageBox.Show(this, sensors.Details(temperatureTrace.Active, fanTrace.Active), "Gadget CPU · Capteurs", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
        ContextMenuStrip.Items.Add(new ToolStripSeparator());
        ContextMenuStrip.Items.Add("Quitter", null, delegate { Close(); });
        timer.Tick += delegate
        {
            cpu.Sample();
            if (sensorRead != null && sensorRead.IsCompleted)
            {
                sensors = sensorRead.Status == TaskStatus.RanToCompletion ? sensorRead.Result : new HardwareSensors();
                if (sensorRead.IsFaulted) sensorRead.Exception.Handle(error => true);
                sensorRead = null;
                temperatureTrace.Refresh(sensors.Temperatures);
                fanTrace.Refresh(sensors.Fans);
                if(showCoreRows)
                    for(int i=0;i<threadHeat.Length;i++)UpdateThreadTemperature(i);
            }
            if (++sensorTicks % 3 == 0 && sensorRead == null)
            {
                bool includeLibre=fanTrace.SelectedId.StartsWith("Libre:",StringComparison.Ordinal)||
                    temperatureTrace.SelectedId.StartsWith("Libre:",StringComparison.Ordinal);
                bool includeThreads=showCoreRows;
                CpuTopology topology=includeThreads?cpu.Topology:null;
                sensorRead=Task.Factory.StartNew(()=>HardwareSensors.Read(includeLibre,includeThreads,topology),
                    System.Threading.CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
            }
            int latest = (cpu.Next + CpuMonitor.Capacity - 1) % CpuMonitor.Capacity;
            temperatureTrace.Sample(latest);
            fanTrace.Sample(latest);
            RefreshDisplay();
        };
        WidgetHub.PauseWhenHidden(this,timer);
        WidgetFlash.Register(this,RefreshDisplay);
    }

    private void ResizeToTheme(int? firstThread=null)
    {
        int padding = ContentPadding * 2;
        int count=paginateThreads?Math.Min(PageSize,curves.Length):curves.Length;
        int space=(int)Math.Floor((Screen.FromPoint(Location).WorkingArea.Height-padding)/scale)-LegendStart-3;
        if(curves.Length>count||count*rowHeight>space)
            count=Math.Min(count,Math.Max(1,(space-ThreadFooterHeight)/rowHeight));
        rows=count;
        if(firstThread.HasValue)
        {
            if(paginateThreads)page=firstThread.Value/rows;
            else scrollRow=firstThread.Value;
        }
        page=Math.Max(0,Math.Min(page,(curves.Length-1)/rows));
        scrollRow=Math.Max(0,Math.Min(scrollRow,curves.Length-rows));
        ClientSize = new Size((int)Math.Ceiling(WidgetWidth * scale),
            (int)Math.Ceiling(PanelHeight * scale) + padding);
    }

    private void SelectTheme(int index, bool enableTransparency)
    {
        ApplyTheme(index,enableTransparency);
        appearance.Publish();
        SaveCurrentSettings();
        RefreshDisplay();
    }

    private void ApplyTheme(int index, bool enableTransparency)
    {
        bool resize = transparent != enableTransparency;
        theme = index;
        transparent = enableTransparency;
        if (resize)
        {
            ResizeToTheme();
            FitToScreen(Location);
        }
        UpdateThemeChecks();
    }

    private void UpdateThemeChecks()
    {
        for (int i = 0; i < ThemeNames.Length; i++)
            ((ToolStripMenuItem)themeMenu.DropDownItems[i]).Checked = i == theme;
        transparencyItem.Checked = transparent;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (!Visible || !IsHandleCreated) return;
        if(appearance!=null)appearance.Poll(ThemeColors[theme]);
        try
        {
            LayeredWidget.SetLayered(Handle, transparent);
            if (transparent)
            {
                Size size = ClientSize;
                layeredPixels = LayeredWidget.Draw(Handle, size, Render);
                layeredSize = size;
            }
            else
            {
                layeredPixels = null;
                Invalidate();
            }
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            if (!transparent) throw;
            transparent = false;
            if(appearance!=null)appearance.Publish();
            layeredPixels = null;
            LayeredWidget.SetLayered(Handle, false);
            ResizeToTheme();
            UpdateThemeChecks();
            Invalidate();
            MessageBox.Show(this, "Le thème transparent n’a pas pu être activé.\r\n" + error.Message,
                "Gadget CPU", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private sealed class SensorTrace
    {
        public readonly float[] History = new float[CpuMonitor.Capacity];
        public SensorReading Active { get; private set; }
        private string activeId, manualId;
        public bool Automatic { get { return manualId==null; } }
        public string SelectedId { get {return manualId??"";} }
        public void Restore(string id){manualId=string.IsNullOrEmpty(id)?null:id;}

        public void Refresh(List<SensorReading> readings)
        {
            if(!Automatic)
            {
                Apply(SensorPreference.Find(readings,reading=>reading.Id,manualId));
                return;
            }

            SensorReading preferred=null;
            foreach(SensorReading reading in readings)
                if(preferred==null || reading.Priority>preferred.Priority ||
                    (reading.Priority==preferred.Priority && reading.Id==activeId) ||
                    (reading.Priority==preferred.Priority && preferred.Id!=activeId && reading.Value>preferred.Value))
                    preferred=reading;
            Apply(preferred);
        }

        public void Select(SensorReading reading)
        {
            manualId=reading==null?null:reading.Id;
            if(reading!=null)Apply(reading);
        }

        private void Apply(SensorReading reading)
        {
            if (reading != null && reading.Id != activeId)
            {
                activeId = reading.Id;
                for (int i = 0; i < History.Length; i++) History[i] = -1;
            }
            Active = reading;
        }

        public void Sample(int slot)
        {
            History[slot] = Active == null ? -1 : Active.Value;
        }
    }

    private static string ThreadSensorKey(int thread)
    {
        return "Sensor:CpuThread:"+thread;
    }

    private List<SensorReading> TemperatureOptions(int thread)
    {
        return thread>=0&&sensors.ThreadTemperatureOptions!=null?sensors.ThreadTemperatureOptions:sensors.Temperatures;
    }

    private void UpdateThreadTemperature(int thread)
    {
        string id=threadSensorIds[thread];
        if(string.IsNullOrEmpty(id))
        {
            threadHeat[thread]=sensors.ThreadTemperatures==null?"—":sensors.ThreadTemperatures[thread];
            return;
        }
        SensorReading reading=SensorPreference.Find(TemperatureOptions(thread),candidate=>candidate.Id,id);
        threadHeat[thread]=reading==null?"—":reading.Value.ToString("0")+"°C";
    }

    private void SetThreadTemperature(int thread,string id)
    {
        threadSensorIds[thread]=id;
        UpdateThreadTemperature(thread);
        try
        {
            using(RegistryKey key=Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if(key!=null)
                {
                    if(id==null)key.DeleteValue(ThreadSensorKey(thread),false);
                    else key.SetValue(ThreadSensorKey(thread),id);
                }
            }
        }
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
        catch(System.IO.IOException){}
        RefreshDisplay();
    }

    private void ShowSensorMenu(bool isFan,int thread=-1)
    {
        Rectangle button=thread>=0?ThreadTemperatureButton(thread):isFan?FanButton:TemperatureButton;
        if(sensorMenu.Visible&&activeSensorButton==button)
        {
            sensorMenu.Close();
            return;
        }
        activeSensorButton=button;
        while(sensorMenu.Items.Count>0)
        {
            ToolStripItem old=sensorMenu.Items[0];
            sensorMenu.Items.RemoveAt(0);
            old.Dispose();
        }

        List<SensorReading> readings=isFan?sensors.Fans:TemperatureOptions(thread);
        SensorTrace trace=isFan?fanTrace:temperatureTrace;
        string saved=thread>=0?threadSensorIds[thread]:trace.SelectedId;
        SensorReading active=SensorPreference.Find(readings,candidate=>candidate.Id,saved);
        string unit=isFan?"tr/min":"°C";
        var auto=new ToolStripMenuItem("Automatique"){Checked=string.IsNullOrEmpty(saved)};
        auto.Click+=delegate
        {
            if(thread>=0)SetThreadTemperature(thread,null);
            else
            {
                trace.Select(null);
                trace.Refresh(isFan?sensors.Fans:sensors.Temperatures);
                SaveCurrentSettings();
                RefreshDisplay();
            }
        };
        sensorMenu.Items.Add(auto);
        if(readings.Count==0)
            sensorMenu.Items.Add(new ToolStripMenuItem(isFan?"Aucun ventilateur CPU détecté":"Aucune température CPU détectée")
                {Enabled=false});
        foreach(SensorReading reading in readings)
        {
            var item=new ToolStripMenuItem((reading.Name+"   "+reading.Format(unit)).Replace("&","&&"))
                {Checked=ReferenceEquals(active,reading),Tag=reading.Id};
            item.Click+=delegate(object sender,EventArgs e)
            {
                string id=(string)((ToolStripMenuItem)sender).Tag;
                if(thread>=0)
                {
                    SetThreadTemperature(thread,id);
                    return;
                }
                List<SensorReading> current=isFan?sensors.Fans:sensors.Temperatures;
                SensorReading picked=SensorPreference.Find(current,candidate=>candidate.Id,id);
                if(picked==null)return;
                trace.Select(picked);
                SaveCurrentSettings();
                if(cpu.Count>0)trace.Sample((cpu.Next+CpuMonitor.Capacity-1)%CpuMonitor.Capacity);
                RefreshDisplay();
            };
            sensorMenu.Items.Add(item);
        }

        int x=isFan?button.Right:button.Left;
        UiText.Localize(sensorMenu.Items);
        sensorMenu.Show(this,ClientPoint(x,button.Bottom),
            isFan?ToolStripDropDownDirection.BelowLeft:ToolStripDropDownDirection.BelowRight);
    }

    private static Color TraceColor(int index,int count)
    {
        double position=(double)index*(ThreadGradient.Length-1)/Math.Max(1,count-1);
        int start=Math.Min((int)position,ThreadGradient.Length-2);
        double fraction=position-start;
        Color a=ThreadGradient[start], b=ThreadGradient[start+1];
        return Color.FromArgb((int)Math.Round(a.R+(b.R-a.R)*fraction),
            (int)Math.Round(a.G+(b.G-a.G)*fraction),(int)Math.Round(a.B+(b.B-a.B)*fraction));
    }

    private static string Percent(float value)
    {
        return value < 0 ? "—" : value.ToString("0") + "%";
    }

    private static string ReadProcessorName()
    {
        try
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (key == null) return "";
                string name = key.GetValue("ProcessorNameString") as string;
                return name == null ? "" : name.Replace("(R)", "").Replace("(TM)", "").Replace("®", "").Replace("™", "").Trim();
            }
        }
        catch (UnauthorizedAccessException) { return ""; }
        catch (System.Security.SecurityException) { return ""; }
        catch (System.IO.IOException) { return ""; }
    }

    private string MemoryLabel()
    {
        string usage = Percent(cpu.Latest(cpu.Ram));
        if (cpu.TotalMemory == 0) return usage;

        const double bytesPerGo = 1024.0 * 1024 * 1024;
        string used = (cpu.UsedMemory / bytesPerGo).ToString("0.#");
        string total = (cpu.TotalMemory / bytesPerGo).ToString("0.#");
        return usage + "  " + used + " | " + total + " Go";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!transparent) Render(e.Graphics);
    }

    private void Render(Graphics g)
    {
        g.TranslateTransform(ContentPadding, ContentPadding);
        g.ScaleTransform(scale, scale);
        g.TextRenderingHint = transparent
            ? System.Drawing.Text.TextRenderingHint.AntiAliasGridFit
            : System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var muted = new SolidBrush(Muted))
        using (var light = new SolidBrush(Light))
        using (var usageInk = new SolidBrush(ProcessorWidgetStyle.LoadTrace))
        using (var topBar = new SolidBrush(appearance.Bar(ThemeColors[theme])))
        using (var grid = new Pen(transparent ? Color.FromArgb(150, 178, 191, 207) : Grid))
        using (var fineGrid = new Pen(transparent ? Color.FromArgb(75, 171, 183, 197) : Color.FromArgb(34, 41, 50)))
        using (var chart = new SolidBrush(appearance.Graph(Color.FromArgb(12, 15, 19))))
        using (var highlight = new SolidBrush(Grid))
        using (var centerText = StringFormat.GenericTypographic)
        using (var nameText = new StringFormat
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center
        })
        using (var rightAligned = new StringFormat
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center
        })
        using (var leftAligned = new StringFormat
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center
        })
        using (var ram = new SolidBrush(ramCurve.Color))
        using (var paging = new SolidBrush(pagingCurve.Color))
        using (var temperature = new SolidBrush(temperatureCurve.Color))
        using (var fan = new SolidBrush(fanCurve.Color))
        {
            centerText.Alignment = StringAlignment.Center;
            centerText.FormatFlags = StringFormatFlags.NoWrap;
            centerText.LineAlignment = StringAlignment.Center;
            if (!transparent)
                g.DrawRectangle(grid, 0, 0, PanelWidth - 1, PanelHeight - 1);
            g.FillRectangle(topBar, 1, 1, PanelWidth - 2, 2);
            WidgetTitle.DrawHeader(g,"CPU",titleFont,light,ProcessorNameArea.Left);
            g.DrawString(processorName,compact,muted,ProcessorNameArea,nameText);
            if(ChartVisible&&showTotal)
            {
                if(transparent)g.DrawRectangle(grid,TotalButton);
                else g.FillRectangle(highlight,TotalButton);
            }
            string frequency=cpu.FrequencyMhz>0?cpu.FrequencyMhz.ToString("0")+" MHz":"— MHz";
            WidgetTitle.FitLine(g,frequency,"10000 MHz",small,usageInk,ProcessorWidgetStyle.Frequency);
            WidgetTitle.FitLine(g,Percent(cpu.Total),"100%",large,usageInk,TotalButton,true);
            WidgetTitle.FitLine(g,"RAM","RAM",small,ram,MemoryLabelArea);
            WidgetTitle.FitLine(g,UiText.Display(MemoryLabel()),"100%  1023,9 | 1024 Go",small,ram,MemoryArea,true);
            string pageLabel=UiText.T("Page ").TrimEnd();
            WidgetTitle.FitLine(g,pageLabel,pageLabel,compact,paging,PagingLabelArea);
            WidgetTitle.FitLine(g,Percent(cpu.Latest(cpu.Paging)),"100%",small,paging,PagingArea,true);
            string temperatureText=temperatureTrace.Active==null?UiText.T("Temp. — ▾"):temperatureTrace.Active.Format("°C")+" ▾";
            WidgetTitle.FitLine(g,temperatureText,"110 °C ▾",small,temperature,TemperatureButton);
            string fanText=fanTrace.Active==null?UiText.T("Vent. — ▾"):fanTrace.Active.Format("tr/min")+" ▾";
            WidgetTitle.FitLine(g,fanText,"10000 tr/min ▾",small,fan,FanButton,true);
            if(ChartVisible)WidgetTitle.FitLine(g,WidgetChart.DurationLabel(duration)+" ▾","5 min ▾",small,light,DurationButton);

            if(ChartVisible)
            {
                int fanScale = FanScale();
                GraphicsState chartState = g.Save();
                var bounds=RectangleF.FromLTRB(ChartLeft-0.5f,ChartTop-0.5f,ChartRight+0.5f,ChartBottom+0.5f);
                g.SetClip(bounds);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                if(!transparent)g.FillRectangle(chart,bounds);
                for(int division=0;division<=4;division++)
                {
                    float y=ChartY(1-division/4f);
                    g.DrawLine(division%2==0?grid:fineGrid,ChartLeft,y,ChartRight,y);
                }
                for(int division=0;division<=8;division++)
                {
                    float x=ChartLeft+(ChartRight-ChartLeft)*division/8f;
                    g.DrawLine(division%2==0?grid:fineGrid,x,ChartTop,x,ChartBottom);
                }

                if (showTotal)
                    DrawCurve(g, cpu.TotalHistory, totalCurve, 100);
                else if (selected >= 0)
                    DrawCore(g, selected, true);
                else
                    for (int i = 0; i < curves.Length; i++) DrawCore(g, i, false);
                DrawCurve(g, cpu.Paging, pagingCurve, 100);
                DrawCurve(g, cpu.Ram, ramCurve, 100);
                DrawCurve(g, temperatureTrace.History, temperatureCurve, 100);
                DrawCurve(g, fanTrace.History, fanCurve, fanScale);
                g.Restore(chartState);
            }

            if(showCoreRows)
            {
                for(int i=FirstThread;i<LastThread;i++)
                {
                    int y=LegendStart+(i-FirstThread)*rowHeight;
                    float usage=Math.Max(0,cpu.Latest(i));
                    if(ChartVisible&&i==selected)
                    {
                        var selection=new Rectangle(ThreadLeft,y,PanelWidth-2*ThreadLeft,rowHeight);
                        if(transparent)g.DrawRectangle(grid,selection.X,selection.Y,selection.Width-1,selection.Height-1);
                        else g.FillRectangle(highlight,selection);
                    }

                    int trackY=y+(rowHeight-2)/2, trackWidth=TrackRight-TrackLeft;
                    g.FillRectangle(Brushes.Black,TrackLeft,trackY,trackWidth,2);
                    using(var value=new SolidBrush(curves[i].Color))
                    {
                        int fillWidth=(int)Math.Round(trackWidth*Math.Min(usage,100)/100);
                        if(fillWidth>0)g.FillRectangle(value,TrackLeft,trackY,fillWidth,2);
                        int textY=y+(rowHeight-threadTextHeight)/2;
                        g.DrawString(threadNumbers[i],compact,value,
                            new RectangleF(ThreadLeft,textY,TrackLeft-ThreadLeft-1,threadTextHeight),leftAligned);
                        Rectangle heat=ThreadTemperatureButton(i);
                        g.DrawString(threadHeat[i]??"—",compact,value,
                            new RectangleF(heat.X,textY,heat.Width,threadTextHeight),rightAligned);
                        g.DrawString(Percent(usage),compact,value,
                            new RectangleF(TemperatureRight+1,textY,PanelWidth-TemperatureRight-3,threadTextHeight),rightAligned);
                    }
                }
                if(ThreadFooter)
                {
                    string label=paginateThreads?(page+1)+"/"+((curves.Length-1)/rows+1)
                        :(FirstThread+1)+"–"+LastThread+" / "+curves.Length;
                    g.DrawString(label,compact,muted,
                        new RectangleF(0,LegendStart+rowHeight*(LastThread-FirstThread),PanelWidth,ThreadFooterHeight),centerText);
                }
            }
        }
        WidgetFlash.Paint(this,g,new Rectangle(0,0,PanelWidth,PanelHeight));
    }

    private int FanScale()
    {
        float maximum = 3000;
        for (int i = 0; i < Math.Min(cpu.Count, duration); i++)
            maximum = Math.Max(maximum, fanTrace.History[(cpu.Next + CpuMonitor.Capacity - 1 - i) % CpuMonitor.Capacity]);
        return (int)Math.Ceiling(maximum / 1000) * 1000;
    }

    private void DrawCore(Graphics g, int index, bool emphasize)
    {
        Pen pen = curves[index];
        Color color = pen.Color;
        pen.Color = emphasize ? color : Color.FromArgb(120, color);
        pen.Width = emphasize ? 1.65f : 1;
        DrawCurve(g, cpu.History[index], pen, 100);
        pen.Color = color;
    }

    private static float ChartY(float fraction)
    {
        return ChartBottom-Math.Min(fraction,1)*(ChartBottom-ChartTop);
    }

    private void DrawCurve(Graphics g, float[] history, Pen pen, float peak)
    {
        PointF? previous = null;
        int visibleSamples = Math.Min(cpu.Count, duration);
        int start = (cpu.Next + CpuMonitor.Capacity - visibleSamples) % CpuMonitor.Capacity;
        for (int j = 0; j < visibleSamples; j++)
        {
            float value = history[(start + j) % CpuMonitor.Capacity];
            if (value < 0)
            {
                previous = null;
                continue;
            }

            var point = new PointF(ChartRight - (visibleSamples - 1 - j) * (ChartRight - ChartLeft) / (float)(duration - 1),
                ChartY(value / peak));
            if (previous.HasValue) g.DrawLine(pen, previous.Value, point);
            else
            {
                float end=point.X<ChartRight-0.5f?Math.Min(point.X+1,ChartRight):point.X-1;
                g.DrawLine(pen,point.X,point.Y,end,point.Y);
            }
            previous = point;
        }
    }

    private Point LogicalPoint(Point point)
    {
        return new Point((int)Math.Floor((point.X - ContentPadding) / scale),
            (int)Math.Floor((point.Y - ContentPadding) / scale));
    }

    private Point ClientPoint(int x, int y)
    {
        return new Point((int)(x * scale) + ContentPadding, (int)(y * scale) + ContentPadding);
    }

    private Rectangle ThreadTemperatureButton(int thread)
    {
        return new Rectangle(TrackRight+1,LegendStart+(thread-FirstThread)*rowHeight,
            TemperatureRight-TrackRight-1,rowHeight);
    }

    private int ThreadTemperatureAt(Point point)
    {
        int thread=ThreadAt(point);
        return thread>=0&&ThreadTemperatureButton(thread).Contains(point)?thread:-1;
    }

    private int ThreadAt(Point point)
    {
        if(!showCoreRows)return -1;
        int rowY = point.Y - LegendStart;
        if(point.X<ThreadLeft||point.X>=PanelWidth-ThreadLeft||rowY<0)return -1;
        int index=FirstThread+rowY/rowHeight;
        return index<LastThread?index:-1;
    }

    private Point ControlPoint(Point clientPoint)
    {
        if (!transparent || layeredPixels == null) return LogicalPoint(clientPoint);

        if ((uint)clientPoint.X < (uint)layeredSize.Width && (uint)clientPoint.Y < (uint)layeredSize.Height)
        {
            int pixel = layeredPixels[clientPoint.Y * layeredSize.Width + clientPoint.X];
            if (((uint)pixel >> 24) > LayeredWidget.EmptyAlpha)
                return LogicalPoint(clientPoint);
        }
        return new Point(-1, -1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (leftPressed && (e.Button & MouseButtons.Left) != 0 && !dragBounds.Contains(e.Location))
        {
            leftPressed = false;
            Capture = false;
            Point screen = System.Windows.Forms.Cursor.Position;
            int coordinates = unchecked((int)((uint)(ushort)screen.X | ((uint)(ushort)screen.Y << 16)));
            SendMessage(Handle, WmNonClientLeftDown, (IntPtr)CaptionHit, (IntPtr)coordinates);
            return;
        }

        Point point = ControlPoint(e.Location);
        Cursor = (ChartVisible && (TotalButton.Contains(point) || DurationButton.Contains(point))) ||
            FanButton.Contains(point) || TemperatureButton.Contains(point) ||
            ThreadTemperatureAt(LogicalPoint(e.Location))>=0 || (ChartVisible&&ThreadAt(point)>=0)
            ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        Size dragSize = SystemInformation.DragSize;
        dragBounds = new Rectangle(e.X - dragSize.Width / 2, e.Y - dragSize.Height / 2, dragSize.Width, dragSize.Height);
        pressedControl = ControlPoint(e.Location);
        Point logical=LogicalPoint(e.Location);
        bool consumed=popupGuard.Consumes(logical);
        if(consumed)pressedControl=new Point(-1,-1);
        pressedThreadTemperature=consumed?-1:ThreadTemperatureAt(logical);
        pressedCore=ChartVisible?ThreadAt(pressedControl):-1;
        Capture = true;
        leftPressed = true;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) leftPressed = false;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!leftPressed || e.Button != MouseButtons.Left) return;
        leftPressed = false;
        Capture = false;
        if (!dragBounds.Contains(e.Location)) return;

        Point point = LogicalPoint(e.Location);
        if (ChartVisible && TotalButton.Contains(pressedControl) && TotalButton.Contains(point))
        {
            showTotal = !showTotal;
            selected = -1;
            SaveCurrentSettings();
            RefreshDisplay();
            return;
        }

        if (ChartVisible && DurationButton.Contains(pressedControl) && DurationButton.Contains(point))
        {
            foreach (ToolStripMenuItem item in durationMenu.Items)
                item.Checked = (int)item.Tag == duration;
            UiText.Localize(durationMenu.Items);
            durationMenu.Show(this, ClientPoint(DurationButton.Left, DurationButton.Bottom));
            return;
        }

        bool fan = FanButton.Contains(pressedControl) && FanButton.Contains(point);
        bool temperature = TemperatureButton.Contains(pressedControl) && TemperatureButton.Contains(point);
        if (fan || temperature)
        {
            ShowSensorMenu(fan);
            return;
        }

        if(pressedThreadTemperature>=0)
        {
            if(ThreadTemperatureAt(point)==pressedThreadTemperature)ShowSensorMenu(false,pressedThreadTemperature);
            return;
        }

        if(ChartVisible&&pressedCore>=0&&ThreadAt(point)==pressedCore&&ThreadTemperatureAt(point)<0)
        {
            showTotal = false;
            selected = selected == pressedCore ? -1 : pressedCore;
            SaveCurrentSettings();
            RefreshDisplay();
        }
    }

    private IntPtr snapHandle;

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
        if(message.Msg==WidgetInstance.WmExitSizeMove)
        {
            if(showCoreRows)
            {
                ResizeToTheme();
                FitToScreen(Location);
                RefreshDisplay();
            }
            instance.SavePosition(Location);
        }
    }

    private void RestorePlacement()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                if (key == null) return;
                snap = !Equals(key.GetValue("Snap"),0);
                temperatureTrace.Restore(key.GetValue("CpuTemperatureSensor") as string);
                fanTrace.Restore(key.GetValue("CpuFanSensor") as string);
                for(int i=0;i<threadSensorIds.Length;i++)
                    threadSensorIds[i]=key.GetValue(ThreadSensorKey(i)) as string;
                showTotal=Equals(key.GetValue("CpuShowTotal"),1);
                object core=key.GetValue("CpuSelectedCore"),savedPage=key.GetValue("CpuPage");
                if(savedPage is int)page=(int)savedPage;
                if(showCoreRows&&!showTotal&&core is int&&(int)core>=0&&(int)core<curves.Length)
                    selected=(int)core;
                object savedDuration = key.GetValue("Duration");
                if (savedDuration is int && Array.IndexOf(Durations, (int)savedDuration) >= 0)
                    duration = (int)savedDuration;
                object savedTheme = key.GetValue("Theme");
                object savedTransparency = key.GetValue("Transparent");
                if (savedTheme is int && (int)savedTheme >= 0 && (int)savedTheme < ThemeNames.Length)
                    theme = (int)savedTheme;
                if (savedTransparency is int)
                    transparent = (int)savedTransparency != 0;
                else if (theme == LegacyTransparentTheme)
                {
                    theme = WhiteTheme;
                    transparent = true;
                }
                Location = WidgetInstance.LoadPosition(key,Location);
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
        catch (InvalidCastException) { }
    }

    private void FitToScreen(Point position)
    {
        Rectangle area = Screen.FromPoint(position).WorkingArea;
        Location = new Point(
            Math.Max(area.Left, Math.Min(position.X, area.Right - Width)),
            Math.Max(area.Top, Math.Min(position.Y, area.Bottom - Height)));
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
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if (key != null)
                {

                    key.SetValue("Snap", snap ? 1 : 0);
                    key.SetValue("Duration", duration);
                    key.SetValue("CpuTemperatureSensor",temperatureTrace.SelectedId);
                    key.SetValue("CpuFanSensor",fanTrace.SelectedId);
                    key.SetValue("CpuShowTotal",showTotal?1:0);
                    key.SetValue("CpuSelectedCore",selected);
                    key.SetValue("CpuPage",page);
                    key.SetValue("PaginateThreads",paginateThreads?1:0);
                    key.SetValue("Theme", theme);
                    key.SetValue("Transparent", transparent ? 1 : 0);
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if(!ThreadFooter)return;
        if(sensorMenu.Visible)sensorMenu.Close();
        int direction=-Math.Sign(e.Delta);
        if(paginateThreads)
        {
            int target=Math.Max(0,Math.Min(page+direction,(curves.Length-1)/rows));
            if(target==page)return;
            page=target;
            selected=-1;
            ResizeToTheme();
            FitToScreen(Location);
            SaveCurrentSettings();
        }
        else
        {
            int target=Math.Max(0,Math.Min(scrollRow+direction,curves.Length-rows));
            if(target==scrollRow)return;
            scrollRow=target;
        }
        RefreshDisplay();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            cpu.Dispose();
            durationMenu.Dispose();
            sensorMenu.Dispose();
            totalCurve.Dispose();
            ramCurve.Dispose();
            pagingCurve.Dispose();
            temperatureCurve.Dispose();
            fanCurve.Dispose();
            foreach (Pen pen in curves) pen.Dispose();
            compact.Dispose();
            small.Dispose();
            large.Dispose();
            titleFont.Dispose();
            if (ContextMenuStrip != null) ContextMenuStrip.Dispose();
        }
        base.Dispose(disposing);
    }
}

}
