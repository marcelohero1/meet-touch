// Ponte entre a extensao Meet Touch Controls e o touchpad de colaboracao da Dell.
// Roda com privilegio elevado e fica como icone na bandeja do Windows: assume o
// touchpad quando a reuniao comeca e devolve o controle para a Dell quando ela termina.
// Compilado com o csc do .NET Framework, que aceita apenas C# 5.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

// Mantenha a versao igual a de extension/manifest.json.
[assembly: AssemblyTitle("Meet Touch")]
[assembly: AssemblyProduct("Meet Touch")]
[assembly: AssemblyDescription("Ponte entre o Google Meet e o touchpad de colaboracao da Dell")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]

static class Log
{
    const long MaxBytes = 1024 * 1024;
    static readonly object Gate = new object();
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "MeetTouchBridge", "bridge.log");

    public static void Write(string message)
    {
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message;
        lock (Gate)
        {
            Console.WriteLine(line);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxBytes) File.Delete(FilePath);
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

interface ITouchpad
{
    Action<int> Pressed { get; set; }
    void EnsureDellRunning();
    // Retorna null quando assumiu o touchpad, ou o motivo da falha.
    string Acquire();
    void Release();
    void SetLight(int button, bool on);
}

static class Buttons
{
    public const int Camera = 0;
    public const int Audio = 1;
    public const int Chat = 2;
    public const int Share = 3;
    public static readonly int[] All = { Share, Audio, Camera, Chat };

    public static string Command(int button)
    {
        switch (button)
        {
            case Camera: return "toggle-camera";
            case Audio: return "toggle-mic";
            case Chat: return "toggle-chat";
            case Share: return "toggle-share";
            default: return null;
        }
    }
}

sealed class DellTouchpad : ITouchpad
{
    const string Agent = "CollaborationTouchpadPlugin.CTPAgent.dll";
    const string AgentPath = @"C:\Program Files\Dell\DellOptimizer\Plugins\Bootstrap\" + Agent;
    const string DellService = "DellTechHub";
    const uint LoadWithAlteredSearchPath = 0x8;
    const int InitOk = 1;
    const int InitAttempts = 10;
    const int StateActivated = 0;
    const int StateNoActiveMeeting = 4;
    const int BrightnessFull = 4;
    static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

    // Processos da Dell que ja seguraram a DLL: DellEnterpriseClientFrameworkSubAgent ate o
    // Dell Optimizer 6.3.3 e DellOptimizer a partir do 6.3.7. Eles continuam vivos depois que
    // o servico para. Alem destes nomes, a ponte procura qualquer processo da Dell que tenha
    // carregado a DLL, para nao depender do nome em versoes futuras.
    static readonly string[] KnownHolders = { "DellOptimizer", "DellEnterpriseClientFrameworkSubAgent" };

    delegate void ButtonPressCallback(int button, bool on);
    delegate void StatusChangeCallback(int state);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport(Agent)] static extern int Init();
    [DllImport(Agent)] static extern bool UnInit();
    [DllImport(Agent)] static extern bool EnableFeature(bool enable);
    [DllImport(Agent)] static extern bool EnableSingleButton(int button, bool enable);
    [DllImport(Agent)] static extern bool Activate(int state);
    [DllImport(Agent)] static extern bool UpdateCTPState();
    [DllImport(Agent)] static extern bool SetButtonVisible(int button, bool visible);
    [DllImport(Agent)] static extern bool SetButtonLight(int button, bool on);
    [DllImport(Agent)] static extern bool SetCTPBrightness(int level);
    [DllImport(Agent)] static extern int GetCTPBrightness();
    [DllImport(Agent)] static extern void SetCTPButtonPressCallback(ButtonPressCallback callback);
    [DllImport(Agent)] static extern void SetCTPStatusChangeCallback(StatusChangeCallback callback);

    // Mantidos em campos para o coletor de lixo nao liberar os callbacks nativos.
    readonly ButtonPressCallback pressCallback;
    readonly StatusChangeCallback statusCallback;
    int savedBrightness;
    bool loaded;

    public Action<int> Pressed { get; set; }

    public DellTouchpad()
    {
        pressCallback = (button, on) => { if (Pressed != null) Pressed(button); };
        statusCallback = state => Log.Write("Estado do touchpad: " + state);
    }

    public void EnsureDellRunning()
    {
        using (var service = new ServiceController(DellService))
        {
            if (service.Status == ServiceControllerStatus.Running) return;
            if (service.Status != ServiceControllerStatus.StartPending) service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, ServiceTimeout);
        }
        Log.Write("Servico da Dell em execucao");
    }

    static void StopDell()
    {
        using (var service = new ServiceController(DellService))
        {
            if (service.Status != ServiceControllerStatus.Stopped)
            {
                if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, ServiceTimeout);
            }
        }
        foreach (var process in Holders())
        {
            using (process)
            {
                Log.Write("Encerrando " + process.ProcessName + " (" + process.Id + "), que usa o touchpad");
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Win32Exception error) { Log.Write("Nao foi possivel encerrar: " + error.Message); }
                catch (InvalidOperationException) { }
            }
        }
    }

    static List<Process> Holders()
    {
        int self = Process.GetCurrentProcess().Id;
        var holders = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            bool holds = process.Id != self
                && process.ProcessName.StartsWith("Dell", StringComparison.OrdinalIgnoreCase)
                && (KnownHolders.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase) || LoadsAgent(process));
            if (holds) holders.Add(process);
            else process.Dispose();
        }
        return holders;
    }

    static bool LoadsAgent(Process process)
    {
        try
        {
            foreach (ProcessModule module in process.Modules)
            {
                if (string.Equals(module.ModuleName, Agent, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch (Win32Exception) { }
        catch (InvalidOperationException) { }
        return false;
    }

    public string Acquire()
    {
        if (!loaded)
        {
            if (LoadLibraryEx(AgentPath, IntPtr.Zero, LoadWithAlteredSearchPath) == IntPtr.Zero)
            {
                return "Falha ao carregar a DLL da Dell: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
            }
            loaded = true;
        }

        StopDell();

        // O canal pode levar alguns segundos para ser liberado depois de parar a Dell.
        int result = 0;
        for (int attempt = 0; attempt < InitAttempts && result != InitOk; attempt++)
        {
            if (attempt > 0) Thread.Sleep(1000);
            result = Init();
        }
        if (result != InitOk)
        {
            EnsureDellRunning();
            return "Init falhou com codigo " + result;
        }

        savedBrightness = GetCTPBrightness();
        SetCTPButtonPressCallback(pressCallback);
        SetCTPStatusChangeCallback(statusCallback);
        EnableFeature(true);
        foreach (int button in Buttons.All) EnableSingleButton(button, true);
        SetCTPBrightness(BrightnessFull);
        UpdateCTPState();
        Activate(StateActivated);
        foreach (int button in Buttons.All) SetButtonLight(button, true);
        foreach (int button in Buttons.All) SetButtonVisible(button, true);
        return null;
    }

    public void Release()
    {
        foreach (int button in Buttons.All) SetButtonVisible(button, false);
        foreach (int button in Buttons.All) SetButtonLight(button, false);
        SetCTPBrightness(savedBrightness);
        Activate(StateNoActiveMeeting);
        UnInit();
        EnsureDellRunning();
    }

    public void SetLight(int button, bool on)
    {
        SetButtonLight(button, on);
    }
}

// Usado apenas nos testes: registra as chamadas e simula um toque no microfone.
sealed class SimulatedTouchpad : ITouchpad
{
    public Action<int> Pressed { get; set; }
    public void EnsureDellRunning() { Log.Write("SIM ensure-dell"); }
    public void Release() { Log.Write("SIM release"); }
    public void SetLight(int button, bool on) { Log.Write("SIM light " + button + " " + on); }

    public string Acquire()
    {
        Log.Write("SIM acquire");
        new Thread(() => { Thread.Sleep(500); Pressed(Buttons.Audio); }) { IsBackground = true }.Start();
        return null;
    }
}

// Servidor WebSocket minimo. Aceita apenas conexoes locais vindas da extensao.
sealed class SocketServer
{
    const string Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    const int MaxPayload = 4096;
    const int OpText = 1, OpClose = 8, OpPing = 9, OpPong = 10;

    readonly TcpListener listener;
    readonly string allowedOrigin;
    readonly Action<string> onMessage;
    readonly Action<bool> onConnection;
    readonly object sendGate = new object();
    NetworkStream current;

    public SocketServer(int port, string origin, Action<string> messageHandler, Action<bool> connectionHandler)
    {
        listener = new TcpListener(IPAddress.Loopback, port);
        allowedOrigin = origin;
        onMessage = messageHandler;
        onConnection = connectionHandler;
    }

    public void Start()
    {
        listener.Start();
        new Thread(AcceptLoop) { IsBackground = true }.Start();
    }

    void AcceptLoop()
    {
        while (true)
        {
            TcpClient client = listener.AcceptTcpClient();
            new Thread(() => Serve(client)) { IsBackground = true }.Start();
        }
    }

    void Serve(TcpClient client)
    {
        bool connected = false;
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                if (!Handshake(stream)) return;
                lock (sendGate) current = stream;
                connected = true;
                onConnection(true);
                ReadFrames(stream);
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                if (connected) onConnection(false);
            }
        }
    }

    bool Handshake(NetworkStream stream)
    {
        var request = new StringBuilder();
        var buffer = new byte[1];
        while (request.Length < 8192 && !request.ToString().EndsWith("\r\n\r\n"))
        {
            if (stream.Read(buffer, 0, 1) == 0) return false;
            request.Append((char)buffer[0]);
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in request.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
        }

        string origin, key;
        headers.TryGetValue("Origin", out origin);
        headers.TryGetValue("Sec-WebSocket-Key", out key);
        if (origin != allowedOrigin || string.IsNullOrEmpty(key))
        {
            Log.Write("Conexao recusada. Origem: " + (origin ?? "(nenhuma)"));
            Write(stream, Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            return false;
        }

        string accept;
        using (var sha = SHA1.Create())
        {
            accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + Guid)));
        }
        Write(stream, Encoding.ASCII.GetBytes(
            "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n"));
        return true;
    }

    void ReadFrames(NetworkStream stream)
    {
        while (true)
        {
            byte[] header = ReadExact(stream, 2);
            int opcode = header[0] & 0x0F;
            bool masked = (header[1] & 0x80) != 0;
            int length = header[1] & 0x7F;
            if (length == 126)
            {
                byte[] extended = ReadExact(stream, 2);
                length = (extended[0] << 8) | extended[1];
            }
            if (!masked || length > MaxPayload) return;

            byte[] mask = ReadExact(stream, 4);
            byte[] payload = ReadExact(stream, length);
            for (int i = 0; i < payload.Length; i++) payload[i] ^= mask[i % 4];

            if (opcode == OpClose) return;
            if (opcode == OpPing) SendFrame(stream, OpPong, payload);
            if (opcode == OpText) onMessage(Encoding.UTF8.GetString(payload));
        }
    }

    static byte[] ReadExact(NetworkStream stream, int count)
    {
        var data = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            int read = stream.Read(data, offset, count - offset);
            if (read == 0) throw new IOException("Conexao encerrada");
            offset += read;
        }
        return data;
    }

    void Write(NetworkStream stream, byte[] data)
    {
        lock (sendGate) stream.Write(data, 0, data.Length);
    }

    void SendFrame(NetworkStream stream, int opcode, byte[] payload)
    {
        using (var frame = new MemoryStream())
        {
            frame.WriteByte((byte)(0x80 | opcode));
            if (payload.Length < 126)
            {
                frame.WriteByte((byte)payload.Length);
            }
            else
            {
                frame.WriteByte(126);
                frame.WriteByte((byte)(payload.Length >> 8));
                frame.WriteByte((byte)payload.Length);
            }
            frame.Write(payload, 0, payload.Length);
            Write(stream, frame.ToArray());
        }
    }

    public void Send(string text)
    {
        NetworkStream stream;
        lock (sendGate) stream = current;
        if (stream == null) return;
        try { SendFrame(stream, OpText, Encoding.UTF8.GetBytes(text)); }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }
}

