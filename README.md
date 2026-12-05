<h2>Screenshots</h2>

<p>
![DeskVigie widgets on the Windows desktop](Assets/DeskVigie1.jpg)
</p>

# DeskVigie

**Floating widgets for Windows**

DeskVigie is a suite of compact floating widgets for monitoring your computer. Each widget can be positioned independently and can snap to screen edges or align with other widgets.

## Download and run

1. Download **DeskVigie-Windows-v1.5.11.zip** from [Releases](https://github.com/rafale21/DeskVigie/releases/latest).
2. Extract the entire archive to a folder of your choice.
3. Run **`Lancer-Tous.cmd`**. To open a single widget or add another instance, use the launcher in that widget's subfolder.

**System requirements** — Windows 10 or 11 and .NET Framework 4.8 or later.

## Available widgets

| Widget | What it shows |
| --- | --- |
| **CPU** | Clock speed, overall and per-thread usage, RAM, Windows page file usage, temperature, and fan speed where sensors are available. The thread list can be split into pages. |
| **GPU** | Usage, clock speed, VRAM, shared memory, temperature, and fan speed. Select an adapter on systems with multiple GPUs. |
| **Network** | Upload and download speeds, network adapter, local IP address, and public IP address. |
| **Disks** | Used space, read and write activity, per-volume graphs, and temperature where sensors are available. |
| **Power** | Measured or estimated power consumption, battery status, and charging power when reported by the hardware. |
| **Clock** | Digital or analog clock, date, and week number with region-specific settings. |
| **Image** | Displays an image from a direct URL, with two configurable sizes and positions and automatic or manual refresh. |
| **TOP / TOP Max** | Ranks processes by CPU, RAM, VRAM, GPU, network, or disk usage. TOP Max tracks peak values. |

## Settings and help

Right-click any widget to open its settings. In the notification area, **Add a widget** opens a new instance, **All widgets on top** controls whether all widgets stay above other windows, and **Open widgets** helps you find hidden or off-screen widgets. Run **`Afficher-Icone.cmd`** to restore the notification area icon if you hid it.

Use **Help → Recovery and settings** to back up or restore settings, including widget positions and image URLs. DeskVigie saves each widget instance's settings as soon as you change them. The [user guide](Lisez-moi.txt) also covers startup with Windows and sensor setup.

In the CPU widget, click a thread's temperature to select its sensor. Use the right-click menu to split the thread list into pages.

Temperature and fan readings depend on your hardware and the sensors exposed by HWiNFO or Libre Hardware Monitor. The Network and Disk TOP widgets may require administrator privileges.

## Build from source

On Windows, run this command from the repository root with the .NET 9 SDK or later.

```powershell
dotnet build .\DeskVigie.csproj -c Release
```

The **`bin\Release\net48`** folder contains the executable, configuration file, libraries, and launchers. Run **`Lancer-Tous.cmd`** from that folder.

See [Lib/Licences](Lib/Licences) for notices for the bundled libraries.

## Support the project

[Donate on Ko-fi](https://ko-fi.com/noadsstudio)
