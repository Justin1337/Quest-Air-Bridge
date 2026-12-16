# Quest Air Bridge

[Auf Deutsch lesen](README.md) · **English**

[Installation](#installation) · [Set up Wi-Fi](#set-up-wi-fi) · [Menu](docs/images/menu-en.png) · [Driver](docs/DRIVER.md#english) · [Uninstall](#uninstall)

Quest Air Bridge uses a D-Link DWA-F18 to create a dedicated 5 GHz Wi-Fi network for a Meta Quest headset. Your Windows PC keeps its existing Ethernet or Wi-Fi connection to the internet. To stream a desktop or game, you also need streaming software on the PC and headset.

**Version 0.4.3 is a preview.** [Headset and streaming tests](TESTSTAND.md) are pending. [Installer status](docs/INSTALLER-STATUS.md)

![Quest Air Bridge with connection status on the left and Wi-Fi settings on the right](docs/images/quest-air-bridge-en.png)

## What you need

- An x64 PC running Windows 11 version 24H2 or later, a DWA-F18 with a working driver and a separate internet connection. Compatibility mode for earlier versions of Windows is experimental.
- A second Wi-Fi adapter on the PC to verify the 5 GHz signal. The adapter you use to get online can do this. If you use Ethernet, the app must be able to identify exactly one other Wi-Fi adapter besides the DWA-F18.
- USB 3 is optional. Streaming performance in USB 2.0 mode remains untested.

## Installation

If your driver works, the installer is all you need. You do not need a certificate, PowerShell or an SDK. The installer, app executable and title bar share the same VR headset icon.

1. Check the source of `Quest-Air-Bridge-0.4.3-x64-Setup.exe` and compare its SHA-256 checksum with the published value. The installer is unsigned. If Windows SmartScreen blocks it, cancel the installation.
2. Double-click the installer and approve the Windows administrator prompt. Choose a new or empty folder on a local hard drive or SSD. Network drives, drive roots and redirected folders are unsupported. You can also add a desktop shortcut.
3. Open **Quest Air Bridge (Desktop)** from the Start menu. The app runs with standard user permissions. It opens in German by default. Select **EN** for English or **DE** for German.

The sharing helper and uninstaller always stay in `%ProgramFiles%\Quest Air Bridge Desktop`. The old **Q** in the Start menu belongs to the separate `0.3.0` MSIX app. Close it and open **Quest Air Bridge (Desktop)** with the VR headset icon.

### Change an existing installation

Stop the session, close the app and run setup again. The wizard recognizes classic desktop versions 0.4.0 through 0.4.3 and offers three options.

- **Update or repair** keeps the current installation folder. Setup refreshes matching Start menu shortcuts and, if you select the desktop icon, the desktop shortcut. Both use a separate icon file.
- **Change installation folder** lets you choose a new folder first. Confirm the move, then confirm removal in the standard uninstaller. Setup then installs the app in the new folder.
- **Uninstall** removes the classic desktop app without reinstalling it.

## Set up Wi-Fi

**Windows 11 version 24H2 or later** · Plug in the DWA-F18. Choose a unique Wi-Fi name and password in the app for this session. The app does not save the password to a file. **Copy** puts it on the Windows clipboard.

**Earlier releases starting with Windows 10 version 2004 (x64)** · Compatibility mode is untested. Follow the link in the app to **Mobile hotspot** in Windows Settings. Leave the hotspot off. Set the name and password and choose a fixed **5 GHz** band. Enter the exact same name in the app and use the Windows hotspot password on the Quest. The app does not read the saved password or overwrite the profile. This mode is unavailable if Windows cannot set or report the band.

1. Select **Start**. The Wi-Fi icon stays **red** while idle and during startup. It turns **green** once the app confirms a 5 GHz signal from the DWA-F18.
2. Join the new network on the Quest. Check that the headset gets an IP address and can reach the PC locally. Then open your streaming app.
3. During a session, **↑** and **↓** show the data sent and received by the PC’s hotspot interface in Mbit/s. These figures do not measure latency or throughput all the way to the headset.
4. Select **Stop** when you are done.

![The PC keeps its existing internet connection and uses the DWA-F18 for a separate Wi-Fi link to the Quest](docs/images/network-layout.svg)

## Help and details

Select **☰** to open the [Menu](docs/images/menu-en.png). **Troubleshoot** shows possible causes and suggested fixes. Diagnostics leave network settings, firewall rules, sharing, services and drivers unchanged. Windows may ask for administrator approval during startup or diagnostics so a separate helper can check Internet Connection Sharing (ICS).

Press **Tab** to move between controls. A white outline shows when the menu button has keyboard focus. It disappears after a mouse click.

- **Driver** · Keep your current driver if it works. If it is missing, check **Optional Windows updates** first. After confirmation, **Download driver …** retrieves ten files from a specific revision of AlanBacker’s GitHub project. The app checks file sizes and SHA-256 hashes before saving. [Install the driver manually in Device Manager](docs/DRIVER.md#english).
- **Wi-Fi access** · [Windows may request location permission](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes) because nearby networks can reveal your location. The app does not request geographic coordinates.
- **PC internet** · The app checks the route to `1.1.1.1`, resolves `www.microsoft.com` and makes an HTTPS request to that site. If the route changes or a check fails, the app attempts to stop its own session. A blocked test site can also trigger a stop.

## Uninstall

Select **Stop** and close the app. You can also remove **Quest Air Bridge 0.4.3 (x64)** through **Windows Settings → Apps → Installed apps**. On Windows 10, the list is called **Apps & features**.

## Credits and license

[AlanBacker’s VR-AirBridge-Hotspot](https://github.com/AlanBacker/VR-AirBridge-Hotspot) served as a technical reference. Its [v1.0.4 installer](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) installs the original project. [UPSTREAM.md](UPSTREAM.md) records the source revision and license.

[MIT License](LICENSE) · [Build](BUILD.md) · [Test results](AirBridge.Tests/RESULTS.md) · [Hardware test report](TESTSTAND.md)
