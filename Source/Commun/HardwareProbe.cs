using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal sealed class HardwareReading
{
    public readonly string Id, Device, DeviceId, Name, Kind;
    public readonly double Value;

    public HardwareReading(string id,string device,string deviceId,string name,string kind,double value)
    {
        Id=id;Device=device;DeviceId=deviceId;Name=name;Kind=kind;Value=value;
    }
}

internal static class HardwareProbe
{
    private static readonly Regex Units=new Regex(@"(°C|°F|RPM|tr/min|[kK]?[wW]|[mMgG][hH][zZ])\s*$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static readonly Regex LocalNumber=new Regex(@"^\s*([-+]?\d+(?:[.,]\d+)?)");
    private static readonly object CacheLock=new object();
    private static readonly HashSet<string> Supported=new HashSet<string>
        {"Temperature","Fan","Clock","Power"};
    private static List<HardwareReading> cache;
    private static int sampledAt;

    public static List<HardwareReading> Read(params string[] types)
    {
        lock(CacheLock)
        {
            if(cache==null || unchecked(Environment.TickCount-sampledAt)>=1000)
            {
                var results=new List<HardwareReading>();
                ReadHwInfo(results,Supported);
                ReadLibre(results,Supported);
                cache=results;
                sampledAt=Environment.TickCount;
            }
            return cache.FindAll(reading=>Array.IndexOf(types,reading.Kind)>=0);
        }
    }

    private static void ReadHwInfo(List<HardwareReading> results,HashSet<string> kinds)
    {
        try
        {
            RegistryView[] views=Environment.Is64BitOperatingSystem
                ? new[]{RegistryView.Registry64,RegistryView.Registry32}:new[]{RegistryView.Registry32};
            foreach(RegistryView view in views)
            {
                int before=results.Count;
                using(RegistryKey root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
                using(RegistryKey key=root.OpenSubKey(@"SOFTWARE\HWiNFO64\VSB")??root.OpenSubKey(@"SOFTWARE\HWiNFO32\VSB"))
                {
                    if(key==null)continue;
                    foreach(string property in key.GetValueNames())
                    {
                        if(!property.StartsWith("ValueRaw",StringComparison.OrdinalIgnoreCase))continue;
                        string index=property.Substring(8);
                        string display=key.GetValue("Value"+index) as string??"";
                        Match match=Units.Match(display);
                        if(!match.Success)continue;
                        string unit=match.Groups[1].Value.ToUpperInvariant();
                        string kind=unit=="°C"||unit=="°F"?"Temperature":unit=="RPM"||unit=="TR/MIN"?"Fan":
                            unit.EndsWith("HZ",StringComparison.Ordinal)?"Clock":"Power";
                        if(!kinds.Contains(kind))continue;
                        string label=key.GetValue("Label"+index) as string??"Capteur "+index;
                        string device=key.GetValue("Sensor"+index) as string??"";
                        double value;
                        if(!Number(Convert.ToString(key.GetValue(property),CultureInfo.InvariantCulture),out value))continue;
                        if(unit=="°F")value=(value-32)*5/9;
                        if(unit=="GHZ"||unit=="KW")value*=1000;
                        results.Add(new HardwareReading("HW:"+index+":"+device+":"+label,device,"HW:"+device,label,kind,value));
                    }
                }
                if(results.Count>before)break;
            }
        }
        catch(UnauthorizedAccessException){}
        catch(System.Security.SecurityException){}
        catch(IOException){}
    }

    private static void ReadLibre(List<HardwareReading> results,HashSet<string> kinds)
    {
        try
        {
            var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:8085/data.json");
            request.Proxy=null;
            request.AllowAutoRedirect=false;
            request.Timeout=1000;
            request.ReadWriteTimeout=1200;
            using(var response=(HttpWebResponse)request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream()))
            {
                var payload=new StringBuilder(); var block=new char[4096]; int count;
                while((count=reader.ReadBlock(block,0,block.Length))>0)
                {
                    if(payload.Length+count>1048576)return;
                    payload.Append(block,0,count);
                }
                var json=new JavaScriptSerializer {MaxJsonLength=1048576,RecursionLimit=48};
                Visit(json.DeserializeObject(payload.ToString()) as Dictionary<string,object>, "", "", results,kinds);
            }
        }
        catch(WebException){}
        catch(IOException){}
        catch(ArgumentException){}
        catch(InvalidOperationException){}
    }

    private static void Visit(Dictionary<string,object> node,string device,string deviceId,List<HardwareReading> result,
        HashSet<string> kinds)
    {
        if(node==null)return;
        string hardware=Field(node,"HardwareId");
        if(hardware.Length>0){device=Field(node,"Text");deviceId=hardware;}
        string kind=Field(node,"Type"), id=Field(node,"SensorId");
        if(kinds.Contains(kind) && id.Length>0)
        {
            double value; string raw=Field(node,"RawValue");
            if(raw.Length==0)raw=Field(node,"Value");
            if(Number(raw,out value))
            {
                if(raw.IndexOf("°F",StringComparison.OrdinalIgnoreCase)>=0)value=(value-32)*5/9;
                if(raw.EndsWith("GHz",StringComparison.OrdinalIgnoreCase)||raw.EndsWith("kW",StringComparison.OrdinalIgnoreCase))
                    value*=1000;
                result.Add(new HardwareReading("LHM:"+id,device,"LHM:"+deviceId,Field(node,"Text"),kind,value));
            }
        }
        object children;
        if(!node.TryGetValue("Children",out children))return;
        var list=children as object[];
        if(list==null)return;
        foreach(object child in list)Visit(child as Dictionary<string,object>,device,deviceId,result,kinds);
    }

    private static string Field(Dictionary<string,object> node,string key)
    {
        object value;
        return node.TryGetValue(key,out value)?Convert.ToString(value,CultureInfo.InvariantCulture)??"":"";
    }

    private static bool Number(string raw,out double value)
    {
        raw=raw??"";
        if(double.TryParse(raw.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value))
            return !double.IsNaN(value) && !double.IsInfinity(value);
        Match match=LocalNumber.Match(raw);
        value=0;
        return match.Success && double.TryParse(match.Groups[1].Value.Replace(',','.'),NumberStyles.Float,
            CultureInfo.InvariantCulture,out value) && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    public static string Normalize(string text)
    {
        return Regex.Replace((text??"").ToLowerInvariant(),@"[^a-z0-9]","");
    }
}
