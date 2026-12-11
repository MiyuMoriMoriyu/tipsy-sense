using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

class MainForm : Form
{
    const int HotkeyId = 1;
    const int WmHotkey = 0x0312;
    const string Host = "app.tipsysense";
    const string RuntimeUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    static readonly Color Back = Color.FromArgb(14, 14, 14);
    static readonly Color Text1 = Color.FromArgb(235, 235, 235);
    static readonly Color Text2 = Color.FromArgb(160, 160, 160);

    readonly Helper helper;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Timer refresh = new Timer();
#if TEST
    readonly Timer probe = new Timer();
    bool probing;
#endif
    readonly string uiDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui");
    WebView2 view;
    CoreWebView2 core;
    string lastState;
    bool ready;
    bool hotkey;

    public MainForm(Helper helper)
    {
        this.helper = helper;
        Text = "Tipsy Sense";
        BackColor = Back;
        StartPosition = FormStartPosition.CenterScreen;
        float scale = DeviceDpi / 96f;
        ClientSize = new Size((int)(960 * scale), (int)(600 * scale));
        MinimumSize = new Size((int)(780 * scale), (int)(500 * scale));
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        refresh.Interval = 200;
        refresh.Tick += delegate
        {
            if (helper.GameClosed) Close();
            else Push();
        };
#if TEST
        probe.Interval = 100;
        probe.Tick += delegate { Probe(); };
#endif
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        hotkey = RegisterHotKey(Handle, HotkeyId, 0x0001 | 0x0002 | 0x4000, (uint)Keys.P);
        helper.Log("panic key " + (hotkey ? "registered" : "unavailable"));
        refresh.Start();
        Init();
    }

