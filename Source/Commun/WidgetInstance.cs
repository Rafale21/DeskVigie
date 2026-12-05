using System;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

internal interface IWidgetSettings
{
    void SaveCurrentSettings();
}

internal sealed class WidgetInstance : IDisposable
{
    public const int WmExitSizeMove=0x0232;
    private readonly Mutex lease;
    private readonly string name;
    public readonly int Slot;

    private WidgetInstance(Mutex lease, string name, int slot)
    {
        this.lease = lease;
        this.name = name;
        Slot = slot;
    }

    public string SettingsKey { get { return @"Software\" + name + (Slot == 1 ? "" : @"\Instances\" + Slot); } }

    internal const string TopMostDefaultKey="DefaultTopmost";
    internal static bool DefaultTopMost
    {
        get {return WidgetAppearance.Read(WidgetAppearance.SharedKey,TopMostDefaultKey,1)!=0;}
        set {WidgetAppearance.Write(WidgetAppearance.SharedKey,TopMostDefaultKey,value?1:0);}
    }

    internal bool ReadTopMost()
    {
        return WidgetAppearance.Read(SettingsKey,"Topmost",DefaultTopMost?1:0)!=0;
    }

    internal void SetTopMost(Form form,bool enabled)
    {
        form.TopMost=enabled;
        WidgetAppearance.Write(SettingsKey,"Topmost",enabled?1:0);
    }

    internal ToolStripMenuItem TopMostMenu(Form form)
    {
        var item=new ToolStripMenuItem("Toujours au premier plan"){Checked=form.TopMost};
        item.Click+=delegate
        {
            SetTopMost(form,!form.TopMost);
            item.Checked=form.TopMost;
        };
        return item;
    }

    public static Point LoadPosition(RegistryKey key,Point fallback)
    {
        object saved=key.GetValue("Position");
        if(saved is long)return DecodePosition((long)saved);
        object x=key.GetValue("Left"),y=key.GetValue("Top");
        return x is int&&y is int?new Point((int)x,(int)y):fallback;
    }

    public void SavePosition(Point position,string valueName="Position")
    {
        try
        {
            using(var key=Registry.CurrentUser.CreateSubKey(SettingsKey))
                if(key!=null)key.SetValue(valueName,EncodePosition(position),RegistryValueKind.QWord);
        }
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
        catch(System.IO.IOException){}
    }

    internal void Reset(bool positionOnly)
    {
        using(var key=Registry.CurrentUser.OpenSubKey(SettingsKey,true))
        {
            if(key==null)return;
            foreach(string value in key.GetValueNames())
            {
                bool position=value.Equals("Position",StringComparison.OrdinalIgnoreCase)||
                    value.Equals("ExpandedPosition",StringComparison.OrdinalIgnoreCase)||
                    value.Equals("Left",StringComparison.OrdinalIgnoreCase)||
                    value.Equals("Top",StringComparison.OrdinalIgnoreCase);
                if(position==positionOnly)key.DeleteValue(value,false);
            }
        }
    }

    internal static readonly string[] SettingsRoots={"GadgetCPU","GadgetReseau","GadgetDisques","GadgetGPU",
        "GadgetConso","GadgetHorloge","GadgetImage","GadgetTopWidgets","GadgetSuite"};

    internal static void ResetAll()
    {
        using(var software=Registry.CurrentUser.OpenSubKey("Software",true))
        {
            if(software==null)return;
            foreach(string name in SettingsRoots)software.DeleteSubKeyTree(name,false);
        }
    }

    internal static long EncodePosition(Point position)
    {
        return ((long)position.X<<32)|(uint)position.Y;
    }

    internal static Point DecodePosition(long saved)
    {
        return new Point((int)(saved>>32),unchecked((int)saved));
    }

    public static WidgetInstance Open(string name, string[] args)
    {
        int requested = 0;
        foreach (string arg in args)
            if (arg.StartsWith("--instance=", StringComparison.Ordinal))
                int.TryParse(arg.Substring(11), out requested);
        int start = requested > 0 ? requested : 1;
        int end = requested > 0 ? requested : 64;
        for (int i = start; i <= end && i <= 64; i++)
        {
            bool created;
            var lease = new Mutex(false, @"Local\GadgetSuite." + name.Replace('\\', '.') + "." + i, out created);
            if (created) return new WidgetInstance(lease, name, i);
            lease.Dispose();
        }
        return null;
    }

    public void Dispose() { lease.Dispose(); }
}
