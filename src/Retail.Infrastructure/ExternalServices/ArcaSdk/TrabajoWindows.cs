using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Job Object de Windows con <c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c> (FE-41): todo proceso asignado muere cuando
/// se cierra el último handle del job, es decir, cuando este objeto se libera o cuando el proceso de Retail termina,
/// aun de golpe (caída, "Finalizar tarea"). Así el <c>node</c> del sidecar nunca queda huérfano sin depender de
/// <c>StopAsync</c>. El handle debe vivir tanto como Retail: se crea una sola instancia compartida.
/// </summary>
internal sealed class TrabajoWindows : IDisposable
{
    private const uint LimiteMatarAlCerrar = 0x2000;
    private const int ClaseInformacionExtendida = 9;

    private readonly SafeJobHandle _handle;

    public TrabajoWindows()
    {
        _handle = CreateJobObject(IntPtr.Zero, null);
        if (_handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo crear el Job Object del sidecar.");
        }

        var informacion = new InformacionExtendidaDelTrabajo();
        informacion.Basica.LimitFlags = LimiteMatarAlCerrar;

        if (!SetInformationJobObject(_handle, ClaseInformacionExtendida, ref informacion, (uint)Marshal.SizeOf<InformacionExtendidaDelTrabajo>()))
        {
            var error = Marshal.GetLastWin32Error();
            _handle.Dispose();
            throw new Win32Exception(error, "No se pudo configurar el Job Object del sidecar.");
        }
    }

    /// <summary>Incluye el proceso en el job. Falla con <see cref="Win32Exception"/> si el proceso ya no existe o no puede asignarse.</summary>
    public void Asignar(Process proceso)
    {
        if (!AssignProcessToJobObject(_handle, proceso.SafeHandle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo asignar el proceso al Job Object del sidecar.");
        }
    }

    public void Dispose()
    {
        _handle.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeJobHandle CreateJobObject(IntPtr atributos, string? nombre);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeJobHandle trabajo, int clase, ref InformacionExtendidaDelTrabajo informacion, uint longitud);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeJobHandle trabajo, SafeHandle proceso);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle()
        {
            return CloseHandle(handle);
        }
    }

    // JOBOBJECT_BASIC_LIMIT_INFORMATION (64 bytes en x64).
    [StructLayout(LayoutKind.Sequential)]
    internal struct InformacionBasicaDelTrabajo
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

    // IO_COUNTERS (48 bytes).
    [StructLayout(LayoutKind.Sequential)]
    internal struct ContadoresDeEntradaSalida
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION (144 bytes en x64).
    [StructLayout(LayoutKind.Sequential)]
    internal struct InformacionExtendidaDelTrabajo
    {
        public InformacionBasicaDelTrabajo Basica;
        public ContadoresDeEntradaSalida Contadores;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}
