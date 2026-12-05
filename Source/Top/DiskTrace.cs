using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace Suite.Top
{
internal sealed class DiskTrace : IDisposable
{
    private readonly object gate=new object();
    private readonly Thread worker;
    private readonly string sessionName;
    private TraceEventSession session;
    private bool disposed;
    private volatile string status="Initialisation…";
    private Dictionary<char,Dictionary<int,long>> bytes=new Dictionary<char,Dictionary<int,long>>();
    private volatile Dictionary<string,char> devices=new Dictionary<string,char>();
    public string Status { get {return status;} }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern uint QueryDosDevice(string name,StringBuilder target,int capacity);

    public DiskTrace()
    {
        using(Process current=Process.GetCurrentProcess())sessionName="DeskVigie-TopDisk-"+current.Id;
        RefreshDevices();
        worker=new Thread(Collect){IsBackground=true,Name="DeskVigie · TOP disques"};
        worker.Start();
    }

    public void RefreshDevices()
    {
        var mapping=new Dictionary<string,char>(StringComparer.OrdinalIgnoreCase);
        var target=new StringBuilder(32768);
        foreach(string drive in Environment.GetLogicalDrives())
        {
            if(drive.Length<2||drive[1]!=':')continue;
            target.Clear();
            if(QueryDosDevice(drive.Substring(0,2),target,target.Capacity)==0)continue;
            string path=target.ToString();
            if(!path.StartsWith(@"\Device\",StringComparison.OrdinalIgnoreCase))continue;
            if(path.StartsWith(@"\Device\Mup",StringComparison.OrdinalIgnoreCase)||
                path.StartsWith(@"\Device\LanmanRedirector",StringComparison.OrdinalIgnoreCase))continue;
            mapping[path]=char.ToUpperInvariant(drive[0]);
        }
        devices=mapping;
    }

    private void Collect()
    {
        try
        {
            using(var trace=new TraceEventSession(sessionName,null,TraceEventSessionOptions.Create))
            {
                lock(gate)
                {
                    if(disposed)return;
                    session=trace;
                    trace.StopOnDispose=true;
                    trace.EnableKernelProvider(KernelTraceEventParser.Keywords.DiskIO|
                        KernelTraceEventParser.Keywords.DiskFileIO|KernelTraceEventParser.Keywords.DiskIOInit|
                        KernelTraceEventParser.Keywords.Thread);
                    trace.Source.Kernel.DiskIORead+=e=>Record(e.ProcessID,e.TransferSize,e.FileName);
                    trace.Source.Kernel.DiskIOWrite+=e=>Record(e.ProcessID,e.TransferSize,e.FileName);
                    status="Au repos";
                }
                trace.Source.Process();
            }
        }
        catch(UnauthorizedAccessException){status="Admin requis";}
        catch(Win32Exception error){status=error.NativeErrorCode==5?"Admin requis":"ETW indisponible";}
        catch(Exception){status="ETW indisponible";}
        finally
        {
            lock(gate)
            {
                session=null;
                if(!disposed&&status=="Au repos")status="ETW indisponible";
            }
        }
    }

    private void Record(int pid,int size,string path)
    {
        if(size<=0||string.IsNullOrEmpty(path))return;
        if(path.StartsWith(@"\??\",StringComparison.Ordinal)||path.StartsWith(@"\\?\",StringComparison.Ordinal))
            path=path.Substring(4);
        char letter;
        if(path.Length>=2 && path[1]==':' && char.ToUpperInvariant(path[0])>='A' &&
            char.ToUpperInvariant(path[0])<='Z')
            letter=char.ToUpperInvariant(path[0]);
        else
        {
            var mapping=devices;
            int separator=path.IndexOf('\\',8);
            string device=separator<0?path:path.Substring(0,separator);
            if(!mapping.TryGetValue(device,out letter))return;
        }
        lock(gate)
        {
            Dictionary<int,long> byProcess;
            if(!bytes.TryGetValue(letter,out byProcess))bytes[letter]=byProcess=new Dictionary<int,long>();
            long current;
            byProcess.TryGetValue(pid,out current);
            byProcess[pid]=current+size;
        }
    }

    public List<RankEntry> TakeRanks(Dictionary<int,string> names)
    {
        Dictionary<char,Dictionary<int,long>> snapshot;
        lock(gate)
        {
            snapshot=bytes;
            bytes=new Dictionary<char,Dictionary<int,long>>();
        }
        var entries=new List<RankEntry>();
        if(snapshot.Count==0)return entries;
        var utilization=DiskPerformance.Read();
        foreach(var disk in snapshot)
        {
            DiskPerformance volume;
            if(!utilization.TryGetValue(disk.Key,out volume)||volume.Busy<=0)continue;
            double total=0;
            foreach(long size in disk.Value.Values)total+=size;
            foreach(var reading in disk.Value)
            {
                if(reading.Key<=0)continue;
                string name;
                if(!names.TryGetValue(reading.Key,out name))name="PID "+reading.Key;
                entries.Add(new RankEntry(name,reading.Key,AllocateBusy(volume.Busy,reading.Value,total),drive:disk.Key));
            }
        }
        return entries;
    }

    internal static double AllocateBusy(double busy,long transferred,double total)
    {
        return busy*transferred/total;
    }

    public void Dispose()
    {
        TraceEventSession active;
        lock(gate){disposed=true;active=session;session=null;}
        if(active!=null)try{active.Dispose();}catch(Win32Exception){}catch(ObjectDisposedException){}
        worker.Join(1500);
    }
}
}
