using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Suite.Network
{
internal sealed class NetworkMonitor
{
    internal const int Capacity = 300;
    private static readonly uint RouteDestination = BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetBestInterface(uint destination, out uint index);

    public readonly double[] Incoming = new double[Capacity];
    public readonly double[] Outgoing = new double[Capacity];
    public readonly List<NetworkInterface> Interfaces = new List<NetworkInterface>();
    public string Selection { get; private set; }
    public NetworkInterface Active { get; private set; }
    public IPAddress LocalAddress { get; private set; }
    public int Next { get; private set; }
    public int Count { get; private set; }
    public double Rx { get; private set; }
    public double Tx { get; private set; }
    private long previousRx, previousTx, previousTime;
    private int refreshAfter;

    public NetworkMonitor(string selection)
    {
        Choose(selection);
    }

    public void Choose(string selection)
    {
        Selection = selection ?? "";
        refreshAfter = 0;
        ResetHistory();
        Update();
    }

    public void Update()
    {
        if (refreshAfter-- <= 0)
        {
            RefreshInterfaces();
            refreshAfter = 2;
        }

        if (Active == null || Active.OperationalStatus != OperationalStatus.Up)
        {
            previousTime = 0;
            Append(-1, -1);
            return;
        }

        try
        {
            IPInterfaceStatistics statistics = Active.GetIPStatistics();
            long now = Stopwatch.GetTimestamp();
            long received = statistics.BytesReceived, sent = statistics.BytesSent;
            double seconds = (now - previousTime) / (double)Stopwatch.Frequency;
            if (previousTime != 0 && seconds > 0 && seconds < 10 && received >= previousRx && sent >= previousTx)
                Append((received - previousRx) / seconds, (sent - previousTx) / seconds);
            else
                Append(-1, -1);
            previousRx = received;
            previousTx = sent;
            previousTime = now;
        }
        catch (NetworkInformationException)
        {
            previousTime = 0;
            refreshAfter = 0;
            Append(-1, -1);
        }
    }

    private void RefreshInterfaces()
    {
        try
        {
            Interfaces.Clear();
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                if (adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    Interfaces.Add(adapter);
            Interfaces.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
        }
        catch (NetworkInformationException) { Interfaces.Clear(); }

        NetworkInterface candidate = Selection.Length == 0 ? ChooseAutomatic() : Interfaces.Find(item => item.Id == Selection);
        if (!string.Equals(Active == null ? null : Active.Id, candidate == null ? null : candidate.Id, StringComparison.Ordinal))
            ResetHistory();
        Active = candidate;
        LocalAddress = GetLocalAddress(candidate);
    }

    private static IPAddress GetLocalAddress(NetworkInterface adapter)
    {
        if (adapter == null || adapter.OperationalStatus != OperationalStatus.Up) return null;
        try
        {
            IPAddress fallback = null, ipv6 = null;
            foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
            {
                IPAddress ip = address.Address;
                if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) continue;
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    byte[] bytes = ip.GetAddressBytes();
                    if (bytes[0] != 169 || bytes[1] != 254) return ip;
                }
                else if (ip.AddressFamily == AddressFamily.InterNetworkV6 && !ip.IsIPv6LinkLocal)
                    ipv6 = ip;
                if (fallback == null) fallback = ip;
            }
            return ipv6 ?? fallback;
        }
        catch (NetworkInformationException) { return null; }
    }

    public static IPAddress ReadPublicAddress()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        return FetchPublicAddress("https://api64.ipify.org/") ?? FetchPublicAddress("https://api.ipify.org/");
    }

    private static IPAddress FetchPublicAddress(string endpoint)
    {
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(endpoint);
            request.AllowAutoRedirect = false;
            request.Timeout = 5000;
            request.ReadWriteTimeout = 2500;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                if (response.StatusCode != HttpStatusCode.OK) return null;
                char[] buffer = new char[64];
                int length = reader.ReadBlock(buffer, 0, buffer.Length);
                if (length == buffer.Length) return null;
                string result = new string(buffer, 0, length).Trim();
                IPAddress address;
                return result.IndexOf('%') < 0 && IPAddress.TryParse(result, out address) ? address : null;
            }
        }
        catch (WebException) { return null; }
        catch (IOException) { return null; }
    }

    private NetworkInterface ChooseAutomatic()
    {
        // Query Windows' routing table only. This does not send anything to the address.
        uint routeIndex;
        bool routeFound = GetBestInterface(RouteDestination, out routeIndex) == 0;
        NetworkInterface gateway = null, local = null;
        foreach (NetworkInterface adapter in Interfaces)
        {
            if (adapter.OperationalStatus != OperationalStatus.Up) continue;
            try
            {
                IPInterfaceProperties properties = adapter.GetIPProperties();
                IPv4InterfaceProperties ipv4 = adapter.Supports(NetworkInterfaceComponent.IPv4)
                    ? properties.GetIPv4Properties() : null;
                if (routeFound && ipv4 != null && ipv4.Index == routeIndex) return adapter;
                if (!IsPhysicalLink(adapter)) continue;
                if (local == null || adapter.Speed > local.Speed) local = adapter;
                if (properties.GatewayAddresses.Count > 0 && (gateway == null || adapter.Speed > gateway.Speed))
                    gateway = adapter;
            }
            catch (NetworkInformationException) { }
        }
        return gateway ?? local;
    }

    private static bool IsPhysicalLink(NetworkInterface adapter)
    {
        switch (adapter.NetworkInterfaceType)
        {
            case NetworkInterfaceType.Wireless80211:
            case NetworkInterfaceType.Ethernet:
            case NetworkInterfaceType.FastEthernetFx:
            case NetworkInterfaceType.FastEthernetT:
            case NetworkInterfaceType.GigabitEthernet:
                return true;
            default:
                return false;
        }
    }

    private void ResetHistory()
    {
        Next = Count = 0;
        previousTime = 0;
        Rx = Tx = -1;
    }

    private void Append(double receive, double send)
    {
        Rx = Incoming[Next] = receive;
        Tx = Outgoing[Next] = send;
        Next = (Next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    public double VisiblePeak(int duration)
    {
        double peak = 1000;
        int visible = Math.Min(duration, Count);
        for (int i = 0; i < visible; i++)
        {
            int index = (Next + Capacity - 1 - i) % Capacity;
            peak = Math.Max(peak, Math.Max(Incoming[index], Outgoing[index]));
        }
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(peak)));
        double ratio = peak / magnitude;
        return magnitude * (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 5 ? 5 : 10);
    }

    public static string FormatRate(double bytes)
    {
        if (bytes < 0) return "—";
        string[] units = { "o/s", "Ko/s", "Mo/s", "Go/s", "To/s" };
        int unit = 0;
        while (unit < units.Length - 1 && bytes >= 1000)
        {
            bytes /= 1000;
            unit++;
        }
        return bytes.ToString(bytes < 10 && unit > 0 ? "0.#" : "0") + " " + units[unit];
    }
}

}