    async void Init()
    {
        try
        {
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(helper.DataDir, "WebView2"));
            view = new WebView2();
            view.DefaultBackgroundColor = Back;
            view.Dock = DockStyle.Fill;
            Controls.Add(view);
            await view.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            helper.Log("window: WebView2 Runtime missing");
            ShowProblem("Tipsy Sense needs the Microsoft Edge WebView2 Runtime to show this window. Your toys still follow the game while Tipsy Sense is open.", true);
            return;
        }
        catch (Exception ex)
        {
            helper.Log("window error " + ex);
            ShowProblem("The window could not start: " + ex.Message, false);
            return;
        }
        core = view.CoreWebView2;
        CoreWebView2Settings s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDevToolsEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        core.SetVirtualHostNameToFolderMapping(Host, uiDir, CoreWebView2HostResourceAccessKind.Deny);
        core.NavigationStarting += (sender, args) => { if (!args.Uri.StartsWith("https://" + Host + "/")) args.Cancel = true; };
        core.NewWindowRequested += (sender, args) => { args.Handled = true; };
        core.WebMessageReceived += OnMessage;
        core.NavigationCompleted += delegate
        {
            ready = true;
            lastState = null;
            Push();
        };
        core.Navigate("https://" + Host + "/index.html");
#if TEST
        if (helper.Fake) probe.Start();
#endif
    }

    void ShowProblem(string text, bool offerRuntime)
    {
        if (view != null)
        {
            Controls.Remove(view);
            view.Dispose();
            view = null;
        }
        Panel panel = new Panel();
        panel.Dock = DockStyle.Fill;
        panel.Padding = new Padding(40);
        Label label = new Label();
        label.Text = text;
        label.ForeColor = Text1;
        label.Font = new Font("Segoe UI", 12f);
        label.Dock = DockStyle.Top;
        label.Height = 90;
        if (offerRuntime)
        {
            LinkLabel link = new LinkLabel();
            link.Text = "Get the WebView2 Runtime from Microsoft, then open Tipsy Sense again";
            link.Font = new Font("Segoe UI", 11f);
            link.LinkColor = Text1;
            link.ActiveLinkColor = Text2;
            link.Dock = DockStyle.Top;
            link.Height = 40;
            link.LinkClicked += delegate { Process.Start(RuntimeUrl); };
            panel.Controls.Add(link);
        }
        panel.Controls.Add(label);
        Controls.Add(panel);
    }

    void Push()
    {
        if (core == null || !ready) return;
        Status s = helper.Snapshot();
        Dictionary<string, object> state = new Dictionary<string, object>();
        state["game"] = !s.GameRunning ? "off" : s.Duel ? "duel" : "on";
        state["listening"] = !s.Muted;
        state["playing"] = s.Playing;
        state["engine"] = s.EngineMissing ? "missing" : s.Connected ? "ok" : "starting";
        state["hint"] = s.ShowNoToyHint && !s.EngineMissing;
        state["hotkey"] = hotkey;
        state["searching"] = s.Searching;
        state["nonew"] = s.NoNewToys;
        state["paused"] = s.Paused;
        List<string> order = new List<string>(s.Known);
        s.Toys.Sort((x, y) => x.Index.CompareTo(y.Index));
        foreach (Toy t in s.Toys) if (!order.Contains(t.Name)) order.Add(t.Name);
        List<object> toys = new List<object>();
        foreach (string name in order)
        {
            int n = 0;
            foreach (Toy t in s.Toys)
            {
                if (t.Name != name) continue;
                n++;
                Dictionary<string, object> tv = ToyState(n == 1 ? name : name + "#" + n, name, true, s);
                tv["battery"] = t.Battery;
                tv["motors"] = Motors(t, s);
                toys.Add(tv);
            }
            if (n == 0) toys.Add(ToyState(name, name, false, s));
        }
        state["toys"] = toys;
        List<object> feel = new List<object>();
        for (int r = 1; r <= Feel.Rows; r++)
        {
            Dictionary<string, object> fv = new Dictionary<string, object>();
            fv["row"] = r;
            fv["strength"] = s.FeelStrength[r];
            fv["seconds"] = s.FeelSeconds[r];
            feel.Add(fv);
        }
        state["feel"] = feel;
        string text = json.Serialize(state);
        if (text == lastState) return;
        lastState = text;
        core.PostWebMessageAsJson(text);
    }

    static Dictionary<string, object> ToyState(string key, string name, bool here, Status s)
    {
        ToySettings ts;
        Dictionary<string, object> tv = new Dictionary<string, object>();
        tv["key"] = key;
        tv["name"] = name;
        tv["here"] = here;
        tv["on"] = !s.Settings.TryGetValue(name, out ts) || ts.On;
        return tv;
    }

    static List<object> Motors(Toy t, Status s)
    {
        ToySettings ts;
        s.Settings.TryGetValue(t.Name, out ts);
        List<object> motors = new List<object>();
        foreach (Motor m in t.Motors)
        {
            MotorSettings ms = null;
            if (ts != null) ts.Motors.TryGetValue(m.Key, out ms);
            Dictionary<string, object> mv = new Dictionary<string, object>();
            mv["key"] = m.Key;
            mv["kind"] = m.Kind;
            mv["level"] = m.Steps > 0 ? (int)Math.Round(100.0 * Math.Abs(m.Sent) / m.Steps) : 0;
            mv["on"] = ms == null || ms.On;
            mv["min"] = ms == null ? 0 : ms.Min;
            mv["max"] = ms == null ? 70 : ms.Max;
            motors.Add(mv);
        }
        return motors;
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        Dictionary<string, object> m;
        try
        {
            m = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
        }
        catch (Exception)
        {
            return;
        }
        object cmd;
        if (m == null || !m.TryGetValue("cmd", out cmd)) return;
        string name = Field(m, "name");
        string motor = Field(m, "motor");
        switch (cmd as string)
        {
            case "stop":
                helper.SetMuted(true, "button");
                break;
            case "resume":
                helper.SetMuted(false, "button");
                break;
            case "test":
                if (name != null) helper.Test(name);
                break;
            case "toy":
                if (name != null && m.ContainsKey("on")) helper.SetToyOn(name, m["on"] is bool && (bool)m["on"]);
                break;
            case "motor":
                if (name != null && motor != null && m.ContainsKey("on")) helper.SetMotorOn(name, motor, m["on"] is bool && (bool)m["on"]);
                break;
            case "range":
                if (name != null && motor != null && m.ContainsKey("min") && m["min"] is int && m.ContainsKey("max") && m["max"] is int)
                    helper.SetRange(name, motor, (int)m["min"], (int)m["max"]);
                break;
            case "scan":
                helper.Scan();
                break;
            case "stopscan":
                helper.StopSearching();
                break;
            case "logs":
                Process.Start("explorer.exe", "\"" + helper.DataDir + "\"");
                break;
            case "forget":
                if (name != null) helper.Forget(name);
                break;
            case "feel":
                if (Number(m, "row") > 0 && Number(m, "strength") >= 0 && Number(m, "seconds") > 0)
                    helper.SetFeel(Number(m, "row"), Number(m, "strength"), Number(m, "seconds"));
                break;
            case "feelreset":
                helper.ResetFeel();
                break;
            case "try":
                if (Number(m, "row") > 0) helper.TryRow(Number(m, "row"));
                break;
        }
        Push();
    }

    static string Field(Dictionary<string, object> m, string key)
    {
        object v;
        return m.TryGetValue(key, out v) ? v as string : null;
    }

    static int Number(Dictionary<string, object> m, string key)
    {
        object v;
        return m.TryGetValue(key, out v) && v is int ? (int)v : -1;
    }

#if TEST
    async void Probe()
    {
        if (core == null || !ready || probing) return;
        string cmdPath = Path.Combine(helper.DataDir, "ui.cmd");
        if (!File.Exists(cmdPath)) return;
        probing = true;
        try
        {
            string script = File.ReadAllText(cmdPath);
            File.Delete(cmdPath);
            string result = await core.ExecuteScriptAsync(script);
            string outPath = Path.Combine(helper.DataDir, "ui.out");
            File.WriteAllText(outPath + ".tmp", result);
            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(outPath + ".tmp", outPath);
        }
        catch (Exception ex)
        {
            helper.Log("probe error " + ex.Message);
        }
        probing = false;
    }
#endif

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        refresh.Stop();
#if TEST
        probe.Stop();
#endif
        if (hotkey) UnregisterHotKey(Handle, HotkeyId);
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            helper.SetMuted(true, "panic key");
            Push();
        }
        base.WndProc(ref m);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