enum PadState { Idle, Active, Failed }

// Retrato do estado da ponte para a bandeja. Imutavel, para ser lido de outra thread.
sealed class BridgeStatus
{
    public readonly PadState State;
    public readonly string Summary;
    public readonly string Detail;
    public readonly bool ExtensionConnected;
    public readonly bool CanRelease;

    public BridgeStatus(PadState state, string summary, string detail, bool extensionConnected, bool canRelease)
    {
        State = state;
        Summary = summary;
        Detail = detail;
        ExtensionConnected = extensionConnected;
        CanRelease = canRelease;
    }

    public bool SameAs(BridgeStatus other)
    {
        return other != null && State == other.State && Summary == other.Summary && Detail == other.Detail
            && ExtensionConnected == other.ExtensionConnected && CanRelease == other.CanRelease;
    }
}

sealed class Bridge
{
    static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(40);
    static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(60);
    static readonly TimeSpan MaxRetry = TimeSpan.FromMinutes(10);
    static readonly TimeSpan PressDebounce = TimeSpan.FromMilliseconds(300);

    readonly ITouchpad pad;
    readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
    readonly Dictionary<int, DateTime> lastPress = new Dictionary<int, DateTime>();
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    SocketServer server;

    // Alterados apenas na thread da ponte (Run).
    bool active, inMeeting, released, closing;
    bool? mic, camera;
    int clients, failures;
    string lastError;
    DateTime lastState = DateTime.MinValue;
    DateTime retryAfter = DateTime.MinValue;
    volatile BridgeStatus status;
    volatile bool shutDown;

