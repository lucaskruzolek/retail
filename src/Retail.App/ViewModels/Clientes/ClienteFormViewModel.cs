using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Retail.App.Converters;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Clientes;

/// <summary>
/// ViewModel para el diálogo modal de creación y modificación de clientes (RF-20).
/// </summary>
public partial class ClienteFormViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = new("es-AR");
    private const string MensajeNoSePudoConsultar = "No se pudo consultar ARCA. Podés cargar los datos a mano.";

    private readonly IPadronService? _padronService;

    private bool _consultaArcaVisible;

    /// <param name="padronService">
    /// Servicio de consulta del padrón (RF-34). Es opcional (PA-13): sin él, el formulario funciona como siempre y
    /// la consulta no aparece.
    /// </param>
    public ClienteFormViewModel(IPadronService? padronService = null)
    {
        _padronService = padronService;
    }

    [ObservableProperty]
    private int _idCliente;

    [ObservableProperty]
    private string _razonSocialONombre = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConsultarArcaCommand))]
    private TipoDocumentoEnum _tipoDocumento = TipoDocumentoEnum.Dni;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConsultarArcaCommand))]
    private string _numeroDocumento = string.Empty;

    [ObservableProperty]
    private CondicionIvaEnum _condicionIva = CondicionIvaEnum.ConsumidorFinal;

    [ObservableProperty]
    private string? _domicilioFiscal;

    [ObservableProperty]
    private string? _telefono;

    [ObservableProperty]
    private string? _email;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeEditarLimite))]
    private bool _tieneCuentaCorriente;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeEditarLimite))]
    private bool _sinLimiteCredito;

    [ObservableProperty]
    private decimal _limiteCredito;

    private string _limiteCreditoTexto = "0";

    public bool PuedeEditarLimite => TieneCuentaCorriente && !SinLimiteCredito;

    /// <summary>
    /// Lo que se ve en el cuadro del límite, sin separador de miles. Es texto para que el binding no lo reformatee
    /// mientras se escribe.
    /// </summary>
    public string LimiteCreditoTexto
    {
        get => _limiteCreditoTexto;
        set
        {
            if (SetProperty(ref _limiteCreditoTexto, value ?? string.Empty))
            {
                LimiteCredito = LeerImporte(_limiteCreditoTexto);
            }
        }
    }

    partial void OnLimiteCreditoChanged(decimal value)
    {
        if (LeerImporte(LimiteCreditoTexto) != value)
        {
            _limiteCreditoTexto = value.ToString("0.##", CulturaArgentina);
            OnPropertyChanged(nameof(LimiteCreditoTexto));
        }
    }

    private static decimal LeerImporte(string texto)
    {
        return decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CulturaArgentina, out var importe) ? importe : 0m;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsAlta))]
    [NotifyPropertyChangedFor(nameof(TituloVentana))]
    private bool _esModoEdicion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(ConsultarArcaCommand))]
    private bool _isBusy;

    public bool IsNotBusy => !IsBusy;

    public Func<Task>? OnGuardarAsync { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public bool EsAlta => !EsModoEdicion;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    public string TituloVentana => EsModoEdicion ? "Modificar Cliente" : "Nuevo Cliente";

    public IReadOnlyList<TipoDocumentoEnum> TiposDocumentoDisponibles { get; } = Enum.GetValues<TipoDocumentoEnum>();

    public IReadOnlyList<CondicionIvaEnum> CondicionesIvaDisponibles { get; } = Enum.GetValues<CondicionIvaEnum>();

    /// <summary>
    /// Verdadero si hay servicio de padrón y ARCA está disponible (facturación activa, PA-16). Se resuelve en
    /// <see cref="InicializarConsultaArcaAsync"/>.
    /// </summary>
    public bool ConsultaArcaVisible
    {
        get => _consultaArcaVisible;
        private set
        {
            if (SetProperty(ref _consultaArcaVisible, value))
            {
                ConsultarArcaCommand.NotifyCanExecuteChanged();
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConsultandoArca))]
    [NotifyPropertyChangedFor(nameof(MensajeConsultaArcaExitoso))]
    [NotifyPropertyChangedFor(nameof(MensajeConsultaArcaAdvertencia))]
    [NotifyPropertyChangedFor(nameof(MensajeConsultaArcaError))]
    [NotifyCanExecuteChangedFor(nameof(ConsultarArcaCommand))]
    private EstadoConsultaArcaEnum _estadoConsultaArca = EstadoConsultaArcaEnum.Deshabilitada;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeConsultaArca))]
    private string? _mensajeConsultaArca;

    public bool TieneMensajeConsultaArca => !string.IsNullOrWhiteSpace(MensajeConsultaArca);

    public bool ConsultandoArca => EstadoConsultaArca == EstadoConsultaArcaEnum.Consultando;

    /// <summary>Datos precargados sin reparos: se muestra con el tono de éxito.</summary>
    public bool MensajeConsultaArcaExitoso => EstadoConsultaArca == EstadoConsultaArcaEnum.Precargado;

    /// <summary>Datos con advertencias o CUIT que ARCA no conoce: se muestra con el tono de advertencia.</summary>
    public bool MensajeConsultaArcaAdvertencia =>
        EstadoConsultaArca is EstadoConsultaArcaEnum.ConAdvertencia or EstadoConsultaArcaEnum.SinResultado;

    /// <summary>No se pudo consultar: se muestra con el tono de peligro.</summary>
    public bool MensajeConsultaArcaError => EstadoConsultaArca == EstadoConsultaArcaEnum.Error;

    partial void OnTipoDocumentoChanged(TipoDocumentoEnum value)
    {
        ReiniciarEstadoConsultaArca();
    }

    partial void OnNumeroDocumentoChanged(string value)
    {
        ReiniciarEstadoConsultaArca();
    }

    /// <summary>
    /// Consulta la disponibilidad de ARCA y decide si se muestra el botón. Cualquier falla (o la cancelación al
    /// cerrar) deja la consulta oculta: nunca debe impedir abrir el formulario (PA-16).
    /// </summary>
    public async Task InicializarConsultaArcaAsync(CancellationToken cancellationToken = default)
    {
        var disponible = false;

        if (_padronService is not null)
        {
            try
            {
                disponible = await _padronService.EstaDisponibleAsync(cancellationToken);
            }
            catch (Exception)
            {
                disponible = false;
            }
        }

        ConsultaArcaVisible = disponible;
        ReiniciarEstadoConsultaArca();
    }

    /// <summary>Cancela la consulta en curso, si la hay. Se invoca al cerrar el diálogo.</summary>
    public void CancelarConsultaArca()
    {
        ConsultarArcaCommand.Cancel();
    }

    private bool PuedeConsultarArca()
    {
        return ConsultaArcaVisible
            && TipoDocumento == TipoDocumentoEnum.Cuit
            && ReglasDocumento.EsCuitValido(NumeroDocumento)
            && EstadoConsultaArca != EstadoConsultaArcaEnum.Consultando
            && !IsBusy;
    }

    /// <summary>
    /// Vuelve a <c>Lista</c> o <c>Deshabilitada</c> y limpia el mensaje (editar el tipo o el CUIT invalida el
    /// resultado anterior). No interrumpe una consulta en curso.
    /// </summary>
    private void ReiniciarEstadoConsultaArca()
    {
        if (EstadoConsultaArca == EstadoConsultaArcaEnum.Consultando)
        {
            return;
        }

        MensajeConsultaArca = null;
        EstadoConsultaArca = PuedeConsultarArca() ? EstadoConsultaArcaEnum.Lista : EstadoConsultaArcaEnum.Deshabilitada;
        ConsultarArcaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Consulta el padrón y precarga el formulario (PA-10). No guarda nada: el usuario revisa y confirma con Guardar.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeConsultarArca))]
    private async Task ConsultarArcaAsync(CancellationToken cancellationToken)
    {
        if (_padronService is null)
        {
            return;
        }

        MensajeConsultaArca = null;
        EstadoConsultaArca = EstadoConsultaArcaEnum.Consultando;

        try
        {
            var resultado = await _padronService.ConsultarAsync(NumeroDocumento.Trim(), cancellationToken);
            AplicarResultadoConsultaArca(resultado);
        }
        catch (OperationCanceledException)
        {
            EstadoConsultaArca = EstadoConsultaArcaEnum.Lista;
        }
        catch (Exception)
        {
            MensajeConsultaArca = MensajeNoSePudoConsultar;
            EstadoConsultaArca = EstadoConsultaArcaEnum.Error;
        }
    }

    private void AplicarResultadoConsultaArca(ResultadoConsultaPadronDto resultado)
    {
        switch (resultado.Estado)
        {
            case EstadoConsultaPadronEnum.Encontrado when resultado.Datos is not null:
                PrecargarDesdePadron(resultado);
                break;

            case EstadoConsultaPadronEnum.NoEncontrado:
                MensajeConsultaArca = resultado.Motivo;
                EstadoConsultaArca = EstadoConsultaArcaEnum.SinResultado;
                break;

            default:
                MensajeConsultaArca = string.IsNullOrWhiteSpace(resultado.Motivo) ? MensajeNoSePudoConsultar : resultado.Motivo;
                EstadoConsultaArca = EstadoConsultaArcaEnum.Error;
                break;
        }
    }

    private void PrecargarDesdePadron(ResultadoConsultaPadronDto resultado)
    {
        var datos = resultado.Datos!;

        // Solo se pisa lo que ARCA informó: un dato ausente no borra lo que el usuario ya tipeó.
        if (!string.IsNullOrWhiteSpace(datos.RazonSocialONombre))
        {
            RazonSocialONombre = datos.RazonSocialONombre;
        }

        if (!string.IsNullOrWhiteSpace(datos.DomicilioFiscal))
        {
            DomicilioFiscal = datos.DomicilioFiscal;
        }

        CondicionIva = datos.CondicionIva;

        var mensaje = $"Datos de ARCA cargados: {EnumATextoConverter.ATexto(datos.CondicionIva)}. Revisalos y guardá.";
        if (resultado.Advertencias.Count > 0)
        {
            mensaje += "\n" + string.Join("\n", resultado.Advertencias);
        }

        MensajeConsultaArca = mensaje;
        EstadoConsultaArca = resultado.Advertencias.Count > 0
            ? EstadoConsultaArcaEnum.ConAdvertencia
            : EstadoConsultaArcaEnum.Precargado;
    }

    partial void OnTieneCuentaCorrienteChanged(bool value)
    {
        if (!value)
        {
            SinLimiteCredito = false;
            LimiteCredito = 0m;
        }
        else if (LimiteCredito <= 0m)
        {
            LimiteCredito = 10000m; // Límite inicial sugerido al habilitar
        }
    }

    public void ConfigurarAlta()
    {
        EsModoEdicion = false;
        IdCliente = 0;
        RazonSocialONombre = string.Empty;
        TipoDocumento = TipoDocumentoEnum.Dni;
        NumeroDocumento = string.Empty;
        CondicionIva = CondicionIvaEnum.ConsumidorFinal;
        DomicilioFiscal = null;
        Telefono = null;
        Email = null;
        TieneCuentaCorriente = false;
        SinLimiteCredito = false;
        LimiteCredito = 0m;
        MensajeError = null;
    }

    public void ConfigurarEdicion(ClienteDto cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        EsModoEdicion = true;
        IdCliente = cliente.IdCliente;
        RazonSocialONombre = cliente.RazonSocialONombre;
        // Un cliente sin documento abre el formulario con el tipo por defecto y el número vacío.
        TipoDocumento = cliente.TipoDocumento ?? TipoDocumentoEnum.Dni;
        NumeroDocumento = cliente.NumeroDocumento ?? string.Empty;
        CondicionIva = cliente.CondicionIva;
        DomicilioFiscal = cliente.DomicilioFiscal;
        Telefono = cliente.Telefono;
        Email = cliente.Email;
        TieneCuentaCorriente = cliente.TieneCuentaCorriente;
        LimiteCredito = cliente.LimiteCredito;
        SinLimiteCredito = cliente.SinLimiteCredito;
        MensajeError = null;
    }

    /// <summary>
    /// Muestra el error devuelto por el servicio. Las reglas de formato no se replican acá: las valida
    /// ClienteService con los validadores de Application, que reutilizan las reglas del Dominio. Una
    /// <see cref="ValidationException"/> trae todos los campos inválidos y se listan uno por línea.
    /// </summary>
    public void InformarError(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        MensajeError = ex is ValidationException validacion && validacion.Errors.Any()
            ? string.Join("\n", validacion.Errors.Select(e => e.ErrorMessage).Distinct())
            : ex.Message;
    }

    public CrearClienteDto GenerarCrearDto() => new()
    {
        RazonSocialONombre = RazonSocialONombre.Trim(),
        TipoDocumento = TipoDocumento,
        NumeroDocumento = NumeroDocumento.Trim(),
        CondicionIva = CondicionIva,
        DomicilioFiscal = string.IsNullOrWhiteSpace(DomicilioFiscal) ? null : DomicilioFiscal.Trim(),
        Telefono = string.IsNullOrWhiteSpace(Telefono) ? null : Telefono.Trim(),
        Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim(),
        TieneCuentaCorriente = TieneCuentaCorriente,
        LimiteCredito = PuedeEditarLimite ? LimiteCredito : 0m,
        SinLimiteCredito = PuedeEditarLimite ? false : TieneCuentaCorriente
    };

    public ActualizarClienteDto GenerarActualizarDto() => new()
    {
        IdCliente = IdCliente,
        RazonSocialONombre = RazonSocialONombre.Trim(),
        TipoDocumento = TipoDocumento,
        NumeroDocumento = NumeroDocumento.Trim(),
        CondicionIva = CondicionIva,
        DomicilioFiscal = string.IsNullOrWhiteSpace(DomicilioFiscal) ? null : DomicilioFiscal.Trim(),
        Telefono = string.IsNullOrWhiteSpace(Telefono) ? null : Telefono.Trim(),
        Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim(),
        TieneCuentaCorriente = TieneCuentaCorriente,
        LimiteCredito = PuedeEditarLimite ? LimiteCredito : 0m,
        SinLimiteCredito = PuedeEditarLimite ? false : TieneCuentaCorriente
    };
}
