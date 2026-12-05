using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Disk
{
internal sealed class GadgetDisques : SuitePanel
{
    private sealed class Volume
    {
        public string Id, Letter, Name;
        public long Total, Used;
        public double Read = -1, Write = -1, Busy = -1;
    }

    private readonly HashSet<string> hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private List<Volume> volumes = new List<Volume>();
    private Task<List<Volume>> working;
    private const int RowHeight = 33, RowsTop = 90, Capacity = 120;
    private int VolumeRowsTop { get {return ChartVisible?RowsTop:23;} }
    private static readonly Rectangle Graph = Rectangle.FromLTRB(4, 23, 150, 72);
    private static readonly Rectangle AllButton = new Rectangle(104,4,46,16);
    private sealed class History
    {
        public readonly double[] Busy = new double[Capacity];
        public int Count, Next;
    }
    private readonly Dictionary<string,History> histories = new Dictionary<string,History>(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string,double> temperatures = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    private Task<Dictionary<string,double>> temperatureTask;
    private string selected = "";
    private int ticks;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetVolumeInformation(string root, StringBuilder volumeName, uint nameLength,
        out uint serial, out uint maximumComponentLength, out uint flags, StringBuilder filesystem, uint filesystemLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetVolumeNameForVolumeMountPoint(string root, StringBuilder volumeName, uint nameLength);

    public GadgetDisques(WidgetInstance instance) : base(instance, "Gadget Disques")
    {
        Initialize(RowsTop+20,43);
    }

    protected override void UpdateSample()
    {
        if (working != null && working.IsCompleted)
        {
            if (working.Status == TaskStatus.RanToCompletion)
            {
                List<Volume> current = working.Result;
                foreach(Volume old in volumes)
                    if(!current.Exists(v=>v.Id==old.Id && v.Letter==old.Letter))
                        temperatures.Remove(old.Letter);
                volumes = current;
                RecordVolumes();
            }
            else if (working.IsFaulted) working.Exception.Handle(error => true);
            working = null;
            ResizeForVolumes();
        }
        if (temperatureTask != null && temperatureTask.IsCompleted)
        {
            if (temperatureTask.Status == TaskStatus.RanToCompletion) temperatures = temperatureTask.Result;
            else if (temperatureTask.IsFaulted) temperatureTask.Exception.Handle(error => true);
            temperatureTask = null;
        }
        if (temperatureTask == null && ticks++ % 10 == 0)
            temperatureTask = Task.Factory.StartNew<Dictionary<string,double>>(DiskTemperature.Read,
                System.Threading.CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        if (working == null)
            working = Task.Factory.StartNew<List<Volume>>(ReadVolumes, System.Threading.CancellationToken.None,
                TaskCreationOptions.None, TaskScheduler.Default);
    }

    protected override void ResizeForChart(){ResizeForVolumes();}

    private void ResizeForVolumes()
    {
        int count = volumes.FindAll(volume => !hidden.Contains(volume.Id)).Count;
        ChangeHeight(VolumeRowsTop + (count == 0 ? 20 : 3 + count * RowHeight));
    }

    private static List<Volume> ReadVolumes()
    {
        var current = new List<Volume>();
        foreach (DriveInfo disk in DriveInfo.GetDrives())
        {
            try
            {
                if ((disk.DriveType != DriveType.Fixed && disk.DriveType != DriveType.Removable) || !disk.IsReady) continue;
                long total = disk.TotalSize, available = disk.TotalFreeSpace;
                if (total <= 0) continue;
                uint serial, length, flags;
                string letter = disk.Name.TrimEnd('\\');
                string label = disk.VolumeLabel;
                var volumeId = new StringBuilder(64);
                string id = GetVolumeNameForVolumeMountPoint(disk.Name, volumeId, (uint)volumeId.Capacity)
                    ? volumeId.ToString() : GetVolumeInformation(disk.Name, null, 0,
                        out serial, out length, out flags, null, 0) ? serial.ToString("X8") + ":" + letter : letter;
                current.Add(new Volume { Id = id, Letter = letter, Name = label,
                    Total = total, Used = total - Math.Min(total, Math.Max(0, available)) });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }
        if (current.Count == 0) return current;
        current.Sort((left,right)=>StringComparer.OrdinalIgnoreCase.Compare(left.Letter,right.Letter));

        var counters=DiskPerformance.Read();
        foreach(Volume volume in current)
        {
            DiskPerformance reading;
            if(!counters.TryGetValue(char.ToUpperInvariant(volume.Letter[0]),out reading))continue;
            volume.Read=reading.ReadBytes;
            volume.Write=reading.WriteBytes;
            volume.Busy=reading.Busy;
        }
        return current;
    }

    private void RecordVolumes()
    {
        var absent = new List<string>(histories.Keys);
        foreach (Volume volume in volumes)
        {
            absent.Remove(volume.Id);
            History history;
            if (!histories.TryGetValue(volume.Id, out history))
                histories.Add(volume.Id, history = new History());
            history.Busy[history.Next] = volume.Busy;
            history.Next = (history.Next + 1) % Capacity;
            history.Count = Math.Min(history.Count + 1, Capacity);
        }
        foreach (string key in absent) histories.Remove(key);
    }

    private static string Digits(double value)
    {
        if(value<=0)return "0";
        int places=Math.Max(0,Math.Min(3,2-(int)Math.Floor(Math.Log10(value))));
        double rounded=Math.Round(value,places);
        return rounded>=1000?rounded.ToString("G3"):rounded.ToString("0"+(places>0?"."+new string('#',places):""));
    }

    private static string UsedCapacity(Volume volume)
    {
        double unit=1024.0*1024;
        string suffix="Mo";
        if(volume.Total>=999.5*unit){unit*=1024;suffix="Go";}
        if(volume.Total>=999.5*unit && suffix=="Go"){unit*=1024;suffix="To";}
        return Digits(volume.Used/unit)+"/"+Digits(volume.Total/unit)+" "+suffix;
    }

    private static string CompactRate(double value)
    {
        if(value<0)return "—";
        string[] units={"o/s","Ko/s","Mo/s","Go/s","To/s"};
        int index=0;
        while(index<units.Length-1 && value>=999.5){value/=1000;index++;}
        return Digits(value)+" "+units[index];
    }

    protected override void Draw(Graphics g)
    {
        Header(g,"DISQUES",100);
        if(ChartVisible)
        {
            bool available=selected.Length>0&&histories.ContainsKey(selected)&&!hidden.Contains(selected);
            string selectedLetter = "";
            var drawn = new List<Volume>();
            foreach (Volume volume in volumes)
            {
                if (hidden.Contains(volume.Id)) continue;
                if (volume.Id == selected) selectedLetter=volume.Letter;
                if (!available || selected == volume.Id) drawn.Add(volume);
            }
            Label(g,selected.Length==0?"Tous ▾":available?selectedLetter+" ▾":"Volume absent ▾",Small,Light,AllButton,true);
            if(!Transparent)using(var bg=new SolidBrush(GraphBackground()))g.FillRectangle(bg,Graph);
            using(var rail=new Pen(Color.FromArgb(110,133,153,176)))
            {
                for(int i=0;i<=4;i++)
                {
                    int y=Graph.Top+Graph.Height*i/4,x=Graph.Left+Graph.Width*i/4;
                    g.DrawLine(rail,Graph.Left,y,Graph.Right,y);
                    g.DrawLine(rail,x,Graph.Top,x,Graph.Bottom);
                }
            }
            GraphicsState drawing=g.Save();
            g.SetClip(new Rectangle(Graph.Left-1,Graph.Top-1,Graph.Width+3,Graph.Height+3));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(Volume volume in drawn)Curve(g,histories[volume.Id],DiskColors.ForLetter(volume.Letter[0]));
            g.Restore(drawing);
            Label(g,"Activité 0–100 %",Small,Muted,new Rectangle(4,73,100,14));
            Label(g,"2 min",Small,Muted,new Rectangle(104,73,46,14),true);
        }
        int row=VolumeRowsTop;
        foreach(Volume volume in volumes)
        {
            if(hidden.Contains(volume.Id))continue;
            Color color=DiskColors.ForLetter(volume.Letter[0]);
            bool highlighted=ChartVisible && volume.Id==selected;
            if(highlighted)
            {
                if(!Transparent)using(var bg=new SolidBrush(Color.FromArgb(65,color)))g.FillRectangle(bg,3,row,147,12);
                using(var focus=new Pen(color))g.DrawRectangle(focus,3,row,147,12);
            }
            Label(g,(highlighted?"▸ ":"")+volume.Letter+" "+volume.Name,Small,color,new Rectangle(5,row,52,12));
            double temperature;
            Label(g,temperatures.TryGetValue(volume.Letter,out temperature)?temperature.ToString("0")+" °C":"— °C",
                Small,Red,new Rectangle(58,row,29,12));
            Label(g,UsedCapacity(volume),Small,Light,new Rectangle(88,row,61,12),true);
            Label(g,"↓ "+CompactRate(volume.Read),Small,Cyan,new Rectangle(4,row+13,56,13));
            Label(g,volume.Busy<0?"— %":Digits(volume.Busy)+" %",Small,color,new Rectangle(61,row+13,32,13));
            Label(g,"↑ "+CompactRate(volume.Write),Small,Orange,new Rectangle(94,row+13,56,13),true);
            using(var track=new SolidBrush(Color.FromArgb(65,color)))
            using(var progress=new SolidBrush(color))
            {
                g.FillRectangle(track,4,row+28,146,2);
                g.FillRectangle(progress,4,row+28,(int)Math.Round(146.0*volume.Used/volume.Total),2);
            }
            row+=RowHeight;
        }
        if(row==VolumeRowsTop)Label(g,volumes.Count==0?"Aucun volume":"Volumes masqués",Small,Muted,new Rectangle(4,row,146,15));
    }

    private static void Curve(Graphics g,History history,Color color)
    {
        using(var pen=new Pen(color,1.3f))
        {
            PointF? prior=null;
            for(int i=0;i<history.Count;i++)
            {
                double rate=history.Busy[(history.Next+Capacity-history.Count+i)%Capacity];
                if(rate<0){prior=null;continue;}
                var point=new PointF(Graph.Right-(history.Count-1-i)*Graph.Width/(float)(Capacity-1),
                    Graph.Bottom-Graph.Height*(float)Math.Min(1,rate/100));
                if(prior.HasValue)g.DrawLine(pen,prior.Value,point);
                prior=point;
            }
        }
    }

    private Volume VolumeAt(Point point)
    {
        if(point.Y<VolumeRowsTop || point.X<4 || point.X>=150)return null;
        int target=(point.Y-VolumeRowsTop)/RowHeight;
        foreach(Volume volume in volumes)
            if(!hidden.Contains(volume.Id) && target--==0)return volume;
        return null;
    }

    protected override bool IsButton(Point point)
    {
        return ChartVisible && (AllButton.Contains(point) || VolumeAt(point)!=null);
    }

    protected override void ClickAt(Point point)
    {
        if(!ChartVisible)return;
        if(AllButton.Contains(point))
        {
            MenuAt(AllButton, items =>
            {
                Choice(items,"Tous les volumes",selected.Length==0,delegate { selected=""; RefreshPanel(); });
                foreach(Volume volume in volumes)
                {
                    if(hidden.Contains(volume.Id))continue;
                    string id=volume.Id;
                    Choice(items,volume.Letter+" "+volume.Name,selected==id,delegate { selected=id; RefreshPanel(); });
                }
            });
            return;
        }
        Volume entry=VolumeAt(point);
        if(entry==null)return;
        selected=selected==entry.Id?"":entry.Id;
        SaveCurrentSettings();
        RefreshPanel();
    }

    protected override void AddMenu(ToolStripItemCollection items)
    {
        var drives = new ToolStripMenuItem("Volumes affichés");
        foreach(Volume volume in volumes)
        {
            string id=volume.Id;
            Choice(drives.DropDownItems,volume.Letter+" "+volume.Name,!hidden.Contains(id),delegate
            {
                if(!hidden.Add(id))hidden.Remove(id);
                if(hidden.Contains(selected))selected="";
                ResizeForVolumes();
                RefreshPanel();
            });
        }
        drives.Enabled=volumes.Count!=0;
        items.Add(drives);
    }

    protected override void LoadSettings(RegistryKey key)
    {
        selected=key.GetValue("SelectedVolume") as string ?? "";
        string[] entries=key.GetValue("Hidden") as string[];
        if(entries!=null) foreach(string id in entries)hidden.Add(id);
    }

    protected override void SaveSettings(RegistryKey key)
    {
        var entries=new string[hidden.Count];
        hidden.CopyTo(entries);
        key.SetValue("Hidden",entries,RegistryValueKind.MultiString);
        key.SetValue("SelectedVolume",selected);
    }
}

}
