using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

internal sealed class GpuReading
{
    public string Name, Key, Luid;
    public ulong Capacity;
    public double Dedicated = -1, Shared = -1, Load = -1;
}

internal static class GpuMonitor
{
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Name;
        public uint Vendor, Device, Subsystem, Revision;
        public UIntPtr DedicatedVideo, DedicatedSystem, SharedSystem;
        public uint Low;
        public int High;
        public uint Flags;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters(IntPtr factory, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DescribeAdapter(IntPtr adapter, out AdapterDescription description);
    private static readonly Regex Luid = new Regex(@"luid_0x([0-9a-f]+)_0x([0-9a-f]+)", RegexOptions.IgnoreCase);
    private static readonly Regex Engine = new Regex(@"_phys_([0-9]+)_eng_([0-9]+)_", RegexOptions.IgnoreCase);

    private static IntPtr Method(IntPtr instance,int slot)
    {
        return Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size);
    }

    private static List<GpuReading> Adapters()
    {
        var result=new List<GpuReading>();
        var ordinal=new Dictionary<string,int>();
        Guid iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        IntPtr factory;
        if(CreateDXGIFactory1(ref iid,out factory)<0 || factory==IntPtr.Zero)return result;
        try
        {
            var enumerate=(EnumAdapters)Marshal.GetDelegateForFunctionPointer(Method(factory,12),typeof(EnumAdapters));
            for(uint index=0;index<32;index++)
            {
                IntPtr adapter;
                if(enumerate(factory,index,out adapter)<0 || adapter==IntPtr.Zero)break;
                try
                {
                    var describe=(DescribeAdapter)Marshal.GetDelegateForFunctionPointer(Method(adapter,10),typeof(DescribeAdapter));
                    AdapterDescription info;
                    if(describe(adapter,out info)<0 || (info.Flags&2)!=0)continue;
                    string hardware=info.Vendor.ToString("X4")+":"+info.Device.ToString("X4")+":"+info.Subsystem.ToString("X8");
                    int occurrence;
                    ordinal.TryGetValue(hardware,out occurrence);
                    ordinal[hardware]=occurrence+1;
                    result.Add(new GpuReading { Name=info.Name, Key=hardware+":"+occurrence,
                        Luid=unchecked((uint)info.High).ToString("X8")+":"+info.Low.ToString("X8"),
                        Capacity=info.DedicatedVideo.ToUInt64() });
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return result;
    }

    private static string CounterLuid(string instance)
    {
        Match match=Luid.Match(instance);
        uint hi,lo;
        if(!match.Success || !uint.TryParse(match.Groups[1].Value,System.Globalization.NumberStyles.HexNumber,null,out hi) ||
            !uint.TryParse(match.Groups[2].Value,System.Globalization.NumberStyles.HexNumber,null,out lo))return "";
        return hi.ToString("X8")+":"+lo.ToString("X8");
    }

    private static bool Query(string text,Action<ManagementBaseObject> read)
    {
        try
        {
            using(var search=new ManagementObjectSearcher("root\\cimv2",text))
            {
                search.Options.ReturnImmediately=true;
                search.Options.Rewindable=false;
                search.Options.Timeout=TimeSpan.FromSeconds(2);
                using(ManagementObjectCollection rows=search.Get())
                    foreach(ManagementBaseObject row in rows)using(row)read(row);
            }
            return true;
        }
        catch(ManagementException){return false;}
        catch(COMException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }

    private sealed class EngineReading
    {
        public string Adapter, Engine;
        public int Pid;
        public double Load;
    }
    private static readonly Regex PidPrefix=new Regex(@"^pid_(\d+)_",RegexOptions.IgnoreCase);
    private static readonly object EngineLock=new object();
    private static List<EngineReading> engineCache;
    private static int enginesSampledAt;
    private static bool enginesSampled;

    private static List<EngineReading> ReadEngines()
    {
        lock(EngineLock)
        {
            if(enginesSampled&&unchecked(Environment.TickCount-enginesSampledAt)<850)return engineCache;
            var readings=new List<EngineReading>();
            bool available=Query("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine",row=>
            {
                string name=row["Name"] as string??"";
                string adapter=CounterLuid(name);
                Match engine=Engine.Match(name);
                if(adapter.Length==0||!engine.Success||row["UtilizationPercentage"]==null)return;
                double usage=Convert.ToDouble(row["UtilizationPercentage"]);
                if(usage<=0||double.IsNaN(usage)||double.IsInfinity(usage))return;
                int pid;
                int.TryParse(PidPrefix.Match(name).Groups[1].Value,out pid);
                readings.Add(new EngineReading{Adapter=adapter,Engine=adapter+"/"+engine.Groups[1].Value+
                    "/"+engine.Groups[2].Value,Pid=pid,Load=usage});
            });
            engineCache=available?readings:null;
            enginesSampledAt=Environment.TickCount;
            enginesSampled=true;
            return engineCache;
        }
    }

    public static Dictionary<int,double> ReadProcessUsage()
    {
        List<EngineReading> readings=ReadEngines();
        if(readings==null)return null;
        var enginesByPid=new Dictionary<int,Dictionary<string,double>>();
        foreach(EngineReading reading in readings)
        {
            if(reading.Pid<=0)continue;
            Dictionary<string,double> engines;
            if(!enginesByPid.TryGetValue(reading.Pid,out engines))
                enginesByPid[reading.Pid]=engines=new Dictionary<string,double>();
            double prior;
            engines.TryGetValue(reading.Engine,out prior);
            engines[reading.Engine]=prior+reading.Load;
        }
        var result=new Dictionary<int,double>();
        foreach(var process in enginesByPid)
            foreach(double usage in process.Value.Values)
            {
                double prior;
                result.TryGetValue(process.Key,out prior);
                result[process.Key]=Math.Min(100,Math.Max(prior,usage));
            }
        return result;
    }

    private static readonly object CacheLock=new object();
    private static List<GpuReading> cache;
    private static int sampledAt;

    public static List<GpuReading> Read()
    {
        lock(CacheLock)
        {
            if(cache!=null && unchecked(Environment.TickCount-sampledAt)<850)return cache;
            cache=ReadAdapters();
            sampledAt=Environment.TickCount;
            return cache;
        }
    }

    private static List<GpuReading> ReadAdapters()
    {
        List<GpuReading> gpus=Adapters();
        if(gpus.Count==0)return gpus;
        var index=new Dictionary<string,GpuReading>(StringComparer.OrdinalIgnoreCase);
        foreach(GpuReading gpu in gpus)index[gpu.Luid]=gpu;

        Query("SELECT Name, DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory",row =>
        {
            GpuReading gpu;
            if(!index.TryGetValue(CounterLuid(row["Name"] as string ?? ""),out gpu))return;
            gpu.Dedicated=Math.Max(0,gpu.Dedicated)+Convert.ToDouble(row["DedicatedUsage"]);
            gpu.Shared=Math.Max(0,gpu.Shared)+Convert.ToDouble(row["SharedUsage"]);
        });

        var engines=new Dictionary<string,double>();
        var readings=ReadEngines();
        if(readings!=null)
        {
            foreach(GpuReading gpu in gpus)gpu.Load=0;
            foreach(EngineReading reading in readings)
            {
                if(!index.ContainsKey(reading.Adapter))continue;
                double prior;
                engines.TryGetValue(reading.Engine,out prior);
                engines[reading.Engine]=prior+reading.Load;
            }
        }
        foreach(KeyValuePair<string,double> engine in engines)
        {
            GpuReading gpu=index[engine.Key.Substring(0,17)];
            gpu.Load=Math.Min(100,Math.Max(gpu.Load,engine.Value));
        }
        return gpus;
    }
}
