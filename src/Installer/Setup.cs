using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class SetupError : Exception
{
    public SetupError(string message) : base(message) { }
}

class Setup
{
    public const string Version = "1.3.0";
    const string AppId = "4150720";
    const string GameFolder = "PUKEY_GODDESS_SHOT_TRICK";
    const string GameExe = "PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping.exe";
    const string WebViewKey = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
    static readonly string[] GameProcesses = { "PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping", "PUKEY_GODDESS_SHOT_TRICK" };

    public string Win64;
    public string Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public string StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    public string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TipsySense");
    public string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TipsySense";
#if TEST
    public string SteamOverride;
#endif

    public string ModsDir
    {
        get
        {
            if (Win64 == null) return null;
            if (File.Exists(Path.Combine(Win64, "ue4ss", "UE4SS.dll"))) return Path.Combine(Win64, "ue4ss", "Mods");
            if (File.Exists(Path.Combine(Win64, "UE4SS.dll"))) return Path.Combine(Win64, "Mods");
            return null;
        }
    }

    public string ModDir
    {
        get { return Path.Combine(ModsDir ?? Path.Combine(Win64, "ue4ss", "Mods"), "TipsySense"); }
    }

    public string AppExe
    {
        get { return Path.Combine(ModDir, "bin", "TipsySense.exe"); }
    }

    public bool LoaderInstalled
    {
        get { return ModsDir != null; }
    }

    public bool ModInstalled
    {
        get { return Win64 != null && File.Exists(AppExe); }
    }

    string StateFile
    {
        get { return Path.Combine(Data, "setup.txt"); }
    }

    string SetupCopy
    {
        get { return Path.Combine(Data, "Tipsy Sense Setup.exe"); }
    }

    public static bool WebViewPresent()
    {
        foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (string prefix in new[] { @"SOFTWARE\WOW6432Node\", @"SOFTWARE\" })
            {
                using (RegistryKey k = root.OpenSubKey(prefix + WebViewKey))
                {
                    string pv = k == null ? null : k.GetValue("pv") as string;
                    if (!string.IsNullOrEmpty(pv) && pv != "0.0.0.0") return true;
                }
            }
        }
        return false;
    }

    public bool FindGame()
    {
        string saved = ReadState("game");
        if (saved != null && Accept(saved)) return true;
        foreach (string lib in SteamLibraries())
        {
            string folder = GameFolder;
            string manifest = Path.Combine(lib, "steamapps", "appmanifest_" + AppId + ".acf");
            if (File.Exists(manifest))
            {
                Match m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
                if (m.Success) folder = m.Groups[1].Value;
            }
            if (Accept(Path.Combine(lib, "steamapps", "common", folder))) return true;
        }
        return false;
    }

    public bool Accept(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        foreach (string p in new[] { path, Path.Combine(path, "Binaries", "Win64"), Path.Combine(path, GameFolder, "Binaries", "Win64") })
        {
            if (File.Exists(Path.Combine(p, GameExe)))
            {
                Win64 = Path.GetFullPath(p);
                return true;
            }
        }
        return false;
    }

    IEnumerable<string> SteamLibraries()
    {
        List<string> steam = new List<string>();
#if TEST
        if (SteamOverride != null) steam.Add(SteamOverride);
        else
#endif
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                if (k != null && k.GetValue("SteamPath") is string) steam.Add(((string)k.GetValue("SteamPath")).Replace('/', '\\'));
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                if (k != null && k.GetValue("InstallPath") is string) steam.Add((string)k.GetValue("InstallPath"));
        }
        List<string> libs = new List<string>();
        foreach (string s in steam)
        {
            if (!libs.Contains(s, StringComparer.OrdinalIgnoreCase)) libs.Add(s);
            string vdf = Path.Combine(s, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
            {
                string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                if (!libs.Contains(lib, StringComparer.OrdinalIgnoreCase)) libs.Add(lib);
            }
        }
        return libs;
    }

    public static string Running()
    {
        foreach (string name in GameProcesses.Concat(new[] { "TipsySense" }))
        {
            Process[] list = Process.GetProcessesByName(name);
            bool any = list.Length > 0;
            foreach (Process p in list) p.Dispose();
            if (any) return name == "TipsySense" ? "Tipsy Sense" : "the game";
        }
        return null;
    }

    public void Install()
    {
        if (Win64 == null) throw new SetupError("The game wasn't found. Use Browse to pick its folder.");
        string busy = Running();
        if (busy != null) throw new SetupError("Close " + busy + " first, then try again.");
        bool loaderBefore = LoaderInstalled;
        using (ZipArchive zip = Payload())
        {
            if (!loaderBefore)
            {
                if (File.Exists(Path.Combine(Win64, "dwmapi.dll")))
                    throw new SetupError("Another mod loader is already using dwmapi.dll in the game folder. Install UE4SS 4.0.0 yourself, then run this again.");
                Extract(zip, "loader/", Win64);
            }
            string mod = ModDir;
            foreach (string sub in new[] { "bin", "Scripts", "licenses" })
                if (Directory.Exists(Path.Combine(mod, sub))) Directory.Delete(Path.Combine(mod, sub), true);
            Extract(zip, "mod/", mod);
        }
        EnableInModsTxt();
        Directory.CreateDirectory(Data);
        Shortcut(Path.Combine(Desktop, "Tipsy Sense.lnk"));
        Shortcut(Path.Combine(StartMenu, "Tipsy Sense.lnk"));
        string self = Assembly.GetExecutingAssembly().Location;
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(SetupCopy), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, SetupCopy, true);
        Register();
        List<string> state = new List<string> { "version=" + Version, "game=" + Win64, "mod=" + ModDir };
        string oldLoader = ReadState("loader");
        if (!loaderBefore) state.Add("loader=installed");
        else if (oldLoader == "installed" && string.Equals(ReadState("game"), Win64, StringComparison.OrdinalIgnoreCase)) state.Add("loader=installed");
        else state.Add("loader=existing");
        File.WriteAllLines(StateFile, state);
    }

