// Etapa 1: apenas consulta o touchpad de colaboração pela DLL da Dell.
// Não acende ícones nem muda o estado do touchpad. Init só é chamado quando o
// canal do touchpad está ocupado, porque nesse caso ele não consegue abrir o dispositivo.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

static class Probe
{
    const string Agent = "CollaborationTouchpadPlugin.CTPAgent.dll";
    const string AgentPath = @"C:\Program Files\Dell\DellOptimizer\Plugins\Bootstrap\" + Agent;
    const string ControlChannel = @"\\?\HID#VEN_06CB&Col05#5&3328E054&0&0004#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    const int ErrorSharingViolation = 32;
    const uint LoadWithAlteredSearchPath = 0x8;

    enum InitResult { Unknown = 0, Ok = 1, NoCtp = 2, OpenExclusiveFailed = 3 }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport(Agent)] static extern bool IsCTPPresent();
    [DllImport(Agent)] static extern bool IsFeatureEnabled();
    [DllImport(Agent)] static extern bool IsActivated();
    [DllImport(Agent)] static extern bool IsDetachable();
    [DllImport(Agent)] static extern int Init();
    [DllImport(Agent)] static extern bool UnInit();

    static int ChannelError()
    {
        using (var handle = CreateFile(ControlChannel, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            return handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        }
    }

    static void Show(string name, Func<bool> query)
    {
        Console.WriteLine(name + " = " + query());
    }

    static int Main()
    {
        if (LoadLibraryEx(AgentPath, IntPtr.Zero, LoadWithAlteredSearchPath) == IntPtr.Zero)
        {
            Console.WriteLine("Falha ao carregar a DLL: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return 1;
        }
        Console.WriteLine("DLL carregada");

        int channelError = ChannelError();
        Console.WriteLine("Canal de controle: erro " + channelError + (channelError == ErrorSharingViolation ? " (ocupado por outro processo)" : ""));

        Show("IsCTPPresent", IsCTPPresent);
        Show("IsFeatureEnabled", IsFeatureEnabled);
        Show("IsActivated", IsActivated);
        Show("IsDetachable", IsDetachable);

        if (channelError != ErrorSharingViolation)
        {
            Console.WriteLine("Init ignorado: o canal não está ocupado e a etapa 1 não deve abrir o dispositivo");
            return 0;
        }

        int result = Init();
        Console.WriteLine("Init = " + result + " (" + (InitResult)result + ")");
        if (result == (int)InitResult.Ok)
        {
            Console.WriteLine("UnInit = " + UnInit());
        }
        return 0;
    }
}