    public event Action StatusChanged;
    public event Action<string> AcquireFailed;

    public Bridge(ITouchpad touchpad)
    {
        pad = touchpad;
        pad.Pressed = OnPressed;
        status = new BridgeStatus(PadState.Idle, "Aguardando reunião", "Aguardando reunião do Meet", false, false);
    }

    public BridgeStatus Status { get { return status; } }

    public void Attach(SocketServer socket)
    {
        server = socket;
    }

    void OnPressed(int button)
    {
        string command = Buttons.Command(button);
        if (command == null) return;
        lock (lastPress)
        {
            DateTime previous;
            if (lastPress.TryGetValue(button, out previous) && DateTime.UtcNow - previous < PressDebounce) return;
            lastPress[button] = DateTime.UtcNow;
        }
        server.Send(json.Serialize(new Dictionary<string, string> { { "type", "press" }, { "command", command } }));
    }

    public void OnConnection(bool connected)
    {
        work.Add(() =>
        {
            clients = Math.Max(0, clients + (connected ? 1 : -1));
            UpdateStatus();
        });
    }

    public void OnMessage(string text)
    {
        Dictionary<string, object> message;
        try { message = json.Deserialize<Dictionary<string, object>>(text); }
        catch (ArgumentException) { return; }
        catch (InvalidOperationException) { return; }
        if (message == null || !"state".Equals(Value(message, "type"))) return;

        bool inCall = true.Equals(Value(message, "inCall"));
        bool? micOn = Value(message, "mic") as bool?;
        bool? cameraOn = Value(message, "camera") as bool?;
        work.Add(() => HandleState(inCall, micOn, cameraOn));
    }