    public bool Uninstall(bool removeSettings)
    {
        string busy = Running();
        if (busy != null) throw new SetupError("Close " + busy + " first, then try again.");
        string game = ReadState("game");
        if (game != null) Accept(game);
        string mod = ReadState("mod") ?? (Win64 != null ? ModDir : null);
        if (mod != null && Directory.Exists(mod) && File.Exists(Path.Combine(mod, "bin", "TipsySense.exe"))) Directory.Delete(mod, true);
        bool loaderGone = false;
        if (ReadState("loader") == "installed" && Win64 != null && OnlyStockMods())
        {
            string ue = Path.Combine(Win64, "ue4ss");
            if (Directory.Exists(ue)) Directory.Delete(ue, true);
            string proxy = Path.Combine(Win64, "dwmapi.dll");
            if (File.Exists(proxy)) File.Delete(proxy);
            loaderGone = true;
        }
        foreach (string lnk in new[] { Path.Combine(Desktop, "Tipsy Sense.lnk"), Path.Combine(StartMenu, "Tipsy Sense.lnk") })
            if (File.Exists(lnk)) File.Delete(lnk);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        if (File.Exists(StateFile)) File.Delete(StateFile);
        if (Directory.Exists(Data))
        {
            foreach (string f in Directory.GetFiles(Data))
            {
                string n = Path.GetFileName(f);
                if (string.Equals(f, SetupCopy, StringComparison.OrdinalIgnoreCase)) continue;
                if (!removeSettings && n == "settings.txt") continue;
                TryDelete(f);
            }
            foreach (string d in Directory.GetDirectories(Data))
                try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return loaderGone;
    }

    public void RemoveSelfLater()
    {
        string self = Assembly.GetExecutingAssembly().Location;
        bool inData = string.Equals(Path.GetFullPath(self), Path.GetFullPath(SetupCopy), StringComparison.OrdinalIgnoreCase);
        if (!inData && !File.Exists(SetupCopy)) return;
        if (!inData)
        {
            TryDelete(SetupCopy);
            if (Directory.Exists(Data) && !Directory.EnumerateFileSystemEntries(Data).Any()) Directory.Delete(Data);
            return;
        }
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del /f /q \"" + SetupCopy + "\" & rmdir \"" + Data + "\" 2>nul");
        psi.CreateNoWindow = true;
        psi.UseShellExecute = false;
        psi.WorkingDirectory = Path.GetTempPath();
        Process.Start(psi);
    }

    bool OnlyStockMods()
    {
        string mods = Path.Combine(Win64, "ue4ss", "Mods");
        if (!Directory.Exists(mods)) return true;
        HashSet<string> stock = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (ZipArchive zip = Payload())
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                Match m = Regex.Match(e.FullName, "^loader/ue4ss/Mods/([^/]+)/");
                if (m.Success) stock.Add(m.Groups[1].Value);
            }
        return Directory.GetDirectories(mods).All(d => stock.Contains(Path.GetFileName(d)));
    }

    void EnableInModsTxt()
    {
        string txt = Path.Combine(ModsDir, "mods.txt");
        if (!File.Exists(txt)) return;
        string[] lines = File.ReadAllLines(txt);
        bool changed = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (Regex.IsMatch(lines[i], @"^\s*TipsySense\s*:\s*0\s*$"))
            {
                lines[i] = "TipsySense : 1";
                changed = true;
            }
        }
        if (changed) File.WriteAllLines(txt, lines);
    }

    void Shortcut(string lnk)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnk));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s = shell.CreateShortcut(lnk);
        s.TargetPath = AppExe;
        s.WorkingDirectory = Path.GetDirectoryName(AppExe);
        s.IconLocation = AppExe + ",0";
        s.Description = "Tipsy Sense";
        s.Save();
    }

    void Register()
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", "Tipsy Sense");
            k.SetValue("DisplayVersion", Version);
            k.SetValue("DisplayIcon", AppExe);
            k.SetValue("InstallLocation", ModDir);
            k.SetValue("UninstallString", "\"" + SetupCopy + "\" --uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            long bytes = Directory.EnumerateFiles(ModDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
        }
    }

    static ZipArchive Payload()
    {
        Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");
        if (s == null) throw new SetupError("This installer is damaged. Download it again.");
        return new ZipArchive(s, ZipArchiveMode.Read);
    }

    static void Extract(ZipArchive zip, string prefix, string dest)
    {
        string root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            if (!e.FullName.StartsWith(prefix) || e.FullName.EndsWith("/")) continue;
            string target = Path.GetFullPath(Path.Combine(dest, e.FullName.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            e.ExtractToFile(target, true);
        }
    }

    string ReadState(string key)
    {
        if (!File.Exists(StateFile)) return null;
        foreach (string line in File.ReadAllLines(StateFile))
            if (line.StartsWith(key + "=")) return line.Substring(key.Length + 1);
        return null;
    }

    static void TryDelete(string f)
    {
        try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
