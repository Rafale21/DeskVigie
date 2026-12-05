using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace Suite.Top
{
internal static class TaskManagerLink
{
    public static void Open(RankEntry entry)
    {
        try
        {
            using (Process launcher = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")) { UseShellExecute = true })) { }
            Task.Factory.StartNew(delegate { SelectIfExposed(entry); },
                CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            MessageBox.Show(error.Message, "Widgets Top 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void SelectIfExposed(RankEntry entry)
    {
        try
        {
            using(Process target=Process.GetProcessById(entry.Pid))
                if(!string.Equals(target.ProcessName,entry.Name,StringComparison.OrdinalIgnoreCase))return;

            AutomationElement window=null;
            for(int i=0;i<10 && window==null;i++)
            {
                foreach(Process process in Process.GetProcessesByName("Taskmgr"))
                    using(process)
                        if(process.MainWindowHandle!=IntPtr.Zero)
                            window=AutomationElement.FromHandle(process.MainWindowHandle);
                if(window==null)Thread.Sleep(200);
            }
            if(window==null)return;

            var names=new OrCondition(new PropertyCondition(AutomationElement.NameProperty,"Détails"),
                new PropertyCondition(AutomationElement.NameProperty,"Details"));
            var types=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
            AutomationElement details=window.FindFirst(TreeScope.Descendants,new AndCondition(names,types));
            if(details==null)return;
            object pattern;
            if(details.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))((SelectionItemPattern)pattern).Select();
            else if(details.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))((InvokePattern)pattern).Invoke();
            else return;

            var pid=new PropertyCondition(AutomationElement.NameProperty,entry.Pid.ToString());
            for(int i=0;i<6;i++)
            {
                Thread.Sleep(150);
                foreach(AutomationElement cell in window.FindAll(TreeScope.Descendants,pid))
                {
                    AutomationElement row=cell;
                    for(int j=0;j<3 && row!=null;j++,row=TreeWalker.ControlViewWalker.GetParent(row))
                    {
                        if(!row.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))continue;
                        var exeName=new OrCondition(new PropertyCondition(AutomationElement.NameProperty,entry.Name),
                            new PropertyCondition(AutomationElement.NameProperty,entry.Name+".exe"));
                        if(row.Current.Name.IndexOf(entry.Name+".exe",StringComparison.OrdinalIgnoreCase)<0 &&
                            row.FindFirst(TreeScope.Descendants,exeName)==null)break;
                        object scroll;
                        if(row.TryGetCurrentPattern(ScrollItemPattern.Pattern,out scroll))((ScrollItemPattern)scroll).ScrollIntoView();
                        ((SelectionItemPattern)pattern).Select();
                        row.SetFocus();
                        return;
                    }
                }
            }
        }
        catch(ArgumentException){}
        catch(InvalidOperationException){}
        catch(ElementNotAvailableException){}
        catch(System.Runtime.InteropServices.COMException){}
        catch(System.ComponentModel.Win32Exception){}
        catch(UnauthorizedAccessException){}
    }
}

}
