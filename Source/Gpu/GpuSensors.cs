using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Suite.Gpu
{
internal sealed class SensorReading
{
    private readonly HardwareReading reading;
    public string Id { get { return reading.Id; } }
    public string Name { get { return reading.Name; } }
    public string Device { get { return reading.Device; } }
    public string DeviceId { get { return reading.DeviceId; } }
    public float Value { get { return (float)reading.Value; } }

    public SensorReading(HardwareReading reading) { this.reading=reading; }
    public string Format(string unit) { return Value.ToString("0")+" "+unit; }
}

internal sealed class GpuSensors
{
    private static readonly Regex GpuDevice=new Regex(@"GPU|GeForce|Radeon|Quadro|\bArc\s+[AB]\d|Intel.*(?:UHD|Iris)",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public readonly List<SensorReading> Temperatures=new List<SensorReading>(), Fans=new List<SensorReading>(),
        Clocks=new List<SensorReading>();

    public static GpuSensors Read()
    {
        var result=new GpuSensors();
        foreach(HardwareReading sensor in HardwareProbe.Read("Temperature","Fan","Clock"))
        {
            if(!sensor.Id.StartsWith("LHM:/gpu",StringComparison.OrdinalIgnoreCase) && !GpuDevice.IsMatch(sensor.Device))continue;
            var reading=new SensorReading(sensor);
            if(sensor.Kind=="Temperature" && sensor.Value>0 && sensor.Value<=150)result.Temperatures.Add(reading);
            else if(sensor.Kind=="Fan" && sensor.Value>=0 && sensor.Value<=100000)result.Fans.Add(reading);
            else if(sensor.Kind=="Clock" && sensor.Value>=0 && sensor.Value<=10000 &&
                !Regex.IsMatch(sensor.Name,@"memory|vram|video|bus|interface",RegexOptions.IgnoreCase))
                result.Clocks.Add(reading);
        }
        result.Temperatures.Sort((a,b)=>Compare(a,b,TemperaturePriority));
        result.Clocks.Sort((a,b)=>Compare(a,b,ClockPriority));
        result.Fans.Sort((a,b)=>Compare(a,b,null));
        return result;
    }

    private static int Compare(SensorReading left,SensorReading right,Func<string,int> priority)
    {
        int compared=priority==null?0:priority(right.Name).CompareTo(priority(left.Name));
        return compared!=0?compared:StringComparer.Ordinal.Compare(left.Id,right.Id);
    }

    private static int TemperaturePriority(string name)
    {
        if(Regex.IsMatch(name,@"^(?:GPU (?:Core|Temperature)|Temperature)$",RegexOptions.IgnoreCase))return 3;
        return Regex.IsMatch(name,@"hot.?spot|junction|memory",RegexOptions.IgnoreCase)?1:2;
    }

    private static int ClockPriority(string name)
    {
        return Regex.IsMatch(name,@"GPU Clock|Core|Graphics",RegexOptions.IgnoreCase)?2:1;
    }
}

}
