using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Helper : IDisposable
{
    const int TickMs = 50;
    const double HeartbeatSeconds = 3;
    const double SqueezeGapSeconds = 2;
    const double NoToyHintSeconds = 20;
    const double AliveSeconds = 0.5;
    const double SearchSeconds = 30;
    const double NoteSeconds = 6;
    const double BatterySeconds = 20;
    const int BatteryFailLimit = 2;
    const double ScanRetrySeconds = 2;
    const double GameCheckSeconds = 1.5;
    const int GameGoneChecks = 2;

    readonly Options options;
    readonly Engine engine;
    readonly Buttplug buttplug;
    readonly EventFeed feed;
    readonly object stateLock = new object();
    readonly object logLock = new object();
    readonly object saveLock = new object();
    readonly StreamWriter logFile;
    readonly string settingsPath;
    readonly string alivePath;
    readonly DateTime started = DateTime.UtcNow;
    Thread worker;
    volatile bool running;
    Pattern pattern;
    readonly List<string> known = new List<string>();
    readonly Dictionary<string, ToySettings> toySettings = new Dictionary<string, ToySettings>();
    readonly int[] feelStrength = (int[])Feel.Strength.Clone();
    readonly int[] feelSeconds = (int[])Feel.Seconds.Clone();
    int defaultMax = 70;
    bool muted;
    bool duel;
    DateTime nextConnect;
    DateTime nextAlive;
    long aliveCount;
    bool aliveFailed;
    DateTime searchUntil;
    DateTime noteUntil;
    bool searchFound;
    DateTime nextScan;
    volatile string scanReason;
    bool paused;
    HashSet<string> lastNames = new HashSet<string>();
    DateTime nextGameCheck;
    bool gameSeen;
    int gameMissing;
    volatile bool gameClosed;

    public Helper(Options options)
    {
        this.options = options;
        logFile = new StreamWriter(Path.Combine(options.Data, "tipsysense.log"), false, Encoding.UTF8);
        settingsPath = Path.Combine(options.Data, "settings.txt");
        LoadSettings();
        engine = new Engine(options);
        buttplug = new Buttplug(Log);
        feed = new EventFeed(options.Events);
        alivePath = Path.Combine(Path.GetDirectoryName(options.Events), "app.alive");
        string fake = "";
#if TEST
        if (options.FakePort > 0) fake = ", fake toys on " + options.FakePort;
#endif
        Log("start, events " + options.Events + ", " + known.Count + " known toys, default max " + defaultMax + fake);
    }

    public void Start()
    {
        running = true;
        worker = new Thread(Loop);
        worker.IsBackground = true;
        worker.Start();
    }

    public bool Muted
    {
        get { lock (stateLock) return muted; }
    }

    public string DataDir
    {
        get { return options.Data; }
    }

#if TEST
    public bool Fake
    {
        get { return options.FakePort > 0; }
    }
#endif

    public bool GameClosed
    {
        get { return gameClosed; }
    }

    public void Scan()
    {
        lock (stateLock)
        {
            paused = false;
            searchUntil = DateTime.UtcNow.AddSeconds(SearchSeconds);
            searchFound = false;
            noteUntil = DateTime.MinValue;
            nextScan = DateTime.MinValue;
        }
        Log("start searching pressed");
    }

    public void StopSearching()
    {
        lock (stateLock)
        {
            paused = true;
            searchUntil = DateTime.MinValue;
            noteUntil = DateTime.MinValue;
        }
        Log("stop searching pressed");
    }

    public void Forget(string name)
    {
        bool removed;
        lock (stateLock)
        {
            removed = known.Remove(name);
            toySettings.Remove(name);
        }
        if (!removed) return;
        SaveSettings();
        Log("forgot " + name);
    }

    public void SetMuted(bool value, string why)
    {
        lock (stateLock)
        {
            muted = value;
            if (value) pattern = null;
        }
        if (value) buttplug.StopAll();
        Log((value ? "stopped by " : "resumed by ") + why);
    }

    public void Test(string name)
    {
        Replace(Pattern.TestBuzz(name), false);
        Log("test buzz " + name);
    }

    public void SetToyOn(string name, bool on)
    {
        lock (stateLock) ToySet(name).On = on;
        SaveSettings();
        Log(name + (on ? " on" : " off"));
    }

    public void SetMotorOn(string name, string key, bool on)
    {
        lock (stateLock) MotorSet(ToySet(name), key).On = on;
        SaveSettings();
        Log(name + " " + key + (on ? " on" : " off"));
    }

    public void SetRange(string name, string key, int min, int max)
    {
        MotorSettings m;
        lock (stateLock)
        {
            m = MotorSet(ToySet(name), key);
            m.Max = Math.Max(5, Math.Min(100, max / 5 * 5));
            m.Min = Math.Max(0, Math.Min(m.Max - 5, min / 5 * 5));
        }
        SaveSettings();
        Log(name + " " + key + " range " + m.Min + "-" + m.Max);
    }

    public void SetFeel(int row, int strength, int seconds)
    {
        if (row < 2 || row > Feel.Rows) return;
        string text;
        lock (stateLock)
        {
            feelStrength[row] = Math.Max(0, Math.Min(100, strength / 5 * 5));
            feelSeconds[row] = Math.Max(1, Math.Min(Feel.MaxSeconds, seconds));
            text = feelStrength[row] + "% " + feelSeconds[row] + "s";
        }
        SaveSettings();
        Log("feel row " + row + " " + text);
    }

    public void ResetFeel()
    {
        lock (stateLock)
        {
            Array.Copy(Feel.Strength, feelStrength, feelStrength.Length);
            Array.Copy(Feel.Seconds, feelSeconds, feelSeconds.Length);
        }
        SaveSettings();
        Log("feel reset to default");
    }

    public void TryRow(int row)
    {
        Pattern p = RowPattern(row);
        if (p == null) return;
        p.Test = true;
        Replace(p, false);
        Log("try row " + row + " " + p.Name + " " + p.Seconds + "s");
    }

    Pattern RowPattern(int row)
    {
        lock (stateLock) return row < 2 || row > Feel.Rows ? null : Pattern.ForRow(row, feelStrength[row], feelSeconds[row]);
    }

    ToySettings ToySet(string name)
    {
        ToySettings t;
        if (!toySettings.TryGetValue(name, out t)) toySettings[name] = t = new ToySettings();
        return t;
    }

    MotorSettings MotorSet(ToySettings t, string key)
    {
        MotorSettings m;
        if (!t.Motors.TryGetValue(key, out m))
        {
            t.Motors[key] = m = new MotorSettings();
            m.Max = defaultMax;
        }
        return m;
    }

    double MotorLevel(string toy, string key, double raw)
    {
        if (raw <= 0) return 0;
        lock (stateLock)
        {
            ToySettings t = ToySet(toy);
            MotorSettings m = MotorSet(t, key);
            if (!t.On || !m.On) return 0;
            return (m.Min + raw * (m.Max - m.Min)) / 100.0;
        }
    }

    bool Replace(Pattern next, bool respectMute)
    {
        lock (stateLock)
        {
            if (respectMute && muted) return false;
            if (pattern != null) next.From = pattern.Level(DateTime.UtcNow);
            pattern = next;
            return true;
        }
    }

    public Status Snapshot()
    {
        Status s = new Status();
        DateTime now = DateTime.UtcNow;
        lock (stateLock)
        {
            s.Muted = muted;
            s.Playing = pattern != null && !pattern.Done(now) ? pattern.Name : null;
            s.Duel = duel;
            s.Searching = scanReason != null;
            s.Paused = paused;
            s.NoNewToys = now < noteUntil;
            s.Known = new List<string>(known);
            s.Settings = new Dictionary<string, ToySettings>();
            foreach (KeyValuePair<string, ToySettings> kv in toySettings) s.Settings[kv.Key] = kv.Value.Copy();
            s.FeelStrength = (int[])feelStrength.Clone();
            s.FeelSeconds = (int[])feelSeconds.Clone();
        }
        s.GameRunning = (now - feed.LastLine).TotalSeconds < HeartbeatSeconds;
        s.EngineMissing = engine.Missing;
        s.Connected = buttplug.Connected;
        s.Toys = buttplug.Toys();
        s.ShowNoToyHint = s.Toys.Count == 0 && (now - started).TotalSeconds > NoToyHintSeconds;
        return s;
    }

    void Loop()
    {
        while (running)
        {
            DateTime now = DateTime.UtcNow;
            try
            {
                KeepAlive(now);
                WatchGame(now);
                KeepConnected(now);
                ManageToys(now);
                foreach (string line in feed.Poll()) Handle(line);
                Drive(now);
            }
            catch (Exception e)
            {
                Log("loop error " + e);
            }
            Thread.Sleep(TickMs);
        }
    }

    void KeepAlive(DateTime now)
    {
        if (now < nextAlive) return;
        nextAlive = now.AddSeconds(AliveSeconds);
        aliveCount++;
        try
        {
            File.WriteAllText(alivePath, started.Ticks + ":" + aliveCount);
            if (aliveFailed) Log("alive file written again");
            aliveFailed = false;
        }
        catch (Exception e)
        {
            if (!aliveFailed) Log("alive file failed: " + e.Message);
            aliveFailed = true;
        }
    }

    void WatchGame(DateTime now)
    {
        if (now < nextGameCheck || gameClosed) return;
        nextGameCheck = now.AddSeconds(GameCheckSeconds);
        bool running = false;
        foreach (string name in options.GameExes)
        {
            Process[] list = Process.GetProcessesByName(name);
            if (list.Length > 0) running = true;
            foreach (Process p in list) p.Dispose();
        }
        if (running)
        {
            if (!gameSeen) Log("game seen");
            gameSeen = true;
            gameMissing = 0;
            return;
        }
        if (!gameSeen || ++gameMissing < GameGoneChecks) return;
        StopPattern("game closed");
        Log("game closed, closing");
        gameClosed = true;
    }

    void KeepConnected(DateTime now)
    {
        if (buttplug.Connected && engine.Running) return;
        if (now < nextConnect) return;
        nextConnect = now.AddSeconds(3);
        if (!engine.Running)
        {
            if (!engine.Start())
            {
                Log("engine missing");
                return;
            }
            Log("engine started on port " + engine.Port);
            Thread.Sleep(500);
        }
        buttplug.Connect(engine.Port);
    }

    void ManageToys(DateTime now)
    {
        if (!buttplug.Connected) return;
        List<Toy> toys = buttplug.Toys();
        HashSet<string> names = new HashSet<string>();
        bool added = false;
        foreach (Toy t in toys)
        {
            names.Add(t.Name);
            lock (stateLock)
            {
                if (!known.Contains(t.Name))
                {
                    known.Add(t.Name);
                    added = true;
                }
                ToySettings ts = ToySet(t.Name);
                foreach (Motor m in t.Motors)
                {
                    if (ts.Motors.ContainsKey(m.Key)) continue;
                    MotorSet(ts, m.Key);
                    added = true;
                }
                if (!lastNames.Contains(t.Name) && now < searchUntil) searchFound = true;
            }
            if (t.BatterySensor >= 0 && now >= t.NextBattery)
            {
                t.NextBattery = now.AddSeconds(BatterySeconds);
                buttplug.ReadBattery(t);
            }
            if (t.BatteryFails >= BatteryFailLimit)
            {
                Log(t.Name + " stopped answering, restarting the toy service");
                engine.Stop();
                return;
            }
        }
        foreach (string n in names) if (!lastNames.Contains(n)) Log("toy found " + n);
        foreach (string n in lastNames) if (!names.Contains(n)) Log("toy lost " + n);
        lastNames = names;
        if (added) SaveSettings();
        string why;
        lock (stateLock)
        {
            if (searchUntil != DateTime.MinValue && now >= searchUntil)
            {
                searchUntil = DateTime.MinValue;
                if (!searchFound) noteUntil = now.AddSeconds(NoteSeconds);
                Log("look for toys ended, " + (searchFound ? "found a toy" : "nothing new"));
            }
            why = paused ? null : now < searchUntil ? "button" : names.Count == 0 ? "no toys" : known.Exists(n => !names.Contains(n)) ? "known toy away" : null;
        }
        if (why != scanReason) Log(why != null ? "scanning (" + why + ")" : paused ? "scanning stopped (button)" : "scanning stopped, every known toy is here");
        scanReason = why;
        if (why != null && !buttplug.Scanning && now >= nextScan)
        {
            nextScan = now.AddSeconds(ScanRetrySeconds);
            buttplug.StartScanning();
        }
        else if (why == null && buttplug.Scanning)
        {
            buttplug.StopScanning();
        }
    }

    void Handle(string line)
    {
        string e = EventFeed.Field(line, "e");
        if (e == null || e == "hb")
        {
            if (e == "hb") lock (stateLock) duel = EventFeed.Field(line, "duel") == "true";
            return;
        }
        Log("event " + line);
        if (e == "drink")
        {
            int abv;
            if (int.TryParse(EventFeed.Field(line, "abv"), out abv)) Play(RowPattern(Feel.RowFor(abv)));
        }
        else if (e == "vomit")
        {
            Play(RowPattern(Feel.Rows));
        }
        else if (e == "stop")
        {
            StopPattern("game " + EventFeed.Field(line, "why"));
        }
    }

    void Play(Pattern p)
    {
        if (p == null) return;
        if (!Replace(p, true)) return;
        Log("play row " + p.Row + " " + p.Name + " " + p.Seconds + "s");
    }

    void StopPattern(string why)
    {
        bool had;
        lock (stateLock)
        {
            had = pattern != null;
            pattern = null;
        }
        buttplug.StopAll();
        foreach (Toy t in buttplug.Toys()) foreach (Motor m in t.Motors) m.Sent = 0;
        Log("stop (" + why + ")" + (had ? "" : " idle"));
    }

    void Drive(DateTime now)
    {
        Pattern p;
        double level;
        lock (stateLock)
        {
            p = pattern;
            if (p != null && p.Done(now)) pattern = null;
            level = p == null ? 0 : p.Level(now);
        }
        if (p != null && !p.Test && (now - feed.LastLine).TotalSeconds > HeartbeatSeconds)
        {
            StopPattern("no heartbeat");
            return;
        }
        foreach (Toy toy in buttplug.Toys()) DriveToy(toy, p != null && p.Target != null && p.Target != toy.Name ? 0 : level, now);
    }

    void DriveToy(Toy toy, double raw, DateTime now)
    {
        if ((now - toy.LastSend).TotalMilliseconds < toy.GapMs) return;
        List<Motor> changed = new List<Motor>();
        foreach (Motor m in toy.Motors)
        {
            double level = MotorLevel(toy.Name, m.Key, raw);
            int target;
            if (m.Kind == "Constrict")
            {
                target = (int)Math.Round(level * m.Steps, MidpointRounding.AwayFromZero);
                if (target != 0 && (now - m.Changed).TotalSeconds < SqueezeGapSeconds) continue;
            }
            else
            {
                target = level <= 0 ? 0 : Math.Max(1, (int)Math.Round(level * m.Steps, MidpointRounding.AwayFromZero));
            }
            if (target == m.Sent) continue;
            m.Sent = target;
            m.Changed = now;
            changed.Add(m);
        }
        if (changed.Count == 0) return;
        toy.LastSend = now;
        buttplug.Output(toy, changed);
    }

    void LoadSettings()
    {
        if (!File.Exists(settingsPath)) return;
        foreach (string line in File.ReadAllLines(settingsPath))
        {
            int v;
            if (line.StartsWith("cap=") && int.TryParse(line.Substring(4), out v)) defaultMax = Math.Max(5, Math.Min(100, v / 5 * 5));
            if (line.StartsWith("toy=") && line.Length > 4 && !known.Contains(line.Substring(4))) known.Add(line.Substring(4));
            if (line.StartsWith("toyoff=") && line.Length > 7) ToySet(line.Substring(7)).On = false;
            if (line.StartsWith("motor=")) LoadMotor(line.Substring(6));
            if (line.StartsWith("feel=")) LoadFeel(line.Substring(5));
        }
    }

    void LoadFeel(string text)
    {
        string[] p = text.Split('|');
        int row, strength, seconds;
        if (p.Length != 3 || !int.TryParse(p[0], out row) || !int.TryParse(p[1], out strength) || !int.TryParse(p[2], out seconds)) return;
        if (row < 2 || row > Feel.Rows) return;
        feelStrength[row] = Math.Max(0, Math.Min(100, strength / 5 * 5));
        feelSeconds[row] = Math.Max(1, Math.Min(Feel.MaxSeconds, seconds));
    }

    void LoadMotor(string text)
    {
        string[] p = text.Split('|');
        if (p.Length < 5) return;
        int n = p.Length;
        int min, max;
        if (!int.TryParse(p[n - 2], out min) || !int.TryParse(p[n - 1], out max)) return;
        string name = string.Join("|", p, 0, n - 4);
        MotorSettings m = MotorSet(ToySet(name), p[n - 4]);
        m.On = p[n - 3] != "0";
        m.Max = Math.Max(5, Math.Min(100, max));
        m.Min = Math.Max(0, Math.Min(m.Max - 5, min));
    }

    void SaveSettings()
    {
        StringBuilder text = new StringBuilder();
        lock (stateLock)
        {
            foreach (string n in known)
            {
                text.Append("toy=" + n + Environment.NewLine);
                ToySettings t;
                if (!toySettings.TryGetValue(n, out t)) continue;
                if (!t.On) text.Append("toyoff=" + n + Environment.NewLine);
                foreach (KeyValuePair<string, MotorSettings> kv in t.Motors)
                    text.Append("motor=" + n + "|" + kv.Key + "|" + (kv.Value.On ? 1 : 0) + "|" + kv.Value.Min + "|" + kv.Value.Max + Environment.NewLine);
            }
            for (int r = 2; r <= Feel.Rows; r++)
                if (feelStrength[r] != Feel.Strength[r] || feelSeconds[r] != Feel.Seconds[r])
                    text.Append("feel=" + r + "|" + feelStrength[r] + "|" + feelSeconds[r] + Environment.NewLine);
        }
        lock (saveLock)
        {
            try { File.WriteAllText(settingsPath, text.ToString()); }
            catch (IOException e) { Log("settings not saved " + e.Message); }
        }
    }

    public void Log(string s)
    {
        lock (logLock)
        {
            logFile.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s);
            logFile.Flush();
        }
    }

    public void Dispose()
    {
        running = false;
        if (worker != null) worker.Join(2000);
        buttplug.StopAll();
        Thread.Sleep(200);
        buttplug.Dispose();
        engine.Dispose();
        try { File.Delete(alivePath); } catch (Exception) { }
        Log("closed");
        lock (logLock) logFile.Dispose();
    }
}

