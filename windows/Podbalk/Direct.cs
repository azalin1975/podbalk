using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;
using Podbalk.Core;
using Windows.Devices.Bluetooth;

namespace Podbalk;

/// <summary>
/// De rechtstreekse verbinding met de AirPods, via de Podbalk-driver. Zonder die driver doet deze klasse niets.
/// Verbindt alleen als de AirPods al met deze computer verbonden zijn, zodat ze niet van de telefoon worden gehaald.
/// </summary>
sealed class Direct
{
    static readonly Guid Interface = new("6f0b2b0e-6c0a-4c55-9e0d-5a3b5c1f7a41");   // ook in podbalkaap.c
    readonly Channel<AapCommand> commands = Channel.CreateBounded<AapCommand>(
        new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropOldest });
    readonly object gate = new();
    DirectState state = new();
    readonly ManualResetEventSlim allowed = new(true), released = new(true);
    volatile Pipe? open;

    /// <summary>Beide komen niet op de draad van het venster binnen.</summary>
    public event Action<DirectState>? Changed;
    public event Action<AapEvent>? Received;

    public void Send(AapCommand command) => commands.Writer.TryWrite(command);

    public void Start() => new Thread(Run) { IsBackground = true, Name = "AirPods" }.Start();

    /// <summary>Laat de driver los en wacht tot dat gebeurd is, zodat Windows hem kan vervangen of verwijderen.</summary>
    public void Pause()
    {
        allowed.Reset();
        // Het lezen kan net opnieuw beginnen, dus vaker afbreken tot de verbinding echt dicht is.
        for (var i = 0; i < 100 && !released.Wait(100); i++) open?.Cancel();
    }

    public void Resume() => allowed.Set();

    void Set(Func<DirectState, DirectState> change)
    {
        DirectState now;
        lock (gate)
        {
            now = change(state);
            if (now == state) return;
            state = now;
        }
        Changed?.Invoke(now);
    }

    void Run()
    {
        var failures = 0;
        while (true)
        {
            allowed.Wait();
            var parts = Parts();
            var part = parts.FirstOrDefault(Connected);
            if (part == null)
            {
                failures = 0;
                Set(_ => new(parts.Count == 0 ? DirectStatus.NoDriver : DirectStatus.Idle));
                Thread.Sleep(parts.Count == 0 ? 10_000 : 3_000);
                continue;
            }
            if (failures == 0) Set(_ => new(DirectStatus.Connecting));
            try
            {
                released.Reset();
                if (!allowed.IsSet) continue;
                using var pipe = new Pipe(part);
                open = pipe;
                failures = 0;
                Talk(pipe);
            }
            catch (IOException e)
            {
                failures++;
                Set(_ => new(allowed.IsSet ? DirectStatus.Failed : DirectStatus.Idle, e.Message));
            }
            catch (UnauthorizedAccessException)
            {
                failures++;
                Set(_ => new(DirectStatus.Denied));
            }
            finally
            {
                open = null;
                released.Set();
            }
            Thread.Sleep(TimeSpan.FromSeconds(Math.Min(60, 1 << Math.Min(failures, 6))));
        }
    }

    void Talk(Pipe pipe)
    {
        var buffer = new byte[4096];
        pipe.Write(Aap.Handshake);
        pipe.Read(buffer, 5_000);   // wacht op de bevestiging voordat we meer sturen
        pipe.Write(Aap.Features);
        pipe.Write(Aap.Notifications);
        while (commands.Reader.TryRead(out _)) { }   // oude opdrachten niet alsnog uitvoeren
        Set(_ => new(DirectStatus.Connected));
        using var stop = new CancellationTokenSource();
        var sender = Task.Run(async () =>
        {
            try
            {
                await foreach (var command in commands.Reader.ReadAllAsync(stop.Token))
                {
                    pipe.Write(command.Packet);
                    Set(now => now.Sent(command));
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }   // de leeslus merkt de breuk ook
        });
        try
        {
            while (true)
            {
                var length = pipe.Read(buffer, Timeout.Infinite);
                if (Aap.Parse(buffer.AsSpan(0, length)) is not { } message) continue;
                Set(now => now.Handle(message));
                Received?.Invoke(message);
            }
        }
        finally
        {
            stop.Cancel();
            sender.Wait();
        }
    }

    static bool Connected(string part)
    {
        if (Aap.Address(part) is not { } address) return false;
        try
        {
            using var device = BluetoothDevice.FromBluetoothAddressAsync(address).AsTask().GetAwaiter().GetResult();
            return device?.ConnectionStatus == BluetoothConnectionStatus.Connected;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>De onderdelen waar de driver bij hoort; voor elke gekoppelde AirPods één.</summary>
    static List<string> Parts()
    {
        var kind = Interface;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (CM_Get_Device_Interface_List_SizeW(out var size, ref kind, null, 0) != 0) return [];
            var buffer = new char[size];
            var result = CM_Get_Device_Interface_ListW(ref kind, null, buffer, size, 0);
            if (result == 0) return [.. new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)];
            if (result != BufferTooSmall) return [];   // anders kwam er net een apparaat bij
        }
        return [];
    }

    /// <summary>Lezen en schrijven tegelijk op één handle, per pakket.</summary>
    sealed class Pipe : IDisposable
    {
        readonly SafeFileHandle handle;

        public Pipe(string part)
        {
            handle = CreateFileW(part, 0xC0000000, 0, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);   // lezen en schrijven, bestaand, overlapped
            if (!handle.IsInvalid) return;
            var error = Marshal.GetLastPInvokeError();
            // De driver laat alleen Podbalk in Program Files binnen.
            throw error == AccessDenied ? new UnauthorizedAccessException() : Error(error);
        }

        public int Read(byte[] buffer, int timeout) => Transfer(buffer, timeout, ReadFile);
        public void Write(byte[] packet) => Transfer(packet, 5_000, WriteFile);

        delegate bool Operation(SafeFileHandle handle, IntPtr buffer, int size, IntPtr done, IntPtr overlapped);

        int Transfer(byte[] data, int timeout, Operation operation)
        {
            using var ready = new ManualResetEvent(false);
            var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
            var overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
            try
            {
                Marshal.StructureToPtr(new NativeOverlapped { EventHandle = ready.SafeWaitHandle.DangerousGetHandle() }, overlapped, false);
                if (!operation(handle, pinned.AddrOfPinnedObject(), data.Length, IntPtr.Zero, overlapped)
                    && Marshal.GetLastPInvokeError() is var error and not IoPending) throw Error(error);
                if (!ready.WaitOne(timeout)) CancelIoEx(handle, overlapped);
                // Wacht ook na annuleren op het einde, want tot dan gebruikt Windows het geheugen.
                if (!GetOverlappedResult(handle, overlapped, out var count, true)) throw Error(Marshal.GetLastPInvokeError());
                return count;
            }
            finally
            {
                Marshal.FreeHGlobal(overlapped);
                pinned.Free();
            }
        }

        static IOException Error(int code) => new(new Win32Exception(code).Message);
        public void Cancel()
        {
            try { CancelIoEx(handle, IntPtr.Zero); }
            catch (ObjectDisposedException) { }   // net gesloten: dat was de bedoeling
        }
        public void Dispose() => handle.Dispose();
    }

    const int BufferTooSmall = 0x1A, IoPending = 997, AccessDenied = 5;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out int size, ref Guid kind, string? device, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid kind, string? device, [Out] char[] buffer, int size, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, int share, IntPtr security, int mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, int size, IntPtr done, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle handle, IntPtr buffer, int size, IntPtr done, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResult(SafeFileHandle handle, IntPtr overlapped, out int count, bool wait);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);
}
