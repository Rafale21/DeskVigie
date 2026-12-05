using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class WidgetHub : ApplicationContext
{
    internal static WidgetHub Current { get; private set; }

    private sealed class WindowEntry
    {
        public Form Form;
        public WidgetInstance Instance;
        public bool Replacing;
        public string Command;
        public int Slot;
        public string Id { get {return Command+":"+Slot;} }
    }

    private static readonly string[] defaults = { "cpu","reseau","disques","gpu","conso","horloge",
        "top-cpu","top-ram","top-vram","top-net","top-disk","top-gpu" };
    private const string TrayPreference="TrayVisible", FolderPreference="LauncherFolder";
    private const string ImageLayoutMigration="ImageLayoutMigration";
    private readonly List<WindowEntry> windows = new List<WindowEntry>();
    private readonly Control dispatcher = new Control();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly Icon gaugeIcon;
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly Suite.Top.TopController tops = new Suite.Top.TopController();
    private readonly string channel;
    private readonly SecurityIdentifier user;
    private readonly object pipeLock = new object();
    private NamedPipeServerStream activePipe;
    private volatile bool stopping;
    private bool hidden,trayVisible,closing,restoring,layoutExists;
    private readonly HashSet<string> startupLayout=new HashSet<string>(StringComparer.Ordinal);
    private readonly Timer startupRetry=new Timer{Interval=8000};
    private readonly HashSet<string> pendingStartup=new HashSet<string>(StringComparer.Ordinal);
    private int retryCount;
    private StartupMode startupMode;
    private string lastSavedLayout;

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

    [STAThread]
    public static void Main(string[] args)
    {
        if(args.Length>0&&args[0]=="--configure-startup")
        {
            Environment.ExitCode=WidgetStartup.ConfigureElevated(args);
            return;
        }
        RememberLauncherFolder();
        SecurityIdentifier sid;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) sid = identity.User;
        int session;
        using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
        string channel = "WidgetsPC." + sid.Value + "." + session;
        if (args.Any(arg => arg.StartsWith("--replace=", StringComparison.Ordinal))) WaitForPrevious(args);
        bool first;
        System.Threading.Mutex lease;
        try { lease=new System.Threading.Mutex(false,@"Local\"+channel,out first); }
        catch(UnauthorizedAccessException)
        {
            HandleLauncherAccess(args);
            return;
        }
        using(lease)
        {
            if (!first)
            {
                SendToExisting(channel, args);
                return;
            }

            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var hub = new WidgetHub(channel, sid))
            {
                hub.OpenArguments(args);
                if(hub.windows.Count>0||hub.trayVisible||hub.startupRetry.Enabled)Application.Run(hub);
            }
        }
    }

    private WidgetHub(string channel, SecurityIdentifier user)
    {
        Current=this;
        this.channel = channel;
        this.user = user;
        IntPtr handle = dispatcher.Handle;
        using(Stream icons=typeof(WidgetHub).Assembly.GetManifestResourceStream("DeskVigie.Compteur.ico"))
        using(var original=new Icon(icons,SystemInformation.SmallIconSize))
            gaugeIcon=(Icon)original.Clone();
        tray.Icon = gaugeIcon;
        tray.Text = "DeskVigie";
        tray.ContextMenuStrip = trayMenu;
        trayMenu.Opening += delegate(object sender, CancelEventArgs e)
        {
            BuildTrayMenu();
            // WinForms can mark an initially empty menu as cancelled before it is built.
            e.Cancel=false;
        };
        tray.DoubleClick += delegate { ToggleWindows(); };
        try
        {
            WidgetStartup.Migrate(defaults);
            startupMode=WidgetStartup.GetMode(updateNormalPath:true);
        }
        catch(Exception error){Debug.WriteLine(error);}
        ReadStartupLayout();
        RecoverPreviousImages();
        startupRetry.Tick+=delegate { RetryStartup(); };
        trayVisible = WidgetAppearance.Read(WidgetAppearance.SharedKey, TrayPreference, 1) == 1;
        tray.Visible = trayVisible;
        var listener = new System.Threading.Thread(Listen) { IsBackground = true, Name = "DeskVigie · commandes" };
        listener.Start();
    }

    private void ReadStartupLayout()
    {
        startupLayout.Clear();
        string saved=WidgetStartup.LoadLayout();
        lastSavedLayout=saved;
        layoutExists=saved!=null;
        if(saved!=null)
            foreach(string item in saved.Split(','))
            {
                string command;
                int slot;
                if(ParseWindow(item,out command,out slot))startupLayout.Add(command+":"+slot);
            }
    }

    private void RecoverPreviousImages()
    {
        if(WidgetAppearance.Read(WidgetAppearance.SharedKey,ImageLayoutMigration,0)==1)return;
        try
        {
            // Previous releases could store Image settings without adding them to the saved layout.
            foreach(int slot in ConfiguredImageSlots())
            {
                if(!layoutExists)
                {
                    foreach(string name in defaults)startupLayout.Add(name+":1");
                    layoutExists=true;
                }
                startupLayout.Add("image:"+slot);
            }
            if(layoutExists)SaveStartupLayout();
            WidgetAppearance.Write(WidgetAppearance.SharedKey,ImageLayoutMigration,1);
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
    }

    private static IEnumerable<int> ConfiguredImageSlots()
    {
        using(var root=Registry.CurrentUser.OpenSubKey(@"Software\GadgetImage"))
        {
            Uri url;
            if(root==null)yield break;
            if(ImageDownload.TryUrl(root.GetValue("Url") as string,out url))yield return 1;
            using(var instances=root.OpenSubKey("Instances"))
            {
                if(instances==null)yield break;
                foreach(string name in instances.GetSubKeyNames())
                {
                    int slot;
                    if(!int.TryParse(name,out slot)||slot<2||slot>64||slot.ToString()!=name)continue;
                    using(var key=instances.OpenSubKey(name))
                        if(key!=null&&ImageDownload.TryUrl(key.GetValue("Url") as string,out url))
                            yield return slot;
                }
            }
        }
    }

    private static void WaitForPrevious(string[] args)
    {
        foreach(string value in args)
        {
            int pid;
            if(!value.StartsWith("--replace=",StringComparison.Ordinal) || !int.TryParse(value.Substring(10),out pid))continue;
            try { using(Process prior=Process.GetProcessById(pid)) prior.WaitForExit(7000); }
            catch(ArgumentException){}
            catch(Win32Exception){}
        }
    }

    private static void SendToExisting(string channel, string[] args)
    {
        try
        {
            using (var client = new NamedPipeClientStream(".",channel,PipeDirection.Out))
            {
                client.Connect(2500);
                using(var writer=new StreamWriter(client,new UTF8Encoding(false)))writer.WriteLine(string.Join(" ",args));
            }
        }
        catch (IOException) { }
        catch (TimeoutException) { }
        catch(UnauthorizedAccessException){HandleLauncherAccess(args);}
    }

    private static void HandleLauncherAccess(string[] args)
    {
        if(args.Length==1&&args[0]=="tray"&&!Suite.Top.TopController.IsAdministrator())
        {
            try
            {
                using(Process elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"tray")
                    {UseShellExecute=true,Verb="runas"})){}
            }
            catch(Win32Exception error)
            {
                if(error.NativeErrorCode!=1223)MessageBox.Show(error.Message,"DeskVigie");
            }
            return;
        }
        MessageBox.Show(UiText.T("Ouvre ce lanceur avec les mêmes droits que DeskVigie."),"DeskVigie");
    }

    private void Listen()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(user,PipeAccessRights.FullControl,AccessControlType.Allow));
        while(!stopping)
        {
            try
            {
                using(var pipe=new NamedPipeServerStream(channel,PipeDirection.In,1,
                    PipeTransmissionMode.Byte,PipeOptions.None,512,512,security))
                {
                    lock(pipeLock)
                    {
                        if(stopping)return;
                        activePipe=pipe;
                    }
                    pipe.WaitForConnection();
                    var line=new List<byte>();
                    while(line.Count<512)
                    {
                        int c=pipe.ReadByte();
                        if(c<0 || c==10)break;
                        if(c!=13)line.Add((byte)c);
                    }
                    if(line.Count==512)continue;
                    string[] args=Encoding.UTF8.GetString(line.ToArray()).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                    if(!stopping)dispatcher.BeginInvoke(new MethodInvoker(delegate { OpenArguments(args); }));
                }
            }
            catch(ObjectDisposedException){return;}
            catch(InvalidOperationException){if(stopping)return; System.Threading.Thread.Sleep(100);}
            catch(IOException){if(!stopping)System.Threading.Thread.Sleep(100);}
            catch(UnauthorizedAccessException){return;}
        }
    }

    private void BuildTrayMenu()
    {
        ClearItems(trayMenu.Items);
        trayMenu.Items.Add(hidden?"Afficher les widgets":"Masquer les widgets",null,delegate { ToggleWindows(); });
        trayMenu.Items.Add(BuildAddWidgetMenu());
        trayMenu.Items.Add(BuildWidgetList());
        trayMenu.Items.Add(BuildTopMostItem());
        trayMenu.Items.Add(NewStartupItem());
        trayMenu.Items.Add(NewFolderItem());
        trayMenu.Items.Add(UiText.LanguageMenu(RefreshWidgetText));
        trayMenu.Items.Add(NewHelpMenu());
        trayMenu.Items.Add("Masquer l’icône",null,delegate { SetTray(false); });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Quitter",null,delegate { Quit(); });
        UiText.Localize(trayMenu.Items);
    }

    private void RefreshWidgetText()
    {
        foreach(WindowEntry entry in windows)WidgetFlash.Redraw(entry.Form);
    }

    private static string BackupFilter { get {return UiText.T("Sauvegarde DeskVigie")+" (*.wpc.xml)|*.wpc.xml";} }

    internal void ExportSettings(IWin32Window owner)
    {
        if(closing)return;
        using(var dialog=new SaveFileDialog {Filter=BackupFilter,FileName="DeskVigie.wpc.xml",
            AddExtension=true,OverwritePrompt=true,RestoreDirectory=true})
        {
            if(dialog.ShowDialog(owner)!=DialogResult.OK)return;
            try
            {
                foreach(WindowEntry entry in windows)((IWidgetSettings)entry.Form).SaveCurrentSettings();
                WidgetSettingsFile backup=WidgetSettingsFile.Capture();
                backup.SetLayout(string.Join(",",startupLayout));
                backup.Write(dialog.FileName);
            }
            catch(Exception error)
            {
                MessageBox.Show(owner,error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
        }
    }

    internal bool RequestSettingsImport(IWin32Window owner)
    {
        if(closing)return false;
        using(var dialog=new OpenFileDialog{Filter=BackupFilter,CheckFileExists=true,RestoreDirectory=true})
        {
            if(dialog.ShowDialog(owner)!=DialogResult.OK)return false;
            WidgetSettingsFile backup;
            try {backup=WidgetSettingsFile.Read(dialog.FileName);}
            catch(Exception error)
            {
                MessageBox.Show(owner,error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return false;
            }

            if(MessageBox.Show(owner,UiText.T("load_settings_warning"),UiText.T("Charger les réglages…"),
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return false;
            dispatcher.BeginInvoke(new Action(()=>ImportSettings(backup)));
            return true;
        }
    }

    private void ImportSettings(WidgetSettingsFile backup)
    {
        if(closing)return;
        string previousLayout=WindowLayout();
        WidgetSettingsFile previous=null;
        bool applied=false;
        startupRetry.Stop();
        pendingStartup.Clear();
        closing=true;
        try
        {
            foreach(WindowEntry entry in windows.ToArray())entry.Form.Close();
            if(windows.Count!=0)throw new InvalidOperationException(UiText.T("Ferme les widgets avant le chargement."));
            previous=WidgetSettingsFile.Capture();
            backup.Apply();
            applied=true;
        }
        catch(Exception error)
        {
            string detail=error.Message;
            if(previous!=null)
                try {previous.Apply();}
                catch(Exception rollback){detail+="\n"+rollback.Message;}
            MessageBox.Show(detail,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
        finally {closing=false;}

        UiText.Reload();
        hidden=false;
        ReadStartupLayout();
        if(applied)RecoverPreviousImages();
        trayVisible=WidgetAppearance.Read(WidgetAppearance.SharedKey,TrayPreference,1)==1;
        tray.Visible=trayVisible;
        if(applied)OpenArguments(new[]{"startup"});
        else RestoreWindows(previousLayout.Split(','),false);
        if(windows.Count==0&&!trayVisible&& !startupRetry.Enabled)
        {
            trayVisible=true;
            tray.Visible=true;
        }
    }

    private static ToolStripMenuItem NewHelpMenu()
    {
        var menu=new ToolStripMenuItem("Aide");
        menu.DropDownItems.Add("Guide des widgets",null,delegate { WidgetHelp.Show(null,false); });
        menu.DropDownItems.Add("Aide capteurs",null,delegate { WidgetHelp.Show(null,true); });
        menu.DropDownItems.Add(new ToolStripSeparator());
        menu.DropDownItems.Add("Faire un don",null,delegate
        {
            try
            {
                using(Process page=Process.Start(new ProcessStartInfo("https://ko-fi.com/noadsstudio")
                    {UseShellExecute=true})){}
            }
            catch(Win32Exception error)
            {
                MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        });
        return menu;
    }

    internal bool RequestResetAllSettings(IWin32Window owner)
    {
        if(closing||MessageBox.Show(owner,UiText.T("reset_all_warning"),UiText.T("Réinitialiser tous les paramètres…"),
            MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return false;
        dispatcher.BeginInvoke(new Action(ResetAllSettings));
        return true;
    }

    private void ResetAllSettings()
    {
        if(closing)return;
        try
        {
            if(!WidgetStartup.RemoveForReset())return;
        }
        catch(Exception error)
        {
            MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return;
        }

        // Close before clearing the registry so normal close handlers cannot write old settings back.
        startupMode=StartupMode.Off;
        startupRetry.Stop();
        closing=true;
        foreach(WindowEntry entry in windows.ToArray())entry.Form.Close();
        try {WidgetInstance.ResetAll();}
        catch(Exception error)
        {
            MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
        ExitThread();
    }

    internal static CheckState TopMostState(IEnumerable<bool> states,bool fallback)
    {
        bool anyOn=false,anyOff=false;
        foreach(bool state in states)
        {
            anyOn|=state;
            anyOff|=!state;
            if(anyOn&&anyOff)return CheckState.Indeterminate;
        }
        return (anyOn||!anyOff&&fallback)?CheckState.Checked:CheckState.Unchecked;
    }

    private ToolStripMenuItem BuildTopMostItem()
    {
        var item=new ToolStripMenuItem("Tous les widgets au premier plan")
        {
            CheckState=TopMostState(windows.Select(entry=>entry.Form.TopMost),WidgetInstance.DefaultTopMost)
        };
        item.Click+=delegate
        {
            bool enabled=TopMostState(windows.Select(entry=>entry.Form.TopMost),
                WidgetInstance.DefaultTopMost)!=CheckState.Checked;
            WidgetInstance.DefaultTopMost=enabled;
            foreach(WindowEntry entry in windows)
                entry.Instance.SetTopMost(entry.Form,enabled);
            item.Checked=enabled;
        };
        return item;
    }

    private ToolStripMenuItem BuildAddWidgetMenu()
    {
        var menu=new ToolStripMenuItem("Ajouter un widget");
        AddWidgetItem(menu,"CPU","cpu");
        AddWidgetItem(menu,"Réseau","reseau");
        AddWidgetItem(menu,"Disques","disques");
        AddWidgetItem(menu,"GPU","gpu");
        AddWidgetItem(menu,"Consommation","conso");
        AddWidgetItem(menu,"Horloge","horloge");
        AddWidgetItem(menu,"Image","image");
        menu.DropDownItems.Add(new ToolStripSeparator());
        var live=new ToolStripMenuItem("TOP");
        var peaks=new ToolStripMenuItem("TOP Max");
        foreach(string command in defaults.Where(name=>name.StartsWith("top-",StringComparison.Ordinal)))
        {
            string label=command=="top-disk"?"Disques":command.Substring(4).ToUpperInvariant();
            AddWidgetItem(live,label,command);
            AddWidgetItem(peaks,label,command+"-max");
        }
        menu.DropDownItems.Add(live);
        menu.DropDownItems.Add(peaks);
        return menu;
    }

    private void AddWidgetItem(ToolStripMenuItem menu,string label,string command)
    {
        menu.DropDownItems.Add(label,null,delegate
        {
            Open(command,new string[0]);
            RememberStartupLayout();
        });
    }

    private ToolStripMenuItem BuildWidgetList()
    {
        var list=new ToolStripMenuItem("Widgets ouverts");
        if(windows.Count==0)
            list.DropDownItems.Add(new ToolStripMenuItem("Aucun widget ouvert") {Enabled=false});
        foreach(WindowEntry entry in windows.ToArray())
        {
            string label=entry.Form.Text+" #"+entry.Slot;
            if(!entry.Form.Visible)label+=" · "+UiText.T("Masqué");
            else if(!IsReachable(entry.Form.Bounds))label+=" · "+UiText.T("Hors écran");
            var item=new ToolStripMenuItem(label);
            item.DropDownItems.Add("Faire clignoter (2 s)",null,delegate { RevealWidget(entry,false); });
            item.DropDownItems.Add("Ramener sur l’écran principal",null,delegate { RevealWidget(entry,true); });
            item.DropDownItems.Add(entry.Instance.TopMostMenu(entry.Form));
            item.DropDownItems.Add("Réinitialiser la position",null,delegate { RecreateWidget(entry,true); });
            item.DropDownItems.Add(new ToolStripSeparator());
            item.DropDownItems.Add("Réinitialiser les paramètres…",null,delegate { RecreateWidget(entry,false); });
            list.DropDownItems.Add(item);
        }
        return list;
    }

    private static bool IsReachable(Rectangle bounds)
    {
        return Screen.AllScreens.Any(screen=>
        {
            Rectangle overlap=Rectangle.Intersect(bounds,screen.WorkingArea);
            return overlap.Width>=Math.Min(bounds.Width,24)&&overlap.Height>=Math.Min(bounds.Height,24);
        });
    }

    internal static Point FitLocation(Rectangle bounds,Rectangle work)
    {
        return new Point(Math.Max(work.Left,Math.Min(bounds.Left,work.Right-bounds.Width)),
            Math.Max(work.Top,Math.Min(bounds.Top,work.Bottom-bounds.Height)));
    }

    private void RevealWidget(WindowEntry entry,bool primary)
    {
        Form form=entry.Form;
        if(!windows.Contains(entry)||form.IsDisposed)return;
        if(primary||!IsReachable(form.Bounds))
        {
            form.Location=FitLocation(form.Bounds,Screen.PrimaryScreen.WorkingArea);
            var panel=form as SuitePanel;
            if(panel!=null)panel.RememberPlacement();
            else entry.Instance.SavePosition(form.Location);
        }
        if(!form.Visible)form.Show();
        hidden=false;
        form.Activate();
        WidgetFlash.Start(form);
    }

    private void RecreateWidget(WindowEntry entry,bool positionOnly)
    {
        if(!windows.Contains(entry)||entry.Form.IsDisposed)return;
        if(!positionOnly&&MessageBox.Show(UiText.T("Rétablir les réglages de ce widget ?"),entry.Form.Text,
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        entry.Replacing=true;
        entry.Form.Close();
        if(windows.Contains(entry)){entry.Replacing=false;return;}
        try {entry.Instance.Reset(positionOnly);}
        catch(Exception error)
        {
            MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        Open(entry.Command,new[]{"--instance="+entry.Slot});
        if(windows.Any(window=>window.Id==entry.Id))hidden=false;
    }

    private static bool HasLaunchers(string folder)
    {
        return !string.IsNullOrEmpty(folder)&&Path.IsPathRooted(folder)&&
            File.Exists(Path.Combine(folder,"Lancer-Tous.cmd"));
    }

    private static void RememberLauncherFolder()
    {
        string folder=Path.GetDirectoryName(Application.ExecutablePath);
        if(!HasLaunchers(folder))return;
        try
        {
            using(var key=Registry.CurrentUser.CreateSubKey(WidgetAppearance.SharedKey))
                if(key!=null&&!string.Equals(key.GetValue(FolderPreference) as string,
                    folder,StringComparison.OrdinalIgnoreCase))
                    key.SetValue(FolderPreference,folder);
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
    }

    private static ToolStripMenuItem NewFolderItem()
    {
        var item=new ToolStripMenuItem("Ouvrir le dossier des widgets") {Name="WidgetHub.Folder"};
        item.Click+=delegate
        {
            try
            {
                string folder=Path.GetDirectoryName(Application.ExecutablePath);
                if(!HasLaunchers(folder))
                {
                    using(var key=Registry.CurrentUser.OpenSubKey(WidgetAppearance.SharedKey))
                    {
                        string saved=key==null?null:key.GetValue(FolderPreference) as string;
                        if(HasLaunchers(saved))folder=saved;
                    }
                }
                string explorerPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                string target=Path.Combine(Path.GetFullPath(folder),".");
                using(Process explorer=Process.Start(new ProcessStartInfo(explorerPath,"\""+target+"\"")
                    {UseShellExecute=false})){}
            }
            catch(Exception error)
            {
                MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        };
        return item;
    }

    private string WindowLayout()
    {
        return string.Join(",",windows.Select(entry=>entry.Id));
    }

    private ToolStripMenuItem NewStartupItem()
    {
        var item=new ToolStripMenuItem("Démarrer avec Windows"){Name="WidgetHub.Startup"};
        try {startupMode=WidgetStartup.GetMode();}
        catch(Exception error){Debug.WriteLine(error);}
        foreach(var mode in new[]{StartupMode.Off,StartupMode.Normal,StartupMode.Administrator})
        {
            StartupMode selected=mode;
            string label=mode==StartupMode.Off?"Désactivé":mode==StartupMode.Normal?"Mode normal":"Mode administrateur";
            var option=new ToolStripMenuItem(label){Checked=startupMode==mode};
            option.Click+=delegate
            {
                try
                {
                    if(selected!=StartupMode.Off&&layoutExists)SaveStartupLayout();
                    WidgetStartup.SetMode(selected,startupMode);
                    startupMode=WidgetStartup.GetMode();
                }
                catch(Exception error)
                {
                    MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            };
            item.DropDownItems.Add(option);
        }
        return item;
    }

    private void RememberStartupLayout()
    {
        if(!layoutExists||restoring)return;
        try {SaveStartupLayout();}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
    }

    private void SaveStartupLayout()
    {
        string layout=string.Join(",",startupLayout.OrderBy(id=>id,StringComparer.Ordinal));
        if(layout==lastSavedLayout)return;
        WidgetStartup.SaveLayout(layout);
        lastSavedLayout=layout;
    }

    private static void ClearItems(ToolStripItemCollection items)
    {
        while(items.Count>0)
        {
            ToolStripItem item=items[0];
            items.RemoveAt(0);
            item.Dispose();
        }
    }

    private void SetTray(bool visible)
    {
        if(!visible && hidden)ToggleWindows();
        trayVisible=visible;
        WidgetAppearance.Write(WidgetAppearance.SharedKey,TrayPreference,visible?1:0);
        tray.Visible=visible;
        if(windows.Count==0 && !visible)ExitThread();
    }

    private void ToggleWindows()
    {
        if(windows.Count==0) { OpenArguments(new[]{"all"}); return; }
        hidden=!hidden;
        foreach(WindowEntry entry in windows.ToArray())
            if(hidden)entry.Form.Hide();else entry.Form.Show();
    }

    internal static void PauseWhenHidden(Form form, Timer timer)
    {
        form.VisibleChanged += delegate { if(form.Visible)timer.Start();else timer.Stop(); };
    }

    private static bool ValidCommand(string command)
    {
        return command=="image" || defaults.Contains(command) || (command.StartsWith("top-",StringComparison.Ordinal) &&
            command.EndsWith("-max",StringComparison.Ordinal) &&
            defaults.Contains(command.Substring(0,command.Length-4)));
    }

    private static bool ParseWindow(string item,out string command,out int slot)
    {
        string[] pair=item.Split(':');
        command=pair[0];slot=0;
        return pair.Length==2&&ValidCommand(command)&&int.TryParse(pair[1],out slot)&&slot>0&&slot<=64;
    }

    private void RestoreWindows(IEnumerable<string> layout,bool automatic)
    {
        restoring=automatic;
        try
        {
            foreach(string item in layout)
            {
                string command;
                int slot;
                if(!ParseWindow(item,out command,out slot))continue;
                if(windows.Any(entry=>entry.Command==command&&entry.Slot==slot))continue;
                Open(command,new[]{"--instance="+slot});
                if(automatic&&!windows.Any(entry=>entry.Command==command&&entry.Slot==slot))
                    pendingStartup.Add(item);
            }
        }
        finally {restoring=false;}
    }

    private void RestoreWithRetry(IEnumerable<string> layout)
    {
        RestoreWindows(layout,true);
        if(pendingStartup.Count>0&&!startupRetry.Enabled)
        {
            retryCount=0;
            startupRetry.Start();
        }
    }

    private void RetryStartup()
    {
        startupRetry.Stop();
        string[] retry=pendingStartup.ToArray();
        pendingStartup.Clear();
        RestoreWindows(retry,true);
        if(pendingStartup.Count>0&&++retryCount<3)startupRetry.Start();
        else if(pendingStartup.Count>0&&trayVisible)
            tray.ShowBalloonTip(5000,"DeskVigie",UiText.T("Certains widgets n’ont pas pu s’ouvrir."),ToolTipIcon.Warning);
        else if(windows.Count==0&&!trayVisible)ExitThread();
    }

    private void OpenArguments(string[] args)
    {
        if(closing)return;
        string command=args.FirstOrDefault(x=>!x.StartsWith("--",StringComparison.Ordinal))??"all";
        if(command=="tray"){SetTray(true);return;}
        string restore=args.FirstOrDefault(arg=>arg.StartsWith("--restore=",StringComparison.Ordinal));
        if(hidden)ToggleWindows();
        if(restore!=null)
        {
            RestoreWindows(restore.Substring(10).Split(','),false);
            RememberStartupLayout();
            return;
        }
        if(command=="startup")
        {
            if(!layoutExists)
            {
                foreach(string name in defaults)startupLayout.Add(name+":1");
                layoutExists=true;
                RememberStartupLayout();
            }
            RestoreWithRetry(startupLayout.ToArray());
            return;
        }
        if(command=="all"||command=="tops"||command=="tops-max")
        {
            RestoreWithRetry(startupLayout.Where(id=>InLauncherGroup(id,command)).ToArray());
            foreach(string name in defaults)
            {
                bool top=name.StartsWith("top-",StringComparison.Ordinal);
                if(command!="all"&&!top)continue;
                string requested=command=="tops-max"?name+"-max":name;
                if(!windows.Any(item=>item.Command==requested)&&
                    !startupLayout.Any(id=>id.StartsWith(requested+":",StringComparison.Ordinal)))
                    Open(requested,args);
            }
        }
        else
        {
            // A standalone launcher reuses its first remembered slot when none are open yet.
            string saved=ValidCommand(command)&&!windows.Any(item=>item.Command==command)&&
                !args.Any(arg=>arg.StartsWith("--instance=",StringComparison.Ordinal))
                ?startupLayout.Where(id=>id.StartsWith(command+":",StringComparison.Ordinal))
                    .OrderBy(id=>id.Length).ThenBy(id=>id,StringComparer.Ordinal).FirstOrDefault():null;
            if(saved==null)Open(command,args);
            else RestoreWithRetry(new[]{saved});
        }
        RememberStartupLayout();
    }

    private static bool InLauncherGroup(string id,string group)
    {
        if(group=="all")return true;
        if(!id.StartsWith("top-",StringComparison.Ordinal))return false;
        int separator=id.IndexOf(':');
        bool max=separator>=4&&id.Substring(separator-4,4)=="-max";
        return max==(group=="tops-max");
    }

    private void Open(string command,string[] args)
    {
        if(!ValidCommand(command))return;
        try
        {
            if(command.StartsWith("top-",StringComparison.Ordinal))
            {
                string token=command.Substring(4).Replace("-max","");
                Suite.Top.Metric metric;
                if(!Enum.TryParse<Suite.Top.Metric>(token,true,out metric))return;
                bool max=command.EndsWith("-max",StringComparison.Ordinal);
                WidgetInstance slot=WidgetInstance.Open(@"GadgetTopWidgets\"+(max?@"Max\":"")+metric,args);
                if(slot==null)return;
                Form tile=null;
                try
                {
                    tile=tops.Create(metric,slot,max,RestartElevated);
                    Register(tile,command,slot);
                }
                catch
                {
                    if(tile!=null)tile.Dispose();
                    slot.Dispose();
                    throw;
                }
                return;
            }

            string name=command=="cpu"?"GadgetCPU":command=="reseau"?"GadgetReseau":command=="disques"?"GadgetDisques":
                command=="gpu"?"GadgetGPU":command=="conso"?"GadgetConso":command=="image"?"GadgetImage":"GadgetHorloge";
            WidgetInstance instance=WidgetInstance.Open(name,args);
            if(instance==null)return;
            Form form=null;
            try
            {
                switch(command)
                {
                    case "cpu": form=Suite.Cpu.Gadget.Create(instance); break;
                    case "reseau": form=new Suite.Network.GadgetReseau(instance); break;
                    case "disques": form=new Suite.Disk.GadgetDisques(instance); break;
                    case "gpu": form=new Suite.Gpu.GadgetGpu(instance); break;
                    case "conso": form=new Suite.Power.GadgetConso(instance); break;
                    case "horloge": form=new ClockWidget(instance); break;
                    case "image": form=new ImageWidget(instance); break;
                }
                Register(form,command,instance);
            }
            catch
            {
                if(form!=null)form.Dispose();
                instance.Dispose();
                throw;
            }
        }
        catch(Exception error)
        {
            if(restoring)Debug.WriteLine(command+": "+error);
            else MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    private void Register(Form form,string command,WidgetInstance slot)
    {
        var entry=new WindowEntry {Form=form,Command=command,Slot=slot.Slot,Instance=slot};
        windows.Add(entry);
        form.FormClosed+=delegate(object sender,FormClosedEventArgs args)
        {
            slot.Dispose();
            windows.Remove(entry);
            if(!closing&&!entry.Replacing&&args.CloseReason==CloseReason.UserClosing)
            {
                startupLayout.Remove(entry.Id);
                RememberStartupLayout();
            }
            if(windows.Count==0&&!entry.Replacing&&!trayVisible&&!closing&&!startupRetry.Enabled)ExitThread();
        };
        form.ContextMenuStrip.Opening+=delegate(object sender, CancelEventArgs e)
        {
            foreach(string name in new[]{"WidgetHub.Tray","WidgetHub.Startup","WidgetHub.Folder"})
            {
                ToolStripItem old=form.ContextMenuStrip.Items[name];
                if(old!=null){form.ContextMenuStrip.Items.Remove(old);old.Dispose();}
            }
            form.ContextMenuStrip.Items.Insert(Math.Max(0,form.ContextMenuStrip.Items.Count-1),NewStartupItem());
            form.ContextMenuStrip.Items.Insert(Math.Max(0,form.ContextMenuStrip.Items.Count-1),NewFolderItem());
            var item=new ToolStripMenuItem(trayVisible?"Masquer l’icône":"Afficher l’icône") {Name="WidgetHub.Tray"};
            item.Click+=delegate { SetTray(!trayVisible); };
            form.ContextMenuStrip.Items.Insert(Math.Max(0,form.ContextMenuStrip.Items.Count-1),item);
            UiText.Localize(form.ContextMenuStrip.Items);
            e.Cancel=false;
        };
        form.Icon=gaugeIcon;
        try{form.Show();}
        catch{windows.Remove(entry);throw;}
        startupLayout.Add(entry.Id);
        pendingStartup.Remove(entry.Id);
        layoutExists=true;
    }

    private void RestartElevated()
    {
        try
        {
            int pid;
            using(Process self=Process.GetCurrentProcess())pid=self.Id;
            string restore=WindowLayout();
            using(Process process=Process.Start(new ProcessStartInfo(Application.ExecutablePath,
                "--replace="+pid+" --restore="+restore) { UseShellExecute=true,Verb="runas" })){}
            Quit();
        }
        catch(Win32Exception error){if(error.NativeErrorCode!=1223)MessageBox.Show(error.Message,"DeskVigie");}
    }

    private void Quit()
    {
        if(closing)return;
        RememberStartupLayout();
        closing=true;
        foreach(WindowEntry entry in windows.ToArray())entry.Form.Close();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            stopping=true;
            lock(pipeLock)if(activePipe!=null)activePipe.Dispose();
            startupRetry.Dispose();
            WidgetFlash.Stop();
            tops.Dispose();
            tray.Visible=false;
            tray.Dispose();
            gaugeIcon.Dispose();
            trayMenu.Dispose();
            dispatcher.Dispose();
            if(Current==this)Current=null;
        }
        base.Dispose(disposing);
    }
}
