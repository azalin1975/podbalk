using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using Microsoft.Win32;

namespace Podbalk;

/// <summary>
/// Installeert en verwijdert de experimentele driver, die in Podbalk.exe zit. Podbalk start zichzelf daarvoor nog een keer,
/// als beheerder. Het zet nooit zelf een beveiliging uit: klopt de stand van Windows niet, dan verandert er niets.
/// </summary>
static class DriverSetup
{
    public const string InstallOption = "--driver-installeren", RemoveOption = "--driver-verwijderen";
    public const int Done = 0, Refused = 2, Restart = 3010;
    const int NoDevice = 259;   // pnputil: geen AirPods gekoppeld; Windows gebruikt de driver zodra die er wel zijn
    const string Prefix = "driver/", Inf = "podbalkaap.inf", Certificate = "podbalk-test.cer";
    const string Subject = "CN=Podbalk TEST";   // ook in windows.yml
    static readonly StoreName[] Stores = [StoreName.Root, StoreName.TrustedPublisher];

    public sealed record State(bool SecureBoot, bool TestMode, bool Installed)
    {
        public bool Ready => !SecureBoot && TestMode;
    }

    /// <summary>Een exe die zonder driver is gebouwd, of een pc met een ARM-processor, biedt hem niet aan.</summary>
    public static bool Available => RuntimeInformation.OSArchitecture == Architecture.X64
        && Resources().Any(name => name == Prefix + Inf);

    public static State Now() => new(SecureBoot(), TestMode(), Packages().Any());

    /// <summary>Vraagt om beheerdersrechten en geeft de uitkomst terug; null als de gebruiker ze niet gaf.</summary>
    public static async Task<int?> Run(string option)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, option) { UseShellExecute = true, Verb = "runas" })!;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return null; }
        catch (Win32Exception e) { return e.NativeErrorCode; }
    }

    /// <summary>Alleen in het exemplaar met beheerdersrechten.</summary>
    public static int Install()
    {
        if (!Available || !Now().Ready) return Refused;
        var folder = PrivateFolder();
        try
        {
            foreach (var name in Resources())
            {
                using var source = typeof(DriverSetup).Assembly.GetManifestResourceStream(name)!;
                using var target = File.Create(Path.Combine(folder.FullName, name[Prefix.Length..]));
                source.CopyTo(target);
            }
            var removed = Remove();
            if (removed is not (Done or Restart)) return removed;
            using (var certificate = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(folder.FullName, Certificate)))
                foreach (var name in Stores)
                {
                    using var store = new X509Store(name, StoreLocation.LocalMachine);
                    store.Open(OpenFlags.ReadWrite);
                    store.Add(certificate);
                }
            var added = Pnputil("/add-driver", Path.Combine(folder.FullName, Inf), "/install");
            if (added is Done or NoDevice) return removed;
            if (added != Restart) Remove();   // niets half achterlaten
            return added;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or Win32Exception)
        {
            RemoveCertificates();
            return Code(e);
        }
        finally { folder.Delete(recursive: true); }
    }

    /// <summary>Alleen in het exemplaar met beheerdersrechten. Verwijdert de driver en daarna het certificaat.</summary>
    public static int Remove()
    {
        try
        {
            var result = Done;
            foreach (var package in Packages().ToList())
            {
                var code = Pnputil("/delete-driver", package, "/uninstall", "/force");
                if (code == Restart) result = Restart;
                else if (code != Done) return code;
            }
            RemoveCertificates();
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or Win32Exception) { return Code(e); }
    }

    static int Code(Exception e) => e.HResult is 0 or Refused or Restart ? 1 : e.HResult;

    static void RemoveCertificates()
    {
        foreach (var name in Stores)
        {
            using var store = new X509Store(name, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            foreach (var certificate in store.Certificates.Where(c => c.Subject == Subject).ToList()) store.Remove(certificate);
        }
    }

    /// <summary>Alleen beheerders mogen erin schrijven, zodat niemand de bestanden tussendoor kan verwisselen.</summary>
    static DirectoryInfo PrivateFolder()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var folder = new DirectoryInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "Podbalk-" + Guid.NewGuid().ToString("N")));
        folder.Create(security);
        return folder;
    }

    /// <summary>De namen (oem12.inf) waaronder Windows onze driver bewaart. De uitvoer van pnputil is vertaald, dus lezen we de bestanden.</summary>
    static IEnumerable<string> Packages()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
        foreach (var file in Directory.EnumerateFiles(folder, "oem*.inf"))
        {
            bool ours;
            try { ours = File.ReadAllText(file).Contains("podbalkaap.sys", StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            if (ours) yield return Path.GetFileName(file);
        }
    }

    static int Pnputil(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe")) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    static IEnumerable<string> Resources() =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(name => name.StartsWith(Prefix));

    static bool SecureBoot() =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", 0) is 1;

    /// <summary>De stand waarin Windows nu draait; een net gewijzigde instelling telt pas na een herstart.</summary>
    static bool TestMode()
    {
        var information = new CodeIntegrity { Length = Marshal.SizeOf<CodeIntegrity>() };
        return NtQuerySystemInformation(103, ref information, information.Length, IntPtr.Zero) == 0 && (information.Options & 2) != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CodeIntegrity { public int Length, Options; }

    [DllImport("ntdll.dll")]
    static extern int NtQuerySystemInformation(int kind, ref CodeIntegrity information, int size, IntPtr returned);
}
