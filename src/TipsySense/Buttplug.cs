using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

class Motor
{
    public int Index;
    public string Kind;
    public string Key;
    public int Steps;
    public bool Rotate;
    public int Sent;
    public DateTime Changed;
}

class Toy
{
    public int Index;
    public string Name;
    public int GapMs;
    public DateTime LastSend;
    public int BatterySensor = -1;
    public int BatteryMax = 100;
    public int Battery = -1;
    public int BatteryFails;
    public DateTime NextBattery;
    public List<Motor> Motors = new List<Motor>();
}

class Buttplug : IDisposable
{
    const double BatteryRetrySeconds = 3;

    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly object sendLock = new object();
    readonly object toyLock = new object();
    readonly Dictionary<int, Toy> toys = new Dictionary<int, Toy>();
    readonly Dictionary<int, Toy> batteryReads = new Dictionary<int, Toy>();
    readonly Action<string> log;
    ClientWebSocket socket;
    ManualResetEvent handshake;
    int nextId = 1;
    volatile bool scanning;

    public Buttplug(Action<string> log)
    {
        this.log = log;
    }

    public bool Connected
    {
        get { ClientWebSocket s = socket; return s != null && s.State == WebSocketState.Open; }
    }

    public bool Scanning
    {
        get { return scanning; }
    }

    public List<Toy> Toys()
    {
        lock (toyLock) return new List<Toy>(toys.Values);
    }

    public bool Connect(int port)
    {
        Close();
        ClientWebSocket s = new ClientWebSocket();
        try
        {
            if (!s.ConnectAsync(new Uri("ws://127.0.0.1:" + port), CancellationToken.None).Wait(3000)) return false;
        }
        catch (AggregateException)
        {
            return false;
        }
        socket = s;
        handshake = new ManualResetEvent(false);
        Task.Factory.StartNew(() => Receive(s), TaskCreationOptions.LongRunning);
        Send("RequestServerInfo", "\"ClientName\":\"Tipsy Sense\",\"MessageVersion\":3");
        if (!handshake.WaitOne(3000))
        {
            Close();
            return false;
        }
        Send("RequestDeviceList", null);
        log("connected to engine on port " + port);
        return true;
    }

    public void StartScanning()
    {
        scanning = true;
        Send("StartScanning", null);
    }

    public void StopScanning()
    {
        scanning = false;
        Send("StopScanning", null);
    }

    public void ReadBattery(Toy toy)
    {
        lock (toyLock)
        {
            int id = Send("SensorReadCmd", "\"DeviceIndex\":" + toy.Index + ",\"SensorIndex\":" + toy.BatterySensor + ",\"SensorType\":\"Battery\"");
            if (id > 0) batteryReads[id] = toy;
        }
    }