    static object Value(Dictionary<string, object> message, string key)
    {
        object value;
        return message.TryGetValue(key, out value) ? value : null;
    }

    void HandleState(bool inCall, bool? micOn, bool? cameraOn)
    {
        lastState = DateTime.UtcNow;
        if (!inCall)
        {
            EndMeeting();
            if (active) Stop("Reuniao encerrada");
            UpdateStatus();
            return;
        }

        inMeeting = true;
        if (!active && !released && !closing && DateTime.UtcNow >= retryAfter) Start();
        UpdateStatus();
        if (!active) return;

        Apply(Buttons.Audio, micOn, ref mic);
        Apply(Buttons.Camera, cameraOn, ref camera);
    }

    void EndMeeting()
    {
        inMeeting = false;
        released = false;
        failures = 0;
        lastError = null;
        retryAfter = DateTime.MinValue;
    }

    void Apply(int button, bool? wanted, ref bool? applied)
    {
        if (wanted == null || wanted == applied) return;
        pad.SetLight(button, wanted.Value);
        applied = wanted;
    }

    void Start()
    {
        Log.Write("Reuniao iniciada");
        string error;
        try
        {
            error = pad.Acquire();
        }
        catch (Exception exception)
        {
            error = "Falha ao assumir o touchpad: " + exception.Message;
            TryEnsureDell();
        }
        mic = null;
        camera = null;
        active = error == null;

        if (active)
        {
            failures = 0;
            lastError = null;
            Log.Write("Touchpad assumido");
            return;
        }

        // Cada tentativa para e religa a Dell, entao o intervalo cresce a cada falha.
        failures++;
        lastError = error;
        double seconds = Math.Min(FirstRetry.TotalSeconds * Math.Pow(2, failures - 1), MaxRetry.TotalSeconds);
        retryAfter = DateTime.UtcNow + TimeSpan.FromSeconds(seconds);
        Log.Write(error + ". Nova tentativa em " + seconds + " s");
        if (failures == 1 && AcquireFailed != null) AcquireFailed(error);
    }

