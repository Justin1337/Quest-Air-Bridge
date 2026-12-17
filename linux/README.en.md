# Quest Air Bridge for Linux

[Deutsch](README.md) · [Quest Air Bridge on GitHub](https://github.com/Justin1337/Quest-Air-Bridge)

Use the D-Link DWA-F18 to connect a PC and a headset over dedicated 5 GHz Wi-Fi. Streaming requires a compatible application on both devices. Choose **EN** in the top bar to switch from German to English.

![Main window with sample data](images/linux-en.png)

## Requirements

- A Linux desktop with Python 3.10 or later, GTK 3 and NetworkManager. The interface was tested on Ubuntu 26.04.1.
- A DWA-F18 with USB ID `2001:3323`, an AP-capable driver and matching firmware. USB 2 is accepted. A fast direct connection is preferable.
- A free adapter. Use Ethernet or another Wi-Fi adapter for the PC's internet connection. Starting the hotspot shares any available internet connection through NetworkManager.
- Permission to use at least one of the 5 GHz channels 36, 40, 44 or 48 at your location. The application respects the channels allowed by Linux.

## Install on Ubuntu and Debian

### Recommended Debian package

Download the [Debian package](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/quest-air-bridge_0.6.0_all.deb). Open a terminal in your download folder and calculate its checksum.

```sh
sha256sum quest-air-bridge_0.6.0_all.deb
```

Compare the result with the line for the `.deb` file in [SHA256SUMS.txt](https://github.com/Justin1337/Quest-Air-Bridge/releases/download/v0.6.0/SHA256SUMS.txt). Install only if the values match.

```sh
sudo apt install ./quest-air-bridge_0.6.0_all.deb
```

APT downloads missing dependencies from your distribution's repositories. Open **Quest Air Bridge** from your application menu or run `quest-air-bridge` in a terminal as a regular user. Check the installed version with `quest-air-bridge --version`. The package recommends `python3-qrcode` for the optional Wi-Fi QR code.

**Switching from the ZIP** · Close the app and run `python3 -B install.py --remove` in the old folder to avoid duplicate menu entries. The Debian package preserves existing ZIP login entries. Set up autostart in the installed application after switching. Both versions share the language preference and remember the last startup mode.

### Portable ZIP

1. Extract the complete ZIP into a permanent folder.
2. Open a terminal there and run `sh start.sh` as a regular user.
3. Optionally run `python3 -B install.py` to add the application to your desktop's app menu. The shortcut points to the extracted folder.

Check the version with `sh start.sh --version`. Install missing dependencies from your distribution's repositories. Only the Wi-Fi QR feature requires `python3-qrcode`.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 gir1.2-gdkpixbuf-2.0 librsvg2-common iw iproute2 network-manager wpasupplicant dnsmasq-base python3-qrcode
```

If the wireless interface is missing, check for kernel and firmware updates from your distribution. The tested Ubuntu system used the `rtw89_8852au` module. Neither download includes a driver.

### Update

Stop the hotspot and close the app. Download the new release and verify its SHA-256 checksum.

- **Debian package** · Repeat the APT command with the new filename. APT replaces the installed version and keeps your login entry. The package does not add a repository.
- **ZIP** · Remove the previous menu and login entries by running `python3 -B install.py --remove` in the old folder. Extract the new ZIP into an empty folder and set up the menu and autostart again if needed.

## Connect your headset

1. Plug in the adapter and select **Refresh**. If your PC depends on the DWA-F18 for internet access, connect through a different adapter first.
2. Check the network name and use the generated password or choose your own. Select **Start**. Local permissions may require confirmation.
3. Wait for **Air Bridge active**. The green Wi-Fi icon confirms that the application has verified its own 5 GHz access point and a local IPv4 address on the PC.
4. Choose the network on your Quest, enter the password and check the headset's IP address. Then open your streaming app.
5. **Stop** ends the current session. Closing the app also releases any performance profile it requested.

Select **Show password** to read the password. Press **Esc** to hide it immediately. The app also hides it when you copy it, open the menu, switch windows or languages, or leave the password unchanged for 60 seconds. While the hotspot is running you can select the network name and the visible password. Stop the hotspot to edit them.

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

- **Air Bridge not found** – Check USB assignment. A virtual machine and the host cannot use the same physical adapter simultaneously.
- **Check wireless region** – Run `iw reg get` to view current settings. Channels marked `no IR` cannot be used to start the hotspot. The app does not change your wireless region.
- **Permission denied** – Check `nmcli general permissions` in your local desktop session. Run the application without sudo.
- **Connection interrupted** – Check NetworkManager, dnsmasq availability and local IPv4 assignment. A route alone does not confirm internet connectivity.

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

Run `python3 -B -m unittest -q` in the `linux/` source directory to run the tests. Use `python3 -B build_deb.py --output publish` to build the Debian package and print its SHA-256 checksum. The build uses only the Python 3.10+ standard library.

[AlanBacker's VR-AirBridge-Hotspot](https://github.com/AlanBacker/VR-AirBridge-Hotspot) served as a technical reference. The [original Windows installer](https://github.com/AlanBacker/VR-AirBridge-Hotspot/releases/tag/v1.0.4) belongs to that project.

[MIT license](LICENSE)
