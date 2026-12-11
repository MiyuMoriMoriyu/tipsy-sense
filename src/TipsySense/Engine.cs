using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

class Engine : IDisposable
{
    const long MaxLogBytes = 5 * 1024 * 1024;

    readonly string exe;
    readonly Options options;
    readonly IntPtr job;
    readonly object logLock = new object();
    Process process;
    StreamWriter log;
    long logged;

    public int Port { get; private set; }
    public bool Missing { get { return !File.Exists(exe); } }

    public Engine(Options options)
    {
        this.options = options;
        exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "intiface-engine.exe");
        job = CreateKillOnCloseJob();
    }

    public bool Running
    {
        get { return process != null && !process.HasExited; }
    }

    public bool Start()
    {
        if (Running) return true;
        if (Missing) return false;
        Port = FreePort();
        ProcessStartInfo info = new ProcessStartInfo(exe, Arguments());
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.WorkingDirectory = options.Data;
        lock (logLock)
        {
            if (log == null) log = new StreamWriter(Path.Combine(options.Data, "engine.log"), false, Encoding.UTF8);
        }
        process = new Process();
        process.StartInfo = info;
        process.OutputDataReceived += Output;
        process.ErrorDataReceived += Output;
        process.Start();
        if (job != IntPtr.Zero) AssignProcessToJobObject(job, process.Handle);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return true;
    }

    string Arguments()
    {
        string common = "--websocket-port " + Port + " --server-name \"Tipsy Sense\" --log info";
#if TEST
        if (options.FakePort > 0)
        {
            string config = Path.Combine(options.Data, "fake-devices.json");
            File.WriteAllText(config, "{\"version\":{\"major\":5,\"minor\":0},\"user_configs\":{\"protocols\":{\"lovense\":{\"communication\":[{\"websocket\":{\"name\":\"LVSDevice\"}}]}}}}");
            return common + " --use-device-websocket-server --device-websocket-server-port " + options.FakePort + " --user-device-config-file \"" + config + "\"";
        }
#endif
        return common + " --use-bluetooth-le --use-lovense-dongle-hid";
    }

    void Output(object sender, DataReceivedEventArgs e)
    {
        if (e.Data == null) return;
        lock (logLock)
        {
            if (log == null || logged > MaxLogBytes) return;
            log.WriteLine(e.Data);
            log.Flush();
            logged += e.Data.Length + 2;
        }
    }

    public void Stop()
    {
        try
        {
            if (Running)
            {
                process.Kill();
                process.WaitForExit(3000);
            }
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        Stop();
        lock (logLock)
        {
            if (log != null) log.Dispose();
            log = null;
        }
        if (job != IntPtr.Zero) CloseHandle(job);
    }

    static int FreePort()
    {
        TcpListener l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    static IntPtr CreateKillOnCloseJob()
    {
        IntPtr handle = CreateJobObject(IntPtr.Zero, null);
        if (handle == IntPtr.Zero) return IntPtr.Zero;
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = 0x2000;
        int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!SetInformationJobObject(handle, 9, ptr, (uint)size))
            {
                CloseHandle(handle);
                return IntPtr.Zero;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return handle;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObject(IntPtr attributes, string name);

    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
}
