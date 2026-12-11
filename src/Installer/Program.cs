using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Setup setup = new Setup();
        bool uninstall = false;
        string game = null;
#if TEST
        string silent = null;
        bool removeSettings = false;
#endif
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--uninstall") uninstall = true;
            else if (args[i] == "--game" && i + 1 < args.Length) game = args[++i];
#if TEST
            else if (args[i] == "--sandbox" && i + 1 < args.Length)
            {
                string dir = Path.GetFullPath(args[++i]);
                setup.Desktop = Path.Combine(dir, "Desktop");
                setup.StartMenu = Path.Combine(dir, "StartMenu");
                setup.Data = Path.Combine(dir, "Data");
                setup.UninstallKey += "-Sandbox";
            }
            else if (args[i] == "--steam" && i + 1 < args.Length) setup.SteamOverride = args[++i];
            else if (args[i] == "--silent" && i + 1 < args.Length) silent = args[++i];
            else if (args[i] == "--remove-settings") removeSettings = true;
#endif
        }
        if (game != null) setup.Accept(game);
#if TEST
        if (silent != null)
        {
            if (game == null) setup.FindGame();
            string result;
            int code = 0;
            try
            {
                if (silent == "uninstall") result = "ok loader-removed=" + setup.Uninstall(removeSettings).ToString().ToLower();
                else
                {
                    setup.Install();
                    result = "ok game=" + setup.Win64;
                }
            }
            catch (Exception e)
            {
                result = "error " + e.GetType().Name + ": " + e.Message;
                code = 2;
            }
            Directory.CreateDirectory(setup.Data);
            File.WriteAllText(Path.Combine(setup.Data, "..", "result.txt"), result);
            if (silent == "uninstall") setup.RemoveSelfLater();
            return code;
        }
#endif
        try
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
        }
        catch (EntryPointNotFoundException)
        {
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupForm(setup, uninstall));
        return 0;
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);
}