class Status
{
    public bool Muted;
    public bool Duel;
    public bool GameRunning;
    public bool EngineMissing;
    public bool Connected;
    public bool ShowNoToyHint;
    public bool Searching;
    public bool Paused;
    public bool NoNewToys;
    public List<string> Known;
    public string Playing;
    public List<Toy> Toys;
    public Dictionary<string, ToySettings> Settings;
    public int[] FeelStrength;
    public int[] FeelSeconds;
}

class MotorSettings
{
    public bool On = true;
    public int Min;
    public int Max = 70;
}

class ToySettings
{
    public bool On = true;
    public Dictionary<string, MotorSettings> Motors = new Dictionary<string, MotorSettings>();

    public ToySettings Copy()
    {
        ToySettings c = new ToySettings();
        c.On = On;
        foreach (KeyValuePair<string, MotorSettings> kv in Motors)
        {
            MotorSettings m = new MotorSettings();
            m.On = kv.Value.On;
            m.Min = kv.Value.Min;
            m.Max = kv.Value.Max;
            c.Motors[kv.Key] = m;
        }
        return c;
    }
}

class EventFeed
{
    readonly string path;
    long position = -1;
    string partial = "";

    public DateTime LastLine = DateTime.MinValue;

    public EventFeed(string path)
    {
        this.path = path;
    }

