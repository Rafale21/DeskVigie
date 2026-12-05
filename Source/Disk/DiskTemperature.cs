using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

namespace Suite.Disk
{
internal static class DiskTemperature
{
    private sealed class Identity { public string Name, Serial; }

    public static Dictionary<string, double> Read()
    {
        var letters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var disks = new Dictionary<int, Identity>();
        var physical = new Dictionary<string, Identity>();
        var temperatures = new Dictionary<string, double>();
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        ReadStorage("SELECT DriveLetter, DiskNumber FROM MSFT_Partition", row =>
        {
            string letter = Convert.ToString(row["DriveLetter"], CultureInfo.InvariantCulture);
            int code;
            if (int.TryParse(letter, out code) && code >= 65 && code <= 90) letter = ((char)code).ToString();
            if (letter.Length == 1 && char.IsLetter(letter[0])) letters[letter + ":"] = Convert.ToInt32(row["DiskNumber"]);
        });
        ReadStorage("SELECT Number, SerialNumber, FriendlyName FROM MSFT_Disk", row =>
            disks[Convert.ToInt32(row["Number"])] = FromRow(row));
        ReadStorage("SELECT DeviceId, SerialNumber, FriendlyName FROM MSFT_PhysicalDisk", row =>
            physical[Convert.ToString(row["DeviceId"], CultureInfo.InvariantCulture)] = FromRow(row));
        ReadStorage("SELECT DeviceId, Temperature FROM MSFT_StorageReliabilityCounter", row =>
        {
            double temp = Convert.ToDouble(row["Temperature"]);
            if (temp > 0 && temp <= 125)
                temperatures[Convert.ToString(row["DeviceId"], CultureInfo.InvariantCulture)] = temp;
        });

        if (letters.Count == 0) return result;
        List<HardwareReading> fallback = null;
        foreach (KeyValuePair<string,int> volume in letters)
        {
            Identity disk;
            if (!disks.TryGetValue(volume.Value, out disk)) continue;
            string found = null;
            foreach (KeyValuePair<string,Identity> device in physical)
            {
                bool exactSerial = disk.Serial.Length >= 4 && disk.Serial == device.Value.Serial;
                bool exactName = disk.Serial.Length < 4 && disk.Name.Length >= 5 && disk.Name == device.Value.Name;
                if (!exactSerial && !exactName) continue;
                if (found != null) { found = null; break; }
                found = device.Key;
            }
            double temperature;
            if (found != null && temperatures.TryGetValue(found, out temperature))
            {
                result[volume.Key] = temperature;
                continue;
            }

            if (fallback == null) fallback = HardwareProbe.Read("Temperature");
            if (disk.Name.Length < 5) continue;
            var matching = new Dictionary<string,double>();
            foreach (HardwareReading sensor in fallback)
            {
                string name = HardwareProbe.Normalize(sensor.Device);
                if (sensor.Value <= 0 || sensor.Value > 125 || !name.Contains(disk.Name)) continue;
                if (!matching.ContainsKey(sensor.DeviceId) || sensor.Name.Equals("Temperature", StringComparison.OrdinalIgnoreCase))
                    matching[sensor.DeviceId] = sensor.Value;
            }
            if (matching.Count > 1 && CountModel(disks, disk.Name) == 1)
            {
                var hw = new List<string>();
                foreach (string key in matching.Keys) if (key.StartsWith("HW:",StringComparison.Ordinal)) hw.Add(key);
                if (hw.Count==1) result[volume.Key]=matching[hw[0]];
            }
            else if (matching.Count == 1 && CountModel(disks, disk.Name) == 1)
                foreach (double value in matching.Values) result[volume.Key] = value;
        }
        return result;
    }

    private static int CountModel(Dictionary<int,Identity> disks, string name)
    {
        int count = 0;
        foreach (Identity disk in disks.Values) if (disk.Name == name) count++;
        return count;
    }

    private static Identity FromRow(ManagementBaseObject row)
    {
        return new Identity { Name=HardwareProbe.Normalize(row["FriendlyName"] as string),
            Serial=HardwareProbe.Normalize(row["SerialNumber"] as string) };
    }

    private static void ReadStorage(string query, Action<ManagementBaseObject> read)
    {
        try
        {
            using (var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",query))
            {
                search.Options.ReturnImmediately = true;
                search.Options.Rewindable = false;
                search.Options.Timeout = TimeSpan.FromSeconds(2);
                using (ManagementObjectCollection rows = search.Get())
                    foreach (ManagementBaseObject row in rows) using (row) read(row);
            }
        }
        catch (ManagementException) { }
        catch (COMException) { }
        catch (UnauthorizedAccessException) { }
    }
}

}
