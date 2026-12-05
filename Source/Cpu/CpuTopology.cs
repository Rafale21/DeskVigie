using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Suite.Cpu
{
internal sealed class CpuTopology
{
    private const int RelationCore=0, RelationPackage=3;
    private static readonly Regex CoreLabel=new Regex(
        @"^(?:CPU\s+)?(?:(?<kind>[PE])-)?Core\s*#?\s*(?<number>[0-9]+)(?:\s*\((?:[PE]-core|CCD\s*[0-9]+)\))?(?:\s+Temperature)?$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship,[Out] byte[] buffer,ref int length);

    private sealed class Core
    {
        public readonly int[] Processors;
        public readonly int Efficiency;
        public Core(int[] processors,int efficiency){Processors=processors;Efficiency=efficiency;}
    }

    private readonly int[] threadCores;
    private readonly int[] performance, efficient;
    private readonly int coreCount;

    private CpuTopology(Core[] cores,IList<int> processors)
    {
        coreCount=cores.Length;
        var index=new Dictionary<int,int>();
        for(int i=0;i<cores.Length;i++)
            foreach(int processor in cores[i].Processors)index.Add(processor,i);
        threadCores=processors.Select(processor=>index[processor]).ToArray();
        int highest=cores.Max(core=>core.Efficiency),lowest=cores.Min(core=>core.Efficiency);
        var ordered=Enumerable.Range(0,coreCount).ToArray();
        performance=highest==lowest?new int[0]:ordered.Where(i=>cores[i].Efficiency==highest).ToArray();
        efficient=highest==lowest?new int[0]:ordered.Where(i=>cores[i].Efficiency==lowest).ToArray();
    }

    public static CpuTopology Read(IList<int> processors)
    {
        // Sensor labels use package-local indices. A simple ordinal is only safe on a single package.
        if(GetEntries(RelationPackage).Count!=1)return null;
        var cores=new List<Core>();
        var seen=new HashSet<int>();
        foreach(byte[] entry in GetEntries(RelationCore))
        {
            if(entry.Length<32)return null;
            int groupCount=BitConverter.ToUInt16(entry,30), stride=IntPtr.Size+8;
            if(groupCount==0||groupCount>(entry.Length-32)/stride)return null;
            var siblings=new List<int>();
            for(int group=0;group<groupCount;group++)
            {
                int offset=32+group*stride;
                int groupNumber=BitConverter.ToUInt16(entry,offset+IntPtr.Size);
                ulong mask=IntPtr.Size==8?BitConverter.ToUInt64(entry,offset):BitConverter.ToUInt32(entry,offset);
                for(int bit=0;bit<IntPtr.Size*8;bit++)
                {
                    if((mask&(1UL<<bit))==0)continue;
                    int processor=groupNumber*64+bit;
                    if(!seen.Add(processor))return null;
                    siblings.Add(processor);
                }
            }
            if(siblings.Count==0)return null;
            cores.Add(new Core(siblings.ToArray(),entry[9]));
        }
        if(cores.Count==0||!seen.SetEquals(processors))return null;
        return new CpuTopology(cores.OrderBy(core=>core.Processors.Min()).ToArray(),processors);
    }

    private static List<byte[]> GetEntries(int relationship)
    {
        var entries=new List<byte[]>();
        int length=0;
        GetLogicalProcessorInformationEx(relationship,null,ref length);
        if(length<8||length>1024*1024)return entries;
        var buffer=new byte[length];
        if(!GetLogicalProcessorInformationEx(relationship,buffer,ref length)||length>buffer.Length)return entries;
        for(int offset=0;offset<length;)
        {
            if(length-offset<8)return new List<byte[]>();
            int size=BitConverter.ToInt32(buffer,offset+4);
            if(size<8||size>length-offset||BitConverter.ToInt32(buffer,offset)!=relationship)
                return new List<byte[]>();
            var entry=new byte[size];
            Buffer.BlockCopy(buffer,offset,entry,0,size);
            entries.Add(entry);
            offset+=size;
        }
        return entries;
    }

    private int CoreIndex(SensorReading reading)
    {
        Match label=CoreLabel.Match(reading.Label.Trim());
        int number;
        if(!label.Success||!int.TryParse(label.Groups["number"].Value,NumberStyles.None,CultureInfo.InvariantCulture,out number))
            return -1;
        bool libre=reading.Id.StartsWith("Libre:",StringComparison.Ordinal);
        // HWiNFO uses Core 0, Libre Hardware Monitor uses Core #1.
        if(libre)number--;
        string kind=label.Groups["kind"].Value;
        if(kind.Length==0)return (uint)number<(uint)coreCount?number:-1;
        int[] type=kind.Equals("P",StringComparison.OrdinalIgnoreCase)?performance:efficient;
        return (uint)number<(uint)type.Length?type[number]:-1;
    }

    private float?[] CoreTemperatures(IEnumerable<SensorReading> readings)
    {
        var hw=new float?[coreCount];
        var libre=new float?[coreCount];
        var seenHw=new bool[coreCount];
        var seenLibre=new bool[coreCount];
        foreach(SensorReading reading in readings)
        {
            if(reading.Value< -99||reading.Value>199)continue;
            int core=CoreIndex(reading);
            if(core<0)continue;
            bool fromLibre=reading.Id.StartsWith("Libre:",StringComparison.Ordinal);
            var values=fromLibre?libre:hw;
            var seen=fromLibre?seenLibre:seenHw;
            values[core]=seen[core]?(float?)null:reading.Value;
            seen[core]=true;
        }
        for(int i=0;i<hw.Length;i++)hw[i]=hw[i]??libre[i];
        return hw;
    }

    public string[] ThreadTemperatures(IEnumerable<SensorReading> readings)
    {
        var values=CoreTemperatures(readings);
        return threadCores.Select(core=>values[core].HasValue?values[core].Value.ToString("0")+"°C":"—").ToArray();
    }
}
}
