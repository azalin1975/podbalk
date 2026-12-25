using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Podbalk.Core;

namespace Podbalk;

/// <summary>De laatste stand op schijf, en de instellingen in het register van de gebruiker.</summary>
static class Storage
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string BluetoothKey = @"SYSTEM\CurrentControlSet\Enum\BTHENUM";
    public const string BackgroundOption = "--achtergrond";
    static readonly string Folder =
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

    public static bool Autostart
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("Podbalk") != null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Podbalk", Command); else key.DeleteValue("Podbalk", throwOnMissingValue: false);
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
}