    void Stop(string reason)
    {
        Log.Write(reason);
        active = false;
        try
        {
            pad.Release();
        }
        catch (Exception error)
        {
            Log.Write("Falha ao devolver o touchpad: " + error.Message);
            TryEnsureDell();
        }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        PadState state = PadState.Idle;
        string summary, detail;
        if (closing)
        {
            summary = detail = "Encerrando";
        }
        else if (active)
        {
            state = PadState.Active;
            summary = "Touchpad ativo no Meet";
            detail = "Touchpad ativo na reunião do Meet";
        }
        else if (inMeeting && released)
        {
            summary = "Touchpad devolvido à Dell";
            detail = "Touchpad devolvido à Dell até o fim desta reunião";
        }
        else if (inMeeting && lastError != null)
        {
            state = PadState.Failed;
            summary = "Falha ao assumir o touchpad";
            detail = "Falha: " + lastError + ". Nova tentativa às " + retryAfter.ToLocalTime().ToString("HH:mm");
        }
        else
        {
            summary = "Aguardando reunião";
            detail = "Aguardando reunião do Meet";
        }

        var next = new BridgeStatus(state, summary, detail, clients > 0, active);
        if (next.SameAs(status)) return;
        status = next;
        Action handler = StatusChanged;
        if (handler != null) handler();
    }

    // Devolve o touchpad e nao tenta assumir de novo ate a reuniao atual terminar.
    public void ReleaseUntilMeetingEnds()
    {
        work.Add(() =>
        {
            if (!active) return;
            released = true;
            Stop("Touchpad devolvido a Dell pelo menu");
        });
    }

    public void TryEnsureDell()
    {
        try { pad.EnsureDellRunning(); }
        catch (Exception error) { Log.Write("Falha ao religar a Dell: " + error.Message); }
    }

    public void Run()
    {
        while (true)
        {
            Action action;
            try
            {
                if (work.TryTake(out action, 1000)) action();
                if (active && DateTime.UtcNow - lastState > Watchdog)
                {
                    EndMeeting();
                    Stop("Extensao sem resposta");
                }
            }
            catch (Exception error)
            {
                // A ponte fica aberta o dia todo. Um erro inesperado nao pode derrubar a thread.
                Log.Write("Erro inesperado: " + error);
            }
        }
    }

    // Devolve o touchpad e para de atender reunioes. Seguro para chamar mais de uma vez.
    public void Shutdown(TimeSpan timeout)
    {
        if (shutDown) return;
        // Nao e descartado: se o tempo esgotar, a acao ainda pode sinalizar depois.
        var done = new ManualResetEventSlim(false);
        work.Add(() =>
        {
            closing = true;
            if (active) Stop("Ponte encerrada");
            UpdateStatus();
            shutDown = true;
            done.Set();
        });
        done.Wait(timeout);
    }
}

// Desenha os icones da bandeja: um quadrado arredondado na cor do estado com quatro
// pontos, um para cada icone do touchpad.
static class TrayIcons
{
    public static readonly Color Brand = Color.FromArgb(0x1A, 0x73, 0xE8);
    public static readonly Color Idle = Color.FromArgb(0x5F, 0x63, 0x68);
    public static readonly Color Active = Color.FromArgb(0x1E, 0x8E, 0x3E);
    public static readonly Color Failed = Color.FromArgb(0xD9, 0x30, 0x25);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    public static Bitmap Draw(Color color, int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var fill = new SolidBrush(color))
        using (var dots = new SolidBrush(Color.White))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            float margin = Math.Max(0.5f, size / 32f);
            float side = size - 2 * margin;
            float radius = side * 0.24f;
            using (var path = new GraphicsPath())
            {
                path.AddArc(margin, margin, radius * 2, radius * 2, 180, 90);
                path.AddArc(margin + side - radius * 2, margin, radius * 2, radius * 2, 270, 90);
                path.AddArc(margin + side - radius * 2, margin + side - radius * 2, radius * 2, radius * 2, 0, 90);
                path.AddArc(margin, margin + side - radius * 2, radius * 2, radius * 2, 90, 90);
                path.CloseFigure();
                graphics.FillPath(fill, path);
            }

