using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class SetupForm : Form
{
    static readonly Color Bg = Color.FromArgb(14, 14, 14);
    static readonly Color Panel = Color.FromArgb(21, 21, 21);
    static readonly Color Card = Color.FromArgb(28, 28, 28);
    static readonly Color Line = Color.FromArgb(31, 31, 31);
    static readonly Color Line2 = Color.FromArgb(45, 45, 45);
    static readonly Color Text1 = Color.FromArgb(238, 238, 238);
    static readonly Color Soft = Color.FromArgb(206, 206, 206);
    static readonly Color Muted = Color.FromArgb(146, 146, 146);
    static readonly Color Accent = Color.FromArgb(232, 232, 232);
    static readonly Color Ink = Color.FromArgb(15, 15, 15);
    static readonly Color Good = ColorTranslator.FromHtml("#7ee0b5");
    static readonly Color Bad = ColorTranslator.FromHtml("#ff8fa8");
    static readonly Color Warn = ColorTranslator.FromHtml("#f5c58a");
    const string WebViewUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    readonly Setup setup;
    readonly float k;
    readonly Label title = new Label();
    readonly Label sub = new Label();
    readonly Panel box = new Panel();
    readonly Label gameValue = new Label();
    readonly Label loaderValue = new Label();
    readonly Label modValue = new Label();
    readonly Label webValue = new LinkLabel();
    readonly Button browse;
    readonly CheckBox wipe = new CheckBox();
    readonly Label status = new Label();
    readonly Button primary;
    readonly Button second;
    readonly Button close;
    string mode;

    public SetupForm(Setup setup, bool uninstall)
    {
        this.setup = setup;
        k = DeviceDpi / 96f;
        Text = "Tipsy Sense Setup";
        BackColor = Bg;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.75f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = S(560, 392);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        Place(title, 24, 20, 400, 34);
        title.Font = new Font("Segoe UI Semibold", 17f);
        Place(sub, 26, 54, 500, 20);
        sub.ForeColor = Muted;

        box.BackColor = Panel;
        box.Bounds = R(24, 88, 512, 176);
        box.Paint += (s, e) => { using (Pen p = new Pen(Line2)) e.Graphics.DrawRectangle(p, 0, 0, box.Width - 1, box.Height - 1); };
        Controls.Add(box);
        Row(0, "Game", gameValue);
        Row(1, "Mod loader (UE4SS)", loaderValue);
        Row(2, "Tipsy Sense", modValue);
        Row(3, "Window part (WebView2)", webValue);
        ((LinkLabel)webValue).LinkColor = Warn;
        ((LinkLabel)webValue).ActiveLinkColor = Text1;
        ((LinkLabel)webValue).LinkClicked += delegate { Process.Start(WebViewUrl); };
        browse = MakeButton("Browse", false);
        browse.Bounds = R(410, 9, 90, 28);
        browse.Click += delegate { Browse(); };
        box.Controls.Add(browse);
        browse.BringToFront();

        wipe.Text = "Also delete my saved toys and Feel settings";
        wipe.ForeColor = Soft;
        wipe.FlatStyle = FlatStyle.Flat;
        wipe.Bounds = R(26, 96, 500, 24);
        Controls.Add(wipe);

        Place(status, 26, 300, 510, 44);
        status.ForeColor = Soft;

        primary = MakeButton("Install", true);
        primary.Bounds = R(406, 348, 130, 32);
        primary.Click += delegate { Primary(); };
        second = MakeButton("Uninstall", false);
        second.Bounds = R(270, 348, 126, 32);
        second.Click += delegate { Second(); };
        close = MakeButton("Close", false);
        close.Bounds = R(24, 348, 90, 32);
        close.Click += delegate { Close(); };
        Controls.AddRange(new Control[] { primary, second, close });

        if (setup.Win64 == null) setup.FindGame();
        View(uninstall ? "uninstall" : "main");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
    }

    void View(string next)
    {
        mode = next;
        bool installed = setup.ModInstalled;
        bool un = mode == "uninstall" || mode == "removed";
        title.Text = un ? "Uninstall Tipsy Sense" : "Tipsy Sense";
        sub.Text = un ? "Removes the mod and its shortcuts. Your game saves are never touched." : "Version " + Setup.Version + ". Your toys react to every drink you take.";
        box.Visible = !un;
        status.Bounds = un ? R(26, 132, 510, 44) : R(26, 300, 510, 44);
        wipe.Visible = mode == "uninstall";
        browse.Visible = mode == "main";
        gameValue.Text = setup.Win64 == null ? "Not found, press Browse" : Shorten(Path.GetFullPath(Path.Combine(setup.Win64, "..", "..", "..")));
        gameValue.ForeColor = setup.Win64 == null ? Warn : Soft;
        loaderValue.Text = setup.Win64 == null ? "-" : setup.LoaderInstalled ? "Already installed" : "Will be installed";
        loaderValue.ForeColor = Soft;
        modValue.Text = setup.Win64 == null ? "-" : installed ? "Installed, will be updated" : "Will be installed";
        modValue.ForeColor = Soft;
        bool web = Setup.WebViewPresent();
        webValue.Text = web ? "Ready" : "Missing, get it from Microsoft";
        webValue.ForeColor = web ? Soft : Warn;
        ((LinkLabel)webValue).LinkArea = web ? new LinkArea(0, 0) : new LinkArea(0, webValue.Text.Length);
        if (mode == "main")
        {
            primary.Text = installed ? "Update" : "Install";
            primary.Enabled = setup.Win64 != null;
            second.Visible = installed;
            second.Text = "Uninstall";
            close.Text = "Close";
            Say(setup.Win64 == null ? "Pick the game's folder with Browse. It's the folder Steam opens from Manage > Browse local files." : "", Soft);
        }
        else if (mode == "done")
        {
            primary.Text = "Open Tipsy Sense";
            primary.Enabled = true;
            second.Visible = false;
            close.Text = "Close";
            modValue.Text = "Installed";
            loaderValue.Text = "Ready";
            modValue.ForeColor = loaderValue.ForeColor = Good;
        }
        else if (mode == "uninstall")
        {
            primary.Text = "Uninstall";
            primary.Enabled = true;
            second.Visible = false;
            close.Text = "Cancel";
            Say("", Soft);
        }
        else if (mode == "removed")
        {
            primary.Visible = false;
            second.Visible = false;
            close.Text = "Close";
        }
    }

    void Primary()
    {
        if (mode == "done")
        {
            Process.Start(new ProcessStartInfo(setup.AppExe) { WorkingDirectory = Path.GetDirectoryName(setup.AppExe) });
            Close();
            return;
        }
        if (primary.Text == "Try as administrator")
        {
            Elevate();
            return;
        }
        Run(mode == "uninstall");
    }

    void Second()
    {
        View("uninstall");
    }

    void Run(bool uninstall)
    {
        UseWaitCursor = true;
        primary.Enabled = second.Enabled = close.Enabled = browse.Enabled = false;
        Say(uninstall ? "Removing..." : "Installing...", Soft);
        Refresh();
        try
        {
            if (uninstall)
            {
                bool loader = setup.Uninstall(wipe.Checked);
                View("removed");
                Say("Tipsy Sense was removed." + (loader ? " The mod loader it added was removed too." : ""), Good);
            }
            else
            {
                setup.Install();
                View("done");
                Say("All set. Open Tipsy Sense, then start the game. Turn your toy on and it shows up in the list.", Good);
            }
        }
        catch (SetupError e)
        {
            View(mode);
            Say(e.Message, Bad);
        }
        catch (UnauthorizedAccessException)
        {
            View(mode);
            Say("Windows blocked writing to the game folder. Try again as administrator.", Bad);
            primary.Text = "Try as administrator";
            primary.Enabled = true;
        }
        catch (IOException e)
        {
            View(mode);
            Say("Something is still using a file: " + e.Message, Bad);
        }
        finally
        {
            UseWaitCursor = false;
            second.Enabled = close.Enabled = browse.Enabled = true;
        }
    }

    void Elevate()
    {
        string args = (mode == "uninstall" ? "--uninstall " : "") + (setup.Win64 != null ? "--game \"" + setup.Win64 + "\"" : "");
        try
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, args) { Verb = "runas", UseShellExecute = true });
            Close();
        }
        catch (Win32Exception)
        {
            Say("Administrator rights were not given.", Bad);
        }
    }

    void Browse()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog())
        {
            d.Description = "Pick the Drunken Goddess Reflux game folder";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (setup.Accept(d.SelectedPath)) View("main");
            else Say("The game wasn't found in that folder. Pick the folder Steam opens from Manage > Browse local files.", Bad);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (mode == "removed") setup.RemoveSelfLater();
        base.OnFormClosed(e);
    }

    void Say(string text, Color color)
    {
        status.Text = text;
        status.ForeColor = color;
    }

    void Row(int i, string name, Label value)
    {
        Label n = new Label();
        n.Text = name;
        n.ForeColor = Muted;
        n.Bounds = R(16, 14 + i * 40, 180, 22);
        value.Bounds = R(196, 14 + i * 40, i == 0 ? 206 : 300, 22);
        value.AutoEllipsis = true;
        box.Controls.Add(n);
        box.Controls.Add(value);
        if (i > 0)
        {
            Panel sep = new Panel();
            sep.BackColor = Line;
            sep.Bounds = R(12, i * 40 + 4, 488, 1);
            box.Controls.Add(sep);
        }
    }

    Button MakeButton(string text, bool main)
    {
        Button b = new Button();
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.Cursor = Cursors.Hand;
        b.BackColor = main ? Accent : Panel;
        b.ForeColor = main ? Ink : Soft;
        b.FlatAppearance.BorderColor = main ? Accent : Line2;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = main ? Color.White : Card;
        b.FlatAppearance.MouseDownBackColor = main ? Soft : Line2;
        if (main) b.Font = new Font("Segoe UI Semibold", 9.75f);
        b.EnabledChanged += delegate { b.BackColor = !b.Enabled ? Card : main ? Accent : Panel; b.ForeColor = !b.Enabled ? Muted : main ? Ink : Soft; };
        return b;
    }

    static string Shorten(string path)
    {
        string[] parts = path.Split('\\');
        string shown = parts.Length <= 4 ? path : parts[0] + "\\...\\" + string.Join("\\", parts.Skip(parts.Length - 2));
        return shown.Length > 1 && shown[1] == ':' ? char.ToUpperInvariant(shown[0]) + shown.Substring(1) : shown;
    }

    void Place(Label l, int x, int y, int w, int h)
    {
        l.Bounds = R(x, y, w, h);
        Controls.Add(l);
    }

    Size S(int w, int h)
    {
        return new Size((int)(w * k), (int)(h * k));
    }

    Rectangle R(int x, int y, int w, int h)
    {
        return new Rectangle((int)(x * k), (int)(y * k), (int)(w * k), (int)(h * k));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