    void Receive(ClientWebSocket s)
    {
        byte[] buffer = new byte[65536];
        MemoryStream message = new MemoryStream();
        try
        {
            while (s.State == WebSocketState.Open)
            {
                WebSocketReceiveResult r = s.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).Result;
                if (r.MessageType == WebSocketMessageType.Close) break;
                message.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                string text = Encoding.UTF8.GetString(message.ToArray());
                message.SetLength(0);
                Handle(text);
            }
        }
        catch (Exception e)
        {
            log("engine receive stopped " + e.GetBaseException().Message);
        }
        if (socket == s) Forget();
        log("engine connection closed");
    }

    void Handle(string text)
    {
        object[] list;
        try { list = json.Deserialize<object[]>(text); }
        catch (ArgumentException) { log("bad message " + text); return; }
        foreach (object item in list)
        {
            Dictionary<string, object> wrapper = item as Dictionary<string, object>;
            if (wrapper == null) continue;
            foreach (KeyValuePair<string, object> kv in wrapper)
            {
                Dictionary<string, object> body = kv.Value as Dictionary<string, object>;
                if (body == null) continue;
                switch (kv.Key)
                {
                    case "ServerInfo":
                        handshake.Set();
                        break;
                    case "DeviceAdded":
                        AddToy(body);
                        break;
                    case "DeviceList":
                        foreach (object d in (IEnumerable)body["Devices"]) AddToy(d as Dictionary<string, object>);
                        break;
                    case "DeviceRemoved":
                        RemoveToy(Convert.ToInt32(body["DeviceIndex"]));
                        break;
                    case "ScanningFinished":
                        scanning = false;
                        break;
                    case "SensorReading":
                        BatteryRead(body, true);
                        break;
                    case "Error":
                        if (!BatteryRead(body, false)) log("engine error " + body["ErrorMessage"]);
                        break;
                }
            }
        }
    }

    bool BatteryRead(Dictionary<string, object> body, bool ok)
    {
        Toy toy;
        int id = Convert.ToInt32(body["Id"]);
        lock (toyLock)
        {
            if (!batteryReads.TryGetValue(id, out toy)) return false;
            batteryReads.Remove(id);
        }
        if (!ok)
        {
            toy.BatteryFails++;
            toy.NextBattery = DateTime.UtcNow.AddSeconds(BatteryRetrySeconds);
            log("battery read failed " + toy.Name + " (" + toy.BatteryFails + ") " + body["ErrorMessage"]);
            return true;
        }
        IList data = body["Data"] as IList;
        if (data == null || data.Count == 0) return true;
        toy.BatteryFails = 0;
        toy.Battery = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 * Convert.ToDouble(data[0]) / toy.BatteryMax)));
        return true;
    }

    void AddToy(Dictionary<string, object> d)
    {
        if (d == null) return;
        Toy toy = new Toy();
        toy.Index = Convert.ToInt32(d["DeviceIndex"]);
        toy.Name = Convert.ToString(d["DeviceName"]);
        toy.GapMs = d.ContainsKey("DeviceMessageTimingGap") ? Convert.ToInt32(d["DeviceMessageTimingGap"]) : 100;
        Dictionary<string, object> messages = d["DeviceMessages"] as Dictionary<string, object>;
        if (messages != null)
        {
            AddMotors(toy, messages, "ScalarCmd", false);
            AddMotors(toy, messages, "RotateCmd", true);
            AddBattery(toy, messages);
        }
        if (toy.Motors.Exists(m => m.Rotate)) toy.Motors.RemoveAll(m => !m.Rotate && m.Kind == "Rotate");
        foreach (Motor m in toy.Motors) m.Key = m.Kind + (toy.Motors.FindAll(x => x.Kind == m.Kind).IndexOf(m) + 1);
        lock (toyLock)
        {
            if (toys.ContainsKey(toy.Index)) return;
            toys[toy.Index] = toy;
        }
        List<string> kinds = new List<string>();
        foreach (Motor m in toy.Motors) kinds.Add(m.Kind + "/" + m.Steps);
        log("toy added " + toy.Index + " " + toy.Name + " [" + string.Join(", ", kinds) + "]");
    }

    static void AddMotors(Toy toy, Dictionary<string, object> messages, string key, bool rotate)
    {
        if (!messages.ContainsKey(key)) return;
        IEnumerable features = messages[key] as IEnumerable;
        if (features == null) return;
        int index = 0;
        foreach (object f in features)
        {
            Dictionary<string, object> feature = f as Dictionary<string, object>;
            Motor m = new Motor();
            m.Index = index++;
            m.Rotate = rotate;
            m.Kind = rotate ? "Rotate" : Convert.ToString(feature["ActuatorType"]);
            m.Steps = feature.ContainsKey("StepCount") ? Math.Max(1, Convert.ToInt32(feature["StepCount"])) : 20;
            if (rotate || m.Kind == "Vibrate" || m.Kind == "Oscillate" || m.Kind == "Rotate" || m.Kind == "Constrict") toy.Motors.Add(m);
        }
    }

    static void AddBattery(Toy toy, Dictionary<string, object> messages)
    {
        if (!messages.ContainsKey("SensorReadCmd")) return;
        IEnumerable sensors = messages["SensorReadCmd"] as IEnumerable;
        if (sensors == null) return;
        int index = 0;
        foreach (object f in sensors)
        {
            Dictionary<string, object> sensor = f as Dictionary<string, object>;
            if (sensor != null && Convert.ToString(sensor["SensorType"]) == "Battery")
            {
                toy.BatterySensor = index;
                IList range = sensor.ContainsKey("SensorRange") ? sensor["SensorRange"] as IList : null;
                IList first = range != null && range.Count > 0 ? range[0] as IList : null;
                if (first != null && first.Count > 1) toy.BatteryMax = Math.Max(1, Convert.ToInt32(first[1]));
                return;
            }
            index++;
        }
    }

    void RemoveToy(int index)
    {
        lock (toyLock) toys.Remove(index);
        log("toy removed " + index);
    }

    public void Output(Toy toy, List<Motor> changed)
    {
        StringBuilder scalars = new StringBuilder();
        StringBuilder rotations = new StringBuilder();
        foreach (Motor m in changed)
        {
            string value = ((double)m.Sent / m.Steps).ToString("R", CultureInfo.InvariantCulture);
            if (m.Rotate)
            {
                if (rotations.Length > 0) rotations.Append(',');
                rotations.Append("{\"Index\":" + m.Index + ",\"Speed\":" + value + ",\"Clockwise\":true}");
            }
            else
            {
                if (scalars.Length > 0) scalars.Append(',');
                scalars.Append("{\"Index\":" + m.Index + ",\"Scalar\":" + value + ",\"ActuatorType\":\"" + m.Kind + "\"}");
            }
        }
        if (scalars.Length > 0) Send("ScalarCmd", "\"DeviceIndex\":" + toy.Index + ",\"Scalars\":[" + scalars + "]");
        if (rotations.Length > 0) Send("RotateCmd", "\"DeviceIndex\":" + toy.Index + ",\"Rotations\":[" + rotations + "]");
    }

    public void StopAll()
    {
        Send("StopAllDevices", null);
    }

    int Send(string type, string fields)
    {
        ClientWebSocket s = socket;
        if (s == null || s.State != WebSocketState.Open) return 0;
        lock (sendLock)
        {
            int id = nextId++;
            string text = "[{\"" + type + "\":{\"Id\":" + id + (fields == null ? "" : "," + fields) + "}}]";
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            try
            {
                s.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(2000);
            }
            catch (AggregateException e)
            {
                log("send failed " + e.GetBaseException().Message);
                return 0;
            }
            return id;
        }
    }

    void Close()
    {
        ClientWebSocket s = socket;
        socket = null;
        if (s == null) return;
        try
        {
            if (s.State == WebSocketState.Open) s.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(1000);
        }
        catch (AggregateException) { }
        s.Dispose();
        Forget();
    }

    void Forget()
    {
        scanning = false;
        lock (toyLock)
        {
            toys.Clear();
            batteryReads.Clear();
        }
    }

    public void Dispose()
    {
        Close();
    }
}
