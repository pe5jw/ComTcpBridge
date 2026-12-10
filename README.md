# ComTcpBridge

A small Windows tray application that gives you a **virtual COM port** and connects it to a
**remote TCP address**. Any program that only knows how to talk to a COM port can then talk to a
device or service that is reachable over the network as a raw TCP stream.

```
 Windows program  <-->  COM23 (virtual)  <==>  ComTcpBridge  <-->  TCP  <-->  host:port
 (logger, terminal,     created with          (this app)                     (serial server,
  radio software...)    com0com                                               ESP32, ser2net...)
```

You configure it once, after that it only shows a status icon in the system tray. If the TCP
connection drops it reconnects by itself, and when you exit it removes the virtual COM ports again,
so your system is left exactly as it was before.

## What can you use it for?

Anything that has a serial interface on one side and a network socket on the other:

- **Remote radio / ham-radio stations** – use rig control (CAT), loggers or digital-mode software
  that only supports COM ports with a radio that sits behind a network serial server.
- **Serial-over-network devices** – ESP32/ESP8266 serial bridges, Tasmota's TCP serial bridge,
  `ser2net`, RS-232/RS-485-to-Ethernet adapters in raw TCP server mode, and similar.
- **Legacy Windows software** – old tools that insist on `COMx` but should talk to something over
  the LAN, a VPN or a tunnel.
- **Lab and automation work** – instruments, GPS receivers, PLCs, microcontroller consoles.
- **Testing** – point a program at a COM port and let it talk to a local TCP test server.

Several bridges can run at the same time, each with its own COM port and its own target.

## How it works

