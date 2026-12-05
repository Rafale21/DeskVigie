using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal abstract class SuitePanel : Form, IWidgetSettings
{
    protected const int PanelWidth = 154;
    private int windowWidth=160;
    private static readonly string[] ThemeNames = { "Orange", "Bleu", "Vert", "Violet", "Rouge", "Noir", "Gris foncé", "Gris", "Blanc" };
    private static readonly Color[] Colors = { Color.FromArgb(255,128,0), Color.Blue, Color.Lime, Color.FromArgb(128,0,255),
        Color.Red, Color.Black, Color.FromArgb(64,64,64), Color.Gray, Color.White };
    protected static readonly Color Light = Color.FromArgb(241,245,249), Muted=Color.FromArgb(171,183,197),
        Cyan = Color.FromArgb(95,220,244), Orange=Color.FromArgb(255,168,74), Green=Color.FromArgb(153,241,161),
        Red=Color.FromArgb(255,76,80), Purple=Color.FromArgb(219,171,255);
    protected readonly Font Small = new Font("Segoe UI", 9, FontStyle.Regular, GraphicsUnit.Pixel);
    protected readonly Font Normal = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    protected readonly Font Heading = WidgetTitle.Create();
    protected readonly WidgetInstance Instance;
    private readonly Timer timer = new Timer { Interval = 1000 };
    private readonly ContextMenuStrip popup = new ContextMenuStrip();
    private WidgetAppearance appearance;
    private readonly PopupClickGuard popupGuard = new PopupClickGuard();
    private Rectangle activePopup;
    private readonly float scale;
    private int height, theme;
    private WidgetChart chartVisibility;
    private int fullHeight,compactHeight;
    protected bool ChartVisible { get {return chartVisibility==null || chartVisibility.Visible;} }
    protected bool Transparent { get; private set; }
    private bool snap = true, pressed;
    private Point press;
    private Rectangle dragBounds;
    private IntPtr snapHandle;
    private int PaddingPx { get { return (int)Math.Round(LayeredWidget.HaloRadius * scale); } }

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);

    protected SuitePanel(WidgetInstance instance, string title, int defaultOffset = 0)
    {
        Instance = instance;
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = instance.ReadTopMost();
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(18,21,26);
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(work.Left + 18 + defaultOffset + 14 * (instance.Slot - 1), work.Top + 18);
    }

    protected void Initialize(int initialHeight,int hiddenChartHeight=0,bool redrawOnTick=true)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Instance.SettingsKey))
            {
                if (key != null)
                {
                    object saved = key.GetValue("Theme");
                    if (saved is int && (int)saved >= 0 && (int)saved < Colors.Length) theme = (int)saved;
                    Transparent = Equals(key.GetValue("Transparent"), 1);
                    snap = !Equals(key.GetValue("Snap"), 0);
                    Location = WidgetInstance.LoadPosition(key,Location);
                    LoadSettings(key);
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
        fullHeight=initialHeight;
        compactHeight=hiddenChartHeight;
        if(hiddenChartHeight>0)chartVisibility=new WidgetChart(Instance.SettingsKey);
        ChangeHeight(ChartVisible?fullHeight:compactHeight);
        appearance=new WidgetAppearance(this,Instance.SettingsKey,()=>theme,()=>Transparent,(index,alpha)=>
        {
            theme=index;Transparent=alpha;
        },RefreshPanel);
        ContextMenuStrip = new ContextMenuStrip();
        ContextMenuStrip.Opening += delegate
        {
            Clear(ContextMenuStrip.Items);
            var pin = Instance.TopMostMenu(this);
            ContextMenuStrip.Items.Add(pin);
            var align = new ToolStripMenuItem("Aimantation aux bords") { Checked = snap };
            align.Click += delegate { snap = !snap; SaveCurrentSettings(); };
            ContextMenuStrip.Items.Add(align);
            var themes = new ToolStripMenuItem("Thème");
            for (int i=0;i<ThemeNames.Length;i++)
            {
                int choice = i;
                var entry = new ToolStripMenuItem(ThemeNames[i]) { Checked = theme == i };
                entry.Click += delegate { theme = choice; appearance.Publish(); SaveCurrentSettings(); RefreshPanel(); };
                themes.DropDownItems.Add(entry);
            }
            themes.DropDownItems.Add(new ToolStripSeparator());
            var alpha = new ToolStripMenuItem("Transparent") { Checked = Transparent };
            alpha.Click += delegate { Transparent = !Transparent; appearance.Publish(); SaveCurrentSettings(); RefreshPanel(); };
            themes.DropDownItems.Add(alpha);
            appearance.AddTheme(themes);
            ContextMenuStrip.Items.Add(themes);
            appearance.AddHelpAndLanguage(ContextMenuStrip.Items);
            if(chartVisibility!=null)
                chartVisibility.AddMenu(ContextMenuStrip.Items,delegate { ResizeForChart(); RefreshPanel(); });
            AddMenu(ContextMenuStrip.Items);
            ContextMenuStrip.Items.Add(new ToolStripSeparator());
            ContextMenuStrip.Items.Add("Quitter",null,delegate { Close(); });
            UiText.Localize(ContextMenuStrip.Items);
        };
        popupGuard.Bind(popup, this, () => activePopup, Logical);
        timer.Tick += delegate
        {
            UpdateSample();
            if(redrawOnTick)RefreshPanel();
            else
            {
                Color accent=AccentColor(),background=BackColor;
                bool transparent=Transparent;
                appearance.Poll(Colors[theme]);
                if(accent!=AccentColor()||background!=BackColor||transparent!=Transparent)
                    RefreshPanel();
            }
        };
        WidgetHub.PauseWhenHidden(this,timer);
        WidgetFlash.Register(this,RefreshPanel);
    }

    protected virtual void ResizeForChart(){ChangeHeight(ChartVisible?fullHeight:compactHeight);}

    protected float PanelScale { get {return scale;} }

    protected Size LogicalWorkArea
    {
        get
        {
            Rectangle work=Screen.FromPoint(Location).WorkingArea;
            return new Size((int)(work.Width/scale),(int)((work.Height-2*PaddingPx)/scale));
        }
    }

    protected void ChangeHeight(int newHeight){ChangePanelSize(windowWidth,newHeight);}

    protected void ChangePanelSize(int newWidth,int newHeight)
    {
        if(height==newHeight&&windowWidth==newWidth)return;
        height=newHeight;
        windowWidth=newWidth;
        ClientSize=new Size((int)Math.Ceiling(windowWidth*scale),(int)Math.Ceiling(height*scale)+2*PaddingPx);
        FitPanelToScreen();
    }

    protected void FitPanelToScreen()
    {
        Rectangle work=Screen.FromPoint(Location).WorkingArea;
        Location = new Point(Math.Max(work.Left, Math.Min(Left, work.Right-Width)),
            Math.Max(work.Top, Math.Min(Top,work.Bottom-Height)));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UpdateSample();
        RefreshPanel();
    }

    protected void RefreshPanel()
    {
        if (!Visible || !IsHandleCreated) return;
        if(appearance!=null)appearance.Poll(Colors[theme]);
        try
        {
            LayeredWidget.SetLayered(Handle,Transparent);
            if (Transparent) LayeredWidget.Draw(Handle,ClientSize,PaintPanel);
            else Invalidate();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            if (!Transparent) throw;
            Transparent=false;
            if(appearance!=null)appearance.Publish();
            LayeredWidget.SetLayered(Handle,false);
            Invalidate();
        }
    }

    protected void MenuAt(Rectangle area, Action<ToolStripItemCollection> fill)
    {
        if (popup.Visible) { popup.Close();return; }
        activePopup = area;
        Clear(popup.Items);
        fill(popup.Items);
        UiText.Localize(popup.Items);
        if (popup.Items.Count>0) popup.Show(this,new Point(PaddingPx+(int)(area.Left*scale),PaddingPx+(int)(area.Bottom*scale)));
    }

    private static void Clear(ToolStripItemCollection items)
    {
        while (items.Count>0) { ToolStripItem item=items[0]; items.RemoveAt(0); item.Dispose(); }
    }

    protected void Choice(ToolStripItemCollection items,string name,bool selected,Action select)
    {
        var item = new ToolStripMenuItem(name.Replace("&","&&")) { Checked=selected };
        item.Click += delegate { select(); SaveCurrentSettings(); };
        items.Add(item);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Transparent) PaintPanel(e.Graphics);
    }

    private void PaintPanel(Graphics g)
    {
        g.TranslateTransform(PaddingPx,PaddingPx);
        g.ScaleTransform(scale,scale);
        g.TextRenderingHint=Transparent ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
        int paintWidth=windowWidth-2*LayeredWidget.HaloRadius;
        if(!Transparent)
            using(var border=new Pen(Color.FromArgb(47,54,64)))g.DrawRectangle(border,0,0,paintWidth-1,height-1);
        using(var bar=new SolidBrush(appearance==null?Colors[theme]:appearance.Bar(Colors[theme])))
            g.FillRectangle(bar,1,1,paintWidth-2,2);
        Draw(g);
        WidgetFlash.Paint(this,g,new Rectangle(0,0,paintWidth,height));
    }

    protected Color AccentColor()
    {
        return appearance==null?Colors[theme]:appearance.Bar(Colors[theme]);
    }

    protected void Header(Graphics g,string value,int right)
    {
        using(var brush=new SolidBrush(Light))WidgetTitle.DrawHeader(g,value,Heading,brush,right);
    }

    protected Color GraphBackground()
    {
        Color basic=Color.FromArgb(12,15,19);
        return appearance==null?basic:appearance.Graph(basic);
    }
    protected static void Label(Graphics g,string value,Font font,Color color,Rectangle box,bool right=false)
    {
        using (var format = new StringFormat {
            FormatFlags=StringFormatFlags.NoWrap, Trimming=StringTrimming.EllipsisCharacter,
            Alignment=right ? StringAlignment.Far : StringAlignment.Near, LineAlignment=StringAlignment.Center })
        using (var brush = new SolidBrush(color)) g.DrawString(UiText.Display(value),font,brush,box,format);
    }

    protected static string Bytes(double bytes, bool rate=false)
    {
        if (bytes < 0) return "—";
        string[] units = { "o", "Ko", "Mo", "Go", "To" };
        int i=0;
        double step=rate ? 1000 : 1024;
        while (bytes>=step && i<units.Length-1) { bytes/=step; i++; }
        return bytes.ToString(i>0 && bytes<100 ? "0.#" : "0")+" "+units[i]+(rate?"/s":"");
    }

    protected abstract void UpdateSample();
    protected abstract void Draw(Graphics graphics);
    protected virtual void AddMenu(ToolStripItemCollection items) { }
    protected virtual void LoadSettings(RegistryKey key) { }
    protected virtual void SaveSettings(RegistryKey key) { }
    protected virtual bool IsButton(Point point) { return false; }
    protected virtual void ClickAt(Point point) { }

    private Point Logical(Point click)
    {
        return new Point((int)Math.Floor((click.X-PaddingPx)/scale),(int)Math.Floor((click.Y-PaddingPx)/scale));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        Size tol=SystemInformation.DragSize;
        dragBounds=new Rectangle(e.X-tol.Width/2,e.Y-tol.Height/2,tol.Width,tol.Height);
        press=Logical(e.Location);
        if(popupGuard.Consumes(press))press=new Point(-1,-1);
        Capture=true;
        pressed=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(pressed && (e.Button&MouseButtons.Left)!=0 && !dragBounds.Contains(e.Location))
        {
            pressed=false; Capture=false;
            Point cursor=System.Windows.Forms.Cursor.Position;
            int coordinates=unchecked((int)((uint)(ushort)cursor.X | ((uint)(ushort)cursor.Y<<16)));
            SendMessage(Handle,0xA1,new IntPtr(2),(IntPtr)coordinates);
            return;
        }
        Cursor=IsButton(Logical(e.Location))?Cursors.Hand:Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(!pressed || e.Button!=MouseButtons.Left)return;
        pressed=false; Capture=false;
        if(dragBounds.Contains(e.Location) && IsButton(press) && IsButton(Logical(e.Location))) ClickAt(press);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(!Capture)pressed=false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        snapHandle=Handle;
        WidgetSnap.Register(snapHandle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        WidgetSnap.Unregister(snapHandle);
        snapHandle=IntPtr.Zero;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        if(message.Msg==0x216 && snap)
        {
            WidgetSnap.Adjust(Handle,message.LParam,(int)Math.Round(12*scale));
            message.Result=new IntPtr(1);
            return;
        }
        base.WndProc(ref message);
        if(message.Msg==WidgetInstance.WmExitSizeMove)SavePlacement();
    }

    internal void RememberPlacement(){SavePlacement();}

    protected virtual void SavePlacement(){Instance.SavePosition(Location);}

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
            using (RegistryKey key=Registry.CurrentUser.CreateSubKey(Instance.SettingsKey))
            {
                if(key!=null)
                {
                    key.SetValue("Theme",theme);
                    key.SetValue("Transparent",Transparent?1:0);
                    key.SetValue("Snap",snap?1:0);

                    SaveSettings(key);
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            timer.Dispose(); popup.Dispose(); Small.Dispose(); Normal.Dispose(); Heading.Dispose();
            if(ContextMenuStrip!=null)ContextMenuStrip.Dispose();
        }
        base.Dispose(disposing);
    }
}
