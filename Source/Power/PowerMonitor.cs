using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Suite.Power
{
internal sealed class PowerValue
{
    public readonly string Id, Name;
    public readonly double Watts;
    public readonly bool Estimated;
    public PowerValue(string id,string name,double watts,bool estimated)
    {
        Id=id;Name=name;Watts=watts;Estimated=estimated;
    }
}

internal sealed class PowerMonitor
{
    [StructLayout(LayoutKind.Sequential)] private struct Stamp
    {
        public uint Low,High;
        public ulong Value { get { return ((ulong)High<<32)|Low; } }
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out Stamp idle,out Stamp kernel,out Stamp user);
    private ulong lastIdle,lastTotal;
    private const double TypicalEfficiency=0.87;

    private double CpuLoad()
    {
        Stamp idle,kernel,user;
        if(!GetSystemTimes(out idle,out kernel,out user))return 0;
        ulong total=kernel.Value+user.Value;
        double fraction=0;
        if(lastTotal>0 && total>lastTotal && idle.Value>=lastIdle)
            fraction=Math.Max(0,Math.Min(1,1-(idle.Value-lastIdle)/(double)(total-lastTotal)));
        lastIdle=idle.Value;lastTotal=total;
        return fraction;
    }

    public double ChargeWatts { get; private set; }

    public List<PowerValue> Read()
    {
        var values=new List<PowerValue>();
        var sensors=HardwareProbe.Read("Power");
        var gpus=GpuMonitor.Read();
        bool battery=System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus !=
            System.Windows.Forms.BatteryChargeStatus.Unknown &&
            (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus &
                System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)==0;

        bool charging=battery && (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus &
            System.Windows.Forms.BatteryChargeStatus.Charging)!=0;
        ChargeWatts=charging?ReadChargeWatts(sensors):0;

        double cpuEstimate=(battery?4:9)+(battery?35:85)*CpuLoad();
        HardwareReading cpu=Find(sensors, s=>IsCpu(s.DeviceId+" "+s.Device) &&
            Regex.IsMatch(s.Name,@"CPU Package Power|^CPU Package$|CPU PPT|Total CPU Power",RegexOptions.IgnoreCase));
        if(cpu==null) cpu=Find(sensors,s=>Regex.IsMatch(s.Name,@"^CPU (?:Package Power|PPT)$",RegexOptions.IgnoreCase));
        values.Add(new PowerValue("cpu","CPU",cpu==null?cpuEstimate:cpu.Value,cpu==null));
        values.Add(new PowerValue("base","Carte mère, RAM, ventilateurs",battery?12:25,true));

        foreach(GpuReading gpu in gpus)
        {
            string model=Model(gpu.Name);
            HardwareReading sensor=Find(sensors,s=>model.Length>3 && Model(s.Device).Contains(model) &&
                Regex.IsMatch(s.Name,@"Board Power|Total.*Power|GPU Power|Total Board|GPU Package",RegexOptions.IgnoreCase) &&
                gpus.FindAll(card=>Model(card.Name)==model).Count==1);
            bool integrated=gpu.Capacity<=512UL*1024*1024 &&
                Regex.IsMatch(gpu.Name,"Intel|Vega|Radeon.*Graphics",RegexOptions.IgnoreCase);
            double util=Math.Max(0,gpu.Load)/100;
            double estimate=integrated?2+16*util : (battery?5+75*util:8+142*util);
            var part=new PowerValue("gpu:"+gpu.Key,gpu.Name,sensor==null?estimate:sensor.Value,sensor==null);
            // The CPU package can already include the integrated GPU.
            if(!integrated) values.Add(part);
            else
                values.Add(new PowerValue("igpu:"+gpu.Key,gpu.Name+" (incluse CPU)",part.Watts,part.Estimated));
        }

        foreach(PowerValue disk in Disks(sensors)) values.Add(disk);
        double total=0;
        foreach(PowerValue value in values)
            if(!value.Id.StartsWith("igpu:",StringComparison.Ordinal) &&
                !value.Id.StartsWith("volume:",StringComparison.Ordinal)) total+=value.Watts;
        HardwareReading input=Find(sensors,s=>
            Regex.IsMatch(s.Device,@"\bPSU\b|power supply|alimentation",RegexOptions.IgnoreCase) &&
            Regex.IsMatch(s.Name,@"(?:\bAC\b.*(?:input|power))|(?:input.*(?:power|watt))",RegexOptions.IgnoreCase));
        double estimateAtInput=battery?total:total/TypicalEfficiency;
        if(input!=null)
        {
            values.Insert(0,new PowerValue("total-estimate","Total estimé",estimateAtInput,true));
            values.Insert(0,new PowerValue("total","Total mesuré",input.Value,false));
        }
        else values.Insert(0,new PowerValue("total","Total estimé",estimateAtInput,true));
        return values;
    }

    private static double ReadChargeWatts(List<HardwareReading> sensors)
    {
        HardwareReading direct=sensors.Find(s=>Math.Abs(s.Value)>0 && Math.Abs(s.Value)<2500 &&
            Regex.IsMatch(s.Name,@"^(?:Battery )?Charge Rate$|Charging Power|Battery.*Charge Power",RegexOptions.IgnoreCase));
        if(direct!=null)return Math.Abs(direct.Value);

        double watts=0;
        Query(@"root\wmi","SELECT Charging, ChargeRate FROM BatteryStatus",row=>
        {
            if(!Equals(row["Charging"],true) || row["ChargeRate"]==null)return;
            double mW=Convert.ToDouble(row["ChargeRate"],CultureInfo.InvariantCulture);
            if(mW>0 && mW<2500000)watts+=mW/1000;
        });
        return watts;
    }

    private static bool IsCpu(string device)
    {
        return Regex.IsMatch(device,@"CPU|Processor|Processeur",RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(device,@"GPU|GeForce|Radeon",RegexOptions.IgnoreCase);
    }

    private static string Model(string name)
    {
        return HardwareProbe.Normalize(Regex.Replace(name??"",@"nvidia|intel|amd|graphics", "",
            RegexOptions.IgnoreCase));
    }

    private static HardwareReading Find(List<HardwareReading> readings,Predicate<HardwareReading> match)
    {
        return readings.Find(entry=>entry.Value>=0 && entry.Value<2500 && match(entry));
    }

    private static List<PowerValue> Disks(List<HardwareReading> sensors)
    {
        var volumes=new Dictionary<int,List<string>>();
        Query(@"root\Microsoft\Windows\Storage","SELECT DiskNumber, DriveLetter FROM MSFT_Partition",row=>
        {
            string letter=Convert.ToString(row["DriveLetter"],CultureInfo.InvariantCulture);
            int code;
            if(int.TryParse(letter,out code)&&code>=65&&code<=90)letter=((char)code).ToString();
            if(letter.Length!=1||!char.IsLetter(letter[0]))return;
            int number=Convert.ToInt32(row["DiskNumber"]);
            List<string> list;
            if(!volumes.TryGetValue(number,out list))volumes[number]=list=new List<string>();
            list.Add(letter+":");
        });
        var result=new List<PowerValue>();
        Query(@"root\cimv2","SELECT Index, Model, InterfaceType FROM Win32_DiskDrive",row=>
        {
            int number=Convert.ToInt32(row["Index"]);
            string model=Convert.ToString(row["Model"]),key=Model(model);
            List<string> letters;
            string label=volumes.TryGetValue(number,out letters)?"Disque "+string.Join(" / ",letters):"Disque "+number;
            HardwareReading sensor=Find(sensors,s=>key.Length>=5 && Model(s.Device).Contains(key) &&
                Regex.IsMatch(s.Name,@"power|consommation",RegexOptions.IgnoreCase));
            double estimate=Regex.IsMatch(model,"SSD|NVMe",RegexOptions.IgnoreCase)?3:
                Regex.IsMatch(Convert.ToString(row["InterfaceType"]),"USB",RegexOptions.IgnoreCase)?3:6;
            result.Add(new PowerValue("disk:"+number,label,sensor==null?estimate:sensor.Value,sensor==null));
        });
        if(result.Count==0)
        {
            foreach(DriveInfo volume in DriveInfo.GetDrives())
            {
                if((volume.DriveType!=DriveType.Fixed && volume.DriveType!=DriveType.Removable)||!volume.IsReady)continue;
                result.Add(new PowerValue("volume:"+volume.Name,"Disque "+volume.Name.TrimEnd('\\'),3,true));
            }
            if(result.Count>0)result.Add(new PowerValue("storage","Stockage (bloc)",3,true));
        }
        return result;
    }

    private static void Query(string scope,string text,Action<ManagementBaseObject> read)
    {
        try
        {
            using(var search=new ManagementObjectSearcher(scope,text))
            {
                search.Options.ReturnImmediately=true;
                search.Options.Rewindable=false;
                search.Options.Timeout=TimeSpan.FromSeconds(2);
                using(ManagementObjectCollection rows=search.Get())
                    foreach(ManagementBaseObject row in rows)using(row)read(row);
            }
        }
        catch(ManagementException){}
        catch(COMException){}
        catch(UnauthorizedAccessException){}
    }
}

}
