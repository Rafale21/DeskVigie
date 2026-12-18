using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

internal enum StartupMode { Off, Normal, Administrator }

internal static class WidgetStartup
{
    private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LayoutName="StartupLayout";
    private static readonly Regex Legacy=new Regex(@"^Gadget(CPU|Reseau)(?:-(\d{1,2}))?$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    private static string CurrentSid()
    {
        using(WindowsIdentity identity=WindowsIdentity.GetCurrent())return identity.User.Value;
    }

    // Keep the installed task identifiable across the product rename.
    private static string TaskName { get {return "Widgets PC - "+CurrentSid();} }

    private static dynamic TaskFolder()
    {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service.GetFolder(@"\");
    }

    // The CLR can translate the same scheduler HRESULT into an IO or COM exception.
    private static bool Missing(Exception error)
    {
        while(error is System.Reflection.TargetInvocationException && error.InnerException!=null)
            error=error.InnerException;
        Win32Exception native=error as Win32Exception;
        if(native!=null && (native.NativeErrorCode==2 || native.NativeErrorCode==3))return true;
        return error.HResult==unchecked((int)0x80070002) ||
            error.HResult==unchecked((int)0x80070003);
    }

    private static object ReadTask(dynamic folder,string name)
    {
        try{return folder.GetTask(name);}
        catch(Exception error){if(Missing(error))return null;throw;}
    }

    private static void DeleteTaskIfPresent(dynamic folder,string name)
    {
        try{folder.DeleteTask(name,0);}
        catch(Exception error){if(!Missing(error))throw;}
    }

    public static StartupMode GetMode(bool updateNormalPath=false)
    {
        object folder=TaskFolder();
        dynamic task=ReadTask(folder,TaskName);
        if(task==null || !(bool)task.Enabled)return StartupMode.Off;
        dynamic definition=task.Definition;
        if((int)definition.Principal.RunLevel==1)return StartupMode.Administrator;
        if(updateNormalPath&&!string.Equals((string)definition.Actions.Item(1).Path,
            Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
            Configure(StartupMode.Normal);
        return StartupMode.Normal;
    }

    public static bool SetMode(StartupMode requested,StartupMode current)
    {
        if((requested==StartupMode.Administrator||current==StartupMode.Administrator)&&
            !Suite.Top.TopController.IsAdministrator())
        {
            try
            {
                string args="--configure-startup "+(int)requested+" "+CurrentSid();
                using(Process elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath,args)
                    {UseShellExecute=true,Verb="runas"}))
                {
                    if(elevated==null)return false;
                    elevated.WaitForExit();
                    return elevated.ExitCode==0;
                }
            }
            catch(Win32Exception error){if(error.NativeErrorCode!=1223)throw;return false;}
        }
        Configure(requested);
        return true;
    }

    public static bool RemoveForReset()
    {
        try
        {
            return SetMode(StartupMode.Off,GetMode());
        }
        catch(COMException error)
        {
            if(error.ErrorCode!=unchecked((int)0x80070005)||Suite.Top.TopController.IsAdministrator())throw;
            return SetMode(StartupMode.Off,StartupMode.Administrator);
        }
        catch(UnauthorizedAccessException)
        {
            if(Suite.Top.TopController.IsAdministrator())throw;
            return SetMode(StartupMode.Off,StartupMode.Administrator);
        }
    }

    public static int ConfigureElevated(string[] args)
    {
        try
        {
            int value;
            if(args.Length!=3||!int.TryParse(args[1],out value)||value<0||value>2)
                return 1;
            if(args[2]!=CurrentSid()||!Suite.Top.TopController.IsAdministrator())
                throw new InvalidOperationException("Le démarrage administrateur doit être configuré avec le même compte Windows, disposant des droits administrateur.");
            Configure((StartupMode)value);
            return 0;
        }
        catch(Exception error)
        {
            MessageBox.Show(error.Message,"DeskVigie",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void Configure(StartupMode mode)
    {
        dynamic folder=TaskFolder();
        if(mode==StartupMode.Off)
        {
            DeleteTaskIfPresent((object)folder,TaskName);
            RemoveLegacy();
            return;
        }

        bool admin=mode==StartupMode.Administrator;
        string path=admin?InstallProtectedCopy():Application.ExecutablePath;
        string sid=CurrentSid();
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        dynamic task=service.NewTask(0);
        const int interactiveToken=3, logonTrigger=9, execAction=0;
        const int createOrUpdate=6, dontAddPrincipalAce=16;
        task.RegistrationInfo.Description="Rouvre les widgets de cette session Windows.";
        task.Principal.UserId=sid;
        task.Principal.LogonType=interactiveToken;
        task.Principal.RunLevel=admin?1:0;
        task.Settings.Enabled=true;
        task.Settings.StartWhenAvailable=true;
        task.Settings.AllowDemandStart=true;
        task.Settings.DisallowStartIfOnBatteries=false;
        task.Settings.StopIfGoingOnBatteries=false;
        task.Settings.ExecutionTimeLimit="PT0S";
        task.Settings.MultipleInstances=2;
        dynamic trigger=task.Triggers.Create(logonTrigger);
        trigger.UserId=sid;
        trigger.Delay="PT15S";
        trigger.Enabled=true;
        dynamic action=task.Actions.Create(execAction);
        action.Path=path;
        action.WorkingDirectory=Path.GetDirectoryName(path);
        action.Arguments="startup";
        string security=admin?"D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FR;;;"+sid+")":
            "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;"+sid+")";
        folder.RegisterTaskDefinition(TaskName,task,createOrUpdate|dontAddPrincipalAce,sid,null,interactiveToken,security);
        RemoveLegacy();
    }

    private static string InstallProtectedCopy()
    {
        string source=Path.GetDirectoryName(Application.ExecutablePath);
        string parent=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if(string.IsNullOrEmpty(parent))throw new IOException("Le dossier Program Files est introuvable.");
        string root=Path.Combine(parent,"Widgets PC - Demarrage");
        var access=new DirectorySecurity();
        var administrators=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
        var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
        var users=new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid,null);
        access.SetOwner(administrators);
        access.SetAccessRuleProtection(true,false);
        const InheritanceFlags inherit=InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit;
        access.AddAccessRule(new FileSystemAccessRule(administrators,FileSystemRights.FullControl,inherit,
            PropagationFlags.None,AccessControlType.Allow));
        access.AddAccessRule(new FileSystemAccessRule(system,FileSystemRights.FullControl,inherit,
            PropagationFlags.None,AccessControlType.Allow));
        access.AddAccessRule(new FileSystemAccessRule(users,FileSystemRights.ReadAndExecute,inherit,
            PropagationFlags.None,AccessControlType.Allow));
        Directory.CreateDirectory(root,access);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Le dossier DeskVigie dans Program Files est redirigé.");
        Directory.SetAccessControl(root,access);
        if(source.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            return Application.ExecutablePath;

        string destination=Path.Combine(root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination,access);
        Directory.CreateDirectory(Path.Combine(destination,"Lib"),access);
        string[] dependencies={"Dia2Lib.dll","Microsoft.Diagnostics.FastSerialization.dll",
            "Microsoft.Diagnostics.Tracing.TraceEvent.dll","OSExtensions.dll","System.Runtime.CompilerServices.Unsafe.dll",
            "TraceReloggerLib.dll"};
        string exe=Path.Combine(destination,"DeskVigie.exe");
        CopyToProtectedFolder(Application.ExecutablePath,exe);
        CopyToProtectedFolder(Application.ExecutablePath+".config",exe+".config");
        foreach(string library in dependencies)
            CopyToProtectedFolder(Path.Combine(source,"Lib",library),Path.Combine(destination,"Lib",library));
        return exe;
    }

    private static void CopyToProtectedFolder(string source,string destination)
    {
        using(var input=File.OpenRead(source))
        using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            input.CopyTo(output);
    }

    private static List<string> LegacyNames(RegistryKey key)
    {
        var names=new List<string>();
        if(key==null)return names;
        foreach(string name in key.GetValueNames())
            if((name.Equals("WidgetsPC",StringComparison.OrdinalIgnoreCase)||Legacy.IsMatch(name))&&
                key.GetValue(name) is string)names.Add(name);
        return names;
    }

    private static void RemoveLegacy()
    {
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey,true))
            foreach(string name in LegacyNames(key))key.DeleteValue(name,false);
    }

    public static bool Migrate(IEnumerable<string> defaults)
    {
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
            if(LegacyNames(key).Count==0)return false;

        // Older versions could replace the saved layout while Windows was closing its windows.
        var layout=new HashSet<string>((LoadLayout()??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries));
        foreach(string command in defaults)
        {
            bool exists=false;
            foreach(string entry in layout)
                if(entry.StartsWith(command+":",StringComparison.Ordinal)){exists=true;break;}
            if(!exists)layout.Add(command+":1");
        }
        SaveLayout(string.Join(",",layout));
        if(GetMode()==StartupMode.Off)Configure(StartupMode.Normal);
        else RemoveLegacy();
        return true;
    }

    public static string LoadLayout()
    {
        try
        {
            using(var key=Registry.CurrentUser.OpenSubKey(WidgetAppearance.SharedKey))
                return key==null?null:key.GetValue(LayoutName) as string;
        }
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        catch(SecurityException){return null;}
    }

    public static void SaveLayout(string layout)
    {
        using(var key=Registry.CurrentUser.CreateSubKey(WidgetAppearance.SharedKey))
        {
            if(key==null)throw new IOException("Le réglage des widgets est inaccessible.");
            key.SetValue(LayoutName,layout,RegistryValueKind.String);
        }
    }
}
