using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Suite.Network
{
internal sealed class GadgetReseau : Form, IWidgetSettings
{
    private const int WidgetWidth = 160, PanelWidth = WidgetWidth - 2 * LayeredWidget.HaloRadius, FullHeight = 164;
    private const int WmMoving = 0x0216, WmNonClientLeftDown = 0x00A1, CaptionHit = 2;
    private readonly WidgetInstance instance;
    private string SettingsKey { get { return instance.SettingsKey; } }
    private static readonly Rectangle AdapterButton = new Rectangle(47, 5, PanelWidth - 50, 16);
    private static readonly Rectangle DurationButton = new Rectangle(105, 120, PanelWidth - 108, 13);
    private static readonly Rectangle Chart = Rectangle.FromLTRB(4, 55, PanelWidth - 4, 119);
    private readonly WidgetChart chartVisibility;
    private bool ChartVisible { get {return chartVisibility.Visible;} }
    private int GraphOffset { get {return ChartVisible?0:80;} }
    private int PanelHeight { get {return FullHeight-GraphOffset;} }
    private Rectangle MoveBelowChart(Rectangle area)
    {
        area.Offset(0,-GraphOffset);
        return area;
    }
    private Rectangle InternalIpButton { get {return MoveBelowChart(InternalIpArea);} }
    private Rectangle RefreshIpButton { get {return MoveBelowChart(RefreshIpArea);} }
    private Rectangle ExternalIpButton { get {return MoveBelowChart(ExternalIpArea);} }
    private static readonly Rectangle InternalIpArea = new Rectangle(4, 134, PanelWidth - 8, 13);
    private static readonly Rectangle RefreshIpArea = new Rectangle(PanelWidth - 22, 148, 18, 13);
    private static readonly Rectangle ExternalIpArea = Rectangle.FromLTRB(4, RefreshIpArea.Top,
        RefreshIpArea.Left - 2, RefreshIpArea.Bottom);
    private static readonly Color Bg = Color.FromArgb(18, 21, 26);
    private static readonly Color Grid = Color.FromArgb(47, 54, 64);
    private static readonly Color Muted = Color.FromArgb(171, 183, 197);
    private static readonly Color Light = Color.FromArgb(241, 245, 249);
    private static readonly Color Accent = Color.FromArgb(255, 168, 74);
    private static readonly int[] Durations = { 30, 60, 120, NetworkMonitor.Capacity };
    private static readonly string[] ThemeNames =
        { "Orange", "Bleu", "Vert", "Violet", "Rouge", "Noir", "Gris foncé", "Gris", "Blanc" };
    private static readonly Color[] ThemeColors =
    {
        Color.FromArgb(255, 128, 0), Color.Blue, Color.Lime,
        Color.FromArgb(128, 0, 255), Color.Red, Color.Black,
        Color.FromArgb(64, 64, 64), Color.Gray, Color.White
    };

    private readonly NetworkMonitor monitor;
    private readonly Pen receive = new Pen(Color.FromArgb(95, 220, 244), 2.0f);
    private readonly Pen send = new Pen(Color.FromArgb(255, 168, 74), 1.3f);
    private readonly Font small = new Font("Segoe UI", 9, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font valueFont = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font title = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Timer timer = new Timer { Interval = 1000 };
    private readonly ContextMenuStrip adapterMenu = new ContextMenuStrip();
    private readonly ToolTip addressTip = new ToolTip();
    private Task<IPAddress> addressLookup;
    private IPAddress publicAddress;
    private bool publicLookupFailed;
    private int startupIpRetries = 2, ipRetryTicks;
    private readonly ContextMenuStrip durationMenu = new ContextMenuStrip();
    private WidgetAppearance appearance;
    private readonly ToolStripMenuItem themeMenu = new ToolStripMenuItem("Thème");
    private readonly ToolStripMenuItem transparencyItem = new ToolStripMenuItem("Transparent") { CheckOnClick = true };
    private int theme, duration = 120;
    private bool transparent, snap = true, leftPressed;
    private Rectangle dragBounds;
    private readonly PopupClickGuard popupGuard = new PopupClickGuard();
    private Point pressedControl;
    private float scale = 1;
    private int[] layeredPixels;
    private Size layeredSize;
    private int ContentPadding { get { return (int)Math.Round(LayeredWidget.HaloRadius * scale); } }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);

    public GadgetReseau(WidgetInstance instance)
    {
        this.instance = instance;
        chartVisibility=new WidgetChart(SettingsKey);
        Text = "Gadget Réseau";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = instance.ReadTopMost();
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Bg;
        StartPublicLookup();
        using (Graphics graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
        ResizeForChart();
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        int margin = (int)Math.Round(18 * scale);
        Location = new Point(Math.Max(work.Left, work.Right - Width * 2 - margin - 4), work.Top + margin + 18 * (instance.Slot - 1));
        monitor = new NetworkMonitor(RestoreSettings());
        FitToScreen(Location);
        BuildMenu();
        timer.Tick += delegate
        {
            monitor.Update();
            UpdatePublicLookup();
            RefreshDisplay();
        };
        WidgetHub.PauseWhenHidden(this,timer);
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
            var item = new ToolStripMenuItem(ThemeNames[i]) { Tag = i, Checked = i == theme };
            item.Click += delegate(object sender, EventArgs e)
            {
                int choice = (int)((ToolStripMenuItem)sender).Tag;
                BeginInvoke(new MethodInvoker(delegate { SelectTheme(choice, transparent); }));
            };
            themeMenu.DropDownItems.Add(item);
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
        ContextMenuStrip.Items.Add("Interface réseau…", null,
            delegate { BeginInvoke(new MethodInvoker(ShowAdapters)); });
        chartVisibility.AddMenu(ContextMenuStrip.Items,delegate { ResizeForChart();FitToScreen(Location);RefreshDisplay(); });
        var durationOption=ContextMenuStrip.Items.Add("Durée du graphique…", null,
            delegate { BeginInvoke(new MethodInvoker(ShowDurations)); });
        ContextMenuStrip.Opening+=delegate { durationOption.Visible=ChartVisible; };
        ContextMenuStrip.Items.Add(new ToolStripSeparator());
        ContextMenuStrip.Items.Add("Quitter", null, delegate { Close(); });

        popupGuard.Bind(adapterMenu, this, () => AdapterButton, LogicalPoint);
        popupGuard.Bind(durationMenu, this, () => DurationButton, LogicalPoint);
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
    }

    private string AdapterLabel()
    {
        if (monitor.Active != null)
            return (monitor.Selection.Length == 0 ? "Auto · " : "") + monitor.Active.Name;
        return monitor.Selection.Length == 0 ? "Auto · Hors ligne" : "Interface absente";
    }

    private void ShowAdapters()
    {
        if (adapterMenu.Visible) { adapterMenu.Close(); return; }
        while (adapterMenu.Items.Count > 0)
        {
            ToolStripItem item = adapterMenu.Items[0];
            adapterMenu.Items.RemoveAt(0);
            item.Dispose();
        }
        AddAdapterChoice("Automatique", "");
        foreach (NetworkInterface adapter in monitor.Interfaces)
        {
            string label = adapter.Name;
            if (adapter.OperationalStatus != OperationalStatus.Up) label += " (hors ligne)";
            AddAdapterChoice(label, adapter.Id);
        }
        UiText.Localize(adapterMenu.Items);
        adapterMenu.Show(this, ClientPoint(AdapterButton.Right, AdapterButton.Bottom), ToolStripDropDownDirection.BelowLeft);
    }

    private void AddAdapterChoice(string label, string id)
    {
        var item = new ToolStripMenuItem(label.Replace("&", "&&")) { Tag = id, Checked = monitor.Selection == id };
        item.Click += delegate(object sender, EventArgs e)
        {
            string choice = (string)((ToolStripMenuItem)sender).Tag;
            if (monitor.Selection == choice) return;
            monitor.Choose(choice);
            SaveCurrentSettings();
            RefreshDisplay();
        };
        adapterMenu.Items.Add(item);
    }

    private void ShowDurations()
    {
        if (!ChartVisible)return;
        if (durationMenu.Visible) { durationMenu.Close(); return; }
        foreach (ToolStripMenuItem item in durationMenu.Items) item.Checked = (int)item.Tag == duration;
        UiText.Localize(durationMenu.Items);
        durationMenu.Show(this, ClientPoint(DurationButton.Right, DurationButton.Bottom), ToolStripDropDownDirection.BelowLeft);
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

    private void StartPublicLookup()
    {
        if (addressLookup != null) return;
        addressLookup = Task.Factory.StartNew<IPAddress>(NetworkMonitor.ReadPublicAddress,
            System.Threading.CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        publicLookupFailed = false;
        ipRetryTicks = 0;
        RefreshDisplay();
    }

    private void UpdatePublicLookup()
    {
        if (addressLookup == null)
        {
            if (ipRetryTicks > 0 && --ipRetryTicks == 0) StartPublicLookup();
            return;
        }
        if (!addressLookup.IsCompleted) return;
        IPAddress result = addressLookup.Status == TaskStatus.RanToCompletion ? addressLookup.Result : null;
        if (addressLookup.IsFaulted) addressLookup.Exception.Handle(error => true);
        addressLookup = null;
        publicLookupFailed = result == null;
        if (result != null)
        {
            publicAddress = result;
            startupIpRetries = 0;
        }
        else if (startupIpRetries > 0)
        {
            startupIpRetries--;
            ipRetryTicks = 3;
        }
    }

    private void OpenResourceMonitor()
    {
        OpenDestination(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "perfmon.exe"), "/res")
            { UseShellExecute = true });
    }

    private void OpenPublicAddress()
    {
        if (publicAddress == null) return;
        string address = publicAddress.ToString();
        OpenDestination(new ProcessStartInfo("https://whatismyipaddress.com/ip/" + address) { UseShellExecute = true });
    }

    private void OpenDestination(ProcessStartInfo destination)
    {
        try
        {
            using (Process process = Process.Start(destination)) { }
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            MessageBox.Show(this, error.Message, "Gadget Réseau", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
            UpdateThemeChecks();
            Invalidate();
            MessageBox.Show(this, "Le thème transparent n’a pas pu être activé.\r\n" + error.Message,
                "Gadget Réseau", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
        g.TextRenderingHint = transparent ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
        using (var top = new SolidBrush(appearance.Bar(ThemeColors[theme])))
        using (var light = new SolidBrush(Light))
        using (var muted = new SolidBrush(Muted))
        using (var rx = new SolidBrush(receive.Color))
        using (var tx = new SolidBrush(send.Color))
        using (var grid = new Pen(transparent ? Color.FromArgb(145, 178, 191, 207) : Grid))
        using (var chartBg = new SolidBrush(appearance.Graph(Color.FromArgb(12, 15, 19))))
        using (var left = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
        using (var right = new StringFormat(left) { Alignment = StringAlignment.Far })
        using (var adapterText = new StringFormat(right) { Trimming = StringTrimming.EllipsisCharacter })
        {
            if (!transparent)
            {
                g.DrawRectangle(grid, 0, 0, PanelWidth - 1, PanelHeight - 1);
                if(ChartVisible)g.FillRectangle(chartBg, Chart);
            }
            g.FillRectangle(top, 1, 1, PanelWidth - 2, 2);
            WidgetTitle.DrawHeader(g,"NET",title,light,43);
            var adapterArea = new Rectangle(AdapterButton.Left, AdapterButton.Top, AdapterButton.Width - 9, AdapterButton.Height);
            var arrowArea = new Rectangle(adapterArea.Right, AdapterButton.Top, 9, AdapterButton.Height);
            g.DrawString(UiText.T(AdapterLabel()), small, muted, adapterArea, adapterText);
            g.DrawString("▾", small, muted, arrowArea, right);
            g.DrawString(UiText.T("↓ Réception"), small, rx, new Rectangle(4, 23, 70, 13), left);
            g.DrawString(UiText.T("Émission ↑"), small, tx, new Rectangle(80, 23, 70, 13), right);
            g.DrawString(UiText.Display(NetworkMonitor.FormatRate(monitor.Rx)), valueFont, rx, new Rectangle(4, 36, 73, 16), left);
            g.DrawString(UiText.Display(NetworkMonitor.FormatRate(monitor.Tx)), valueFont, tx, new Rectangle(77, 36, 73, 16), right);

            if(ChartVisible)
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = Chart.Top + Chart.Height * i / 4;
                    g.DrawLine(grid, Chart.Left, y, Chart.Right, y);
                }
                for (int i = 0; i <= 8; i++)
                {
                    int x = Chart.Left + Chart.Width * i / 8;
                    g.DrawLine(grid, x, Chart.Top, x, Chart.Bottom);
                }
                double peak = monitor.VisiblePeak(duration);
                GraphicsState state = g.Save();
                g.SetClip(new Rectangle(Chart.Left - 1, Chart.Top - 1, Chart.Width + 3, Chart.Height + 3));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawCurve(g, monitor.Incoming, receive, peak);
                DrawCurve(g, monitor.Outgoing, send, peak);
                g.Restore(state);

                g.DrawString(UiText.Display("Max " + NetworkMonitor.FormatRate(peak)), small, muted, new Rectangle(4, 120, 97, 13), left);
                g.DrawString(WidgetChart.DurationLabel(duration) + " ▾", small, light, DurationButton, right);
            }

            string local = monitor.LocalAddress == null ? "—" : monitor.LocalAddress.ToString();
            string external = publicAddress != null ? publicAddress.ToString()
                : addressLookup != null ? UiText.T("Recherche…") : "—";
            DrawAddress(g, UiText.T("IP int."), local, InternalIpButton, muted, rx, left, adapterText);
            DrawAddress(g, UiText.T("IP ext."), external, ExternalIpButton, muted,
                publicAddress == null ? muted : rx, left, adapterText);
            g.DrawRectangle(grid, RefreshIpButton);
            using (var center = new StringFormat(left) { Alignment = StringAlignment.Center })
                g.DrawString(addressLookup != null ? "…" : publicLookupFailed ? "!" : "↻",
                    valueFont, light, RefreshIpButton, center);
        }
        WidgetFlash.Paint(this,g,new Rectangle(0,0,PanelWidth,PanelHeight));
    }

    private void DrawAddress(Graphics g, string label, string address, Rectangle region,
        Brush labelColor, Brush textColor, StringFormat labelFormat, StringFormat valueFormat)
    {
        const int labelWidth = 34;
        Rectangle labelArea = new Rectangle(region.Left, region.Top, labelWidth, region.Height);
        Rectangle addressArea = Rectangle.FromLTRB(labelArea.Right + 1, region.Top, region.Right, region.Bottom);
        g.DrawString(label, small, labelColor, labelArea, labelFormat);
        g.DrawString(address, small, textColor, addressArea, valueFormat);
    }

    private void DrawCurve(Graphics g, double[] history, Pen pen, double peak)
    {
        int visible = Math.Min(duration, monitor.Count);
        int start = (monitor.Next + NetworkMonitor.Capacity - visible) % NetworkMonitor.Capacity;
        var points = new PointF[visible];
        int run = 0;
        for (int i = 0; i <= visible; i++)
        {
            if (i < visible)
            {
                double rate = history[(start + i) % NetworkMonitor.Capacity];
                if (rate >= 0)
                {
                    points[run++] = new PointF(Chart.Right - (visible - 1 - i) * Chart.Width / (float)(duration - 1),
                        Chart.Bottom - (float)(rate / peak * Chart.Height));
                    continue;
                }
            }
            if (run == 1) g.DrawLine(pen, points[0].X - 1, points[0].Y, points[0].X, points[0].Y);
            else if (run > 1)
            {
                var segment = new PointF[run];
                Array.Copy(points, segment, run);
                g.DrawLines(pen, segment);
            }
            run = 0;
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
        Cursor = AdapterButton.Contains(point) || (ChartVisible && DurationButton.Contains(point)) || InternalIpButton.Contains(point) ||
            (ExternalIpButton.Contains(point) && publicAddress != null) ||
            (RefreshIpButton.Contains(point) && addressLookup == null) ? Cursors.Hand : Cursors.Default;
        UpdateAddressTip(point);
    }

    private void UpdateAddressTip(Point point)
    {
        string hint = "";
        if (InternalIpButton.Contains(point))
            hint = "Ouvrir le Moniteur de ressources" +
                (monitor.LocalAddress == null ? "" : "\nIP interne : " + monitor.LocalAddress);
        else if (ExternalIpButton.Contains(point))
            hint = publicAddress == null ? "IP externe indisponible" :
                publicAddress + "\nOuvrir WhatIsMyIPAddress";
        else if (RefreshIpButton.Contains(point))
            hint = addressLookup != null ? "Recherche de l’IP externe…" :
                publicLookupFailed ? "Actualisation échouée. Cliquer pour réessayer." :
                "Actualiser l’IP externe";

        if (addressTip.GetToolTip(this) != UiText.T(hint)) addressTip.SetToolTip(this, UiText.T(hint));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Size tolerance = SystemInformation.DragSize;
        dragBounds = new Rectangle(e.X - tolerance.Width / 2, e.Y - tolerance.Height / 2, tolerance.Width, tolerance.Height);
        pressedControl = ControlPoint(e.Location);
        if (popupGuard.Consumes(pressedControl)) pressedControl = new Point(-1, -1);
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
        if (AdapterButton.Contains(pressedControl) && AdapterButton.Contains(point)) ShowAdapters();
        else if (ChartVisible && DurationButton.Contains(pressedControl) && DurationButton.Contains(point)) ShowDurations();
        else if (InternalIpButton.Contains(pressedControl) && InternalIpButton.Contains(point)) OpenResourceMonitor();
        else if (ExternalIpButton.Contains(pressedControl) && ExternalIpButton.Contains(point)) OpenPublicAddress();
        else if (RefreshIpButton.Contains(pressedControl) && RefreshIpButton.Contains(point)) StartPublicLookup();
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
        if(message.Msg==WidgetInstance.WmExitSizeMove)instance.SavePosition(Location);
    }

    private void ResizeForChart()
    {
        ClientSize = new Size((int)Math.Ceiling(WidgetWidth * scale),
            (int)Math.Ceiling(PanelHeight * scale) + 2 * ContentPadding);
    }

    private void FitToScreen(Point position)
    {
        Rectangle area = Screen.FromPoint(position).WorkingArea;
        Location = new Point(
            Math.Max(area.Left, Math.Min(position.X, area.Right - Width)),
            Math.Max(area.Top, Math.Min(position.Y, area.Bottom - Height)));
    }

    private string RestoreSettings()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                if (key == null) return "";
                snap = !Equals(key.GetValue("Snap"), 0);
                transparent = Equals(key.GetValue("Transparent"), 1);
                object savedDuration = key.GetValue("Duration"), savedTheme = key.GetValue("Theme");
                if (savedDuration is int && Array.IndexOf(Durations, (int)savedDuration) >= 0) duration = (int)savedDuration;
                if (savedTheme is int && (int)savedTheme >= 0 && (int)savedTheme < ThemeNames.Length) theme = (int)savedTheme;
                Location = WidgetInstance.LoadPosition(key,Location);
                return key.GetValue("Adapter") as string ?? "";
            }
        }
        catch (UnauthorizedAccessException) { return ""; }
        catch (System.Security.SecurityException) { return ""; }
        catch (System.IO.IOException) { return ""; }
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

                    key.SetValue("Theme", theme);
                    key.SetValue("Transparent", transparent ? 1 : 0);
                    key.SetValue("Snap", snap ? 1 : 0);
                    key.SetValue("Duration", duration);
                    key.SetValue("Adapter", monitor.Selection);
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
            timer.Dispose();
            addressTip.Dispose();
            adapterMenu.Dispose();
            durationMenu.Dispose();
            receive.Dispose();
            send.Dispose();
            small.Dispose();
            valueFont.Dispose();
            title.Dispose();
            if (ContextMenuStrip != null) ContextMenuStrip.Dispose();
        }
        base.Dispose(disposing);
    }
}

}
