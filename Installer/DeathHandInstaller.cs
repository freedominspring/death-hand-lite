using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace DeathHandSetup
{
    public sealed class InstalledFile { public string Path; public string Sha256; }
    public sealed class InstallRecord { public string Product; public string Version; public List<InstalledFile> Files = new List<InstalledFile>(); }
    public sealed class PayloadRecord { public string Version; public string ClientPackage; public string ClientSha256; public string SourceManifest; public string SourceManifestSha256; }
    public sealed class SourceFile { public string Path; public string Sha256; public long Length; public string PayloadPath; public string ClientPath; public string UpstreamKind; }
    public sealed class SourceRecord { public int Schema; public string Product; public string Version; public List<SourceFile> Files; }
    internal enum InstallAction { Auto, Upgrade, Reinstall, NewCopy, Uninstall }
    internal sealed class ExistingInstall
    {
        internal string Root, Version;
        public override string ToString() { return Version + "  -  " + Root; }
    }

    internal sealed class DiskSpace
    {
        internal string Volume;
        internal long AvailableBytes;
        internal bool IdentityUncertain;
    }

    internal static class Setup
    {
#if LITE
        internal const string Edition = "Lite", Product = "Death Hand Lite", ClientExe = "DeathHandLite.exe";
        internal static readonly bool IncludesServer = false;
        private const string RegistrationName = "MelodiumHouse.DeathHand.Lite";
#elif NATIVE
        internal const string Edition = "Native", Product = "Death Hand Native", ClientExe = "DeadSignalNative.exe";
        internal static readonly bool IncludesServer = false;
        private const string RegistrationName = "MelodiumHouse.DeathHand.Native";
#else
        internal const string Edition = "Local", Product = "Death Hand Local", ClientExe = "DeadSignalLocal.exe";
        internal static readonly bool IncludesServer = true;
        private const string RegistrationName = "MelodiumHouse.DeathHand.Local";
#endif
        internal static string ClientSymbols { get { return Path.ChangeExtension(ClientExe, ".pdb"); } }
        private static string ClientIcon(string root)
        {
#if LITE
            string badge = Path.Combine(root, "Client", "assets", "death_hand_lite.ico");
            if (File.Exists(badge)) return badge;
#endif
            return Path.Combine(root, "Client", "assets", "dead_signal.ico");
        }
        private static string registrationBase = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        private static string programsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        private static string desktopFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        internal const int InstallerRevision = 4;
        internal static string Version { get { return ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
            Assembly.GetExecutingAssembly(), typeof(AssemblyInformationalVersionAttribute))).InformationalVersion; } }
        internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        static Setup()
        {
            // .NET's extended-path I/O, without changing the machine-wide Windows policy.
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool silent = args.Contains("--silent"), shortcuts = !args.Contains("--no-shortcuts");
            string target = DefaultRoot;
            int option = Array.IndexOf(args, "--install-dir");
            if (option >= 0 && option + 1 < args.Length) target = args[option + 1];
            try {
                if (args.Contains("--selftest")) { SelfTest(); return 0; }
                int preview = Array.IndexOf(args, "--preview");
                if (preview >= 0 && preview + 1 < args.Length) {
                    using (var form = new SetupForm(target)) {
                        form.Show(); Application.DoEvents();
                        using (var bitmap = new Bitmap(form.Width, form.Height)) {
                            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                            bitmap.Save(args[preview + 1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        form.Close();
                    }
                    return 0;
                }
#if UNINSTALLER
                target = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!silent && MessageBox.Show("Uninstall " + Product + "? Saved data and personally edited source will be kept.",
                    Product, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
                Uninstall(target, shortcuts); return 0;
#else
                if (!Environment.Is64BitOperatingSystem) throw new InvalidOperationException("Death Hand requires 64-bit Windows 10 or Windows 11.");
                if (silent) {
                    int sourceIndex = Array.IndexOf(args, "--source-dir");
                    string sourceDirectory = sourceIndex < 0 ? DefaultSourceRoot(target) : sourceIndex + 1 < args.Length ? args[sourceIndex + 1] : "";
                    if (args.Contains("--source-only")) { ExtractSource(sourceDirectory, delegate { }, delegate { return false; }); return 0; }
                    int actionIndex = Array.IndexOf(args, "--action");
                    InstallAction action = actionIndex < 0 ? InstallAction.Auto : ParseAction(actionIndex + 1 < args.Length ? args[actionIndex + 1] : "");
                    if (action == InstallAction.Uninstall) { ValidateAction(target, action, DiscoverInstallations(target)); Uninstall(target, shortcuts); }
                    else Install(target, args.Contains("--include-source"), shortcuts, delegate { }, delegate { return false; }, action, null, null, sourceDirectory);
                }
                else using (var form = new SetupForm(target)) Application.Run(form);
                return 0;
#endif
            } catch (Exception error) {
                Console.Error.WriteLine(error.Message);
                if (!silent) MessageBox.Show(error.Message, "Death Hand setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        internal static string DefaultRoot
        {
            get
            {
#if LITE
                try { if (new DriveInfo(@"D:\").IsReady) return @"D:\Games\Death Hand Lite"; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
#else
                return @"D:\Games\Death Hand Lite";
#endif
            }
        }

        private static Stream OpenBundledPayload()
        {
            return File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "lite-payload.zip"));
        }
        internal static string DefaultSourceRoot(string gameRoot) { return Path.GetFullPath(gameRoot).TrimEnd('\\') + " Source v" + Version; }

        internal static string InstallId(string root)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(
                Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant()))).Replace("-", "").ToLowerInvariant();
        }

        internal static InstallAction ParseAction(string value)
        {
            switch (value) {
                case "auto": return InstallAction.Auto;
                case "upgrade": return InstallAction.Upgrade;
                case "reinstall": return InstallAction.Reinstall;
                case "new-copy": return InstallAction.NewCopy;
                case "uninstall": return InstallAction.Uninstall;
                default: throw new ArgumentException("Unknown setup action. Use upgrade, reinstall, new-copy or uninstall.");
            }
        }

        internal static InstallRecord ReadInstallRecord(string root)
        {
            string path = Path.Combine(Path.GetFullPath(root), "install_manifest.json");
            for (string part = path; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                if ((File.Exists(part) || Directory.Exists(part)) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked installation metadata is not supported: " + part);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new IOException("Install manifest is too large.");
            InstallRecord record;
            try { record = Json.Deserialize<InstallRecord>(File.ReadAllText(path)); }
            catch (ArgumentException error) { throw new IOException("Invalid install manifest.", error); }
            catch (InvalidOperationException error) { throw new IOException("Invalid install manifest.", error); }
            System.Version parsed;
            if (record == null || record.Product != Product || record.Files == null || !System.Version.TryParse(record.Version, out parsed))
                throw new IOException("This folder belongs to a different product or has an invalid install manifest.");
            return record;
        }

        internal static ExistingInstall FindInstallation(string directory)
        {
            string root = Path.GetFullPath(directory).TrimEnd('\\');
            InstallRecord record = ReadInstallRecord(root);
            if (record == null) return null;
            System.Version newest = new System.Version(record.Version);
            // A client may have updated since Setup last wrote its manifest. Do not downgrade it.
            foreach (string role in new[] { "Client", "Server" }) {
                string path = Path.Combine(root, role, "VERSION.txt");
                if (!File.Exists(path) || new FileInfo(path).Length > 4096) continue;
                var match = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path), @"(?m)^Version:\s*([0-9]+(?:\.[0-9]+)+)\s*$");
                System.Version value;
                if (match.Success && System.Version.TryParse(match.Groups[1].Value, out value) && value > newest) newest = value;
            }
            return new ExistingInstall { Root = root, Version = newest.ToString() };
        }

        internal static List<ExistingInstall> DiscoverInstallations(string requested)
        {
            var paths = new List<string> { requested, DefaultRoot };
            using (RegistryKey uninstall = Registry.CurrentUser.OpenSubKey(registrationBase)) {
                if (uninstall != null) foreach (string name in uninstall.GetSubKeyNames().Where(n =>
                    n == RegistrationName || System.Text.RegularExpressions.Regex.IsMatch(n, "^" + System.Text.RegularExpressions.Regex.Escape(RegistrationName) + @"\.[0-9a-f]{64}$"))) {
                    using (RegistryKey key = uninstall.OpenSubKey(name)) {
                        string location = key == null ? null : key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(location)) paths.Add(location);
                    }
                }
            }
            var result = new List<ExistingInstall>();
            foreach (string path in paths) {
                try {
                    ExistingInstall value = FindInstallation(path);
                    if (value != null && !result.Any(i => SameRoot(i.Root, value.Root))) result.Add(value);
                } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            }
            return result.OrderByDescending(i => new System.Version(i.Version)).ThenBy(i => i.Root).ToList();
        }

        internal static bool SameRoot(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static bool OverlapsRoot(string a, string b)
        {
            a = Path.GetFullPath(a).TrimEnd('\\'); b = Path.GetFullPath(b).TrimEnd('\\');
            return SameRoot(a, b) || a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase) || b.StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase);
        }

        internal static string SuggestCopyRoot(string existing)
        {
            string basis = Path.GetFullPath(existing).TrimEnd('\\') + " - Copy";
            string target = basis;
            for (int suffix = 2; Directory.Exists(target) || File.Exists(target); suffix++) target = basis + " " + suffix;
            return target;
        }

        internal static InstallAction ValidateAction(string root, InstallAction action, IEnumerable<ExistingInstall> known)
        {
            ExistingInstall previous = FindInstallation(root);
            if (action == InstallAction.Uninstall) {
                if (previous == null) throw new IOException("Uninstall requires an existing " + Product + " installation.");
                return action;
            }
            if (previous != null && new System.Version(previous.Version) > new System.Version(Version))
                throw new IOException("This installation is newer than Setup " + Version + ". Use a newer Setup or install a separate copy; no downgrade is allowed.");
            if (action == InstallAction.Auto) action = previous == null ? InstallAction.NewCopy :
                new System.Version(previous.Version) < new System.Version(Version) ? InstallAction.Upgrade : InstallAction.Reinstall;
            if (action == InstallAction.Upgrade && (previous == null || new System.Version(previous.Version) >= new System.Version(Version)))
                throw new IOException("Upgrade requires an older managed installation. Choose Reinstall for the same version or a new folder for another copy.");
            if (action == InstallAction.Reinstall && previous == null)
                throw new IOException("Reinstall requires an existing " + Product + " installation.");
            if (action == InstallAction.NewCopy) {
                if (previous != null || (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()))
                    throw new IOException("A separate copy needs an empty folder. The existing installation was not changed.");
                if (known.Any(i => OverlapsRoot(root, i.Root)))
                    throw new IOException("A separate copy cannot be inside, contain, or overwrite another installation. Choose a different sibling folder.");
                for (string parent = Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('\\')); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                    if (File.Exists(Path.Combine(parent, "install_manifest.json")))
                        throw new IOException("A separate copy cannot be nested inside an existing installation, including an unregistered copy.");
            }
            return action;
        }

        internal static bool SafePath(string value)
        {
            if (!SafeRelativePath(value)) return false;
            string[] parts = value.Split('/');
            if (parts.Any(p => p.Equals("RustProfiles", StringComparison.OrdinalIgnoreCase))) return false;
            if (parts.Any(p => p.Equals("data", StringComparison.OrdinalIgnoreCase) || p.Equals("history", StringComparison.OrdinalIgnoreCase)
                || p.Equals("backups", StringComparison.OrdinalIgnoreCase) || p.StartsWith(".env", StringComparison.OrdinalIgnoreCase))) return false;
            string root = parts[0];
            if (!IncludesServer && (root.Equals("Server", StringComparison.OrdinalIgnoreCase) || (root == "Source" && parts.Any(p => p.Equals("Server", StringComparison.OrdinalIgnoreCase))))) return false;
            if (parts.Any(p => p.Equals(IncludesServer ? "DeadSignalNative.exe" : "DeadSignalLocal.exe", StringComparison.OrdinalIgnoreCase))) return false;
            return root == "Client" || root == "Server" || root == "Source" || root == "Docs"
                || (parts.Length == 1 && (root == "README_FIRST.txt" || root == "CREDITS.txt" || root == "THIRD_PARTY_NOTICES.txt" || root == "LICENSE.txt"
                    || root == "Uninstall.exe" || root == "INSTALL_VERSION.txt"));
        }

        internal static bool SafeRelativePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Contains('\\') || value.Contains(':') || value.StartsWith("/")) return false;
            string[] parts = value.Split('/');
            if (parts.Any(p => p.Length == 0 || p == "." || p == ".." || p.EndsWith(".") || p.EndsWith(" "))) return false;
            if (parts.Any(p => p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return false;
            if (parts.Any(p => System.Text.RegularExpressions.Regex.IsMatch(p.Split('.')[0], @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))) return false;
            return true;
        }

        internal static string Resolve(string root, string relative)
        {
            if (!SafePath(relative)) throw new InvalidDataException("Unsafe package path: " + relative);
            string result = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!result.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Path escaped installation.");
            for (string path = result; !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path)) {
                if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked installation paths are not supported: " + path);
            }
            return result;
        }

        internal static string Hash(string file)
        {
            using (var stream = File.OpenRead(ExtendedIoPath(file))) using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static string ExtendedIoPath(string path)
        {
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            string full = Path.GetFullPath(path);
            return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool GetDiskFreeSpaceEx(string directory, out ulong available, out ulong total, out ulong free);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumePathName(string path, System.Text.StringBuilder volume, uint size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeNameForVolumeMountPoint(string path, System.Text.StringBuilder volume, uint size);

        internal static DiskSpace ReadDiskSpace(string directory)
        {
            string path = Path.GetFullPath(directory);
            while (!Directory.Exists(path)) {
                if (File.Exists(path)) throw new IOException("A file blocks the installation path: " + path);
                path = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(path)) throw new IOException("Cannot locate storage for " + directory);
            }
            var volume = new System.Text.StringBuilder(32768);
            ulong available, total, free;
            if (!GetVolumePathName(path, volume, (uint)volume.Capacity) || !GetDiskFreeSpaceEx(path, out available, out total, out free))
                throw new IOException("Cannot verify available disk space for " + directory + ". Windows error " +
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ". No installed files were changed.");
            var identity = new System.Text.StringBuilder(64);
            bool identified = GetVolumeNameForVolumeMountPoint(volume.ToString(), identity, (uint)identity.Capacity);
            return new DiskSpace { Volume = identified ? identity.ToString() : volume.ToString(),
                IdentityUncertain = !identified, AvailableBytes = (long)Math.Min(available, (ulong)long.MaxValue) };
        }

        // Per-file allocation allowance plus a per-volume reserve; never credit overwritten files as free space.
        internal static long DiskBytes(long length)
        {
            if (length < 0) throw new InvalidDataException("Negative package size.");
            return checked(((length + 4095) / 4096 + 1) * 4096);
        }

        internal static long WithDiskReserve(long bytes)
        {
            if (bytes < 0) throw new InvalidDataException("Negative disk requirement.");
            return checked(bytes + bytes / 20 + 64L * 1024 * 1024);
        }

        internal static void RequireDiskSpace(string destination, long destinationBytes, string staging, long stagingBytes,
            Func<string, DiskSpace> readSpace)
        {
            if (destinationBytes < 0 || stagingBytes < 0) throw new InvalidDataException("Negative disk requirement.");
            DiskSpace target = readSpace(destination), temp = readSpace(staging);
            if (target == null || temp == null || string.IsNullOrWhiteSpace(target.Volume) || string.IsNullOrWhiteSpace(temp.Volume) ||
                target.AvailableBytes < 0 || temp.AvailableBytes < 0) throw new IOException("Available disk space could not be verified. No installed files were changed.");
            // Remote/SUBST aliases without a stable identity must not independently spend the same free bytes twice.
            if (target.IdentityUncertain || temp.IdentityUncertain || string.Equals(target.Volume, temp.Volume, StringComparison.OrdinalIgnoreCase))
                CheckDisk(destination + " (destination and temp/staging at " + staging + ")", WithDiskReserve(checked(destinationBytes + stagingBytes)), Math.Min(target.AvailableBytes, temp.AvailableBytes));
            else {
                CheckDisk(destination + " (destination)", WithDiskReserve(destinationBytes), target.AvailableBytes);
                CheckDisk(staging + " (temp/staging and rollback)", WithDiskReserve(stagingBytes), temp.AvailableBytes);
            }
        }

        private static void CheckDisk(string label, long required, long available)
        {
            if (available < required) throw new IOException("Not enough free disk space on " + label + ". Need " +
                required.ToString("N0") + " bytes free; available " + available.ToString("N0") +
                " bytes. Free space or choose another folder/temp drive and retry. Existing installation files were preserved.");
        }

        internal static Dictionary<string, long> PlanDiskFiles(ZipArchive archive, bool source, bool client)
        {
            var files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ZipArchiveEntry entry in archive.Entries) {
                if (!client && entry.FullName == "payload.json") continue;
                string name = client ? "Client/" + entry.FullName.Replace('\\', '/') : entry.FullName;
                if (client && entry.Name.Length == 0) continue;
                if (!SafePath(name) || !names.Add(name)) throw new InvalidDataException("Duplicate or unsafe package path: " + name);
                if (source || !name.StartsWith("Source/", StringComparison.Ordinal)) files.Add(name, DiskBytes(entry.Length));
            }
            if (client && files.ContainsKey("Client/assets/crash_symbols/" + ClientSymbols))
                files["Client/" + ClientSymbols] = files["Client/assets/crash_symbols/" + ClientSymbols];
            return files;
        }

        internal static long RollbackDiskBytes(string root, IEnumerable<string> paths)
        {
            long bytes = 0;
            foreach (string relative in paths) {
                string path = Resolve(root, relative);
                if (File.Exists(path)) bytes = checked(bytes + DiskBytes(new FileInfo(path).Length));
            }
            return bytes;
        }

        internal static void Install(string directory, bool source, bool shortcuts, Action<int, string> progress, Func<bool> cancelled, InstallAction action = InstallAction.Auto,
            Func<string, DiskSpace> readSpace = null, Func<Stream> openPayload = null, string sourceDirectory = null)
        {
            string root = Path.GetFullPath(directory).TrimEnd('\\');
            if (root.Length < 5 || root.Equals(Path.GetPathRoot(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a dedicated game folder, not a drive root.");
            string recordPath = Path.Combine(root, "install_manifest.json");
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any() && !File.Exists(recordPath))
                throw new IOException("Choose an empty folder or an existing " + Product + " installation. No files were replaced.");
            InstallRecord previous = ReadInstallRecord(root);
            action = ValidateAction(root, action, DiscoverInstallations(root));
            if (action == InstallAction.Uninstall) throw new IOException("Use the uninstall action, not the install operation.");
            Resolve(root, "INSTALL_VERSION.txt");
            string stagingRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string stage = Path.Combine(stagingRoot, "death-hand-stage-" + Guid.NewGuid().ToString("N"));
            Resolve(stage, "INSTALL_VERSION.txt");
            readSpace = readSpace ?? ReadDiskSpace;
            var record = new InstallRecord { Product = Product, Version = Version };
            var installed = new List<string>(); var replaced = new List<string>();
            bool committed = false, retainRecovery = false;
            bool manifestSource = false;
            try {
                progress(1, "Verifying installer payload...");
                using (Stream payload = openPayload == null ? OpenBundledPayload() : openPayload())
                using (var archive = new ZipArchive(payload, ZipArchiveMode.Read)) {
                    PayloadRecord info;
                    using (var reader = new StreamReader(archive.GetEntry("payload.json").Open())) info = Json.Deserialize<PayloadRecord>(reader.ReadToEnd());
                    if (info.Version != Version || !SafePath(info.ClientPackage)) throw new InvalidDataException("Installer version/payload mismatch.");
                    manifestSource = !string.IsNullOrEmpty(info.SourceManifest);
                    if (source && manifestSource) {
                        string selectedSource = sourceDirectory ?? DefaultSourceRoot(root);
                        ValidateSourceDestination(selectedSource);
                        if (OverlapsRoot(root, selectedSource)) throw new IOException("Choose a source folder separate from the game installation, not inside or containing it.");
                    }
                    if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                    var diskFiles = PlanDiskFiles(archive, source && !manifestSource, false);
                    ZipArchiveEntry clientEntry = archive.GetEntry(info.ClientPackage);
                    if (clientEntry == null || !diskFiles.ContainsKey(info.ClientPackage)) throw new InvalidDataException("Missing nested client package.");
                    string package = Resolve(stage, info.ClientPackage);
                    // Read the authenticated nested ZIP directory before expanding any client or source files.
                    RequireDiskSpace(root, 0, stage, DiskBytes(clientEntry.Length), readSpace);
                    CopyEntry(clientEntry, package, delegate(long count) {
                        if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                    });
                    if (Hash(package) != info.ClientSha256) throw new InvalidDataException("Client package integrity check failed.");
                    using (var clientPlan = ZipFile.OpenRead(package)) foreach (var file in PlanDiskFiles(clientPlan, true, true)) {
                        if (diskFiles.ContainsKey(file.Key)) throw new InvalidDataException("Client path collides with installer payload: " + file.Key);
                        diskFiles.Add(file.Key, file.Value);
                    }
                    long diskTotal = diskFiles.Values.Aggregate(0L, (sum, bytes) => checked(sum + bytes));
                    long metadataBytes = 16L * 1024 * 1024;
                    RequireDiskSpace(root, checked(diskTotal + metadataBytes), stage,
                        checked(diskTotal - DiskBytes(clientEntry.Length) + RollbackDiskBytes(root, diskFiles.Keys)), readSpace);
                    long total = archive.Entries.Where(e => e.Name.Length > 0 && e.FullName != "payload.json"
                        && ((source && !manifestSource) || !e.FullName.StartsWith("Source/"))).Sum(e => e.Length), done = 0;
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in archive.Entries) {
                        if (entry.FullName == "payload.json") continue;
                        if (!seen.Add(entry.FullName) || !SafePath(entry.FullName)) throw new InvalidDataException("Duplicate or unsafe installer entry.");
                        if ((!source || manifestSource) && entry.FullName.StartsWith("Source/")) continue;
                        if (entry.FullName == info.ClientPackage) { done += entry.Length; continue; }
                        if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                        CopyEntry(entry, Resolve(stage, entry.FullName), delegate(long bytes) {
                            if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                            done += bytes; progress(3 + (int)(35 * done / Math.Max(1, total)), "Preparing " + entry.FullName);
                        });
                    }
                    progress(40, "Installing client textures, sprites and sounds...");
                    using (var client = ZipFile.OpenRead(package)) {
                        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        long bytes = client.Entries.Sum(e => e.Length), extracted = 0;
                        foreach (var entry in client.Entries) {
                            string name = entry.FullName.Replace('\\', '/');
                            if (entry.Name.Length == 0) continue;
                            if (!names.Add(name) || !SafePath("Client/" + name)) throw new InvalidDataException("Unsafe client archive.");
                            if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                            CopyEntry(entry, Resolve(stage, "Client/" + name), delegate(long count) {
                                if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                                extracted += count; progress(40 + (int)(40 * extracted / Math.Max(1, bytes)), "Installing " + name);
                            });
                        }
                        if (!names.Contains(ClientExe) || !names.Contains("VERSION.txt")
#if LITE && UNIFIED
                            || names.Contains("DeathHandLiteEngine.exe")
                            || !names.Contains("GameData/levels.txt") || !names.Contains("GameData/buildnumber.txt")
                            || !names.Contains("GameData/armory.tsv") || !names.Contains("assets/death_hand_lite.ico")
                            || new[] { "bunker", "colditz", "dry_dock", "lantern_row", "alpine_switch", "ochre_court",
                                "midway", "painted_steps", "brass_arcade" }.Any(map =>
                                    !names.Contains("GameData/" + map + "/scene.dhs") ||
                                    !names.Contains("GameData/" + map + "/rules.tsv") ||
                                    !names.Contains("GameData/" + map + "/textureAtlas.png"))
#elif LITE
                            || !names.Contains("DeathHandLiteEngine.exe")
#endif
                            ) throw new InvalidDataException("Client package is incomplete.");
                        string symbols = Resolve(stage, "Client/assets/crash_symbols/" + ClientSymbols);
                        if (File.Exists(symbols)) File.Copy(symbols, Resolve(stage, "Client/" + ClientSymbols), true);
                        string version = File.ReadAllText(Resolve(stage, "Client/VERSION.txt"));
                        if (!System.Text.RegularExpressions.Regex.IsMatch(version, @"(?m)^Version:\s*" + System.Text.RegularExpressions.Regex.Escape(Version) + @"\s*$"))
                            throw new InvalidDataException("Client version is incorrect.");
                    }
                }
                if (!IncludesServer) {
                    using (Stream payload = openPayload == null ? OpenBundledPayload() : openPayload())
                    using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
                    using (var reader = new StreamReader(archive.GetEntry("payload.json").Open()))
                        File.Delete(Resolve(stage, Json.Deserialize<PayloadRecord>(reader.ReadToEnd()).ClientPackage));
                }
                var files = Directory.GetFiles(stage, "*", SearchOption.AllDirectories);
                foreach (string file in files) {
                    string relative = file.Substring(stage.Length + 1).Replace('\\', '/');
                    string target = Resolve(root, relative);
                    if (target.Length >= 248) throw new IOException("The selected installation folder is too long for Windows/.NET compatibility. Choose a shorter path, such as C:\\Games\\Death Hand Local. Existing files were preserved.");
                    if (File.Exists(target) && previous != null) {
                        InstalledFile prior = previous.Files.Find(f => f.Path.Equals(relative, StringComparison.OrdinalIgnoreCase));
                        if (prior == null || !string.Equals(Hash(target), prior.Sha256, StringComparison.OrdinalIgnoreCase)) {
                            if (relative.StartsWith("Source/")) continue;
                            throw new IOException("Upgrade/repair stopped: modified or unowned runtime file was preserved: " + target + ". Keep this copy and install a separate copy, or back up and resolve the change explicitly.");
                        }
                    }
                    if (File.Exists(target)) using (File.Open(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    record.Files.Add(new InstalledFile { Path = relative, Sha256 = Hash(file) });
                }
                if (cancelled()) throw new OperationCanceledException("Installation cancelled. Existing files were preserved.");
                if (source && manifestSource) ExtractSource(sourceDirectory ?? DefaultSourceRoot(root), progress, cancelled, openPayload, readSpace);
                long applyBytes = record.Files.Aggregate(16L * 1024 * 1024, (sum, file) =>
                    checked(sum + DiskBytes(new FileInfo(Resolve(stage, file.Path)).Length)));
                RequireDiskSpace(root, applyBytes, stage, RollbackDiskBytes(root, record.Files.Select(f => f.Path)), readSpace);
                progress(85, "Applying verified files. Please wait...");
                foreach (InstalledFile file in record.Files) {
                    string target = Resolve(root, file.Path), staged = Resolve(stage, file.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target)) {
                        string backup = Path.Combine(stage, "rollback", file.Path.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(backup)); File.Move(target, backup); replaced.Add(file.Path);
                    }
                    File.Move(staged, target); installed.Add(file.Path);
                }
                // Previously opted-in source is retained on upgrades; personal edits are never deleted.
                if (previous != null) foreach (InstalledFile old in previous.Files)
                    if (!record.Files.Any(f => f.Path.Equals(old.Path, StringComparison.OrdinalIgnoreCase)) && SafePath(old.Path)) record.Files.Add(old);
                string pending = recordPath + ".new";
                using (var writer = new StreamWriter(new FileStream(pending, FileMode.CreateNew, FileAccess.Write))) writer.Write(Json.Serialize(record));
                if (File.Exists(recordPath)) File.Replace(pending, recordPath, null); else File.Move(pending, recordPath);
                committed = true;
                if (shortcuts) {
                    try { Register(root); }
                    catch (Exception error) {
                        File.WriteAllText(Path.Combine(root, "shortcut-warning.txt"), "Game installed successfully. Shortcut registration failed: " + error.Message);
                        progress(100, "Installed. Open Client/" + ClientExe + "; shortcuts could not be created.");
                        return;
                    }
                }
                progress(100, Product + " " + Version + " installed.");
            } catch (Exception original) {
                if (!committed) {
                    try {
                        foreach (string relative in installed.AsEnumerable().Reverse()) { string file = Resolve(root, relative); if (File.Exists(file)) File.Delete(file); }
                        foreach (string relative in replaced.AsEnumerable().Reverse()) File.Move(Path.Combine(stage, "rollback", relative.Replace('/', '\\')), Resolve(root, relative));
                    } catch (Exception recovery) {
                        retainRecovery = true;
                        throw new IOException(original.Message + " Rollback could not finish: " + recovery.Message + ". Recovery files were preserved at " + stage, original);
                    }
                }
                throw;
            } finally {
                if (!retainRecovery && stage.StartsWith(stagingRoot + "\\death-hand-stage-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(stage)) {
                    try { Directory.Delete(stage, true); } catch { /* Retain staging if a scanner has a transient file lock. */ }
                }
            }
        }

        private static void CopyEntry(ZipArchiveEntry entry, string target, Action<long> progress)
        {
            target = ExtendedIoPath(target);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var input = entry.Open()) using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write)) {
                var buffer = new byte[1024 * 1024]; int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) > 0) { output.Write(buffer, 0, count); progress(count); }
            }
        }

        internal static void ValidateSourceDestination(string directory)
        {
            if (directory.StartsWith(@"\\?\", StringComparison.Ordinal) || directory.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new IOException("Choose a normal drive or network folder, not a device namespace.");
            string root = Path.GetFullPath(directory).TrimEnd('\\');
            if (root.Length < 5 || root == Path.GetPathRoot(root).TrimEnd('\\') || File.Exists(root))
                throw new IOException("Choose a dedicated, empty source folder, not a drive root or file.");
            for (string path = root; !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path)) {
                if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked source paths are not supported: " + path);
                if (Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, "install_manifest.json")))
                    throw new IOException("Source extraction cannot overwrite or be nested in a development tree or game installation.");
            }
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("Source extraction needs a fresh empty folder. Existing source is never overwritten.");
        }

        private static string SourceTarget(string root, string relative, string upstreamKind = null)
        {
            bool cargo = relative != null && System.Text.RegularExpressions.Regex.IsMatch(relative, @"^rust-android/third-party-src/cargo/[^/]+/.+$");
            bool classified = !string.IsNullOrEmpty(upstreamKind);
            bool fixture = classified && upstreamKind != "source" && upstreamKind != "cargo-checksum";
            string fixturePattern = upstreamKind == "coff-object" ? @"pregenerated/[A-Za-z0-9_.-]+\.o" :
                upstreamKind == "coff-import-library" ? @"lib/[A-Za-z0-9_.-]+\.(lib|a)" :
                upstreamKind == "gzip-test-fixture" ? @"(tests|examples)/[A-Za-z0-9_./-]+\.gz" :
                upstreamKind == "pgp-public-key" ? @"mk/[A-Za-z0-9_.-]+\.gpg\.key" : null;
            if (classified && (!cargo || (fixture && (fixturePattern == null || !System.Text.RegularExpressions.Regex.IsMatch(relative,
                @"^rust-android/third-party-src/cargo/[^/]+/" + fixturePattern + "$")))))
                throw new InvalidDataException("Invalid upstream source classification: " + relative);
            if (!SafeRelativePath(relative) || System.Text.RegularExpressions.Regex.IsMatch(relative,
                @"(^|/)(\.git|\.private|\.cache|\.toolchains|node_modules|\.gradle|\.env[^/]*)(/|$)|\.(exe|dll|pdb|apk|aab|class|jar|aar|so|zip|7z|p12|pfx|pem|keystore|jks|clixml)$|(^|/)(credentials|secrets?)[^/]*$|^(Client|Server)/data/|^native/Server/",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                (!classified && System.Text.RegularExpressions.Regex.IsMatch(relative, @"(^|/)(target|build|outputs|diagnostics|history|backups|logs)(/|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ||
                (!fixture && System.Text.RegularExpressions.Regex.IsMatch(relative, @"\.(o|obj|lib|a|gz|key)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ||
                (!IncludesServer && relative.StartsWith("Server/", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Unsafe source manifest target: " + relative);
            string target = Path.GetFullPath(Path.Combine(root, relative.Replace('/', '\\')));
            if (!target.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) || target.Length >= 30000)
                throw new IOException("Source path escapes the destination or exceeds the bounded extended-path limit.");
            return ExtendedIoPath(target);
        }

        internal static void ExtractSource(string directory, Action<int, string> progress, Func<bool> cancelled,
            Func<Stream> openPayload = null, Func<string, DiskSpace> readSpace = null)
        {
            ValidateSourceDestination(directory);
            string root = Path.GetFullPath(directory).TrimEnd('\\');
            string stage = root + ".extract-" + Guid.NewGuid().ToString("N");
            bool created = false;
            try {
                using (Stream payload = openPayload == null ? OpenBundledPayload() : openPayload())
                using (var archive = new ZipArchive(payload, ZipArchiveMode.Read)) {
                    PlanDiskFiles(archive, false, false);
                    PayloadRecord info;
                    using (var reader = new StreamReader(archive.GetEntry("payload.json").Open())) info = Json.Deserialize<PayloadRecord>(reader.ReadToEnd());
                    if (info.Version != Version || !SafePath(info.ClientPackage) || info.SourceManifest != "Source/" + Version + "/manifest.json")
                        throw new InvalidDataException("Complete source manifest is missing or has the wrong version.");
                    var manifestEntry = archive.GetEntry(info.SourceManifest);
                    if (manifestEntry == null || manifestEntry.Length > 16 * 1024 * 1024) throw new InvalidDataException("Missing or oversized source manifest.");
                    byte[] manifestBytes;
                    using (var memory = new MemoryStream()) { using (var stream = manifestEntry.Open()) stream.CopyTo(memory); manifestBytes = memory.ToArray(); }
                    string manifestHash;
                    using (var sha = SHA256.Create()) manifestHash = BitConverter.ToString(sha.ComputeHash(manifestBytes)).Replace("-", "").ToLowerInvariant();
                    if (manifestHash != info.SourceManifestSha256) throw new InvalidDataException("Source manifest integrity check failed.");
                    var manifest = Json.Deserialize<SourceRecord>(System.Text.Encoding.UTF8.GetString(manifestBytes));
                    if (manifest == null || manifest.Schema != 1 || manifest.Product != Product || manifest.Version != Version || manifest.Files == null || manifest.Files.Count == 0)
                        throw new InvalidDataException("Invalid source manifest.");
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    long bytes = DiskBytes(manifestBytes.Length);
                    foreach (var file in manifest.Files) {
                        SourceTarget(root, file.Path, file.UpstreamKind); SourceTarget(stage, file.Path, file.UpstreamKind);
                        if (!names.Add(file.Path) || file.Path.Equals("source-manifest.json", StringComparison.OrdinalIgnoreCase) || file.Length < 0 ||
                            file.Sha256 == null || !System.Text.RegularExpressions.Regex.IsMatch(file.Sha256, "^[0-9a-f]{64}$") ||
                            (string.IsNullOrEmpty(file.ClientPath) == string.IsNullOrEmpty(file.PayloadPath))) throw new InvalidDataException("Invalid source file reference.");
                        if (file.ClientPath != null && !SafePath("Client/" + file.ClientPath)) throw new InvalidDataException("Unsafe client source reference.");
                        if (file.PayloadPath != null && !SafePath(file.PayloadPath)) throw new InvalidDataException("Unsafe payload source reference.");
                        bytes = checked(bytes + DiskBytes(file.Length));
                    }
                    ZipArchiveEntry package = archive.GetEntry(info.ClientPackage);
                    if (package == null) throw new InvalidDataException("Missing client assets for source extraction.");
                    long required = WithDiskReserve(checked(bytes + DiskBytes(package.Length)));
                    DiskSpace available = (readSpace ?? ReadDiskSpace)(root);
                    if (available.AvailableBytes < required) throw new IOException("Insufficient source extraction space: requires " + required + " bytes.");
                    progress(1, "Source extraction requires " + required + " bytes; verifying source and assets...");
                    if (cancelled()) throw new OperationCanceledException("Source extraction cancelled.");
                    Directory.CreateDirectory(stage); created = true;
                    string clientPath = Path.Combine(stage, ".source-client.zip");
                    CopyEntry(package, clientPath, delegate { if (cancelled()) throw new OperationCanceledException("Source extraction cancelled."); });
                    if (Hash(clientPath) != info.ClientSha256) throw new InvalidDataException("Source client assets failed integrity verification.");
                    using (var client = ZipFile.OpenRead(clientPath)) {
                        PlanDiskFiles(client, true, true);
                        int count = 0;
                        foreach (var file in manifest.Files) {
                            if (cancelled()) throw new OperationCanceledException("Source extraction cancelled.");
                            var entry = file.ClientPath != null ? client.GetEntry(file.ClientPath) : archive.GetEntry(file.PayloadPath);
                            if (entry == null || entry.Length != file.Length) throw new InvalidDataException("Missing source bytes: " + file.Path);
                            string target = SourceTarget(stage, file.Path, file.UpstreamKind);
                            CopyEntry(entry, target, delegate { if (cancelled()) throw new OperationCanceledException("Source extraction cancelled."); });
                            if (Hash(target) != file.Sha256) throw new InvalidDataException("Source hash mismatch: " + file.Path);
                            progress(1 + 98 * ++count / manifest.Files.Count, "Extracting " + file.Path);
                        }
                    }
                    File.Delete(clientPath);
                    File.WriteAllBytes(Path.Combine(stage, "source-manifest.json"), manifestBytes);
                }
                if (cancelled()) throw new OperationCanceledException("Source extraction cancelled.");
                ValidateSourceDestination(root);
                if (Directory.Exists(root)) Directory.Delete(root, false);
                Directory.Move(stage, root); created = false;
                progress(100, "Source extracted to " + root + ". No installation or registration was created.");
            } finally {
                // Only the fresh GUID staging tree belongs to this operation, never the selected source tree.
                if (created && stage.StartsWith(root + ".extract-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(stage)) Directory.Delete(ExtendedIoPath(stage), true);
            }
        }

        private static void Shortcut(string file, string target, string root)
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(type), link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
            try {
                Type lt = link.GetType(); lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(target) });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { ClientIcon(root) });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            } finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }

        private static string RegistrationPath(string root) { return registrationBase + "\\" + RegistrationName + "." + InstallId(root); }
        private static string LegacyRegistrationPath { get { return registrationBase + "\\" + RegistrationName; } }
        private static string CopyLabel(string root)
        {
            string name = Path.GetFileName(root.TrimEnd('\\'));
            if (name.Length > 28) name = name.Substring(0, 28);
            return name + " - " + InstallId(root).Substring(0, 12);
        }

        private static string StartFolder(string root) { return Path.Combine(programsFolder, "Melodium House", Product + " (" + CopyLabel(root) + ")"); }
        private static string DesktopLink(string root) { return Path.Combine(desktopFolder, Product + " (" + CopyLabel(root) + ").lnk"); }

        private static bool RegisteredAt(string keyPath, string root)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath)) {
                string location = key == null ? null : key.GetValue("InstallLocation") as string;
                return !string.IsNullOrEmpty(location) && SameRoot(location, root);
            }
        }

        private static bool ShortcutTargets(string file, string target)
        {
            if (!File.Exists(file)) return false;
            object shell = null, link = null;
            try {
                Type type = Type.GetTypeFromProgID("WScript.Shell"); shell = Activator.CreateInstance(type);
                link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
                string actual = (string)link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
                return !string.IsNullOrEmpty(actual) && SameRoot(actual, target);
            } catch { return false; }
            finally {
                if (link != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
                if (shell != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void RemoveOwnedLinks(string start, string desktop, string root)
        {
            string[] names = { "Play Death Hand.lnk", "Host a Local Server.lnk", "Read Me First.lnk" };
            string[] targets = { Path.Combine(root, "Client", ClientExe), Path.Combine(root, "Server", "start_local_server.bat"), Path.Combine(root, "README_FIRST.txt") };
            for (int i = 0; i < names.Length; i++) {
                string file = Path.Combine(start, names[i]);
                if (ShortcutTargets(file, targets[i])) File.Delete(file);
            }
            if (ShortcutTargets(desktop, targets[0])) File.Delete(desktop);
            if (Directory.Exists(start) && !Directory.EnumerateFileSystemEntries(start).Any()) Directory.Delete(start);
        }

        private static void Register(string root)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistrationPath(root))) {
                key.SetValue("DisplayName", Product + " (" + CopyLabel(root) + ") - In Development"); key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "Melodium House"); key.SetValue("InstallLocation", root);
                string icon = ClientIcon(root);
                key.SetValue("DisplayIcon", File.Exists(icon) ? icon : Path.Combine(root, "Client", ClientExe));
                key.SetValue("UninstallString", "\"" + Path.Combine(root, "Uninstall.exe") + "\"");
                key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
            }
            string start = StartFolder(root);
            Directory.CreateDirectory(start);
            Shortcut(Path.Combine(start, "Play Death Hand.lnk"), Path.Combine(root, "Client", ClientExe), root);
            if (IncludesServer) Shortcut(Path.Combine(start, "Host a Local Server.lnk"), Path.Combine(root, "Server", "start_local_server.bat"), root);
            Shortcut(Path.Combine(start, "Read Me First.lnk"), Path.Combine(root, "README_FIRST.txt"), root);
            Shortcut(DesktopLink(root), Path.Combine(root, "Client", ClientExe), root);
            if (RegisteredAt(LegacyRegistrationPath, root)) {
                RemoveOwnedLinks(Path.Combine(programsFolder, "Melodium House", Product), Path.Combine(desktopFolder, Product + ".lnk"), root);
                Registry.CurrentUser.DeleteSubKeyTree(LegacyRegistrationPath);
            }
        }

        private static void Unregister(string root)
        {
            if (RegisteredAt(RegistrationPath(root), root)) Registry.CurrentUser.DeleteSubKeyTree(RegistrationPath(root));
            RemoveOwnedLinks(StartFolder(root), DesktopLink(root), root);
            if (RegisteredAt(LegacyRegistrationPath, root)) {
                Registry.CurrentUser.DeleteSubKeyTree(LegacyRegistrationPath);
                RemoveOwnedLinks(Path.Combine(programsFolder, "Melodium House", Product), Path.Combine(desktopFolder, Product + ".lnk"), root);
            }
        }

        internal static void Uninstall(string directory, bool shortcuts)
        {
            string root = Path.GetFullPath(directory).TrimEnd('\\'), manifest = Path.Combine(root, "install_manifest.json");
            InstallRecord record = ReadInstallRecord(root);
            if (record == null) throw new IOException("Not a " + Product + " installation.");
            string self = Assembly.GetExecutingAssembly().Location;
            foreach (InstalledFile file in record.Files) {
                string path = Resolve(root, file.Path);
                if (!file.Path.StartsWith("Source/", StringComparison.OrdinalIgnoreCase) && !path.Equals(self, StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
                    string.Equals(Hash(path), file.Sha256, StringComparison.OrdinalIgnoreCase)) using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            foreach (InstalledFile file in record.Files) {
                string path = Resolve(root, file.Path);
                if (path.Equals(self, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                // Source exports are user-owned. Old embedded source folders remain untouched too.
                if (file.Path.StartsWith("Source/", StringComparison.OrdinalIgnoreCase) || !string.Equals(Hash(path), file.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
                File.Delete(path);
            }
            File.Delete(manifest);
            if (shortcuts) Unregister(root);
            var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (InstalledFile file in record.Files) for (string path = Path.GetDirectoryName(Resolve(root, file.Path));
                path.Length > root.Length; path = Path.GetDirectoryName(path)) parents.Add(path);
            foreach (string path in parents.OrderByDescending(p => p.Length)) if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
            // Only this executable and an empty root are removed after this process exits.
            InstalledFile ownedSelf = record.Files.Find(f => f.Path == "Uninstall.exe");
            if (ownedSelf != null && self.Equals(Path.Combine(root, "Uninstall.exe"), StringComparison.OrdinalIgnoreCase) && Hash(self) == ownedSelf.Sha256) {
                string command = "Start-Sleep -Seconds 2; try { if ((Get-FileHash -LiteralPath '" + self.Replace("'", "''") + "' -Algorithm SHA256).Hash -eq '" + ownedSelf.Sha256 + "') { [IO.File]::Delete('" + self.Replace("'", "''") + "') } } catch {}; try { [IO.Directory]::Delete('" + root.Replace("'", "''") + "', $false) } catch {}";
                Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(command))) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            }
        }

        private static void SelfTest()
        {
            foreach (string path in new[] { "../outside", "Client/../outside", "C:/outside", "Client/data/profile.json", "Server/history/run.json", "Server/.env", "Client/x:bad", "Source/a/./b", "Client/NUL.txt", "Client/COM1" })
                if (SafePath(path)) throw new Exception("Accepted unsafe path " + path);
            foreach (string path in new[] { "Client/" + ClientExe, "Source/Client/a.cs", "Docs/HOSTING.md" })
                if (!SafePath(path)) throw new Exception("Rejected valid path " + path);
            Check(SafePath("Server/runtime/node.exe") == IncludesServer, "Wrong server payload policy.");
            Check(SafePath("Client/GameData/bunker/scene.dhs") && !SafePath("Client/rustprofiles/slot/save.json"), "Career isolation failed.");
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            foreach (string path in new[] { "src/target/parser.rs", "src/Windows/Win32/System/Diagnostics/mod.rs", "src/build/helper.rs" })
                SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/" + path, "source");
            SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/pregenerated/x86.o", "coff-object");
            SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/lib/windows.lib", "coff-import-library");
            SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/lib/libwindows.a", "coff-import-library");
            SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/tests/input.gz", "gzip-test-fixture");
            SourceTarget(temp, "rust-android/third-party-src/cargo/probe-1.0.0/mk/public.gpg.key", "pgp-public-key");
            foreach (string path in new[] { "Client/target/a.rs", "rust-android/third-party-src/cargo/probe-1.0.0/src/target/a.rs", "Client/private.key" })
                RejectSourceReference(temp, path, null);
            foreach (string path in new[] { "src/.git/config", "src/.env", "private.pem", "run.exe", "run.dll", "src/private.key" })
                RejectSourceReference(temp, "rust-android/third-party-src/cargo/probe-1.0.0/" + path, "source");
            RejectSourceReference(temp, "Client/lib/public.gpg.key", "pgp-public-key");
            RejectSourceReference(temp, "rust-android/third-party-src/cargo/probe-1.0.0/mk/public.gpg.key", "coff-object");
            RejectSourceReference(temp, "rust-android/third-party-src/cargo/probe-1.0.0/src/main.rs", "unknown");
            foreach (string path in new[] { "lib/libwindows.a", "lib/run.exe", "lib/run.dll", "src/private.key" })
                RejectSourceReference(temp, "rust-android/third-party-src/cargo/probe-1.0.0/" + path, "source");
            foreach (string path in new[] { "src/libwindows.a", "lib/run.exe", "lib/run.dll", "lib/../run.a", "lib/secret.key" })
                RejectSourceReference(temp, "rust-android/third-party-src/cargo/probe-1.0.0/" + path, "coff-import-library");
            RejectSourceReference(temp, "Client/lib/libwindows.a", "coff-import-library");
            string fixture = Path.Combine(temp, "death-hand-setup-test-" + Guid.NewGuid().ToString("N"));
            string savedRegistry = registrationBase, savedPrograms = programsFolder, savedDesktop = desktopFolder;
            string testKey = @"Software\Melodium House\InstallerTests\" + Guid.NewGuid().ToString("N");
            try {
                registrationBase = testKey; programsFolder = Path.Combine(fixture, "Programs"); desktopFolder = Path.Combine(fixture, "Desktop");
                Directory.CreateDirectory(desktopFolder);
                string first = Path.Combine(fixture, "first"), second = Path.Combine(fixture, "second"), empty = Path.Combine(fixture, "empty");
                foreach (string root in new[] { first, second }) {
                    Directory.CreateDirectory(Path.Combine(root, "Client")); Directory.CreateDirectory(Path.Combine(root, "Server"));
                    File.WriteAllText(Path.Combine(root, "install_manifest.json"), Json.Serialize(new InstallRecord { Product = Product, Version = "0.0.9" }));
                    File.WriteAllText(Path.Combine(root, "Client", ClientExe), "test-target-only");
                    File.WriteAllText(Path.Combine(root, "Server", "start_local_server.bat"), "test-target-only");
                    File.WriteAllText(Path.Combine(root, "README_FIRST.txt"), "test-target-only");
                }
                var known = new[] { FindInstallation(first), FindInstallation(second) };
                Check(ValidateAction(first, InstallAction.Uninstall, known) == InstallAction.Uninstall, "Managed copy cannot be uninstalled.");
                RejectChoice(empty, InstallAction.Uninstall, known);
                string other = Path.Combine(fixture, "other-edition"); Directory.CreateDirectory(other);
                File.WriteAllText(Path.Combine(other, "install_manifest.json"), Json.Serialize(new InstallRecord { Product = IncludesServer ? "Death Hand Native" : "Death Hand Local", Version = Version }));
                RejectChoice(other, InstallAction.Upgrade, known); RejectChoice(other, InstallAction.Uninstall, known);
                Check(ValidateAction(first, InstallAction.Auto, known) == InstallAction.Upgrade, "Older copy did not default to upgrade.");
                Check(ValidateAction(first, InstallAction.Reinstall, known) == InstallAction.Reinstall, "Older copy cannot be reinstalled.");
                Check(ValidateAction(empty, InstallAction.NewCopy, known) == InstallAction.NewCopy, "Separate empty folder rejected.");
                RejectChoice(first, InstallAction.NewCopy, known); RejectChoice(Path.Combine(first, "nested"), InstallAction.NewCopy, known);
                RejectChoice(Path.Combine(first, "unregistered-nested"), InstallAction.NewCopy, new ExistingInstall[0]);
                RejectChoice(fixture, InstallAction.NewCopy, known); RejectChoice(empty, InstallAction.Upgrade, known);
                RejectChoice(empty, InstallAction.Reinstall, known);
                using (var form = new SetupForm(first, known)) {
                    Check(!form.SourceSelected && form.OffersUpgrade && form.OffersReinstall && form.OffersUninstall && form.SelectedAction == InstallAction.Upgrade,
                        "Older-install GUI choices/source default incorrect.");
                    form.ChooseAction(InstallAction.NewCopy);
                    Check(!SameRoot(form.SelectedDirectory, first) && ValidateAction(form.SelectedDirectory, InstallAction.NewCopy, known) == InstallAction.NewCopy,
                        "GUI separate-copy target would replace the old copy.");
                    form.ChooseAction(InstallAction.Reinstall); Check(SameRoot(form.SelectedDirectory, first), "Reinstall lost selected folder.");
                    form.ChooseAction(InstallAction.Uninstall); Check(SameRoot(form.SelectedDirectory, first), "Uninstall lost selected folder.");
                }
                File.WriteAllText(Path.Combine(second, "Client", "VERSION.txt"), "Version: " + Version);
                Check(ValidateAction(second, InstallAction.Auto, known) == InstallAction.Reinstall, "Same-version repair not selected.");
                RejectChoice(second, InstallAction.Upgrade, known);
                using (var form = new SetupForm(second, new[] { FindInstallation(second) })) {
                    Check(!form.OffersUpgrade && form.OffersReinstall && form.SelectedAction == InstallAction.Reinstall, "Same-version GUI incorrect.");
                }
                System.Version current = new System.Version(Version);
                File.WriteAllText(Path.Combine(second, "Client", "VERSION.txt"), "Version: " + current.Major + "." + (current.Minor + 1));
                RejectChoice(second, InstallAction.Auto, known); RejectChoice(second, InstallAction.Reinstall, known);
                using (var form = new SetupForm(second, new[] { FindInstallation(second) })) {
                    Check(!form.OffersUpgrade && !form.OffersReinstall && form.SelectedAction == InstallAction.NewCopy && !SameRoot(form.SelectedDirectory, second),
                        "Newer client was offered a downgrade or a destructive new-copy target.");
                }
                using (var form = new SetupForm(empty, new ExistingInstall[0])) Check(!form.SourceSelected && form.SelectedAction == InstallAction.NewCopy, "Fresh install/source default incorrect.");
                Check(ParseAction("upgrade") == InstallAction.Upgrade && ParseAction("reinstall") == InstallAction.Reinstall && ParseAction("new-copy") == InstallAction.NewCopy, "CLI action parsing failed.");
                bool invalid = false; try { ParseAction("erase"); } catch (ArgumentException) { invalid = true; } Check(invalid, "Unknown action accepted.");
                Check(InstallId(first) != InstallId(second) && InstallId(first) == InstallId(first.ToUpperInvariant()), "Copy registration identity is unstable.");
                Register(first); Register(second);
                Check(RegisteredAt(RegistrationPath(first), first) && RegisteredAt(RegistrationPath(second), second), "Separate uninstall entries missing.");
                Check(ShortcutTargets(DesktopLink(first), Path.Combine(first, "Client", ClientExe)) &&
                    ShortcutTargets(DesktopLink(second), Path.Combine(second, "Client", ClientExe)), "Copy shortcuts point at the wrong installation.");
                Check(File.Exists(Path.Combine(StartFolder(first), "Host a Local Server.lnk")) == IncludesServer, "Wrong edition host shortcut.");
                Check(DiscoverInstallations(first).Any(i => SameRoot(i.Root, second)), "Registered second copy was not discovered.");
                string foreign = Path.Combine(StartFolder(first), "Play Death Hand.lnk");
                Shortcut(foreign, Path.Combine(second, "Client", ClientExe), second);
                File.Delete(Path.Combine(first, "Client", ClientExe));
                Unregister(first);
                Check(!RegisteredAt(RegistrationPath(first), first) && !File.Exists(DesktopLink(first)) &&
                    RegisteredAt(RegistrationPath(second), second) && File.Exists(DesktopLink(second)) && File.Exists(foreign),
                    "Removing one registration deleted another copy or a personally redirected shortcut.");
                File.WriteAllText(Path.Combine(first, "Client", ClientExe), "test-target-only");
                using (RegistryKey legacy = Registry.CurrentUser.CreateSubKey(LegacyRegistrationPath)) legacy.SetValue("InstallLocation", first);
                string legacyLink = Path.Combine(desktopFolder, Product + ".lnk");
                Shortcut(legacyLink, Path.Combine(first, "Client", ClientExe), first);
                Register(first);
                Check(!RegisteredAt(LegacyRegistrationPath, first) && !File.Exists(legacyLink) && RegisteredAt(RegistrationPath(first), first), "Legacy registration/shortcut migration failed.");
                Console.WriteLine("Installer policy PASS: older/same/newer discovery, upgrade/repair/new-copy/uninstall GUI choices, edition isolation, safe empty non-overlapping copies, source-off default, CLI actions, isolated registry/shortcuts and legacy migration.");
            } finally {
                registrationBase = savedRegistry; programsFolder = savedPrograms; desktopFolder = savedDesktop;
                if (testKey.StartsWith(@"Software\Melodium House\InstallerTests\", StringComparison.Ordinal)) Registry.CurrentUser.DeleteSubKeyTree(testKey, false);
                if (fixture.StartsWith(temp + "\\death-hand-setup-test-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(fixture)) Directory.Delete(fixture, true);
            }
            Console.WriteLine("Installer path safety and source-off default PASS");
        }

        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        private static void RejectSourceReference(string root, string path, string kind)
        {
            bool rejected = false;
            try { SourceTarget(root, path, kind); }
            catch (IOException) { rejected = true; }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Unsafe source classification accepted: " + path);
        }
        private static void RejectChoice(string root, InstallAction action, IEnumerable<ExistingInstall> known)
        {
            bool rejected = false; try { ValidateAction(root, action, known); } catch (IOException) { rejected = true; }
            Check(rejected, "Unsafe/unavailable install action was accepted: " + action + " " + root);
        }
    }

    internal sealed class InstallChoice : RadioButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            int size = Math.Max(12, (int)(14 * e.Graphics.DpiX / 96));
            var mark = new Rectangle(0, (Height - size) / 2, size, size);
            ControlPaint.DrawRadioButton(e.Graphics, mark, ButtonState.Inactive | (Checked ? ButtonState.Checked : ButtonState.Normal));
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(size + 5, 0, Math.Max(0, Width - size - 5), Height),
                Color.FromArgb(165, 170, 175), TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly TextBox destination = new TextBox();
        private readonly CheckBox source = new CheckBox(), shortcuts = new CheckBox(), sourceOnly = new CheckBox();
        private readonly TextBox sourceDestination = new TextBox();
        private readonly Button sourceBrowse = new Button();
        private readonly ComboBox existing = new ComboBox();
        private readonly RadioButton upgrade = new InstallChoice(), reinstall = new InstallChoice(), newCopy = new InstallChoice(), uninstall = new InstallChoice();
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Label status = new Label(), existingLabel = new Label();
        private readonly Button install = new Button(), cancel = new Button(), browse = new Button();
        private volatile bool busy, cancelled;
        private bool selecting;
        private string newDestination;
        private long lastProgress;
        internal bool SourceSelected { get { return source.Checked; } }
        internal bool OffersUpgrade { get { return upgrade.Enabled; } }
        internal bool OffersReinstall { get { return reinstall.Enabled; } }
        internal bool OffersUninstall { get { return uninstall.Enabled; } }
        internal InstallAction SelectedAction { get { return upgrade.Checked ? InstallAction.Upgrade : reinstall.Checked ? InstallAction.Reinstall : uninstall.Checked ? InstallAction.Uninstall : InstallAction.NewCopy; } }
        internal string SelectedDirectory { get { return destination.Text; } }
        private ExistingInstall SelectedInstallation { get { return existing.SelectedItem as ExistingInstall; } }
        internal SetupForm(string path) : this(path, Setup.DiscoverInstallations(path)) { }
        internal SetupForm(string path, IEnumerable<ExistingInstall> known)
        {
            newDestination = path;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
            Text = Setup.Product + " " + Setup.Version + " - Setup (Revision " + Setup.InstallerRevision + ")"; ClientSize = new Size(760, 790);
            StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            AutoScroll = true;
            Shown += delegate {
                Rectangle area = Screen.FromControl(this).WorkingArea;
                int width = Math.Min(Width, Math.Max(240, area.Width - 24)), height = Math.Min(Height, Math.Max(240, area.Height - 24));
                if (width != Width || height != Height) {
                    Size = new Size(width, height); Location = new Point(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2);
                }
            };
            Font = new Font("Segoe UI", 10); BackColor = Color.FromArgb(24, 26, 28); ForeColor = Color.White;
            var title = new Label { Text = "DEATH HAND  " + Setup.Version, Font = new Font("Segoe UI", 22, FontStyle.Bold) };
            title.SetBounds(24, 16, 710, 42); Controls.Add(title);
            var by = new Label { Text = "By Melodium House  |  In Development" }; by.SetBounds(26, 62, 710, 25); Controls.Add(by);
            var description = new Label { Text = "Install Death Hand Lite for offline solo and split-screen play.\r\nJoseph Leo Hickey III | MelodiumHouse.com" };
            description.SetBounds(26, 100, 710, 49); Controls.Add(description);
            existingLabel.Text = "Existing installation"; existingLabel.AutoEllipsis = true;
            existingLabel.SetBounds(26, 152, 710, 23); Controls.Add(existingLabel);
            existing.DropDownStyle = ComboBoxStyle.DropDownList; existing.ForeColor = Color.Black; existing.BackColor = Color.WhiteSmoke;
            existing.DrawMode = DrawMode.OwnerDrawFixed; existing.ItemHeight = 22;
            existing.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                e.DrawBackground();
                if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, existing.Items[e.Index].ToString(), e.Font, e.Bounds,
                    (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : Color.Black,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            };
            existing.SetBounds(26, 178, 708, 29); existing.TabIndex = 0;
            existing.SelectedIndexChanged += delegate { if (!selecting && !busy) RecommendAction(); }; Controls.Add(existing);
            var actions = new GroupBox { Text = "Installation action", ForeColor = Color.White, TabIndex = 1 };
            actions.SetBounds(26, 220, 708, 144); Controls.Add(actions);
            upgrade.Text = "&Upgrade this copy to " + Setup.Version; upgrade.SetBounds(16, 23, 674, 26); upgrade.TabIndex = 0;
            reinstall.Text = "&Reinstall / repair this copy with " + Setup.Version; reinstall.SetBounds(16, 51, 674, 26); reinstall.TabIndex = 1;
            newCopy.Text = "Install another &copy in a different folder"; newCopy.SetBounds(16, 79, 674, 26); newCopy.TabIndex = 2;
            uninstall.Text = "&Uninstall the selected copy (keep saved data)"; uninstall.SetBounds(16, 107, 674, 26); uninstall.TabIndex = 3;
            foreach (RadioButton choice in new[] { upgrade, reinstall, newCopy, uninstall }) {
                choice.ForeColor = Color.White;
                actions.Controls.Add(choice); choice.CheckedChanged += delegate { if (!selecting && !busy) UpdateAction(); };
            }
            var label = new Label { Text = "Destination folder" }; label.SetBounds(26, 376, 710, 23); Controls.Add(label);
            destination.Text = path; destination.SetBounds(26, 402, 598, 29); destination.TabIndex = 2;
            destination.TextChanged += delegate { if (!busy && !selecting && !destination.ReadOnly && newCopy.Checked) newDestination = destination.Text; };
            destination.Leave += delegate { if (!busy && !destination.ReadOnly) DetectTypedInstallation(); }; Controls.Add(destination);
            browse.Text = "&Browse..."; browse.SetBounds(638, 400, 96, 31); browse.TabIndex = 3; browse.Click += delegate {
                using (var dialog = new FolderBrowserDialog { Description = "Choose an empty folder or an existing " + Setup.Product + " installation", SelectedPath = destination.Text }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try {
                        ExistingInstall found = Setup.FindInstallation(dialog.SelectedPath);
                        if (found != null) AddInstallation(found, true);
                        else {
                            newDestination = Directory.EnumerateFileSystemEntries(dialog.SelectedPath).Any() ? Path.Combine(dialog.SelectedPath, Setup.Product) : dialog.SelectedPath;
                            ChooseAction(InstallAction.NewCopy); destination.Text = newDestination;
                        }
                    } catch (Exception error) { status.Text = error.Message; }
                }
            }; Controls.Add(browse);
            source.Text = "Extract PC + Java Android + Rust Android source (optional)"; source.Checked = false; source.SetBounds(26, 442, 708, 29); source.TabIndex = 4; Controls.Add(source);
            sourceOnly.Text = "Source only (do not install or register the game)"; sourceOnly.SetBounds(26, 473, 708, 29); sourceOnly.TabIndex = 5; Controls.Add(sourceOnly);
            sourceDestination.Text = Setup.DefaultSourceRoot(path); sourceDestination.SetBounds(26, 509, 598, 29); sourceDestination.TabIndex = 6; Controls.Add(sourceDestination);
            sourceBrowse.Text = "Browse..."; sourceBrowse.SetBounds(638, 507, 96, 31); sourceBrowse.TabIndex = 7; Controls.Add(sourceBrowse);
            sourceBrowse.Click += delegate { using (var dialog = new FolderBrowserDialog { Description = "Choose a fresh empty source folder", SelectedPath = sourceDestination.Text }) {
                if (dialog.ShowDialog(this) == DialogResult.OK) sourceDestination.Text = dialog.SelectedPath;
            } };
            source.CheckedChanged += delegate { sourceDestination.Enabled = sourceBrowse.Enabled = source.Checked && !busy; if (!source.Checked) sourceOnly.Checked = false; };
            sourceOnly.CheckedChanged += delegate { if (sourceOnly.Checked) source.Checked = true; if (!busy) UpdateAction(); };
            sourceDestination.Enabled = sourceBrowse.Enabled = false;
            var sourceNote = new Label { Text = "Source is always embedded. Extraction uses a fresh folder and verifies hashes;\r\nrequired disk space is shown for confirmation before writing." };
            sourceNote.SetBounds(26, 547, 708, 43); Controls.Add(sourceNote);
            shortcuts.Text = "Create separate Start menu and desktop shortcuts for this copy"; shortcuts.Checked = true; shortcuts.SetBounds(26, 598, 708, 29); shortcuts.TabIndex = 8; Controls.Add(shortcuts);
            status.SetBounds(26, 637, 708, 62); Controls.Add(status);
            progress.SetBounds(26, 704, 708, 17); Controls.Add(progress);
            install.Text = "Install"; install.SetBounds(500, 744, 114, 32); install.TabIndex = 9;
            cancel.Text = "Cancel"; cancel.SetBounds(626, 744, 108, 32); cancel.TabIndex = 10;
            foreach (var button in new[] { install, cancel, browse, sourceBrowse }) { button.ForeColor = Color.Black; button.BackColor = Color.WhiteSmoke; }
            Controls.Add(install); Controls.Add(cancel); AcceptButton = install; CancelButton = cancel;
            cancel.Click += delegate { if (busy) { cancelled = true; status.Text = "Cancelling safely..."; } else Close(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) { e.Cancel = true; cancelled = true; } };
            install.Click += delegate {
                if (install.Text == "Close") { Close(); return; }
                string target = destination.Text; InstallAction action = SelectedAction;
                bool only = sourceOnly.Checked;
                string selectedSource = sourceDestination.Text;
                try { if (only || (source.Checked && action != InstallAction.Uninstall)) Setup.ValidateSourceDestination(selectedSource); if (!only) Setup.ValidateAction(Path.GetFullPath(target), action, existing.Items.Cast<ExistingInstall>()); }
                catch (Exception error) { status.Text = error.Message; MessageBox.Show(this, error.Message, "Choose an installation action", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                if (!only && action != InstallAction.NewCopy && MessageBox.Show(this,
                    (action == InstallAction.Uninstall ? "Uninstall" : action == InstallAction.Upgrade ? "Upgrade" : "Reinstall / repair") + " this installation?\r\n\r\n" + target +
                    "\r\n\r\nSaved data, modified runtime and source will be kept. Close this copy before continuing.",
                    Setup.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                bool include = source.Checked, links = shortcuts.Checked;
                busy = true; cancelled = false; SetInputsEnabled(false);
                new Thread(delegate() {
                    Exception failure = null;
                    try {
                        Action<int, string> report = delegate(int value, string text) {
                            if (text.StartsWith("Source extraction requires ")) {
                                bool accepted = false;
                                Invoke((Action)delegate { accepted = MessageBox.Show(this, text + "\r\n\r\nDestination: " + selectedSource + "\r\nContinue?", "Extract complete source", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; });
                                if (!accepted) throw new OperationCanceledException("Source extraction cancelled before writing.");
                            }
                            Report(value, text);
                        };
                        if (only) Setup.ExtractSource(selectedSource, report, delegate { return cancelled; });
                        else if (action == InstallAction.Uninstall) Setup.Uninstall(target, true);
                        else Setup.Install(target, include, links, report, delegate { return cancelled; }, action, null, null, selectedSource);
                    } catch (Exception ex) { failure = ex; }
                    BeginInvoke((Action)delegate {
                        busy = false; install.Enabled = true; cancel.Enabled = true;
                        if (failure == null) { install.Text = "Close"; cancel.Visible = false; status.Text = only ? "Source extracted to " + selectedSource + ". No game was installed." : action == InstallAction.Uninstall ? "Uninstalled. Saved data and modified files were preserved." : "Installed. Use the desktop shortcut to play. Read README_FIRST.txt."; }
                        else { SetInputsEnabled(true); status.Text = failure.Message; MessageBox.Show(this, failure.Message, "Setup did not complete", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    });
                }) { IsBackground = true }.Start();
            };
            foreach (ExistingInstall value in known) existing.Items.Add(value);
            if (existing.Items.Count > 0) {
                int index = existing.Items.Cast<ExistingInstall>().ToList().FindIndex(i => Setup.SameRoot(i.Root, path));
                existing.SelectedIndex = Math.Max(0, index);
            } else { existing.Enabled = upgrade.Enabled = reinstall.Enabled = uninstall.Enabled = false; newCopy.Text = "Install a &new copy"; ChooseAction(InstallAction.NewCopy); }
        }

        internal void ChooseAction(InstallAction action)
        {
            if ((action == InstallAction.Upgrade && !upgrade.Enabled) || (action == InstallAction.Reinstall && !reinstall.Enabled) || (action == InstallAction.Uninstall && !uninstall.Enabled))
                throw new InvalidOperationException("This installation action is not available.");
            selecting = true;
            upgrade.Checked = action == InstallAction.Upgrade; reinstall.Checked = action == InstallAction.Reinstall; newCopy.Checked = action == InstallAction.NewCopy; uninstall.Checked = action == InstallAction.Uninstall;
            selecting = false; UpdateAction();
        }

        private void EnableActions()
        {
            ExistingInstall value = SelectedInstallation;
            existing.Enabled = existing.Items.Count > 0;
            upgrade.Enabled = value != null && new System.Version(value.Version) < new System.Version(Setup.Version);
            reinstall.Enabled = value != null && new System.Version(value.Version) <= new System.Version(Setup.Version);
            uninstall.Enabled = value != null;
        }

        private void RecommendAction()
        {
            EnableActions();
            newDestination = Setup.SuggestCopyRoot(SelectedInstallation.Root);
            ChooseAction(upgrade.Enabled ? InstallAction.Upgrade : reinstall.Enabled ? InstallAction.Reinstall : InstallAction.NewCopy);
        }

        private void UpdateAction()
        {
            bool copy = SelectedAction == InstallAction.NewCopy;
            existingLabel.Text = SelectedInstallation == null ? "Existing installation: none detected" :
                "Existing installation: " + SelectedInstallation.Version + " (" + Path.GetFileName(SelectedInstallation.Root) + ")";
            if (copy) destination.Text = newDestination;
            destination.ReadOnly = !copy;
            if (!copy && SelectedInstallation != null) destination.Text = SelectedInstallation.Root;
            install.Text = copy ? "Install Copy" : SelectedAction == InstallAction.Uninstall ? "Uninstall" : SelectedAction == InstallAction.Upgrade ? "Upgrade" : "Reinstall";
            if (sourceOnly.Checked) install.Text = "Extract Source";
            destination.Enabled = browse.Enabled = !sourceOnly.Checked;
            source.Enabled = SelectedAction != InstallAction.Uninstall || sourceOnly.Checked;
            sourceDestination.Enabled = sourceBrowse.Enabled = source.Checked && source.Enabled;
            shortcuts.Enabled = SelectedAction != InstallAction.Uninstall && !sourceOnly.Checked;
            if (SelectedAction == InstallAction.Uninstall) status.Text = "Only this copy's managed files and shortcuts are removed. Saved data and edited source remain.";
            else if (SelectedInstallation == null) status.Text = "The complete offline game is included. Source installation is optional. Choose an empty game folder.";
            else if (!OffersReinstall) status.Text = "Installed " + SelectedInstallation.Version + " is newer than Setup. Only a separate copy is allowed.";
            else status.Text = copy ? "Separate folder, profiles, saves and server identity. Nothing is copied from the existing installation." :
                "Installed " + SelectedInstallation.Version + " -> " + Setup.Version + ". Modified runtime blocks replacement; saves and source are kept.";
        }

        private void AddInstallation(ExistingInstall value, bool recommend)
        {
            int index = existing.Items.Cast<ExistingInstall>().ToList().FindIndex(i => Setup.SameRoot(i.Root, value.Root));
            selecting = true;
            if (index < 0) { existing.Items.Add(value); index = existing.Items.Count - 1; }
            existing.SelectedIndex = index; selecting = false;
            newCopy.Text = "Install another &copy in a different folder";
            if (recommend) RecommendAction(); else { EnableActions(); UpdateAction(); }
        }

        private void DetectTypedInstallation()
        {
            newDestination = destination.Text;
            try {
                ExistingInstall value = Setup.FindInstallation(destination.Text);
                if (value != null) AddInstallation(value, false);
            } catch (Exception error) { status.Text = error.Message; }
        }

        private void SetInputsEnabled(bool enabled)
        {
            install.Enabled = destination.Enabled = source.Enabled = shortcuts.Enabled = browse.Enabled = newCopy.Enabled = enabled;
            sourceOnly.Enabled = sourceDestination.Enabled = sourceBrowse.Enabled = enabled;
            existing.Enabled = upgrade.Enabled = reinstall.Enabled = uninstall.Enabled = false;
            if (enabled) { EnableActions(); UpdateAction(); }
        }
        private void Report(int value, string text)
        {
            long now = Stopwatch.GetTimestamp(); if (value < 100 && now - lastProgress < Stopwatch.Frequency / 10) return;
            lastProgress = now; BeginInvoke((Action)delegate { progress.Value = Math.Max(0, Math.Min(100, value)); status.Text = text; });
        }
    }
}
