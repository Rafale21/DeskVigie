# DeskVigie

Compact floating widgets for **Windows, Linux Mint and Arch Linux**. Monitor CPU, GPU, memory, storage, network traffic and power from your desktop. Drag widgets to position them individually or snap them together.

![DeskVigie widgets on the Windows desktop](Assets/DeskVigie1.jpg)

## Download DeskVigie v1.5.12

| System | Download | Installation |
| --- | --- | --- |
| Windows 10 and 11 | [Windows ZIP](https://github.com/Rafale21/DeskVigie/releases/download/v1.5.12/DeskVigie-Windows-v1.5.12.zip) | Extract the whole archive and run `Lancer-Tous.cmd`. |
| Linux Mint | [Debian package](https://github.com/Rafale21/DeskVigie/releases/download/v1.5.12/deskvigie_1.5.12_all.deb) | Open the file with the package installer. |
| Arch Linux | [Arch package](https://github.com/Rafale21/DeskVigie/releases/download/v1.5.12/deskvigie-1.5.12-1-any.pkg.tar.zst) | Install the local package with `pacman` as shown below. |

[Release notes and all downloads](https://github.com/Rafale21/DeskVigie/releases/tag/v1.5.12)

### Windows

Windows requires .NET Framework 4.8 or later. Close DeskVigie before upgrading. Existing settings and positions carry over. If you use administrator startup, select **Start with Windows → Administrator mode** again to update the startup copy. Use the launchers in the widget subfolders to open individual widgets.

### Linux Mint and Arch Linux

Run the command for your distribution from the folder containing the downloaded package.

**Linux Mint**

```bash
sudo apt install ./deskvigie_1.5.12_all.deb
```

**Arch Linux**

```bash
sudo pacman -U ./deskvigie-1.5.12-1-any.pkg.tar.zst
```

Launch **DeskVigie** from the applications menu or run `deskvigie` as your regular user. X11 is recommended for precise positioning. On Wayland, window placement and tray support depend on your desktop.

Right-click an Image widget and select **Images and refresh** (**Image et actualisation**). Enter an interval in seconds. Use `300` for five minutes or `0` for manual refresh. The optional start time uses `HH:MM`.

Linux settings are stored in `~/.config/deskvigie/settings.json`. Backups are platform-specific. Some controls are in French. See the [Linux guide](Linux/usr/share/deskvigie/Guide.txt).

## Available widgets

| Widget | What it shows |
| --- | --- |
| **CPU** | Clock speed, overall and per-thread usage, RAM, Windows page file or Linux swap usage, temperature, and fan speed where sensors are available. The thread list can be split into pages. |
| **GPU** | Usage, clock speed, VRAM usage in percent and bytes, shared memory on Windows, temperature, and fan speed. Select an adapter on systems with multiple GPUs. |
| **Network** | Upload and download speeds, network adapter, local IP address, and public IP address. |
| **Disks** | Used space, read and write activity, per-volume graphs, and temperature where sensors are available. |
| **Power** | Measured or estimated power consumption, battery status, and charging power when reported by the hardware. |
| **Clock** | Digital or analog clock, date, and week number with region-specific settings. |
| **Image** | Displays an image from a direct URL, with two configurable sizes and positions and automatic or manual refresh. |
| **TOP / TOP Max** | Ranks processes by CPU, RAM, VRAM, GPU, network, or disk usage. TOP Max tracks peak values. |

On Linux, process rankings cover CPU, RAM, disk activity, GPU and VRAM. Per-process network usage is currently Windows-only. Linux GPU and VRAM rankings depend on driver support. NVIDIA polling is optional because it can wake a dedicated GPU.

## Windows settings and help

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

For Linux, see the [package build instructions](Linux/README.md).

## Support the project

[Donate on Ko-fi](https://ko-fi.com/noadsstudio)
