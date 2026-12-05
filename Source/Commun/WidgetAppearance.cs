using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class WidgetAppearance
{
    internal const string SharedKey=@"Software\GadgetSuite\Preferences";
    private readonly Form form;
    private readonly string localKey;
    private readonly Func<int> palette;
    private readonly Func<bool> transparent;
    private readonly Action<int,bool> apply;
    private readonly Action refresh;
    private bool synchronized, windowsAccent, tint;
    private int lastPoll;
    private Color bar;
    private static Color windowsColor;
    private static int windowsSample=unchecked(Environment.TickCount-1000);
    private bool haveBar;

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetColorizationColor(out uint color, out bool opaque);

    public WidgetAppearance(Form form,string settings,Func<int> palette,Func<bool> transparent,
        Action<int,bool> apply,Action refresh)
    {
        this.form=form;localKey=settings;this.palette=palette;this.transparent=transparent;this.apply=apply;this.refresh=refresh;
        int local=Read(localKey,"AppearanceOptions",3);
        windowsAccent=(local&1)!=0;
        tint=(local&2)!=0;
        lastPoll=unchecked(Environment.TickCount-1000);
    }

    internal static int Read(string path,string name,int fallback)
    {
        try
        {
            using(RegistryKey key=Registry.CurrentUser.OpenSubKey(path))
            {
                object value=key==null?null:key.GetValue(name);
                return value is int?(int)value:fallback;
            }
        }
        catch(UnauthorizedAccessException){return fallback;}
        catch(System.Security.SecurityException){return fallback;}
        catch(System.IO.IOException){return fallback;}
    }

    internal static void Write(string path,string name,int value)
    {
        try
        {
            using(RegistryKey key=Registry.CurrentUser.CreateSubKey(path))
                if(key!=null)key.SetValue(name,value,RegistryValueKind.DWord);
        }
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
        catch(System.IO.IOException){}
    }

    private int Packed()
    {
        return palette()+(transparent()?16:0)+(windowsAccent?32:0)+(tint?64:0);
    }

    public void Publish()
    {
        if(Read(SharedKey,"AppearanceSync",1)==1)Write(SharedKey,"Appearance",Packed());
        Remember();
        lastPoll=unchecked(Environment.TickCount-1000);
    }

    public void Remember()
    {
        Write(localKey,"AppearanceOptions",(windowsAccent?1:0)+(tint?2:0));
    }

    public void Poll(Color chosen)
    {
        int now=Environment.TickCount;
        if(!haveBar || unchecked(now-lastPoll)>=400)
        {
            lastPoll=now;
            synchronized=Read(SharedKey,"AppearanceSync",1)==1;
            if(synchronized)
            {
                int value=Read(SharedKey,"Appearance",-1);
                if(value<0)
                {
                    value=Packed();
                    Write(SharedKey,"Appearance",value);
                }
                windowsAccent=(value&32)!=0;
                tint=(value&64)!=0;
                int incoming=value&15;
                bool alpha=(value&16)!=0;
                if(incoming<9 && (incoming!=palette()||alpha!=transparent()))
                {
                    apply(incoming,alpha);
                    chosen=Palette(incoming);
                }
            }

            bar=chosen;
            if(windowsAccent)
            {
                if(unchecked(now-windowsSample)>=1000)
                {
                    uint value;
                    bool opaque;
                    windowsColor=DwmGetColorizationColor(out value,out opaque)>=0
                        ?Color.FromArgb((int)((value>>16)&255),(int)((value>>8)&255),(int)(value&255))
                        :Color.Empty;
                    windowsSample=now;
                }
                if(!windowsColor.IsEmpty)bar=windowsColor;
            }
            haveBar=true;
            Color background=Tint(Color.FromArgb(18,21,26),bar,0.12);
            if(form.BackColor!=background)form.BackColor=background;
        }
    }

    public static Color Palette(int index)
    {
        Color[] colors={Color.FromArgb(255,128,0),Color.Blue,Color.Lime,Color.FromArgb(128,0,255),
            Color.Red,Color.Black,Color.FromArgb(64,64,64),Color.Gray,Color.White};
        return colors[Math.Max(0,Math.Min(8,index))];
    }

    public Color Bar(Color fallback){return haveBar?bar:fallback;}

    public Color Graph(Color normal)
    {
        return Tint(normal,bar,0.08);
    }

    private Color Tint(Color original,Color accent,double influence)
    {
        if(!tint || !haveBar && accent.IsEmpty)return original;
        return Color.FromArgb((int)(original.R*(1-influence)+accent.R*influence),
            (int)(original.G*(1-influence)+accent.G*influence),(int)(original.B*(1-influence)+accent.B*influence));
    }

    public void AddTheme(ToolStripMenuItem theme)
    {
        var sync=new ToolStripMenuItem("Synchroniser les thèmes");
        var windows=new ToolStripMenuItem("Couleur de Windows");
        var dark=new ToolStripMenuItem("Teinter le fond sombre");
        sync.Click+=delegate
        {
            bool enabled=Read(SharedKey,"AppearanceSync",1)==0;
            if(enabled)Write(SharedKey,"Appearance",Packed());
            Write(SharedKey,"AppearanceSync",enabled?1:0);
            Publish();
            refresh();
        };
        windows.Click+=delegate{windowsAccent=!windowsAccent;Publish();refresh();};
        dark.Click+=delegate{tint=!tint;Publish();refresh();};
        EventHandler update=delegate
        {
            sync.Checked=Read(SharedKey,"AppearanceSync",1)==1;
            windows.Checked=windowsAccent;
            dark.Checked=tint;
            UiText.Localize(theme.DropDownItems);
        };
        theme.DropDownOpening+=update;
        theme.DropDownItems.Add(new ToolStripSeparator());
        theme.DropDownItems.Add(sync);
        theme.DropDownItems.Add(windows);
        theme.DropDownItems.Add(dark);
        update(null,EventArgs.Empty);
    }

    public void AddHelpAndLanguage(ToolStripItemCollection items)
    {
        items.Add(UiText.LanguageMenu(refresh));
        items.Add("Aide capteurs",null,delegate { WidgetHelp.Show(form,true); });
    }
}
