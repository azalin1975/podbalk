using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Podbalk.Core;

namespace Podbalk;

/// <summary>De laatste stand op schijf, en de instellingen in het register van de gebruiker.</summary>
static class Storage
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string SettingsKey = @"Software\Podbalk";
    const string BluetoothKey = @"SYSTEM\CurrentControlSet\Enum\BTHENUM";
    public const string BackgroundOption = "--achtergrond";
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Podbalk");
    static readonly string StateFile = Path.Combine(Folder, "state.json");
    static string Command => $"\"{Environment.ProcessPath}\" {BackgroundOption}";

    public static PodState Load()
    {
        try { return JsonSerializer.Deserialize<PodState>(File.ReadAllText(StateFile)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public static void Save(PodState state)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(StateFile + ".nieuw", JsonSerializer.Serialize(state));
            File.Move(StateFile + ".nieuw", StateFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* volgende keer beter */ }
    }

    static readonly string KeyFile = Path.Combine(Folder, "sleutel.dat");

    /// <summary>De sleutel van de AirPods, door Windows versleuteld voor deze gebruiker.</summary>
    public static PodKey? LoadKey()
    {
        try
        {
            return PodKey.Parse(Encoding.UTF8.GetString(
                ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
    }

    public static void SaveKey(string json)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser));
    }

    public static void DeleteKey() => File.Delete(KeyFile);

    public static bool Autostart
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("Podbalk") != null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Podbalk", Command); else key.DeleteValue("Podbalk", throwOnMissingValue: false);
        }
    }

    /// <summary>Pauzeren als je een oortje uitdoet; staat aan tot de gebruiker het uitzet, net als op Ubuntu.</summary>
    public static bool EarPause
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(SettingsKey); return key?.GetValue("EarPause") is not 0; }
        set { using var key = Registry.CurrentUser.CreateSubKey(SettingsKey); key.SetValue("EarPause", value ? 1 : 0); }
    }

    /// <summary>De melding bij een bijna lege batterij, met de grens per onderdeel.</summary>
    public static LowSettings Low
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            var result = new LowSettings(key?.GetValue("LowAlert") is not 0);
            foreach (var pod in LowSettings.Pods)
                if (key?.GetValue("Low_" + pod) is int limit && LowSettings.Choices.Contains(limit)) result = result.With(pod, limit);
            return result;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            key.SetValue("LowAlert", value.Enabled ? 1 : 0);
            foreach (var pod in LowSettings.Pods) key.SetValue("Low_" + pod, value.Limit(pod));
        }
    }

    /// <summary>Is het programma verplaatst, dan moet Windows voortaan de nieuwe plek starten.</summary>
    public static void RefreshAutostart()
    {
        if (Autostart) Autostart = true;
    }

    public static HashSet<int> PairedModels()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(BluetoothKey);
            return Core.PairedModels.Parse(key?.GetSubKeyNames() ?? []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    /// <summary>De nummers waaronder Windows de gekoppelde AirPods kent, met al hun onderdelen.</summary>
    public static HashSet<Guid> AirPodsContainers()
    {
        var result = new HashSet<Guid>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(BluetoothKey);
            foreach (var service in root?.GetSubKeyNames() ?? [])
            {
                if (Core.PairedModels.Parse([service]).Count == 0) continue;
                using var devices = root!.OpenSubKey(service);
                foreach (var name in devices?.GetSubKeyNames() ?? [])
                {
                    using var device = devices!.OpenSubKey(name);
                    if (Guid.TryParse(device?.GetValue("ContainerID") as string, out var container)) result.Add(container);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return result;
    }
}