            float dot = size * 0.2f;
            float offset = size * 0.19f;
            float center = size / 2f;
            foreach (float x in new[] { center - offset, center + offset })
            {
                foreach (float y in new[] { center - offset, center + offset })
                {
                    graphics.FillEllipse(dots, x - dot / 2, y - dot / 2, dot, dot);
                }
            }
        }
        return bitmap;
    }

    public static Icon Create(Color color, int size)
    {
        using (Bitmap bitmap = Draw(color, size))
        {
            IntPtr handle = bitmap.GetHicon();
            try
            {
                using (Icon temporary = Icon.FromHandle(handle)) return (Icon)temporary.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }

    // Grava um .ico com imagens PNG em varios tamanhos, usado como icone do executavel.
    public static void Export(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = new List<byte[]>();
        foreach (int size in sizes)
        {
            using (Bitmap bitmap = Draw(Brand, size))
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                images.Add(stream.ToArray());
            }
        }

        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dimension = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                writer.Write(dimension);
                writer.Write(dimension);
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images) writer.Write(image);
        }
    }
}

sealed class TrayApp : ApplicationContext
{
    const int TooltipLimit = 63;
    const int BalloonMs = 10000;

    readonly Bridge bridge;
    readonly SynchronizationContext ui;
    readonly NotifyIcon notify;
    readonly Dictionary<PadState, Icon> icons = new Dictionary<PadState, Icon>();
    readonly ToolStripMenuItem statusItem;
    readonly ToolStripMenuItem extensionItem;
    readonly ToolStripMenuItem releaseItem;
    readonly ToolStripMenuItem exitItem;
    readonly RegisteredWaitHandle quitWait;
    bool exiting;

    public TrayApp(Bridge bridge, WaitHandle quitSignal)
    {
        this.bridge = bridge;
        ui = SynchronizationContext.Current;

        int size = SystemInformation.SmallIconSize.Width;
        icons[PadState.Idle] = TrayIcons.Create(TrayIcons.Idle, size);
        icons[PadState.Active] = TrayIcons.Create(TrayIcons.Active, size);
        icons[PadState.Failed] = TrayIcons.Create(TrayIcons.Failed, size);

        var menu = new ContextMenuStrip();
        var title = new ToolStripMenuItem("Meet Touch") { Enabled = false };
        title.Font = new Font(title.Font, FontStyle.Bold);
        statusItem = new ToolStripMenuItem() { Enabled = false };
        extensionItem = new ToolStripMenuItem() { Enabled = false };
        releaseItem = new ToolStripMenuItem("Devolver o touchpad à Dell", null, (sender, e) => bridge.ReleaseUntilMeetingEnds());
        exitItem = new ToolStripMenuItem("Sair", null, (sender, e) => Exit());
        menu.Items.Add(title);
        menu.Items.Add(statusItem);
        menu.Items.Add(extensionItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(releaseItem);
        menu.Items.Add(new ToolStripMenuItem("Abrir o log", null, (sender, e) => OpenLog()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        notify = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        notify.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) ShowStatusBalloon(); };

        bridge.StatusChanged += () => ui.Post(state => Render(), null);
        bridge.AcquireFailed += error => ui.Post(state =>
            notify.ShowBalloonTip(BalloonMs, "Meet Touch", "Não foi possível assumir o touchpad. " + error, ToolTipIcon.Warning), null);
        quitWait = ThreadPool.RegisterWaitForSingleObject(quitSignal, (state, timedOut) => ui.Post(s => Exit(), null), null, -1, true);
        SystemEvents.SessionEnding += OnSessionEnding;
        Render();
    }

    void Render()
    {
        BridgeStatus status = bridge.Status;
        notify.Icon = icons[status.State];
        string tooltip = "Meet Touch: " + status.Summary;
        notify.Text = tooltip.Length > TooltipLimit ? tooltip.Substring(0, TooltipLimit) : tooltip;
        statusItem.Text = status.Detail;
        extensionItem.Text = status.ExtensionConnected ? "Extensão do Chrome conectada" : "Extensão do Chrome sem conexão";
        releaseItem.Enabled = status.CanRelease && !exiting;
    }

    void ShowStatusBalloon()
    {
        BridgeStatus status = bridge.Status;
        ToolTipIcon kind = status.State == PadState.Failed ? ToolTipIcon.Warning : ToolTipIcon.Info;
        notify.ShowBalloonTip(BalloonMs, "Meet Touch", status.Detail, kind);
    }

    static void OpenLog()
    {
        // Abre pelo Explorer para o editor nao herdar o privilegio elevado da ponte.
        if (File.Exists(Log.FilePath)) Process.Start("explorer.exe", "\"" + Log.FilePath + "\"");
    }

    void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        bridge.Shutdown(TimeSpan.FromSeconds(5));
    }

