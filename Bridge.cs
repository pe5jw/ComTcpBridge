using System.Net.Sockets;
using Microsoft.Win32.SafeHandles;

namespace ComTcpBridge;

enum BridgeState { Idle, Connecting, Connected, Error }

/// <summary>
/// Connects the internal com0com endpoint (\\.\CNCBn) to a TCP server.
/// Bytes flow transparently in both directions. If TCP drops, the serial port stays open and the
/// bridge reconnects automatically.
/// </summary>
sealed class Bridge : IDisposable
{
    readonly string devicePath;
    readonly string host;
    readonly int tcpPort;
    readonly CancellationTokenSource cts = new();
    Task? portTask, tcpTask;

    volatile FileStream? port;
    volatile NetworkStream? net;

    public event Action<BridgeState, string>? StateChanged;

    public Bridge(string devicePath, string host, int tcpPort)
    {
        this.devicePath = devicePath;
        this.host = host;
        this.tcpPort = tcpPort;
    }

    public void Start()
    {
        portTask = Task.Run(() => PortLoop(cts.Token));
        tcpTask = Task.Run(() => TcpLoop(cts.Token));
    }

    void Report(BridgeState s, string text)
    {
        Log.Write($"[{s}] {text}");
        StateChanged?.Invoke(s, text);
    }

    // ---------- serial side ----------

    FileStream OpenPort()
    {
        var h = Native.CreateFile(devicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, 0, IntPtr.Zero,
            Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (h.IsInvalid)
        {
            var err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            h.Dispose();
            throw new IOException($"Opening {devicePath} failed (Win32 error {err})");
        }

        // Reads: return immediately with whatever is available, otherwise wait up to 200 ms for a byte (0 bytes = timeout).
        // Writes: at most 1 s, so we never hang if nobody has opened the COM side.
        var to = new Native.COMMTIMEOUTS
        {
            ReadIntervalTimeout = uint.MaxValue,
            ReadTotalTimeoutMultiplier = uint.MaxValue,
            ReadTotalTimeoutConstant = 200,
            WriteTotalTimeoutMultiplier = 0,
            WriteTotalTimeoutConstant = 1000,
        };
        if (!Native.SetCommTimeouts(h, ref to))
        {
            var err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            h.Dispose();
            throw new IOException($"SetCommTimeouts failed (Win32 error {err})");
        }
        return new FileStream(h, FileAccess.ReadWrite, 4096, isAsync: true);
    }

    async Task PortLoop(CancellationToken ct)
    {
        var buf = new byte[4096];
        while (!ct.IsCancellationRequested)
        {
            FileStream? fs = null;
            try
            {
                fs = OpenPort();
                port = fs;
                Log.Write("Internal port opened: " + devicePath);

                while (!ct.IsCancellationRequested)
                {
                    int n = await fs.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
                    if (n == 0) continue;                       // timeout, nothing received
                    var ns = net;
                    if (ns == null) continue;                   // not connected: discard data
                    try { await ns.WriteAsync(buf, 0, n, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception e)
                    {
                        Log.Write("TCP write failed: " + e.Message);
                        try { ns.Close(); } catch { }           // let TcpLoop reconnect
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Report(BridgeState.Error, "Serial port: " + e.Message);
            }
            finally
            {
                port = null;
                try { fs?.Dispose(); } catch { }
            }

            if (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(2000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
        }
    }

    // ---------- TCP side ----------

    async Task TcpLoop(CancellationToken ct)
    {
        var buf = new byte[4096];
        while (!ct.IsCancellationRequested)
        {
            Report(BridgeState.Connecting, $"Connecting to {host}:{tcpPort}…");
            using var client = new TcpClient { NoDelay = true };
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
                linked.CancelAfter(TimeSpan.FromSeconds(5));
                await client.ConnectAsync(host, tcpPort, linked.Token).ConfigureAwait(false);

                var s = client.Client;
                s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 10);
                s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
                s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                var why = e is OperationCanceledException ? "timeout" : e.Message;
                Report(BridgeState.Error, $"Cannot connect to {host}:{tcpPort} ({why}); retrying…");
                await Delay(3000, ct).ConfigureAwait(false);
                continue;
            }

            var ns = client.GetStream();
            net = ns;
            Report(BridgeState.Connected, $"Connected to {host}:{tcpPort}");

            try
            {
                while (!ct.IsCancellationRequested)
                {
                    int n = await ns.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
                    if (n == 0) { Log.Write("TCP: connection closed by server"); break; }

                    var fs = port;
                    if (fs == null) continue;                   // port temporarily unavailable
                    try { await fs.WriteAsync(buf, 0, n, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception e) { Log.Write("Writing to serial port failed: " + e.Message); }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Log.Write("TCP read: " + e.Message); }
            finally
            {
                net = null;
                try { ns.Dispose(); } catch { }
            }

            if (ct.IsCancellationRequested) break;
            Report(BridgeState.Error, $"Connection to {host}:{tcpPort} lost; recovering…");
            await Delay(2000, ct).ConfigureAwait(false);
        }
        Report(BridgeState.Idle, "Stopped");
    }

    static async Task Delay(int ms, CancellationToken ct)
    {
        try { await Task.Delay(ms, ct).ConfigureAwait(false); } catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        try { cts.Cancel(); } catch (Exception e) { Log.Write("Bridge.Cancel: " + e.Message); }
        bool done = false;
        try { done = Task.WaitAll(new[] { portTask, tcpTask }.Where(t => t != null).Cast<Task>().ToArray(), 4000); }
        catch (Exception e) { Log.Write("Bridge.Dispose: " + e.Message); }
        if (!done) Log.Write($"Bridge {devicePath}: stopping took longer than 4 s");
        cts.Dispose();
    }
}
