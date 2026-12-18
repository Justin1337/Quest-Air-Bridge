# Quest Air Bridge

**For Windows and Linux**

**Downloads** · [Windows installer (x64)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-x64-Setup.exe) · [Linux package (.deb)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) · [Linux (portable ZIP)](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip)

[Deutsch](README.md) · **English** · [Version 0.6.0](https://github.com/Justin1337/Quest-Air-Bridge/releases/tag/v0.6.0) · [SHA-256 checksums](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt)

Create a dedicated 5 GHz Wi-Fi connection between your PC and a Meta Quest with a D-Link DWA-F18. Keep the PC online through a separate Ethernet or Wi-Fi adapter. To stream a game or desktop, you also need compatible streaming software on both devices.

[Install on Windows](#installation) · [Windows driver](docs/DRIVER.md#english) · [Install on Linux](linux/README.en.md) · [Linux troubleshooting](linux/README.en.md#troubleshooting)

![Quest Air Bridge showing connection status and Wi-Fi settings](docs/images/quest-air-bridge-en.png)

## Linux

We recommend **Ubuntu 26.04 LTS** for the DWA-F18. Plug the adapter directly into your PC. To stay online, use Ethernet or a second Wi-Fi adapter for internet access.

| Your system | Download and instructions |
| --- | --- |
| Ubuntu, Debian or Ubuntu-based Linux Mint | [Install the Debian package](linux/README.en.md#recommended-debian-package) |
| Fedora, Arch Linux, openSUSE or another Linux desktop with NetworkManager and GTK 3 | [Set up the portable ZIP](linux/README.en.md#portable-zip) |

**Quick start for Ubuntu, Debian and Mint**

1. Download the [Debian package](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) and [verify it](linux/README.en.md#recommended-debian-package).
2. Open the folder containing the file in your file manager. Right-click a blank area and select **Open in Terminal**.
3. Run this command and confirm the installation.

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

Open **Quest Air Bridge** from the app menu. Select **EN**, then **Start**. Once **Air Bridge active** appears, connect your Quest to the displayed Wi-Fi network. If the adapter is missing, [check the driver](linux/README.en.md#check-the-driver).

## Windows

[Set up Wi-Fi](#set-up-wi-fi) · [QR code](#wi-fi-qr-code) · [Traffic history](#traffic-history) · [Performance mode](#performance-mode) · [Menu](docs/images/menu-en.png) · [Uninstall](#uninstall)

### What you need

- An x64 PC running Windows 11 version 24H2 or later, a DWA-F18 with a working driver and a separate internet connection. On Windows 10 version 2004 or later and Windows 11 before 24H2, [compatibility mode](#set-up-wi-fi) requires a Windows hotspot profile with a fixed 5 GHz band.
- A second Wi-Fi adapter on the PC to verify the 5 GHz signal. The adapter you use to get online can do this. If you use Ethernet, the app must be able to identify exactly one other Wi-Fi adapter besides the DWA-F18.
- You can use a USB 2.0 port. Available bandwidth may limit streaming quality.

## Installation

The [Windows installer](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-x64-Setup.exe) includes the app, the .NET runtime and a driver installation helper. Running the installer requires no personal certificate, PowerShell or SDK. If the Realtek driver is missing, you need the driver files separately. [Driver sources and rollback](docs/DRIVER.md#english) · [Build from source](BUILD.md)

1. Download the installer from the GitHub release linked above. Open a terminal in your download folder and run `certutil -hashfile Quest-Air-Bridge-0.6.0-x64-Setup.exe SHA256`. Continue only if the result matches the installer entry in [SHA256SUMS.txt](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt). The installer is unsigned. If Windows SmartScreen blocks it, cancel the installation.
2. Double-click the installer. Approve the Windows administrator prompt and choose **English** or **Deutsch** in the language dialog. Choose a new or empty folder on a local hard drive or SSD. Network drives, drive roots and redirected folders are unsupported. You can also add a desktop shortcut.
3. To open the app right away, select **Launch Quest Air Bridge now** on the last page and click **Finish**. You can also open **Quest Air Bridge (Desktop)** from the Start menu later. The app opens in German by default. Select **EN** for English or **DE** for German.
4. **If the driver is missing or outdated**, connect just one DWA-F18 and select **☰ → Driver help → Install driver …**. The app checks the installed version and offers Realtek `1.27.831.2023` only if the driver is missing or older. Confirm the installation in the app and approve the Windows administrator prompt. [Driver guide](docs/DRIVER.md#english)

The driver installation helper, sharing helper and uninstaller stay in `%ProgramFiles%\Quest Air Bridge Desktop`. If you see two Start menu entries, choose the one with the VR headset icon.

### Change an existing installation

Stop the session, close the app and run the installer for the same or a newer version. When the wizard recognizes your desktop installation, it offers three options.

- **Update or repair** keeps the current installation folder. Setup refreshes matching Start menu shortcuts and, if you select the desktop icon, the desktop shortcut. If you clear the checkbox, an existing desktop shortcut stays as it is. Both shortcuts use `QuestAirBridge-Headset.ico`.
- **Change installation folder** lets you choose a new folder first. Confirm the move, then confirm removal in the standard uninstaller. Setup then installs the app in the new folder.
- **Uninstall** removes the classic desktop app without reinstalling it.

## Set up Wi-Fi

At launch the app reads device information and the local route. Internet access is still unverified at this point. **Check again** runs the full check. **Start** always checks connectivity, sharing and Wi-Fi independently of the preview.

**Windows 11 version 24H2 or later** · Plug in the DWA-F18. Choose a unique Wi-Fi name and password in the app for this session. The app does not save the password to a file. **Copy** puts it on the Windows clipboard.

Select **Show password** to read the password. Press **Esc** to hide it immediately. It also disappears after a minute without typing, when you copy it, open the menu, switch windows or change the language. While Air Bridge is running, you can select the network name and the visible password. Stop the session before editing them.

**Earlier releases starting with Windows 10 version 2004 (x64)** · In compatibility mode, follow the link in the app to **Mobile hotspot** in Windows Settings. Leave the hotspot off. Set the name and password and choose a fixed **5 GHz** band. Enter the exact same name in the app and use the Windows hotspot password on the Quest. The app does not read the saved password or overwrite the profile. This mode is unavailable if Windows cannot set or report the band.

1. Select **Start**. The Wi-Fi icon stays **red** while idle and during startup. It turns **green** once the app confirms a 5 GHz signal from the DWA-F18.
2. Select the network on your Quest and enter the password or use the [QR code](#wi-fi-qr-code). Check that the headset gets an IP address and can reach the PC locally. Then open your streaming app.
3. Open [Traffic history](#traffic-history) to see the PC’s send and receive rates.
4. Select **Stop** when you are done.

You can also select **Stop** while the app prepares to start or checks the connection. If Windows is already processing the start request, the app waits for the result and stops only a confirmed session that it started. Give it time to finish.

![The PC keeps its existing internet connection and uses the DWA-F18 for a separate Wi-Fi link to the Quest](docs/images/network-layout.svg)

**Before putting your PC to sleep**, select **Stop** if possible. If the PC goes to sleep during a session, the app hides the QR code and traffic rates and requests that performance settings be restored. On wake it checks the connection again. A hotspot that is still on may now belong to another app. If ownership is unclear, check **Windows Settings → Network & internet → Mobile hotspot**. Once the hotspot is off, select **Check again**.

## Wi-Fi QR code

On Windows 11 version 24H2 or later, select **☰ → Wi-Fi QR code** while a session started by this app is active. Scan the code with a device that supports Wi-Fi QR codes. Without a scanner or in compatibility mode, select the network on your Quest and enter the password manually.

Keep the entire code and its white border in the camera frame. If the scanner has trouble reading it, enlarge the app window. The code adapts to the window size and display scaling.

Wi-Fi names can be up to 32 bytes long. Accented letters and emoji can take several bytes each. The QR code marks these names as UTF-8. Check that the scanner shows the correct network name before connecting.

**The code contains your Wi-Fi password.** The app generates it in memory and never sends it over the network. It disappears after 60 seconds, when you switch windows or when the session ends. Select **Hide code** to close it immediately.

## Traffic history

**☰ → Traffic history** becomes available once the app confirms that the session is active. **↑ PC sends** and **↓ PC receives** show rates in Mbit/s for all devices on the hotspot combined.

- The large number shows the current rate from the most recent measurement interval.
- **Ø** shows the average over up to 15 intervals, weighted by their duration.
- **Devices** shows the last known number of connected devices. The app checks this about every 20 seconds.
- **Packet errors** and **Discarded** show the Windows counters for both directions on the virtual adapter over the time shown. A dash indicates missing data or a counter reset. Even with zero errors, packets may be lost or delayed over Wi-Fi. The app sends no test packets to collect these values.

**Yellow bands** mark missing readings. If Windows temporarily stops reporting counters, the app shows a dash until it has two valid readings again. The average excludes those gaps and includes measured zeros.

If more than ten seconds pass without a reading, the app hides the previous rate and chart. This does not turn off Wi-Fi. History starts over after a pause of this length or a change of transmitter.

If no device was connected at the last check, the app reminds you to select the Wi-Fi network on your Quest. With devices connected, it flags pauses of at least six seconds across multiple samples. The session stays active.

The chart uses the hotspot interface’s existing counters. It runs no additional pings or Wi-Fi scans and does not calculate latency. [Preview with sample data](docs/images/traffic-en.png)

## Quick menu and startup

Minimize the window, then select the **headset icon** next to the Windows clock. If the icon is hidden, select the arrow next to the clock first. When the main window is open, selecting the icon brings it to the front.

The quick menu stays open while you change settings, start or stop Air Bridge. Click outside it, press **Esc** or select **Restore window** to close it.

![Quick menu with an active Air Bridge and a minimized window](docs/images/tray-en.png)

Open the quick menu or hover over the headset to see the last confirmed device count. It refreshes during regular connection checks, usually every 20 seconds. **0 devices** means nobody is connected. **Devices –** means Windows did not report a count. If the signal drops, the count disappears until the app confirms the connection again.

- **Minimize** hides the main window and keeps the connection and traffic measurements running. Choose **Restore window**, double-click the headset or launch the app again to see the latest reading. If you disconnected a monitor, the app checks that the title bar is still within reach.
- **Start with Windows** is off by default and applies to your user account. Choose **Normal** or **Minimized**. Turning startup off and on preserves your choice. Signing in launches only the app. You control when the hotspot and performance mode start.
- **If the taskbar is still loading**, the app waits a few seconds for the headset icon when starting minimized. If the icon remains unavailable, the window opens without taking focus away from your game.
- **Stop and exit** and the **×** button stop the app's own session. If Windows cannot confirm the stop, the main window reopens so you can check the status.

Use **Tab** to move through the quick menu. Press **Space** to toggle the selected switch. **Esc** closes just the quick menu. If the startup entry is unreadable or belongs to another installation, the menu shows a message and leaves the entry alone. After moving the app to a different folder, check whether you need to turn **Start with Windows** back on.

## Performance mode

**Performance mode** is off by default. The switch in the quick menu and under **☰** takes effect immediately, even before Wi-Fi starts. Power consumption may increase.

**For virtual monitors**, open **☰ → Help & details**, check **Desktop work**, then turn on performance mode. No game needs to be running. To change profiles, turn performance mode off first. The selection lasts until you close the app.

This profile only considers Mixed Reality Link, Meta Remote Desktop and Virtual Desktop Streamer in supported Windows installation folders. It raises priority from Normal to Above Normal. Processes already running at higher priority, games and other apps keep their current priorities. The counter shows how many processes actually received a boost. The power plan rules apply to both profiles.

If Windows temporarily loses track of the transmitter, the Wi-Fi icon turns red and the app hides the QR code and traffic rate. The app checks once more. If the internet check just succeeded, it waits 200 milliseconds and checks only the local transmitter, adapter and route. Performance mode stays on if the check confirms the current session. Otherwise the app restores your previous settings. You can turn the mode off at any time.

- **Power plan** · When the PC is plugged in, the app can activate an existing **Ultimate Performance** plan. If you unplug the PC, the app reverses its plan change at the next check. To use that plan again after plugging in, turn performance mode off and back on.
- **Plan status** · Open **☰ → Performance mode** or hover over the switch in the quick menu to check the plan. The message tells you if Windows could not confirm AC power, no suitable plan was found, the plan changed outside the app, or reading or switching the plan failed. The app preserves any plan you choose in Windows.
- **Default profile** · The app can raise the priority of Steam, SteamVR, the Meta VR server, Virtual Desktop Streamer, ALVR Dashboard and foreground games from `steamapps\common`. It can lower the priority of Steam WebHelper, Epic WebHelper and OneDrive Standalone Updater when they run in the background. It never uses real-time priority and cannot guarantee a particular latency. [Full list and selection rules](AirBridge.Core/PerformanceTuning.cs)

The default profile checks which window is active about every eight seconds. If you switch from your game to another app, the next check restores the game's previous priority. Streaming apps keep their priority boost. If the check detects a priority change you made, it leaves that process alone.

When you turn the mode off, stop the session or close the app, a separate process restores your previous settings. An orange warning appears only if restoration is pending. Select the switch again to retry. The app also retries the next time it opens. After recovery, you can turn the mode back on.

## Help and details

Select **☰** to open the [Menu](docs/images/menu-en.png). **Troubleshoot** shows possible causes and suggested fixes. Diagnostics leave network settings, firewall rules, sharing, services and drivers unchanged. Windows may ask for administrator approval during startup or diagnostics so a separate helper can check Internet Connection Sharing (ICS).

Select **☰ → Troubleshoot → Summary** to [preview the report](docs/images/report-en.png). It includes the app version and a fixed set of anonymized findings. It omits identifiers, Wi-Fi names, addresses and raw messages. Only **Copy** puts the report on the Windows clipboard. The app never sends it automatically.

Press **Tab** to move between visible controls. **Esc** closes the QR code or traffic history first, then the menu. A white outline shows when the menu button has keyboard focus. It disappears after a mouse click.

- **Driver help** · Stop Air Bridge before [installing the driver](docs/DRIVER.md#english). The app checks the app folder and the Windows Driver Store. You can also choose a local folder or approve a download from this GitHub project. If the package is unavailable, check **Optional Windows updates**. **Check folder …** verifies all ten files without making any changes.
- **[Roll back the driver](docs/DRIVER.md#roll-back-the-driver)** · The app backs up the current driver before an update. If an interrupted update leaves the same DWA-F18 without a driver and Windows reports Code 28, select **☰ → Driver help → Roll back …** first. If the device had no driver before the first installation, rollback only removes the association. Windows may assign the driver again.
- **Wi-Fi access** · [Windows may request location permission](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes) because nearby networks can reveal your location. The app does not request geographic coordinates.
- **Hotspot turns off during breaks** · Open **Troubleshoot** while the Air Bridge is active with no devices connected. If Windows reports the setting, the results show whether [automatic shutoff](https://learn.microsoft.com/en-us/uwp/api/windows.networking.networkoperators.networkoperatortetheringmanager.isnoconnectionstimeoutenabled?view=winrt-26100) is enabled. Windows may turn off the hotspot five minutes after the last device disconnects. The app leaves this setting unchanged.
- **PC internet** · The app checks the route to `1.1.1.1`, resolves `www.microsoft.com` and makes an HTTPS request to that site. If the Windows internet profile is temporarily missing or DNS or HTTPS fails during automatic monitoring, the app checks once more while the route and transmitter remain unchanged. If the route changes or the failure persists, the app attempts to stop its own session.

## Uninstall

Select **Stop** and close the app. Open **Windows Settings → Apps → Installed apps** and search for **Quest Air Bridge**. Choose the entry with your version number and the **(x64)** suffix. On Windows 10, the list is called **Apps & features**. The DWA-F18 driver and local driver backup stay on the PC.

## Credits and license

[AlanBacker’s VR-AirBridge-Hotspot](https://github.com/AlanBacker/VR-AirBridge-Hotspot) served as a technical reference. Its [v1.0.4 installer](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) installs the original project. [UPSTREAM.md](UPSTREAM.md) records the source revision and license.

[MIT License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.txt) · [Build](BUILD.md)
