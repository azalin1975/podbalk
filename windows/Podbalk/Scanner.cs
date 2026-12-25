using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Podbalk.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Radios;

namespace Podbalk;

enum BluetoothStatus { On, Off, Missing }

/// <summary>
/// Luistert naar het signaal van de AirPods. Met het venster open continu; op de achtergrond een paar seconden
/// per halve minuut, zodat Bluetooth-geluid er geen last van heeft.
/// </summary>
sealed class Scanner
{
    static readonly TimeSpan Listen = TimeSpan.FromSeconds(8), Period = TimeSpan.FromSeconds(30);
    readonly BluetoothLEAdvertisementWatcher watcher = new() { ScanningMode = BluetoothLEScanningMode.Passive };
    readonly SignalPicker picker = new();
    readonly SemaphoreSlim wake = new(0, 1);
    volatile bool continuous;
    volatile IReadOnlySet<int> paired = new HashSet<int>();
    BluetoothStatus? status;
    volatile PodKey? key;

    /// <summary>Hiermee herkent Podbalk de eigen AirPods en leest hij de batterij per 1%.</summary>
    public PodKey? Key { set => key = value; }

    /// <summary>Beide komen niet op de draad van het venster binnen.</summary>
    public event Action<ProximityPacket, int>? Received;
    public event Action<BluetoothStatus>? StatusChanged;

    public bool Continuous
    {
        set
        {
            continuous = value;
            if (value && wake.CurrentCount == 0) wake.Release();
        }
    }

    public Scanner() => watcher.Received += (_, args) =>
    {
        foreach (var section in args.Advertisement.ManufacturerData)
        {
            if (section.CompanyId != ProximityPacket.Apple) continue;
            var data = section.Data.ToArray();
            if (ProximityPacket.Parse(data) is not { } packet) continue;
            var known = key;
            var own = known?.Owns(args.BluetoothAddress) == true;
            if (own) packet = known!.Refine(packet, data);
            else if (!paired.Accepts(packet.Model)) continue;
            int rssi = args.RawSignalStrengthInDBm;
            bool accepted;
            lock (picker) accepted = picker.Accept(rssi, DateTimeOffset.UtcNow, own);
            if (accepted) Received?.Invoke(packet, rssi);
        }
    };

    public async Task Run()
    {
        while (true)
        {
            var current = await Status();
            if (current != status) StatusChanged?.Invoke((status = current).Value);
            if (current == BluetoothStatus.On)
            {
                paired = Storage.PairedModels();
                Try(() =>
                {
                    if (watcher.Status is not (BluetoothLEAdvertisementWatcherStatus.Started or
                        BluetoothLEAdvertisementWatcherStatus.Stopping)) watcher.Start();
                });
                await Task.Delay(Listen);
                if (continuous) continue;
                Try(watcher.Stop);
                await wake.WaitAsync(Period - Listen);
            }
            else await wake.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    static async Task<BluetoothStatus> Status()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter is not { IsLowEnergySupported: true }) return BluetoothStatus.Missing;
            var radio = await adapter.GetRadioAsync();
            return radio?.State == RadioState.On ? BluetoothStatus.On : BluetoothStatus.Off;
        }
        // Zonder Bluetooth-dienst of adapter geeft Windows een fout in plaats van een leeg antwoord.
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException or
            System.IO.FileNotFoundException) { return BluetoothStatus.Missing; }
    }

    /// <summary>Bluetooth kan net tussen controle en aanroep wegvallen; de volgende ronde probeert het opnieuw.</summary>
    static void Try(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is COMException or InvalidOperationException) { }
    }
}
