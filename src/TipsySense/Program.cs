using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Options options = Options.Parse(args);
        bool created;
#if TEST
        string mutexName = options.FakePort > 0 ? "TipsySense.Test" : "TipsySense.Main";
#else
        string mutexName = "TipsySense.Main";
#endif
        using (Mutex single = new Mutex(true, mutexName, out created))
        {
            if (!created)
            {
                ShowRunning();
                return;
            }
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (EntryPointNotFoundException)
            {
                SetProcessDPIAware();
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (Helper helper = new Helper(options))
            {
                helper.Start();
                Application.Run(new MainForm(helper));
            }
        }
    }

    static void ShowRunning()
    {
        IntPtr hwnd = FindWindow(null, "Tipsy Sense");
        if (hwnd == IntPtr.Zero) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
        SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string className, string title);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
}

class Options
{
    public string Events;
    public string Data;
#if TEST
    public int FakePort;
#endif
    public List<string> GameExes = new List<string> { "PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping", "PUKEY_GODDESS_SHOT_TRICK" };

    public static Options Parse(string[] args)
    {
        Options o = new Options();
        string bin = AppDomain.CurrentDomain.BaseDirectory;
        o.Events = Path.GetFullPath(Path.Combine(bin, "..", "events.log"));
        o.Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TipsySense");
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            if (args[i] == "--events") o.Events = Path.GetFullPath(args[i + 1]);
            else if (args[i] == "--data") o.Data = Path.GetFullPath(args[i + 1]);
#if TEST
            else if (args[i] == "--fake") o.FakePort = int.Parse(args[i + 1]);
#endif
            else if (args[i] == "--game-exe") o.GameExes = new List<string>(args[i + 1].Split(','));
        }
        Directory.CreateDirectory(o.Data);
        return o;
    }
}