    public List<string> Poll()
    {
        List<string> lines = new List<string>();
        FileInfo info = new FileInfo(path);
        if (!info.Exists)
        {
            position = 0;
            return lines;
        }
        long length = info.Length;
        if (position < 0)
        {
            position = length;
            return lines;
        }
        if (length < position)
        {
            position = 0;
            partial = "";
        }
        if (length == position) return lines;
        byte[] data;
        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            fs.Seek(position, SeekOrigin.Begin);
            data = new byte[length - position];
            int read = 0;
            while (read < data.Length)
            {
                int n = fs.Read(data, read, data.Length - read);
                if (n <= 0) break;
                read += n;
            }
            position += read;
            if (read < data.Length) Array.Resize(ref data, read);
        }
        string text = partial + Encoding.UTF8.GetString(data);
        string[] parts = text.Split('\n');
        partial = parts[parts.Length - 1];
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string line = parts[i].Trim();
            if (line.Length > 0) lines.Add(line);
        }
        if (lines.Count > 0) LastLine = DateTime.UtcNow;
        return lines;
    }

    public static string Field(string line, string key)
    {
        Match m = Regex.Match(line, "\"" + key + "\":(?:\"([^\"]*)\"|([^,}]+))");
        if (!m.Success) return null;
        return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value.Trim();
    }
}