1. [com0com](https://sourceforge.net/projects/com0com/) can create *pairs* of linked virtual
   serial ports: whatever is written to one end comes out of the other end.
2. For every bridge you configure, ComTcpBridge asks com0com (through its `setupc.exe`) to create
   a pair. One end is renamed to the COM port you picked (for example `COM23`). Your program
   opens that port.
3. The other end (`\\.\CNCBn`) stays hidden. ComTcpBridge opens it itself and copies the bytes
   between it and a TCP connection to the address you configured, in both directions.
4. If the TCP connection fails or is closed, the COM port stays available (data sent while
   disconnected is discarded) and the app keeps retrying every few seconds.
5. On exit the app removes the pairs it created. If it was killed or crashed, the pairs are
   reused (or cleaned up) the next time it starts.

## Requirements

- Windows 10 or 11, 64-bit
- [com0com](https://sourceforge.net/projects/com0com/) installed (it must include `setupc.exe`,
  normally in `C:\Program Files (x86)\com0com`; see *Installation*)
- Administrator rights (creating and removing virtual COM ports requires them; the app asks for
  elevation when it starts)
- Developed and tested with com0com 3.0.0.0 (driver dated 2012-06-04, signed by "CyberCircuits") on
  Windows 11 22H2 (build 22621)
- To build: the [.NET 8 SDK](https://dotnet.microsoft.com/download). To run the default
  (framework-dependent) build: the .NET 8 Desktop Runtime

## Installation

### 1. Install com0com

Download com0com from its official SourceForge project (ComTcpBridge does not host or
redistribute it):

- Project page: <https://sourceforge.net/projects/com0com/>
- Homepage: <http://com0com.sourceforge.net/>
- Release 3.0.0.0 files: <https://sourceforge.net/projects/com0com/files/com0com/3.0.0.0/> – use
  the signed package `com0com-3.0.0.0-i386-and-x64-signed.zip` and follow the ReadMe that comes
  with it

com0com is a Windows kernel driver: it has to be installed once (administrator rights required)
and cannot be used "portably" from a folder. Be aware that the project is old and largely
unmaintained, and that its signed driver does not install on every current Windows 10/11 system
(see *Troubleshooting* below). Other community-signed builds exist; they are not endorsed by
this project, so check where they come from before installing any driver. ComTcpBridge does not
ship with, download or install com0com itself (see
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)).

ComTcpBridge checks for com0com every time it starts (default install folders, the list of
installed programs, and the folder stored in its settings). If it is missing, a window explains
what to do and offers:

- **Open download page** – opens the com0com project page in your browser
- **Run installer…** – pick the installer you downloaded; after confirmation ComTcpBridge starts
  it and checks again when it finishes (only run installers from a source you trust)
- **Select folder…** – point to an existing installation (the folder that contains `setupc.exe`)
- **Check again** / **Exit**

### 2. Get ComTcpBridge

**Download:** a ready-made `ComTcpBridge.exe` (with a SHA-256 checksum) is attached to each
[release](https://github.com/pe5jw/ComTcpBridge/releases). The exe is not code-signed, so Windows
SmartScreen may show a warning. It needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).

**Or build it yourself:**

```
git clone https://github.com/pe5jw/ComTcpBridge.git
cd ComTcpBridge
build.bat
```

or, equivalent:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

The result is `publish\ComTcpBridge.exe`. You can copy that single file wherever you like.

### 3. Run it

Start `ComTcpBridge.exe`. Windows will ask for administrator permission (UAC). A second instance
cannot be started; if the app is already running you will get a notice.

## Screenshots

<!-- Add screenshots to docs/images and uncomment:
![Tray menu](docs/images/tray-menu.png)
![Configuration window](docs/images/config.png)
-->

## Using the app

### First start

On the very first start, the configuration window opens by itself and asks for your first bridge:

| Field | Meaning |
| --- | --- |
| **COM port** | The virtual COM port to create, for example `COM23`. The first free port is suggested automatically; you can pick another free one from the list or type your own. Ports that are in use or reserved are refused. |
| **IP address / hostname** | The TCP server to connect to, e.g. `192.168.1.50` or `radio.example.org`. |
| **TCP port** | The port on that server, 1–65535. |

Confirm with **OK**. The app creates the virtual port pair, connects, and minimizes to the system
tray. Select `COM23` (or whatever you chose) in your other program.

If com0com is not found, the app shows the "com0com not found" window described above instead.

### Tray icon and menu

The tray icon shows the combined state of all enabled bridges:

| Icon colour | Meaning |
| --- | --- |
| Green | All enabled bridges are connected |
| Orange | Connecting / preparing |
| Red | At least one bridge has an error or lost its connection (it keeps retrying) |
| Grey | Nothing enabled or stopped |

Hover over the icon to see the status of each bridge. Right-click it for the menu:

- **Status lines** – one line per bridge, e.g. `COM23 ⇄ 192.168.1.50:4532 – Connected to …`
- **Configure…** (also: double-click the icon) – open the configuration window
- **Restart** – stop and restart all bridges
- **Open log** – open the log file
- **Exit** – stop all bridges, remove the virtual COM ports and quit

### Configuring bridges

Open **Configure…** to manage all bridges in a list:

- **Add…** – add a bridge (the next free COM port is suggested)
- **Edit…** (or double-click a row) – change COM port, host or TCP port
- **Delete** – remove a bridge and its virtual port pair
- **Checkbox** – enable or disable a bridge without deleting it (a disabled bridge has no virtual
  port)
- **Start automatically at logon** – creates a Windows Task Scheduler task that starts the app
  with the required privileges when you sign in, without a UAC prompt. Un-tick it to remove the
  task again.

When you press **OK**, all bridges are restarted with the new settings. Changing the COM port
of an existing bridge renames the virtual port; deleting or disabling one removes it.

### Connection behaviour

- ComTcpBridge is a TCP **client**: it connects to a server that is already listening.
- If the server is unreachable or the connection drops, the app retries every few seconds.
  TCP keep-alive is enabled, so half-dead connections are noticed.
- While there is no TCP connection, data written to the COM port is discarded.
- Data is passed through unchanged (raw bytes, `TCP_NODELAY` is on, so latency stays low).

## Files and configuration

Everything lives in `%AppData%\ComTcpBridge\`:

| File | Purpose |
| --- | --- |
| `config.json` | Your bridges and settings |
| `log.txt` | Diagnostic log (kept small; recreated when it exceeds ~512 KB) |

You normally never need to edit `config.json` by hand – use the configuration window. For
reference, a configuration with one bridge looks like this:

```json
{
  "Bridges": [
    {
      "Id": "972a243a-4689-4106-9bed-f6c2ad30b29e",
      "ComPort": "COM23",
      "Host": "192.168.1.50",
      "TcpPort": 4532,
      "Enabled": true,
      "PairIndex": 0
    }
  ],
  "Com0comDir": null
}
```

`PairIndex` is managed by the app (it remembers which com0com pair belongs to the bridge, so it
can clean up after a crash); leave it alone. `Com0comDir` is only set if you pointed the app to
a non-default com0com folder. Configurations from older single-bridge versions are migrated
automatically.

## Limitations

- **Raw byte stream only.** Baud rate, parity, stop bits and the modem-control lines (RTS, DTR,
  CTS, DSR…) set by your program are **not** forwarded; the TCP side receives plain bytes. This
  is fine for most serial-over-TCP servers, but it means features that rely on control lines
  (e.g. PTT or CW keying through RTS/DTR) will not work through the bridge. RFC 2217 is not
  supported.
- **No encryption or authentication.** Traffic is plain TCP. Use it only on trusted networks, or
  run it through a VPN or an SSH/TLS tunnel.
- **Windows only**, and it depends on the com0com driver and administrator rights.
- Client mode only; ComTcpBridge does not listen for incoming TCP connections.

## Troubleshooting

- **"com0com not found" window** – install com0com, or select the folder that contains `setupc.exe`.
- **Driver signature errors (e.g. "Code 52") or `setupc install` fails** – com0com is an old,
  largely unmaintained driver, and some users report that its signed 3.0 installer does not
  install on current Windows 10/11 systems (for example with Secure Boot enabled). Check the
  com0com project's bug tracker and mailing list for workarounds, or use an installation that
  already works on your machine. ComTcpBridge only uses whatever com0com installation exists; it
  cannot fix the driver itself.
- **A COM port is "already in use or reserved"** – choose another one; Windows may be holding
  the number for a USB device that is currently unplugged.
- **The port is created but nothing arrives** – check that the target host/port is reachable
  (the tray icon shows orange/red and the status text tells you why) and that your program is
  using the *virtual* COM port you configured.
- **Something else goes wrong** – open the log from the tray menu (**Open log**) or read
  `%AppData%\ComTcpBridge\log.txt`; every `setupc` call and every error is recorded there.

## Project layout

| File | Contents |
| --- | --- |
| `Program.cs` | Entry point, single-instance guard, global error logging |
| `TrayApp.cs` | Tray icon, menu, start-up/shutdown, orchestration of pairs and bridges |
| `ConfigForm.cs`, `BridgeForm.cs` | Configuration windows |
| `Bridge.cs` | The serial ⇄ TCP bridge with automatic reconnect |
| `Com0com.cs`, `Com0comMissingForm.cs` | com0com detection, wrapper around `setupc.exe`, free-COM-number detection, "com0com not found" window |
| `AutoStart.cs` | Start-at-logon through Task Scheduler |
| `Config.cs`, `Log.cs`, `Native.cs` | Settings, logging and Win32 interop |

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

ComTcpBridge is released under the [MIT License](LICENSE).

com0com is a separate project under its own license and is **not** part of this repository; see
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). This is an independent project and is not
affiliated with or endorsed by the com0com project or by Microsoft.

## Disclaimer

The software is provided "as is", without warranty of any kind. It installs and removes a kernel
driver–based virtual device through a third-party tool and runs with administrator rights; use it
at your own risk and test it before depending on it for anything important.
