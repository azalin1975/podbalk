using System.IO;
using System.Runtime.InteropServices;
using Windows.Devices.Enumeration;
using Windows.Media.Control;
using Windows.Media.Devices;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Podbalk;

/// <summary>Bedient de spelers die Windows kent: dezelfde als bij de mediatoetsen.</summary>
sealed class Media
{
    const string Container = "System.Devices.ContainerId";
    List<Session> paused = [];

    /// <summary>Speelt er iets, en gaat het geluid naar de AirPods? Anders luistert iemand via de luidsprekers.</summary>
    public static Task<bool> PlayingOnAirPods() => Try(async () => (await Playing()).Count > 0 && await OnAirPods());

    public static Task<bool> OnAirPodsNow() => Try(OnAirPods);

    /// <summary>Geeft terug of er echt iets is gepauzeerd.</summary>
    public Task<bool> Pause() => Try(async () =>
    {
        if (!await OnAirPods()) return false;
        var stopped = new List<Session>();
        foreach (var session in await Playing())
            if (await session.TryPauseAsync()) stopped.Add(session);
        if (stopped.Count == 0) return false;
        paused = stopped;
        return true;
    });

    /// <summary>Geeft terug of het hervatten klaar is; zolang de AirPods nog niet verbonden zijn, is dat niet zo.</summary>
    public Task<bool> Resume() => Try(async () =>
    {
        if (!await OnAirPods()) return false;
        var sessions = paused;
        paused = [];
        foreach (var session in sessions) await session.TryPlayAsync();
        return true;
    });

    static async Task<List<Session>> Playing() => [.. (await SessionManager.RequestAsync()).GetSessions().Where(session =>
        session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)];

    /// <summary>Windows geeft de geluidsuitgang en het Bluetooth-apparaat van dezelfde AirPods één gezamenlijk nummer.</summary>
    static async Task<bool> OnAirPods()
    {
        var id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
        if (string.IsNullOrEmpty(id)) return false;
        var device = await DeviceInformation.CreateFromIdAsync(id, [Container]);
        return device.Properties.TryGetValue(Container, out var value) && value is Guid container
            && Storage.AirPodsContainers().Contains(container);
    }

    /// <summary>Een speler of uitgang kan net verdwijnen; dan doen we niets.</summary>
    static async Task<bool> Try(Func<Task<bool>> action)
    {
        try { return await action(); }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException or
            ArgumentException or IOException) { return false; }
    }
}
