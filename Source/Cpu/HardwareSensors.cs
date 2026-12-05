using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Suite.Cpu
{
internal sealed class SensorReading
{
    public readonly string Id, Name, Label;
    public readonly float Value;
    public readonly int Priority;

    public SensorReading(string id, string name, float value, int priority, string label = "")
    {
        Id = id;
        Name = name;
        Label = label;
        Value = value;
        Priority = priority;
    }

    public string Format(string unit)
    {
        return Value.ToString("0") + " " + unit;
    }
}

internal sealed class HardwareSensors
{
    private static readonly Regex CpuLabel = new Regex(
        @"(?:^|[^A-Za-z0-9])(?:CPU(?:[-_ ]?[0-9]+)?|Processor|Processeur)(?=$|[^A-Za-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GpuLabel = new Regex(@"GPU|GeForce|Radeon|Quadro|\bArc\s+[AB]\d",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public readonly List<SensorReading> Temperatures = new List<SensorReading>();
    public string[] ThreadTemperatures;
    public List<SensorReading> ThreadTemperatureOptions;
    public readonly List<SensorReading> Fans = new List<SensorReading>();
    private string source;

    public string Details(SensorReading temperature, SensorReading fan)
    {
        if (source == null)
            return UiText.T("sensor_help");

        var details = new StringBuilder(source + "\n\nCPU · "+UiText.T("Température")+"\n");
        AppendDetails(details, Temperatures, temperature, "°C", "Aucun capteur de température CPU trouvé.");
        details.Append("\nCPU · "+UiText.T("Ventilateur")+"\n");
        AppendDetails(details, Fans, fan, "tr/min", "Aucun ventilateur identifié comme CPU. Si le capteur a un nom générique, renomme-le CPU Fan dans le logiciel de capteurs.");
        return details.ToString();
    }

    private static void AppendDetails(StringBuilder details, List<SensorReading> readings,
        SensorReading active, string unit, string emptyMessage)
    {
        if (readings.Count == 0) details.AppendLine(UiText.T(emptyMessage));
        foreach (SensorReading reading in readings)
        {
            if (ReferenceEquals(reading, active)) details.Append("→ ");
            details.AppendLine(reading.Name + "  " + reading.Format(unit));
        }
    }

    public static HardwareSensors Read(bool includeLibre, bool includeThreads, CpuTopology topology)
    {
        HardwareSensors result=ReadHWiNFO();
        if(result==null)result=ReadLibreHardwareMonitor();
        else if(includeLibre||includeThreads||result.Fans.Count==0||result.Temperatures.Count==0)
        {
            HardwareSensors secondary=ReadLibreHardwareMonitor();
            if(includeLibre||result.Fans.Count==0)result.Fans.AddRange(secondary.Fans);
            if(includeLibre||result.Temperatures.Count==0)
                result.Temperatures.AddRange(secondary.Temperatures);
            else if(includeThreads&&secondary.Temperatures.Count>0)
            {
                result.ThreadTemperatureOptions=new List<SensorReading>(result.Temperatures);
                result.ThreadTemperatureOptions.AddRange(secondary.Temperatures);
                result.ThreadTemperatureOptions.Sort(CompareReadings);
            }
        }
        result.Fans.Sort(CompareReadings);
        result.Temperatures.Sort(CompareReadings);
        if(includeThreads)
        {
            if(result.ThreadTemperatureOptions==null)result.ThreadTemperatureOptions=result.Temperatures;
            if(topology!=null)result.ThreadTemperatures=topology.ThreadTemperatures(result.ThreadTemperatureOptions);
        }
        return result;
    }

    private static int CompareReadings(SensorReading left, SensorReading right)
    {
        int priority = right.Priority.CompareTo(left.Priority);
        return priority != 0 ? priority : StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name);
    }

    private static HardwareSensors ReadHWiNFO()
    {
        try
        {
            if (Environment.Is64BitOperatingSystem)
            {
                HardwareSensors data=ReadGadgetRegistry(RegistryHive.LocalMachine,RegistryView.Registry64)??
                    ReadGadgetRegistry(RegistryHive.CurrentUser,RegistryView.Registry64);
                if(data!=null)return data;
            }
            return ReadGadgetRegistry(RegistryHive.LocalMachine,RegistryView.Registry32)??
                ReadGadgetRegistry(RegistryHive.CurrentUser,RegistryView.Registry32);
        }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
        catch (IOException) { return null; }
    }

    private static HardwareSensors ReadGadgetRegistry(RegistryHive hive, RegistryView view)
    {
        using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
        using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\HWiNFO64\VSB") ??
            root.OpenSubKey(@"SOFTWARE\HWiNFO32\VSB"))
        {
            if (key == null) return null;
            var result = new HardwareSensors { source = "HWiNFO · Gadget" };
            foreach (string entry in key.GetValueNames())
            {
                if (!entry.StartsWith("ValueRaw", StringComparison.OrdinalIgnoreCase)) continue;
                string index = entry.Substring("ValueRaw".Length);
                string unitValue = key.GetValue("Value" + index) as string;
                if (string.IsNullOrEmpty(unitValue)) continue;
                string label = key.GetValue("Label" + index) as string ?? "Capteur " + index;
                string device = key.GetValue("Sensor" + index) as string ?? "";
                string raw = Convert.ToString(key.GetValue(entry), CultureInfo.InvariantCulture);
                float value;
                if (string.IsNullOrEmpty(raw) ||
                    !float.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                    float.IsNaN(value) || float.IsInfinity(value)) continue;

                unitValue = unitValue.TrimEnd();
                string id = "HWiNFO:" + index + ":" + device + ":" + label;
                if (unitValue.EndsWith("RPM", StringComparison.OrdinalIgnoreCase) ||
                    unitValue.EndsWith("tr/min", StringComparison.OrdinalIgnoreCase))
                    result.AddFan(id, device, label, value);
                else if ((unitValue.EndsWith("°C", StringComparison.OrdinalIgnoreCase) ||
                    unitValue.EndsWith("°F", StringComparison.OrdinalIgnoreCase)) &&
                    !GpuLabel.IsMatch(label) &&
                    (CpuLabel.IsMatch(device) || (!GpuLabel.IsMatch(device) &&
                        (CpuLabel.IsMatch(label) || label.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0))))
                {
                    if (unitValue.EndsWith("°F", StringComparison.OrdinalIgnoreCase)) value = (value - 32) * 5 / 9;
                    result.AddTemperature(id, device, label, value);
                }
            }
            return result.Temperatures.Count > 0 || result.Fans.Count > 0 ? result : null;
        }
    }

    private static HardwareSensors ReadLibreHardwareMonitor()
    {
        var result = new HardwareSensors();
        try
        {
            var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:8085/data.json");
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.Timeout = 1500;
            request.ReadWriteTimeout = 1500;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream))
            {
                if (response.StatusCode != HttpStatusCode.OK) return result;
                var json = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 64 };
                var buffer = new char[4096];
                var payload = new StringBuilder();
                int count;
                while ((count = reader.ReadBlock(buffer, 0, buffer.Length)) > 0)
                {
                    if (payload.Length + count > json.MaxJsonLength) return result;
                    payload.Append(buffer, 0, count);
                }
                var root = json.DeserializeObject(payload.ToString()) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("Children")) return result;
                result.ReadNode(root, "");
                result.source = "Libre Hardware Monitor";
            }
        }
        catch (WebException) { return new HardwareSensors(); }
        catch (IOException) { return new HardwareSensors(); }
        catch (ArgumentException) { return new HardwareSensors(); }
        catch (InvalidOperationException) { return new HardwareSensors(); }
        return result;
    }

    private static string Field(Dictionary<string, object> node, string key)
    {
        object value;
        return node.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
    }

    private static bool TryValue(Dictionary<string, object> node, out float value)
    {
        string raw = Field(node, "RawValue");
        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return !float.IsNaN(value) && !float.IsInfinity(value);

        // Libre Hardware Monitor 0.9.6 includes localized units in RawValue.
        if (string.IsNullOrEmpty(raw)) raw = Field(node, "Value");
        Match formatted = Regex.Match(raw, @"^\s*([-+]?\d+(?:[.,]\d+)?)\s*(°C|°F|RPM|tr/min)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!formatted.Success ||
            !float.TryParse(formatted.Groups[1].Value.Replace(',', '.'), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) || float.IsInfinity(value))
            return false;
        if (formatted.Groups[2].Value.Equals("°F", StringComparison.OrdinalIgnoreCase))
            value = (value - 32) * 5 / 9;
        return true;
    }

    private void ReadNode(Dictionary<string, object> node, string device)
    {
        string type = Field(node, "Type");
        string name = Field(node, "Text");
        if (Field(node, "HardwareId").Length > 0) device = name;

        float value;
        if ((type == "Temperature" || type == "Fan") &&
            TryValue(node, out value))
        {
            string id = Field(node, "SensorId");
            if (type == "Fan")
            {
                if (!id.StartsWith("/gpu", StringComparison.OrdinalIgnoreCase))
                    AddFan("Libre:" + (id.Length > 0 ? id : device + ":" + name), device, name, value);
            }
            else if (id.StartsWith("/intelcpu/", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("/amdcpu/", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("/cpu/", StringComparison.OrdinalIgnoreCase))
                AddTemperature("Libre:" + id, device, name, value);
        }

        object children;
        if (!node.TryGetValue("Children", out children)) return;
        var list = children as object[];
        if (list == null) return;
        foreach (object child in list)
        {
            var childNode = child as Dictionary<string, object>;
            if (childNode != null) ReadNode(childNode, device);
        }
    }

    private void AddFan(string id, string device, string name, float value)
    {
        if (value < 0 || value > 100000 || GpuLabel.IsMatch(device + " " + name) || !CpuLabel.IsMatch(name))
            return;
        Fans.Add(new SensorReading(id, DisplayName(device, name), value, 0));
    }

    private static string DisplayName(string device, string name)
    {
        return device.Length > 0 ? name + " · " + device : name;
    }

    private void AddTemperature(string id, string device, string name, float value)
    {
        int priority = 1;
        if (name.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("CPU Die", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.Equals("CPU (Tdie)", StringComparison.OrdinalIgnoreCase)) priority = 3;
        else if (name.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0) priority = 2;
        Temperatures.Add(new SensorReading(id, DisplayName(device, name), value, priority, name));
    }
}

}
