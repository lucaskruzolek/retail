using FluentAssertions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Clientes;
using Retail.App.ViewModels.Comun;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class ClientesViewModelTests : IDisposable
{
    private readonly IClienteService _clienteService;
    private readonly IClienteDialogService _dialogService;
    private readonly ClientesViewModel _sut;

    private readonly List<ClienteDto> _clientesLista;

    private readonly List<ClienteDto> _clientesEjemplo =
    [
        new()
        {
            IdCliente = 1,
            RazonSocialONombre = "Librería San Martín",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-11111111-1",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = true,
            LimiteCredito = 50000m,
            SaldoCuentaCorriente = 15000m
        },
        new()
        {
            IdCliente = 2,
            RazonSocialONombre = "Juan Pérez",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "20-22222222-2",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m,
            SaldoCuentaCorriente = 0m
        },
        new()
        {
            IdCliente = 3,
            RazonSocialONombre = "Escuela Nro 5",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-33333333-3",
            CondicionIva = CondicionIvaEnum.Exento,
            TieneCuentaCorriente = true,
            LimiteCredito = 80000m,
            SaldoCuentaCorriente = 0m
        }
    ];

    public ClientesViewModelTests()
    {
        _clientesLista = new List<ClienteDto>(_clientesEjemplo);
        _clienteService = Substitute.For<IClienteService>();
        _dialogService = Substitute.For<IClienteDialogService>();

        _clienteService.ListarClientesPaginadosAsync(Arg.Any<ConsultaClientesDto>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var consulta = callInfo.Arg<ConsultaClientesDto>();
                var query = _clientesLista.AsEnumerable();
                if (!string.IsNullOrWhiteSpace(consulta.TerminoBusqueda))
                {
                    query = query.Where(c =>
                        c.RazonSocialONombre.Contains(consulta.TerminoBusqueda, StringComparison.OrdinalIgnoreCase) ||
                        (c.NumeroDocumento != null && c.NumeroDocumento.Contains(consulta.TerminoBusqueda, StringComparison.OrdinalIgnoreCase)) ||
                        (c.Email != null && c.Email.Contains(consulta.TerminoBusqueda, StringComparison.OrdinalIgnoreCase)));
                }
                if (consulta.CondicionIva.HasValue)
                {
                    query = query.Where(c => c.CondicionIva == consulta.CondicionIva.Value);
                }
                if (consulta.EstadosDeuda is [FiltroDeudaClienteEnum.ConDeuda])
                {
                    query = query.Where(c => c.SaldoCuentaCorriente > 0m);
                }
                if (consulta.EstadosDeuda is [FiltroDeudaClienteEnum.SinDeuda])
                {
                    query = query.Where(c => c.SaldoCuentaCorriente <= 0m);
                }
                if (consulta.EstadosCuentaCorriente is [FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente])
                {
                    query = query.Where(c => c.TieneCuentaCorriente);
                }
                if (consulta.EstadosCuentaCorriente is [FiltroCuentaCorrienteClienteEnum.SinCuentaCorriente])
                {
                    query = query.Where(c => !c.TieneCuentaCorriente);
                }
                var filtrados = query.ToList();
                int tamano = Math.Max(1, consulta.TamanoPagina);
                int pagina = Math.Max(1, consulta.Pagina);
                var items = filtrados.Skip((pagina - 1) * tamano).Take(tamano).ToList();

                return new ClientesPaginadosDto
                {
                    Items = items,
                    TotalRegistros = filtrados.Count,
                    TotalClientes = _clientesLista.Count,
                    TotalClientesConDeuda = _clientesLista.Count(c => c.SaldoCuentaCorriente > 0m),
                    TotalDeudaCartera = _clientesLista.Sum(c => c.SaldoCuentaCorriente),
                    PaginaActual = pagina,
                    TamanoPagina = tamano
                };
            });

        _clienteService.CrearClienteAsync(Arg.Any<CrearClienteDto>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var dto = callInfo.Arg<CrearClienteDto>();
                var nuevo = new ClienteDto
                {
                    IdCliente = _clientesLista.Count > 0 ? _clientesLista.Max(c => c.IdCliente) + 1 : 1,
                    RazonSocialONombre = dto.RazonSocialONombre,
                    TipoDocumento = dto.TipoDocumento,
                    NumeroDocumento = dto.NumeroDocumento,
                    CondicionIva = dto.CondicionIva,
                    TieneCuentaCorriente = dto.TieneCuentaCorriente,
                    LimiteCredito = dto.LimiteCredito,
                    SaldoCuentaCorriente = 0m
                };
                _clientesLista.Add(nuevo);
                return nuevo;
            });

        _clienteService.ActualizarClienteAsync(Arg.Any<ActualizarClienteDto>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var dto = callInfo.Arg<ActualizarClienteDto>();
                int idx = _clientesLista.FindIndex(c => c.IdCliente == dto.IdCliente);
                if (idx >= 0)
                {
                    var actual = _clientesLista[idx];
                    _clientesLista[idx] = new ClienteDto
                    {
                        IdCliente = actual.IdCliente,
                        RazonSocialONombre = dto.RazonSocialONombre,
                        TipoDocumento = dto.TipoDocumento,
                        NumeroDocumento = dto.NumeroDocumento,
                        CondicionIva = dto.CondicionIva,
                        TieneCuentaCorriente = dto.TieneCuentaCorriente,
                        LimiteCredito = dto.LimiteCredito,
                        SaldoCuentaCorriente = actual.SaldoCuentaCorriente,
                        Telefono = dto.Telefono,
                        Email = dto.Email,
                        DomicilioFiscal = dto.DomicilioFiscal
                    };
                }
                return Task.CompletedTask;
            });

        _clienteService.BajaClienteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                int id = callInfo.Arg<int>();
                _clientesLista.RemoveAll(c => c.IdCliente == id);
                return Task.CompletedTask;
            });

        _sut = new ClientesViewModel(
            _clienteService,
            _dialogService);
    }

    [Fact]
    public async Task CargarClientesAsync_DebeCargarClientesYCalcularMetricas()
    {
        // Act
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Assert
        _sut.Clientes.Should().HaveCount(3);
        _sut.TotalClientes.Should().Be(3);
        _sut.TotalClientesConDeuda.Should().Be(1);
        _sut.TotalDeudaCartera.Should().Be(15000m);
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task TextoBusqueda_FiltraPorNombreYDocumento()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act - Buscar por documento
        _sut.TextoBusqueda = "22222222";
        await Task.Delay(350);

        // Assert
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Juan Pérez");

        // Act - Buscar por nombre
        _sut.TextoBusqueda = "Escuela";
        await Task.Delay(350);

        // Assert
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Escuela Nro 5");
    }

    [Fact]
    public async Task FiltroDeuda_ConDeuda_FiltraSoloClientesConSaldoDeudor()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act
        AplicarFiltro(_sut.FiltroDeuda, (int)FiltroDeudaClienteEnum.ConDeuda);
        await Task.Delay(100);

        // Assert
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Librería San Martín");
        _sut.PaginaActual.Should().Be(1);
    }

    [Fact]
    public async Task FiltroCuentaCorriente_ConCuentaCorriente_FiltraSoloClientesConCuentaCorriente()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act
        AplicarFiltro(_sut.FiltroCuentaCorriente, (int)FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente);
        await Task.Delay(100);

        // Assert
        _sut.Clientes.Should().HaveCount(2);
        _sut.Clientes.Should().NotContain(c => c.RazonSocialONombre == "Juan Pérez");
    }

    [Fact]
    public async Task FiltroCuentaCorriente_SinCuentaCorriente_FiltraSoloClientesSinCuentaCorriente()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act
        AplicarFiltro(_sut.FiltroCuentaCorriente, (int)FiltroCuentaCorrienteClienteEnum.SinCuentaCorriente);
        await Task.Delay(100);

        // Assert
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Juan Pérez");
    }

    [Fact]
    public async Task FiltroDeuda_ConAmbasOpciones_NoFiltra()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act: marcar las dos opciones equivale a no filtrar (IdsAplicados queda vacío)
        AplicarFiltro(
            _sut.FiltroDeuda,
            (int)FiltroDeudaClienteEnum.ConDeuda,
            (int)FiltroDeudaClienteEnum.SinDeuda);
        await Task.Delay(100);

        // Assert
        _sut.FiltroDeuda.HayFiltroActivo.Should().BeFalse();
        _sut.Clientes.Should().HaveCount(3);
    }

    [Fact]
    public async Task CargarClientes_ConFiltrosDeColumna_ArmaLaConsultaConLosEstadosAplicados()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);
        AplicarFiltro(_sut.FiltroDeuda, (int)FiltroDeudaClienteEnum.SinDeuda);
        AplicarFiltro(_sut.FiltroCuentaCorriente, (int)FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente);
        await Task.Delay(100);

        // Assert
        await _clienteService.Received().ListarClientesPaginadosAsync(
            Arg.Is<ConsultaClientesDto>(c =>
                c.EstadosDeuda.SequenceEqual(new[] { FiltroDeudaClienteEnum.SinDeuda }) &&
                c.EstadosCuentaCorriente.SequenceEqual(new[] { FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente })),
            Arg.Any<CancellationToken>());
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Escuela Nro 5");
    }

    [Fact]
    public async Task LimpiarFiltros_ConBusquedaYFiltrosDeColumna_RestableceTodo()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);
        AplicarFiltro(_sut.FiltroDeuda, (int)FiltroDeudaClienteEnum.ConDeuda);
        AplicarFiltro(_sut.FiltroCuentaCorriente, (int)FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente);
        _sut.TextoBusqueda = "San";
        await Task.Delay(350);
        _sut.HayFiltrosActivos.Should().BeTrue();
        _sut.LimpiarFiltrosCommand.CanExecute(null).Should().BeTrue();

        // Act
        _sut.LimpiarFiltrosCommand.Execute(null);
        await Task.Delay(100);

        // Assert
        _sut.TextoBusqueda.Should().BeEmpty();
        _sut.FiltroDeuda.HayFiltroActivo.Should().BeFalse();
        _sut.FiltroCuentaCorriente.HayFiltroActivo.Should().BeFalse();
        _sut.HayFiltrosActivos.Should().BeFalse();
        _sut.LimpiarFiltrosCommand.CanExecute(null).Should().BeFalse();
        _sut.Clientes.Should().HaveCount(3);
    }

    [Fact]
    public async Task AlternarSoloConDeuda_AlternaElFiltroDeLaColumnaSaldoDeudor()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act / Assert: la primera vez aplica "Con deuda"
        _sut.AlternarSoloConDeudaCommand.Execute(null);
        await Task.Delay(100);
        _sut.FiltroDeuda.IdsAplicados.Should().Equal((int)FiltroDeudaClienteEnum.ConDeuda);
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Librería San Martín");

        // La segunda vez lo quita
        _sut.AlternarSoloConDeudaCommand.Execute(null);
        await Task.Delay(100);
        _sut.FiltroDeuda.HayFiltroActivo.Should().BeFalse();
        _sut.Clientes.Should().HaveCount(3);
    }

    /// <summary>Marca las casillas indicadas del filtro y pulsa "Aplicar", como lo hace el usuario desde la cabecera.</summary>
    private static void AplicarFiltro(FiltroColumnaViewModel filtro, params int[] idsMarcados)
    {
        foreach (var opcion in filtro.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = idsMarcados.Contains(opcion.Id);
        }

        filtro.AplicarCommand.Execute(null);
    }

    [Fact]
    public async Task NuevoCliente_AbreDialogoYAgregaALaLista()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        var nuevoClienteDto = new ClienteDto
        {
            IdCliente = 4,
            RazonSocialONombre = "Biblioteca Popular",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-44444444-4",
            CondicionIva = CondicionIvaEnum.Exento,
            TieneCuentaCorriente = true,
            LimiteCredito = 30000m,
            SaldoCuentaCorriente = 0m
        };

        Func<CrearClienteDto, Task>? callback = null;
        _dialogService.MostrarDialogoCrear(Arg.Do<Func<CrearClienteDto, Task>>(cb => callback = cb));

        // Act
        _sut.NuevoClienteCommand.Execute(null);

        callback.Should().NotBeNull();
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Biblioteca Popular",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-44444444-4",
            CondicionIva = CondicionIvaEnum.Exento,
            TieneCuentaCorriente = true,
            LimiteCredito = 30000m
        };
        await callback!(dto);

        // Assert
        _sut.Clientes.Should().Contain(c => c.RazonSocialONombre == "Biblioteca Popular");
        _sut.TotalClientes.Should().Be(4);
    }

    [Fact]
    public void EditarCliente_SinSeleccion_NoAbreDialogo()
    {
        // Arrange
        _sut.ClienteSeleccionado = null;

        // Act
        _sut.EditarClienteCommand.Execute(null);

        // Assert
        _dialogService.DidNotReceiveWithAnyArgs().MostrarDialogoModificar(default!, default!);
    }

    [Fact]
    public async Task EditarCliente_ConSeleccion_AbreDialogoYActualizaCliente()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);
        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 2);

        Func<ActualizarClienteDto, Task>? callback = null;
        _dialogService.MostrarDialogoModificar(Arg.Any<ClienteDto>(), Arg.Do<Func<ActualizarClienteDto, Task>>(cb => callback = cb));

        // Act
        _sut.EditarClienteCommand.Execute(null);

        callback.Should().NotBeNull();
        var dto = new ActualizarClienteDto
        {
            IdCliente = 2,
            RazonSocialONombre = "Juan Pérez Modificado",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "20-22222222-2",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = true,
            LimiteCredito = 15000m
        };
        await callback!(dto);

        // Assert
        await _clienteService.Received(1).ActualizarClienteAsync(Arg.Any<ActualizarClienteDto>(), Arg.Any<CancellationToken>());
        _sut.Clientes.Should().Contain(c => c.RazonSocialONombre == "Juan Pérez Modificado");
    }

    [Fact]
    public async Task DarDeBajaClienteAsync_ConSaldoDeudor_MuestraErrorYNoElimina()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Cliente 1 tiene SaldoCuentaCorriente = 15000m
        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 1);

        // Act
        await _sut.DarDeBajaClienteCommand.ExecuteAsync(null);

        // Assert
        _dialogService.Received(1).MostrarError(Arg.Is<string>(s => s.Contains("Denegada")), Arg.Any<string>());
        await _clienteService.DidNotReceive().BajaClienteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DarDeBajaClienteAsync_SinSaldoYConfirmado_EliminaYActualizaLista()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Cliente 2 tiene SaldoCuentaCorriente = 0
        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 2);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        // Act
        await _sut.DarDeBajaClienteCommand.ExecuteAsync(null);

        // Assert
        await _clienteService.Received(1).BajaClienteAsync(2, Arg.Any<CancellationToken>());
        _sut.Clientes.Should().NotContain(c => c.IdCliente == 2);
        _sut.TotalClientes.Should().Be(2);
    }

    [Fact]
    public async Task DarDeBajaClienteAsync_CanceladoPorUsuario_NoElimina()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 2);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        // Act
        await _sut.DarDeBajaClienteCommand.ExecuteAsync(null);

        // Assert
        await _clienteService.DidNotReceive().BajaClienteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        _sut.Clientes.Should().Contain(c => c.IdCliente == 2);
    }

    [Fact]
    public async Task CobrarCuentaCorrienteAsync_ConClienteYSaldoDeudor_InvocaDialogoYActualizaSaldoLocal()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Cliente 1 tiene Deuda = 15000
        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 1);

        var resultadoCobranza = new CobranzaResultadoDto
        {
            IdCobranza = 50,
            IdCliente = 1,
            ClienteNombre = "Librería San Martín",
            FechaHora = DateTime.UtcNow,
            MedioPago = MedioPagoEnum.Efectivo,
            MontoAbonado = 5000m,
            SaldoAnterior = 15000m,
            NuevoSaldo = 10000m
        };

        _dialogService.MostrarCobranzaModalAsync(Arg.Is<ClienteDto>(c => c.IdCliente == 1))
            .Returns(resultadoCobranza);

        // Simular que el servicio reflejará el saldo actualizado al recargar
        int idx = _clientesLista.FindIndex(c => c.IdCliente == 1);
        _clientesLista[idx] = _clientesLista[idx] with { SaldoCuentaCorriente = 10000m };

        // Act
        await _sut.CobrarCuentaCorrienteCommand.ExecuteAsync(null);

        // Assert
        await _dialogService.Received(1).MostrarCobranzaModalAsync(Arg.Is<ClienteDto>(c => c.IdCliente == 1));
        var clienteActualizado = _sut.Clientes.First(c => c.IdCliente == 1);
        clienteActualizado.SaldoCuentaCorriente.Should().Be(10000m);
        _sut.TotalDeudaCartera.Should().Be(10000m);
    }

    [Fact]
    public async Task CobrarCuentaCorrienteAsync_SinClienteSeleccionado_MuestraAviso()
    {
        // Arrange
        _sut.ClienteSeleccionado = null;

        // Act
        await _sut.CobrarCuentaCorrienteCommand.ExecuteAsync(null);

        // Assert
        _dialogService.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Advertencia, Arg.Any<TimeSpan?>());
        await _dialogService.DidNotReceive().MostrarCobranzaModalAsync(Arg.Any<ClienteDto>());
    }

    [Fact]
    public async Task CobrarCuentaCorrienteAsync_ClienteSinDeuda_MuestraAvisoSinAbrirModal()
    {
        // Arrange
        var clienteSinDeuda = new ClienteDto
        {
            IdCliente = 20,
            RazonSocialONombre = "Cliente Al Día",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "11223344",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = true,
            LimiteCredito = 50000m,
            SaldoCuentaCorriente = 0m
        };
        _sut.ClienteSeleccionado = clienteSinDeuda;

        // Act
        await _sut.CobrarCuentaCorrienteCommand.ExecuteAsync(null);

        // Assert
        _dialogService.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Advertencia, Arg.Any<TimeSpan?>());
        await _dialogService.DidNotReceive().MostrarCobranzaModalAsync(Arg.Any<ClienteDto>());
    }

    [Fact]
    public async Task LiquidarCuentaAsync_LiquidacionRegistrada_RecargaElClienteYAvisa()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);
        _sut.ClienteSeleccionado = _sut.Clientes.First(c => c.IdCliente == 1);
        _dialogService.MostrarLiquidarCuenta(Arg.Is<ClienteDto>(c => c.IdCliente == 1)).Returns(LiquidacionRegistrada());
        int idx = _clientesLista.FindIndex(c => c.IdCliente == 1);
        _clientesLista[idx] = _clientesLista[idx] with { SaldoCuentaCorriente = 0m };

        // Act
        await _sut.LiquidarCuentaCommand.ExecuteAsync(null);

        // Assert
        _sut.ClienteSeleccionado!.SaldoCuentaCorriente.Should().Be(0m);
        _sut.PuedeLiquidar.Should().BeTrue("la cuenta sigue habilitada y tiene historial");
        _dialogService.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task LiquidarCuentaAsync_ClienteSinCuentaCorriente_AvisaSinAbrirElDialogo()
    {
        // Act
        await _sut.LiquidarCuentaCommand.ExecuteAsync(new ClienteDto
        {
            IdCliente = 20,
            RazonSocialONombre = "Cliente de contado",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "11223344",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m,
            SaldoCuentaCorriente = 0m
        });

        // Assert
        _dialogService.DidNotReceiveWithAnyArgs().MostrarLiquidarCuenta(default!);
        _dialogService.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Advertencia, Arg.Any<TimeSpan?>());
    }

    private static LiquidacionDto LiquidacionRegistrada()
    {
        return new LiquidacionDto
        {
            IdLiquidacion = 9,
            IdCliente = 1,
            ClienteNombre = "Librería San Martín",
            FechaHora = DateTime.UtcNow,
            IdTurno = 1,
            IdUsuario = 1,
            ModoPrecio = ModoPrecioLiquidacionEnum.Original,
            Ventas = [new VentaLiquidadaDto { IdVenta = 3, SoloCobro = false, ImporteLiquidado = 15000m }],
            Renglones = [],
            TotalOriginal = 15000m,
            Total = 15000m,
            TotalFacturable = 15000m,
            ACuentaAplicado = 0m,
            Cobrado = 15000m
        };
    }

    [Fact]
    public async Task Paginacion_ConTamanoInferior_DivideEnPaginasYNavega()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        // Act - Ajustar tamaño a 2 (con 3 clientes => 2 páginas)
        _sut.TamanoPagina = 2;
        await Task.Delay(100);

        // Assert página 1
        _sut.TotalPaginas.Should().Be(2);
        _sut.PaginaActual.Should().Be(1);
        _sut.Clientes.Should().HaveCount(2);
        _sut.PuedeAvanzarPagina.Should().BeTrue();
        _sut.PuedeRetrocederPagina.Should().BeFalse();

        // Act - Avanzar
        await _sut.PaginaSiguienteCommand.ExecuteAsync(null);

        // Assert página 2
        _sut.PaginaActual.Should().Be(2);
        _sut.Clientes.Should().HaveCount(1);
        _sut.PuedeAvanzarPagina.Should().BeFalse();
        _sut.PuedeRetrocederPagina.Should().BeTrue();

        // Act - Retroceder
        await _sut.PaginaAnteriorCommand.ExecuteAsync(null);
        _sut.PaginaActual.Should().Be(1);
        _sut.Clientes.Should().HaveCount(2);

        // Act - Última página
        await _sut.UltimaPaginaCommand.ExecuteAsync(null);
        _sut.PaginaActual.Should().Be(2);

        // Act - Primera página
        await _sut.PrimeraPaginaCommand.ExecuteAsync(null);
        _sut.PaginaActual.Should().Be(1);
    }

    [Fact]
    public async Task Paginacion_CambioDeFiltro_ReiniciaAPaginaUno()
    {
        // Arrange
        await _sut.CargarClientesCommand.ExecuteAsync(null);

        _sut.TamanoPagina = 1;
        await Task.Delay(100);
        await _sut.PaginaSiguienteCommand.ExecuteAsync(null);
        _sut.PaginaActual.Should().Be(2);

        // Act - Cambiar filtro de búsqueda
        _sut.TextoBusqueda = "Escuela";
        await Task.Delay(350);

        // Assert
        _sut.PaginaActual.Should().Be(1);
        _sut.TotalRegistrosFiltrados.Should().Be(1);
        _sut.Clientes.Should().ContainSingle(c => c.RazonSocialONombre == "Escuela Nro 5");
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }
}
