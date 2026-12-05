using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Microsoft.Win32;

internal sealed class WidgetSettingsFile
{
    private const int Limit=4*1024*1024;
    private const string Root="widgets-pc-settings";
    private const string Shared=@"GadgetSuite\Preferences";
    private sealed class Entry
    {
        public string Name;
        public RegistryValueKind Kind;
        public object Value;
    }
    private readonly Dictionary<string,List<Entry>> entries=
        new Dictionary<string,List<Entry>>(StringComparer.OrdinalIgnoreCase);

    internal static bool ValidKey(string path)
    {
        string[] parts=path.Split('\\');
        if(!WidgetInstance.SettingsRoots.Contains(parts[0],StringComparer.OrdinalIgnoreCase))return false;
        if(parts[0].Equals("GadgetSuite",StringComparison.OrdinalIgnoreCase))
            return path.Equals(Shared,StringComparison.OrdinalIgnoreCase);
        int start=1;
        if(parts[0].Equals("GadgetTopWidgets",StringComparison.OrdinalIgnoreCase))
        {
            if(parts.Length>1&&parts[1].Equals("Max",StringComparison.OrdinalIgnoreCase))start++;
            if(parts.Length<=start||
                !Enum.GetNames(typeof(Suite.Top.Metric)).Contains(parts[start],StringComparer.OrdinalIgnoreCase))
                return false;
            start++;
        }
        if(parts.Length==start)return true;
        int slot;
        return parts.Length==start+2 && parts[start].Equals("Instances",StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(parts[start+1],NumberStyles.None,CultureInfo.InvariantCulture,out slot)&&slot>=2&&slot<=64&&
            parts[start+1]==slot.ToString(CultureInfo.InvariantCulture);
    }

    private static readonly HashSet<string> Flags=new HashSet<string>(new[]{
        "AnchorMinute","Anchored","Appearance","AppearanceOptions","AppearanceSync","ChartVisible",
        "ClockMode","CompactOriginal","CompactWidth","CpuPage","CpuSelectedCore","CpuShowTotal","DefaultTopmost","Direction","Duration","ExpandedWidth","ImageLayoutMigration","Interval",
        "IntervalUnit","Language","Left","OriginalSize","PaginateThreads","ShowCoreRows","Snap","Theme","Top","Topmost",
        "Transparent","TrayVisible","Width"},StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> TextNames=new HashSet<string>(new[]{
        "Adapter","Card","CpuFanSensor","CpuTemperatureSensor","Device","SelectedVolume","StartupLayout","Url","WeekRegion"},StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> LongNames=new HashSet<string>(new[]{
        "AnchorDate","ExpandedPosition","Position"},StringComparer.OrdinalIgnoreCase);

    internal static bool ValidValue(string name,RegistryValueKind kind)
    {
        switch(kind)
        {
            case RegistryValueKind.String:
                return TextNames.Contains(name)||(name.Length>7&&name.Length<=512&&
                    name.StartsWith("Sensor:",StringComparison.OrdinalIgnoreCase));
            case RegistryValueKind.DWord: return Flags.Contains(name);
            case RegistryValueKind.QWord: return LongNames.Contains(name);
            case RegistryValueKind.MultiString: return name.Equals("Hidden",StringComparison.OrdinalIgnoreCase);
            default: return false;
        }
    }

    internal static WidgetSettingsFile Capture()
    {
        var settings=new WidgetSettingsFile();
        using(var software=Registry.CurrentUser.OpenSubKey("Software"))
            if(software!=null)
                foreach(string root in WidgetInstance.SettingsRoots)
                    settings.CaptureKey(software,root,0);
        return settings;
    }

    private void CaptureKey(RegistryKey software,string path,int depth)
    {
        if(depth>4)return;
        using(var key=software.OpenSubKey(path))
        {
            if(key==null)return;
            if(ValidKey(path))
                foreach(string name in key.GetValueNames())
                {
                    RegistryValueKind kind=key.GetValueKind(name);
                    if(!ValidValue(name,kind))continue;
                    Add(path,new Entry{Name=name,Kind=kind,Value=key.GetValue(name)});
                }
            foreach(string child in key.GetSubKeyNames())CaptureKey(software,path+"\\"+child,depth+1);
        }
    }

    private void Add(string path,Entry entry)
    {
        List<Entry> values;
        if(!entries.TryGetValue(path,out values))entries[path]=values=new List<Entry>();
        values.Add(entry);
    }

    internal void SetLayout(string layout)
    {
        List<Entry> values;
        if(entries.TryGetValue(Shared,out values))
            values.RemoveAll(value=>value.Name.Equals("StartupLayout",StringComparison.OrdinalIgnoreCase));
        Add(Shared,new Entry{Name="StartupLayout",Kind=RegistryValueKind.String,Value=layout});
    }

    internal void Write(string file)
    {
        byte[] bytes;
        using(var stream=new MemoryStream())
        {
            using(var xml=XmlWriter.Create(stream,new XmlWriterSettings{Indent=true,Encoding=new UTF8Encoding(false),NewLineHandling=NewLineHandling.Entitize}))
            {
                xml.WriteStartElement(Root);
                xml.WriteAttributeString("version","1");
                foreach(var key in entries)
                {
                    xml.WriteStartElement("key");
                    xml.WriteAttributeString("path",key.Key);
                    foreach(Entry entry in key.Value)
                    {
                        xml.WriteStartElement("value");
                        xml.WriteAttributeString("name",entry.Name);
                        xml.WriteAttributeString("kind",entry.Kind.ToString());
                        if(entry.Kind==RegistryValueKind.MultiString)
                            foreach(string item in (string[])entry.Value)xml.WriteElementString("item",item);
                        else xml.WriteString(Convert.ToString(entry.Value,CultureInfo.InvariantCulture));
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            if(stream.Length>Limit)throw new IOException(UiText.T("Sauvegarde de réglages invalide."));
            bytes=stream.ToArray();
        }
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)),Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllBytes(temp,bytes);
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }

    internal static WidgetSettingsFile Read(string file)
    {
        var document=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
        using(var stream=File.OpenRead(file))
        {
            if(stream.Length>Limit)throw Invalid();
            using(var reader=XmlReader.Create(stream,new XmlReaderSettings
            {
                DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit
            }))document.Load(reader);
        }
        var result=new WidgetSettingsFile();
        XmlElement root=document.DocumentElement;
        if(root==null||root.Name!=Root||root.GetAttribute("version")!="1")throw Invalid();
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(XmlNode child in root.ChildNodes)
        {
            if(child.NodeType==XmlNodeType.Whitespace)continue;
            var key=child as XmlElement;
            if(key==null||key.Name!="key")throw Invalid();
            string path=key.GetAttribute("path");
            if(!ValidKey(path)||!paths.Add(path))throw Invalid();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(XmlNode node in key.ChildNodes)
            {
                if(node.NodeType==XmlNodeType.Whitespace)continue;
                var value=node as XmlElement;
                if(value==null||value.Name!="value")throw Invalid();
                string name=value.GetAttribute("name");
                if(!names.Add(name))throw Invalid();
                Entry record=ReadEntry(name,value);
                if(!ValidValue(name,record.Kind))throw Invalid();
                result.Add(path,record);
            }
        }
        return result;
    }

    private static Entry ReadEntry(string name,XmlElement value)
    {
        switch(value.GetAttribute("kind"))
        {
            case "String":
                return new Entry{Name=name,Kind=RegistryValueKind.String,Value=PlainText(value)};
            case "DWord":
                return new Entry{Name=name,Kind=RegistryValueKind.DWord,Value=XmlConvert.ToInt32(PlainText(value))};
            case "QWord":
                return new Entry{Name=name,Kind=RegistryValueKind.QWord,Value=XmlConvert.ToInt64(PlainText(value))};
            case "MultiString":
                var items=new List<string>();
                foreach(XmlNode node in value.ChildNodes)
                {
                    if(node.NodeType==XmlNodeType.Whitespace)continue;
                    if(node.NodeType!=XmlNodeType.Element||node.Name!="item")throw Invalid();
                    items.Add(PlainText(node));
                }
                return new Entry{Name=name,Kind=RegistryValueKind.MultiString,Value=items.ToArray()};
            default: throw Invalid();
        }
    }

    private static string PlainText(XmlNode node)
    {
        foreach(XmlNode child in node.ChildNodes)
            if(child.NodeType!=XmlNodeType.Text&&child.NodeType!=XmlNodeType.CDATA&&child.NodeType!=XmlNodeType.Whitespace)throw Invalid();
        return node.InnerText;
    }

    private static InvalidDataException Invalid()
    {
        return new InvalidDataException(UiText.T("Sauvegarde de réglages invalide."));
    }

    internal void Apply()
    {
        using(var software=Registry.CurrentUser.OpenSubKey("Software",true))
        {
            if(software==null)throw new IOException(UiText.T("Sauvegarde de réglages invalide."));
            foreach(string root in WidgetInstance.SettingsRoots)
                if(root!="GadgetSuite")software.DeleteSubKeyTree(root,false);
            using(var shared=software.OpenSubKey(Shared,true))
                if(shared!=null)
                    foreach(string name in shared.GetValueNames())
                        if(!name.Equals("LauncherFolder",StringComparison.OrdinalIgnoreCase))
                            shared.DeleteValue(name,false);
            foreach(var entry in entries)
                using(var key=software.CreateSubKey(entry.Key))
                    foreach(Entry value in entry.Value)key.SetValue(value.Name,value.Value,value.Kind);
        }
    }
}
