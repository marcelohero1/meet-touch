// Etapa 3: repete a ordem de chamadas do plugin da Dell para mostrar os icones
// por 30 segundos, registra os toques e grava o log interno da DLL.
// Sai sem fazer nada se o canal de controle continuar ocupado.
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

static class LightTest
{
    const string Agent = "CollaborationTouchpadPlugin.CTPAgent.dll";
    const string AgentPath = @"C:\Program Files\Dell\DellOptimizer\Plugins\Bootstrap\" + Agent;
    const string ControlChannel = @"\\?\HID#VEN_06CB&Col05#5&3328E054&0&0004#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    const int ErrorSharingViolation = 32;
    const uint LoadWithAlteredSearchPath = 0x8;
    const int ButtonCamera = 0;
    const int ButtonAudio = 1;
    const int ButtonChat = 2;
    const int ButtonShare = 3;
    const int StateActivated = 0;
    const int StateNoActiveMeeting = 4;
    const int BrightnessFull = 4;
    const int InitOk = 1;
    const int TestSeconds = 30;

    static readonly int[] AllButtons = { ButtonShare, ButtonAudio, ButtonCamera, ButtonChat };

    delegate void ButtonPressCallback(int button, bool on);
    delegate void StatusChangeCallback(int state);

    // Mantidos em campos para o coletor de lixo nao liberar os callbacks nativos.
    static readonly ButtonPressCallback OnPress = (button, on) => Log("TOQUE botao=" + button + " on=" + on);
    static readonly StatusChangeCallback OnStatus = state => Log("STATUS estado=" + state);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport(Agent)] static extern void InitLogger([MarshalAs(UnmanagedType.LPWStr)] string path);
    [DllImport(Agent)] static extern void UnInitLogger();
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
    [DllImport(Agent)] static extern int GetClickMode();
    [DllImport(Agent)] static extern void SetCTPButtonPressCallback(ButtonPressCallback callback);
    [DllImport(Agent)] static extern void SetCTPStatusChangeCallback(StatusChangeCallback callback);

    static void Log(string message)
    {
        Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " " + message);
    }

    static int ChannelError()
    {
        using (var handle = CreateFile(ControlChannel, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            return handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        }
    }

    static void SetAll(string name, Func<int, bool> action)
    {
        foreach (int button in AllButtons)
        {
            Log(name + " botao " + button + " = " + action(button));
        }
    }

    static int Main()
    {
        if (LoadLibraryEx(AgentPath, IntPtr.Zero, LoadWithAlteredSearchPath) == IntPtr.Zero)
        {
            Log("Falha ao carregar a DLL: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return 1;
        }

        int channelError = ChannelError();
        Log("Canal de controle: erro " + channelError);
        if (channelError == ErrorSharingViolation)
        {
            Log("Canal ocupado. Nada foi enviado ao touchpad.");
            return 3;
        }

        string folder = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        InitLogger(Path.Combine(folder, "ctp-agent.log"));

        int init = Init();
        Log("Init = " + init);
        if (init != InitOk)
        {
            Log("Init nao liberou o touchpad. Nada foi enviado ao touchpad.");
            UnInitLogger();
            return 4;
        }

        int brightness = GetCTPBrightness();
        Log("Brilho atual = " + brightness + ", modo de clique = " + GetClickMode());

        try
        {
            SetCTPButtonPressCallback(OnPress);
            SetCTPStatusChangeCallback(OnStatus);
            Log("EnableFeature = " + EnableFeature(true));
            SetAll("EnableSingleButton", button => EnableSingleButton(button, true));
            Log("SetCTPBrightness = " + SetCTPBrightness(BrightnessFull));
            Log("UpdateCTPState = " + UpdateCTPState());
            Log("Activate = " + Activate(StateActivated));
            SetAll("SetButtonLight", button => SetButtonLight(button, true));
            SetAll("SetButtonVisible", button => SetButtonVisible(button, true));
            Log("Observe o touchpad e toque nos icones por " + TestSeconds + " segundos.");
            Thread.Sleep(TestSeconds * 1000);
        }
        finally
        {
            SetAll("SetButtonVisible off", button => SetButtonVisible(button, false));
            SetAll("SetButtonLight off", button => SetButtonLight(button, false));
            Log("Brilho restaurado = " + SetCTPBrightness(brightness));
            Log("Activate off = " + Activate(StateNoActiveMeeting));
            Log("UnInit = " + UnInit());
            UnInitLogger();
        }
        return 0;
    }
}
