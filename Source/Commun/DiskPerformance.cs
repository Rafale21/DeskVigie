using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

internal sealed class DiskPerformance
{
    private static readonly object CacheLock=new object();
    private static Dictionary<char,DiskPerformance> cache;
    private static int sampledAt;

    public readonly double ReadBytes,WriteBytes,Busy;

    private DiskPerformance(double read,double write,double busy)
    {
        ReadBytes=read;WriteBytes=write;Busy=busy;
    }

    public static Dictionary<char,DiskPerformance> Read()
    {
        lock(CacheLock)
        {
            if(cache!=null && unchecked(Environment.TickCount-sampledAt)<750)return cache;
            var results=new Dictionary<char,DiskPerformance>();
            try
            {
                const string query="SELECT Name, DiskReadBytesPersec, DiskWriteBytesPersec, PercentIdleTime FROM Win32_PerfFormattedData_PerfDisk_LogicalDisk";
                using(var search=new ManagementObjectSearcher(@"root\cimv2",query))
                {
                    search.Options.ReturnImmediately=true;
                    search.Options.Rewindable=false;
                    search.Options.Timeout=TimeSpan.FromSeconds(2);
                    using(ManagementObjectCollection readings=search.Get())
                        foreach(ManagementBaseObject item in readings)
                            using(item)
                            {
                                string name=item["Name"] as string;
                                if(string.IsNullOrEmpty(name)||name.Length!=2||name[1]!=':')continue;
                                double read=ReadNumber(item["DiskReadBytesPersec"]);
                                double write=ReadNumber(item["DiskWriteBytesPersec"]);
                                double idle=ReadNumber(item["PercentIdleTime"]);
                                double busy=idle<0?-1:100-Math.Max(0,Math.Min(100,idle));
                                results[char.ToUpperInvariant(name[0])]=new DiskPerformance(read,write,busy);
                            }
                }
            }
            catch(ManagementException){}
            catch(COMException){}
            catch(UnauthorizedAccessException){}
            cache=results;
            sampledAt=Environment.TickCount;
            return cache;
        }
    }

    private static double ReadNumber(object value)
    {
        return value==null?-1:Convert.ToDouble(value,CultureInfo.InvariantCulture);
    }
}
