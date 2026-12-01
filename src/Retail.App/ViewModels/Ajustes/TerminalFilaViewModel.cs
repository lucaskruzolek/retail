using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Retail.Application.DTOs.Terminales;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>Una fila de la lista de terminales de Ajustes: nombre, equipo y punto de venta editable (FE-10).</summary>
public partial class TerminalFilaViewModel : ObservableObject
{
    public const int PuntoVentaMaximo = 99999;

    private readonly Func<TerminalFilaViewModel, int, Task> _asignar;

    public TerminalFilaViewModel(TerminalDto terminal, Func<TerminalFilaViewModel, int, Task> asignar)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        _asignar = asignar ?? throw new ArgumentNullException(nameof(asignar));

        Id = terminal.Id;
        Nombre = terminal.Nombre;
        NombreEquipo = terminal.NombreEquipo;
        _puntoVentaGuardado = terminal.PuntoVenta;
        _puntoVentaTexto = terminal.PuntoVenta?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public int Id { get; }

    public string Nombre { get; }

    public string NombreEquipo { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAviso))]
    [NotifyCanExecuteChangedFor(nameof(AsignarCommand))]
    private int? _puntoVentaGuardado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AsignarCommand))]
    private string _puntoVentaTexto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAviso))]
    private bool _facturacionActiva;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AsignarCommand))]
    private bool _estaGuardando;

    [ObservableProperty]
    private string? _mensaje;

    [ObservableProperty]
    private bool _mensajeEsError;

    /// <summary>Con facturación activa, una terminal sin punto de venta no puede cobrar (FE-10).</summary>
    public bool MostrarAviso => FacturacionActiva && PuntoVentaGuardado is null;

    partial void OnPuntoVentaTextoChanged(string value)
    {
        // Editar el valor descarta el mensaje de la operación anterior.
        Mensaje = null;
    }

    private bool PuedeAsignar() => !EstaGuardando && int.TryParse(PuntoVentaTexto, out var valor) && valor != PuntoVentaGuardado;

    [RelayCommand(CanExecute = nameof(PuedeAsignar))]
    private async Task AsignarAsync()
    {
        if (!int.TryParse(PuntoVentaTexto, out var puntoVenta) || puntoVenta is < 1 or > PuntoVentaMaximo)
        {
            MostrarMensaje($"Ingrese un punto de venta entero entre 1 y {PuntoVentaMaximo}.", esError: true);
            return;
        }

        EstaGuardando = true;
        try
        {
            await _asignar(this, puntoVenta);
        }
        finally
        {
            EstaGuardando = false;
        }
    }

    internal void RegistrarAsignacion(int puntoVenta)
    {
        PuntoVentaGuardado = puntoVenta;
        PuntoVentaTexto = puntoVenta.ToString(CultureInfo.InvariantCulture);
        MostrarMensaje("Punto de venta asignado.", esError: false);
    }

    internal void MostrarMensaje(string mensaje, bool esError)
    {
        Mensaje = mensaje;
        MensajeEsError = esError;
    }
}
