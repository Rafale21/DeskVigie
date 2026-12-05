using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace Suite.Top
{
internal enum Metric { CPU, RAM, VRAM, NET, DISK, GPU }
internal enum NetDirection { Total, Emission, Reception }

internal sealed class RankEntry
{
    public readonly string Name;
    public readonly int Pid;
    public readonly double Value;
    public readonly int Count;
    public readonly char Drive;

    public RankEntry(string name, int pid, double value, int count = 1,char drive='\0')
    {
        Name = name;
        Pid = pid;
        Value = value;
        Count = count;
        Drive = drive;
    }
}

internal sealed class TopSampler
{
    private sealed class CpuBaseline
    {
        public long Start, ProcessorTicks;
    }

    private Dictionary<int, CpuBaseline> previous = new Dictionary<int, CpuBaseline>();
    private long previousTime;

    public sealed class ProcessSample
    {
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        public readonly List<RankEntry> Cpu = new List<RankEntry>();
        public readonly List<RankEntry> Ram = new List<RankEntry>();
    }

    public ProcessSample ReadProcesses(bool cpu, bool ram)
    {
        var result = new ProcessSample();
        var current = new Dictionary<int, CpuBaseline>();
        long now = Stopwatch.GetTimestamp();
        double elapsedTicks = (now - previousTime) * (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency;
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                int pid = process.Id;
                if (pid == 0) continue;
                string name;
                try { name = process.ProcessName; }
                catch (InvalidOperationException) { continue; }
                catch (System.ComponentModel.Win32Exception) { continue; }
                result.Names[pid] = name;

                if(ram)try
                {
                    long bytes = process.WorkingSet64;
                    if (bytes > 0) result.Ram.Add(new RankEntry(name, pid, bytes));
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }

                if(cpu)try
                {
                    var reading = new CpuBaseline { Start = process.StartTime.ToUniversalTime().Ticks,
                        ProcessorTicks = process.TotalProcessorTime.Ticks };
                    current[pid] = reading;
                    CpuBaseline before;
                    if (previousTime != 0 && elapsedTicks > 0 && previous.TryGetValue(pid, out before) &&
                        before.Start == reading.Start && reading.ProcessorTicks > before.ProcessorTicks)
                    {
                        double percent = 100.0 * (reading.ProcessorTicks - before.ProcessorTicks) /
                            (elapsedTicks * Environment.ProcessorCount);
                        result.Cpu.Add(new RankEntry(name, pid, Math.Min(100, percent)));
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        previous = current;
        previousTime = now;
        return result;
    }

    public static Dictionary<int, double> ReadVram()
    {
        try
        {
            const string query = "SELECT Name, DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory";
            var totals = new Dictionary<int, double>();
            using (var search = new ManagementObjectSearcher("root\\cimv2", query))
            {
                search.Options.ReturnImmediately = true;
                search.Options.Rewindable = false;
                search.Options.Timeout = TimeSpan.FromSeconds(2);
                using (ManagementObjectCollection readings = search.Get())
                    foreach (ManagementBaseObject reading in readings)
                    {
                        using (reading)
                        {
                            string instance = reading["Name"] as string ?? "";
                            if (!instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) continue;
                            int end = instance.IndexOf('_', 4), pid;
                            if (end < 0 || !int.TryParse(instance.Substring(4, end - 4), out pid) || pid <= 0) continue;
                            double bytes = Convert.ToDouble(reading["DedicatedUsage"], CultureInfo.InvariantCulture);
                            if (bytes <= 0) continue;
                            double sum;
                            totals.TryGetValue(pid, out sum);
                            totals[pid] = sum + bytes;
                        }
                    }
            }
            return totals;
        }
        catch (ManagementException) { return null; }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static List<RankEntry> ByProcess(Dictionary<int, double> values, Dictionary<int, string> names)
    {
        var entries = new List<RankEntry>();
        foreach (KeyValuePair<int, double> value in values)
        {
            string name;
            if (!names.TryGetValue(value.Key, out name)) name = "PID " + value.Key;
            entries.Add(new RankEntry(name, value.Key, value.Value));
        }
        return entries;
    }

    private sealed class RamGroup
    {
        public RankEntry Representative;
        public double Sum;
        public int Count;
    }

    public static List<RankEntry> GroupRam(List<RankEntry> entries)
    {
        var groups=new Dictionary<string,RamGroup>(StringComparer.OrdinalIgnoreCase);
        foreach(RankEntry entry in entries)
        {
            RamGroup group;
            if(!groups.TryGetValue(entry.Name,out group))
                groups[entry.Name]=group=new RamGroup{Representative=entry};
            if(CompareRank(entry,group.Representative)<0)group.Representative=entry;
            group.Sum+=entry.Value;
            group.Count++;
        }
        var result=new List<RankEntry>(groups.Count);
        foreach(RamGroup group in groups.Values)
        {
            RankEntry entry=group.Representative;
            result.Add(new RankEntry(entry.Name,entry.Pid,group.Sum,group.Count));
        }
        return result;
    }

    private static int CompareRank(RankEntry left,RankEntry right)
    {
        int value=right.Value.CompareTo(left.Value);
        if(value!=0)return value;
        int pid=left.Pid.CompareTo(right.Pid);
        if(pid!=0)return pid;
        int drive=left.Drive.CompareTo(right.Drive);
        return drive!=0?drive:StringComparer.OrdinalIgnoreCase.Compare(left.Name,right.Name);
    }

    public static RankEntry[] Highest(ICollection<RankEntry> entries)
    {
        var best=new RankEntry[Math.Min(5,entries.Count)];
        int count=0;
        foreach(RankEntry entry in entries)
        {
            int position=count;
            while(position>0&&CompareRank(entry,best[position-1])<0)position--;
            if(position==best.Length)continue;
            int last=Math.Min(count,best.Length-1);
            for(int index=last;index>position;index--)best[index]=best[index-1];
            best[position]=entry;
            if(count<best.Length)count++;
        }
        return best;
    }

}

internal sealed class NetworkTrace : IDisposable
{
    private readonly object gate = new object();
    private sealed class Amount { public double Rx, Tx; }
    private Dictionary<string, Dictionary<int, Amount>> bytes = NewWindow();
    private Dictionary<IPAddress, string> owners = new Dictionary<IPAddress, string>();
    public readonly List<NetworkInterface> Interfaces = new List<NetworkInterface>();

    private static Dictionary<string, Dictionary<int, Amount>> NewWindow()
    {
        return new Dictionary<string, Dictionary<int, Amount>>(StringComparer.OrdinalIgnoreCase);
    }
    private TraceEventSession session;
    private readonly Thread worker;
    private readonly string sessionName;
    private bool disposed;
    private volatile bool available;
    private volatile string status = "Initialisation…";
    private long lastRead = Stopwatch.GetTimestamp();

    public bool Available { get { return available; } }
    public string Status { get { return status; } }

    public NetworkTrace(int instance)
    {
        using (Process current = Process.GetCurrentProcess())
            sessionName = "GadgetSuiteTopNet-" + current.SessionId + "-" + instance;
        worker = new Thread(Collect) { IsBackground = true, Name = "Gadget Top NET" };
        worker.Start();
    }

    private void Collect()
    {
        try
        {
            using (var trace = new TraceEventSession(sessionName, null, TraceEventSessionOptions.Create))
            {
                lock (gate)
                {
                    if (disposed) return;
                    session = trace;
                    trace.StopOnDispose = true;
                    trace.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);
                    // Network counters only. No capture of packet content and no trace file.
                    trace.Source.Kernel.TcpIpSend += e => Count(e.ProcessID, e.size, e.saddr, true);
                    trace.Source.Kernel.TcpIpRecv += e => Count(e.ProcessID, e.size, e.daddr, false);
                    trace.Source.Kernel.TcpIpSendIPV6 += e => Count(e.ProcessID, e.size, e.saddr, true);
                    trace.Source.Kernel.TcpIpRecvIPV6 += e => Count(e.ProcessID, e.size, e.daddr, false);
                    trace.Source.Kernel.UdpIpSend += e => Count(e.ProcessID, e.size, e.saddr, true);
                    trace.Source.Kernel.UdpIpRecv += e => Count(e.ProcessID, e.size, e.daddr, false);
                    trace.Source.Kernel.UdpIpSendIPV6 += e => Count(e.ProcessID, e.size, e.saddr, true);
                    trace.Source.Kernel.UdpIpRecvIPV6 += e => Count(e.ProcessID, e.size, e.daddr, false);
                    lastRead = Stopwatch.GetTimestamp();
                    available = true;
                }
                trace.Source.Process();
            }
        }
        catch (UnauthorizedAccessException) { status = "Admin requis"; }
        catch (System.ComponentModel.Win32Exception error) { status = error.NativeErrorCode == 5 ? "Admin requis" : "ETW indisponible"; }
        catch (Exception) { status = "ETW indisponible"; }
        finally
        {
            lock (gate)
            {
                session = null;
                if (available) status = "ETW indisponible";
                available = false;
            }
        }
    }

    public void RefreshInterfaces()
    {
        var mapped = new Dictionary<IPAddress, string>();
        Interfaces.Clear();
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                Interfaces.Add(nic);
                try
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (UnicastIPAddressInformation address in nic.GetIPProperties().UnicastAddresses)
                        mapped[Normalize(address.Address)] = nic.Id;
                }
                catch (NetworkInformationException) { }
            }
        }
        catch (NetworkInformationException) { }
        Interfaces.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
        lock (gate) owners = mapped;
    }

    private static IPAddress Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) return address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            return new IPAddress(address.GetAddressBytes());
        return address;
    }

    private void Count(int pid, int size, IPAddress localAddress, bool sending)
    {
        if (pid <= 0 || size <= 0) return;
        lock (gate)
        {
            Add("", pid, size, sending);
            string owner;
            if (localAddress != null && owners.TryGetValue(Normalize(localAddress), out owner))
                Add(owner, pid, size, sending);
        }
    }

    private void Add(string adapter, int pid, int size, bool sending)
    {
        Dictionary<int, Amount> totals;
        if (!bytes.TryGetValue(adapter, out totals))
            bytes.Add(adapter, totals = new Dictionary<int, Amount>());
        Amount amount;
        if (!totals.TryGetValue(pid, out amount)) totals.Add(pid, amount = new Amount());
        if (sending) amount.Tx += size;
        else amount.Rx += size;
    }

    public Func<string, NetDirection, Dictionary<int, double>> TakeRates()
    {
        Dictionary<string, Dictionary<int, Amount>> snapshot;
        double seconds;
        lock (gate)
        {
            long now = Stopwatch.GetTimestamp();
            seconds = (now - lastRead) / (double)Stopwatch.Frequency;
            lastRead = now;
            snapshot = bytes;
            bytes = NewWindow();
        }
        return delegate(string adapter, NetDirection direction)
        {
            var rates = new Dictionary<int, double>();
            Dictionary<int, Amount> samples;
            if (seconds <= 0 || !snapshot.TryGetValue(adapter, out samples)) return rates;
            foreach (KeyValuePair<int, Amount> entry in samples)
            {
                double count = direction == NetDirection.Emission ? entry.Value.Tx :
                    direction == NetDirection.Reception ? entry.Value.Rx : entry.Value.Tx + entry.Value.Rx;
                if (count > 0) rates.Add(entry.Key, count / seconds);
            }
            return rates;
        };
    }

    public void Dispose()
    {
        TraceEventSession running;
        lock (gate)
        {
            disposed = true;
            running = session;
        }
        if (running != null)
        {
            try { running.Stop(); }
            catch (Exception) { }
        }
        worker.Join(1500);
    }
}

}
