using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Podbalk;

/// <summary>Een Windows-melding zonder geluid; de ballon van het pictogram bij de klok maakt altijd geluid.</summary>
static class Alert
{
    const string Id = "Podbalk";
    const string Key = @"Software\Classes\AppUserModelId\" + Id;

    /// <summary>Geeft false als Windows de melding niet aanneemt.</summary>
    public static bool Show(string title, string text)
    {
        try
        {
            Register();
            var xml = new XmlDocument();
            xml.LoadXml("<toast><visual><binding template=\"ToastGeneric\"><text/><text/></binding></visual><audio silent=\"true\"/></toast>");
            var lines = xml.GetElementsByTagName("text");
            lines[0].InnerText = title;
            lines[1].InnerText = text;
            // Een nieuwe melding vervangt de vorige, en na een uur zegt de stand niets meer.
            var toast = new ToastNotification(xml) { Tag = "batterij", ExpirationTime = DateTimeOffset.Now.AddHours(1) };
            ToastNotificationManager.CreateToastNotifier(Id).Show(toast);
            return true;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException) { return false; }
    }

    /// <summary>Hoeveel meldingen er in het berichtencentrum staan; voor de test in windows.yml.</summary>
    public static int Count() => ToastNotificationManager.History.GetHistory(Id).Count;

    /// <summary>Zonder installatie kent Windows de naam en het pictogram van Podbalk nog niet.</summary>
    static void Register()
    {
        var picture = Path.Combine(Storage.Folder, "podbalk.png");
        if (!File.Exists(picture))
        {
            Directory.CreateDirectory(Storage.Folder);
            using var stream = File.Create(picture);
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(App.Icon) } }.Save(stream);
        }
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        key.SetValue("DisplayName", "Podbalk");
        key.SetValue("IconUri", picture);
    }
}