    void Exit()
    {
        if (exiting) return;
        exiting = true;
        exitItem.Enabled = false;
        releaseItem.Enabled = false;
        notify.Text = "Meet Touch: encerrando";
        ThreadPool.QueueUserWorkItem(state =>
        {
            bridge.Shutdown(TimeSpan.FromSeconds(45));
            ui.Post(s => ExitThread(), null);
        });
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.SessionEnding -= OnSessionEnding;
        quitWait.Unregister(null);
        notify.Visible = false;
        notify.Dispose();
        foreach (Icon icon in icons.Values) icon.Dispose();
        base.ExitThreadCore();
    }
}

static class Program
{
    const int Port = 51888;
    const int TestPort = 51889;
    const string ExtensionIdArgument = "--extension-id=";
    const string ExportIconArgument = "--export-icon=";
    // O instalador sinaliza este evento para a ponte sair devolvendo o touchpad.
    const string QuitEventName = @"Global\MeetTouchBridgeQuit";
    const int ExitInvalidArguments = 2;
    const int ExitPortInUse = 3;
    const uint MessageFilterAdd = 1;
    static readonly Regex ExtensionIdFormat = new Regex("^[a-p]{32}$");

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilter(uint message, uint flag);

    // O ID muda conforme a pasta de onde a extensao foi carregada no Chrome.
    static string ReadExtensionId(string[] args)
    {
        string argument = args.FirstOrDefault(value => value.StartsWith(ExtensionIdArgument));
        if (argument == null) return null;
        string id = argument.Substring(ExtensionIdArgument.Length);
        return ExtensionIdFormat.IsMatch(id) ? id : null;
    }

    [STAThread]
    static int Main(string[] args)
    {
        string export = args.FirstOrDefault(value => value.StartsWith(ExportIconArgument));
        if (export != null)
        {
            TrayIcons.Export(export.Substring(ExportIconArgument.Length));
            return 0;
        }

        bool simulate = args.Contains("--simulate");
        bool tray = !simulate && !args.Contains("--no-tray");
        int port = simulate ? TestPort : Port;
        string extensionId = ReadExtensionId(args);
        if (extensionId == null)
        {
            Log.Write("Informe um ID de extensao valido com " + ExtensionIdArgument);
            return ExitInvalidArguments;
        }

        bool created;
        using (new Mutex(true, simulate ? @"Local\MeetTouchBridgeTest" : @"Global\MeetTouchBridge", out created))
        {
            if (!created) return 0;

            ITouchpad pad = simulate ? (ITouchpad)new SimulatedTouchpad() : new DellTouchpad();
            var bridge = new Bridge(pad);
            var server = new SocketServer(port, "chrome-extension://" + extensionId, bridge.OnMessage, bridge.OnConnection);
            bridge.Attach(server);
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => bridge.Shutdown(TimeSpan.FromSeconds(3));

            // Se a ponte caiu no meio de uma reuniao, a Dell pode ter ficado parada.
            bridge.TryEnsureDell();
            try
            {
                server.Start();
            }
            catch (SocketException error)
            {
                Log.Write("Nao foi possivel abrir a porta " + port + ": " + error.Message);
                return ExitPortInUse;
            }
            Log.Write("Ponte pronta na porta " + port);

            if (!tray)
            {
                bridge.Run();
                return 0;
            }

            new Thread(bridge.Run) { IsBackground = true, Name = "Bridge" }.Start();
            RunTray(bridge);
            return 0;
        }
    }

    static void RunTray(Bridge bridge)
    {
        SetProcessDPIAware();
        // A ponte roda elevada e o Explorer nao. Sem isto, o icone some se o Explorer reiniciar.
        ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), MessageFilterAdd);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        using (var quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitEventName))
        using (var app = new TrayApp(bridge, quit))
        {
            Application.Run(app);
        }
    }
}
