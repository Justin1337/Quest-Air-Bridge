# Quest Air Bridge for Linux

[**Debian package (.deb)**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb) · [**Portable ZIP**](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip) · [SHA-256 checksums](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt)

[Deutsch](README.md) · [Quest Air Bridge on GitHub](https://github.com/Justin1337/Quest-Air-Bridge)

Use the D-Link DWA-F18 to connect a PC and a headset over dedicated 5 GHz Wi-Fi. Streaming requires a compatible application on both devices. Choose **EN** in the top bar to switch from German to English.

## Installation

We recommend **Ubuntu 26.04 LTS** for the DWA-F18. Choose one of the two downloads below. You can skip the “Source code” files on GitHub.

| Your system | Which download to use |
| --- | --- |
| Ubuntu, Debian or Ubuntu-based Linux Mint | [Debian package](#recommended-debian-package) with automatic dependency installation via APT |
| Fedora, Arch Linux, openSUSE or another Linux desktop | [Portable ZIP](#portable-zip) with [dependencies](#requirements) installed separately |

**Before you start** · Plug one DWA-F18 directly into your PC. Keep it free for your Quest. Use Ethernet or another Wi-Fi adapter to stay online and download any missing packages. Your distribution supplies the 5 GHz driver and firmware.

### Recommended Debian package

**1. Download the file**

Download [quest-air-bridge_0.6.0_all.deb](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb). Keep its original name. If you already use the portable ZIP, [remove its menu and login entries first](#remove).

**2. Open a terminal in the right folder**

Find the downloaded file in your file manager. Right-click a blank area in that folder and select **Open in Terminal**. If the file is in the standard `Downloads` folder, you can also open a terminal and type `cd ~/Downloads`.

**3. Verify the download**

Copy the entire line into the terminal and press Enter. It checks the file against the [published SHA-256 checksum](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt) for version 0.6.0.

```sh
echo '488092dffcd25d5bad57419ce42e435b37132a9693cf233fd649b2611c41abc4  quest-air-bridge_0.6.0_all.deb' | sha256sum -c -
```

Continue only if you see **OK**. If the file cannot be found, check the folder and filename. If the checksum differs, download the file again.

**4. Install**

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

Keep the `./` before the filename. Enter your Linux password when prompted. The terminal usually hides what you type. Review the package list and confirm the installation. APT needs internet access to download missing packages. These can include `python3-qrcode` for the optional Wi-Fi QR code.

**5. Open the app**

Open **Quest Air Bridge** from the app menu or type `quest-air-bridge` in a terminal. Run it as a regular user without `sudo`. Select **EN** in the top bar. To check the installed version, run `quest-air-bridge --version`. This download prints `Quest Air Bridge 0.6.0`.

[Connect your Quest](#connect-your-headset) · [Troubleshooting](#troubleshooting)

### Portable ZIP

**1. Install the dependencies**

The app runs directly from the extracted folder. Install the [required packages](#requirements) through your distribution’s package manager first. On Ubuntu, Debian and Ubuntu-based Linux Mint you can use the following command.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 gir1.2-gdkpixbuf-2.0 librsvg2-common iw iproute2 network-manager wpasupplicant dnsmasq-base python3-qrcode
```

**2. Download and verify**

Download [Quest-Air-Bridge-0.6.0-Linux.zip](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/Quest-Air-Bridge-0.6.0-Linux.zip). Right-click a blank area in the folder containing the ZIP, select **Open in Terminal** and check the file.

```sh
echo '97d442ccb20cca24f0d2c818f6091966225f81b2e49357e9bb313c289a8e2e9c  Quest-Air-Bridge-0.6.0-Linux.zip' | sha256sum -c -
```

**3. Extract and launch**

Once you see **OK**, extract the entire ZIP to a permanent location such as your home folder. Open the extracted `Quest-Air-Bridge-0.6.0-Linux` folder. When you can see both `start.sh` and `app.py`, open a new terminal **in that folder** and run the following command without `sudo`.

```sh
sh start.sh
```

Run `sh start.sh --version` to check the version. [Connect your Quest](#connect-your-headset).

**4. Optionally add the app to your menu**

Close the app and run this command from the same directory.

```sh
python3 -B install.py
```

The menu shortcut points to the extracted folder, so keep that folder in place. Configure [start at login](#help-and-details) separately in the app. You start the hotspot manually each time.

## Connect your headset

1. Plug in the adapter and select **Refresh**. If your PC depends on the DWA-F18 for internet access, connect through a different adapter first.
2. When **Ready to start** appears, check the network name and use the generated password or choose your own. Select **Start**. Linux may ask for confirmation.
3. Wait for **Air Bridge active**. The green Wi-Fi icon confirms that the application has verified its own 5 GHz access point and a local IPv4 address on the PC.
4. Choose the network on your Quest, enter the password and check the headset's IP address. Then open your streaming app.
5. **Stop** ends the current session. Closing the app also releases any performance profile it requested.

Select **Show password** to read the password. Press **Esc** to hide it immediately. The app also hides it when you copy it, open the menu, switch windows or languages, or leave the password unchanged for 60 seconds. While the hotspot is running you can select the network name and the visible password. Stop the hotspot to edit them.

![Main window with sample data](images/linux-en.png)

## Requirements

- A graphical Linux desktop with NetworkManager managing Wi-Fi. You also need `iw`, `iproute2`, `wpa_supplicant` and `dnsmasq`. Package names vary by distribution.
- System Python 3.10 or newer at `/usr/bin/python3`, PyGObject (`gi`), GTK 3 and GdkPixbuf with SVG support. The QR code feature uses the optional Python module `qrcode`.
- APT installs the required packages for the Debian version. If you use the ZIP, install them through your distribution’s package manager.
- Exactly one connected DWA-F18 with USB ID `2001:3323`, an AP-capable driver and matching firmware. USB 2 is accepted. A fast direct connection is preferable.
- The DWA-F18 must be idle. Use Ethernet or another Wi-Fi adapter for the PC's internet connection. Starting the hotspot shares any available internet connection through NetworkManager.
- Permission to use at least one of the 5 GHz channels 36, 40, 44 or 48 at your location. The application respects the channels allowed by Linux.

### Check the driver

Run this command to check whether the driver module lists the DWA-F18 USB ID `2001:3323`.

```sh
modinfo -F alias rtw89_8852au | grep -i 'v2001p3323'
```

A matching line confirms only that the module lists the device. Use **Troubleshoot** to check the driver and available channels. If there is no match or the Wi-Fi interface is missing, check for kernel and firmware updates from your distribution. Neither download includes a driver.

## Help and details

- **Troubleshoot** checks USB, driver, wireless region and available channels. You can copy a short report without network names, passwords or device addresses.
- **Wi-Fi QR code** is available only for a confirmed session. It contains the password. Only show it to people you intend to give access. The Copy button uses your system clipboard.
- **Traffic** shows the last 30 seconds of adapter throughput. The average weights each measurement by its duration and excludes gaps marked in yellow. These counters do not measure VR latency.
- **Performance mode** requests a temporary high-performance profile where supported. This may increase power consumption. Application priorities stay unchanged.
- **Start with Linux** opens the app normally or minimized at login. The hotspot stays off. Choose **Off** to remove autostart. The quick menu switch remembers your last choice.
- **Minimize** shows a headset icon on compatible panels. Use the icon to open the **quick menu** or choose **Restore window**. On Wayland the desktop decides where the quick menu appears.
- **Can't see an icon?** Use the window overview or launch the app again. In the same D-Bus session a normal launch restores the existing window. On Ubuntu the icon uses AppIndicators. Classic XEmbed trays are also supported on X11.

[Menu](images/linux-menu.png) · [Checks](images/linux-checks.png) · [Traffic](images/linux-traffic.png) · [Quick menu](images/linux-tray.png)

All screenshots show the running interface with sample data.

## Troubleshooting

- **File not found** – Run `pwd` to see your current directory and `ls` to list its files. Run the APT command where the `.deb` is located. For the ZIP, run `sh start.sh` inside the extracted folder.
- **Missing packages** – On Ubuntu, Debian or Linux Mint, check your internet connection, run `sudo apt update` and repeat the install command. If the ZIP reports a GTK error, check the [required packages](#requirements).
- **Air Bridge not found** – Connect the DWA-F18 directly to the PC and check again. If it still does not appear, run `lsusb -d 2001:3323` to see whether Linux detects the adapter.
- **Check wireless region** – Run `iw reg get` to view current settings. Channels marked `no IR` cannot be used to start the hotspot. The app does not change your wireless region.
- **Permission denied** – Check `nmcli general permissions` in your local desktop session. Run the application without sudo.
- **Connection interrupted** – Check NetworkManager, dnsmasq availability and local IPv4 assignment. A route alone does not confirm internet connectivity.

## Update

Stop the hotspot and close the app. Download the new release and verify its SHA-256 checksum.

- **Debian package** · Repeat the APT command with the new filename. APT replaces the installed version and keeps your login entry. The package does not add a repository.
- **ZIP** · Remove the previous menu and login entries by running `python3 -B install.py --remove` in the old folder. Extract the new ZIP into an empty folder and set up the menu and autostart again if needed.

## Remove

Stop the hotspot and close the app.

**Debian package** · The first command removes the matching login entry for your account. The second removes the package from the computer.

```sh
quest-air-bridge --remove-autostart
sudo apt remove quest-air-bridge
```

APT leaves home folders untouched. A remaining login entry is inactive while the package is absent and can become active again after a reinstall. To remove it later, run `python3 -B install.py --remove-package-autostart` from the extracted ZIP folder. This leaves edited and unrelated entries intact.

**ZIP** · Run `python3 -B install.py --remove` in the original folder. Delete the folder only after its menu and login entries are gone. If the app reports an edited or unrelated menu entry, launch the app from the old folder, turn off autostart and check the menu entry.

**Reset preferences** · Turn off autostart and close the app first. To reset the language and last startup mode, delete `language` and `last-autostart-mode` from `$XDG_CONFIG_HOME/quest-air-bridge/` or, by default, `~/.config/quest-air-bridge/`.

## Technical notes

The app uses a volatile profile bound to its [NetworkManager D-Bus client](https://networkmanager.pages.freedesktop.org/NetworkManager/NetworkManager/gdbus-org.freedesktop.NetworkManager.html). The app itself writes no Wi-Fi passwords to files.

Run `python3 -B build_deb.py --output publish` in the `linux/` source directory to build the Debian package and print its SHA-256 checksum. The build uses only the Python 3.10+ standard library.

[AlanBacker's VR-AirBridge-Hotspot](https://github.com/AlanBacker/VR-AirBridge-Hotspot) served as a technical reference. The [original Windows installer](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) belongs to that project.

[MIT license](LICENSE)
