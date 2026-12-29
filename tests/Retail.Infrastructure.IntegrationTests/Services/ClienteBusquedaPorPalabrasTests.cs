using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Clientes;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

public class ClienteBusquedaPorPalabrasTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_BusqCli_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        await _context.DisposeAsync();
    }

    public void Dispose()
    {
        _context?.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task BuscarClientes_ConPalabrasSalteadas_EncuentraYOrdenaPorCercania()
    {
        _context.Clientes.AddRange(
            CrearCliente("Ana Pérez de Gómez", "20111222"),
            CrearCliente("Gómez Ana", "20333444"),
            CrearCliente("Gómez Luis", "20555666"));
        await _context.SaveChangesAsync();
        var sut = new ClienteQueryService(_context);

        var rapido = await sut.BuscarClientesRapidoAsync("gomez ana");
        var pagina = await sut.ObtenerClientesPaginadosAsync(new ConsultaClientesDto { TerminoBusqueda = "gomez ana" });

        rapido.Select(c => c.RazonSocialONombre).Should().Equal("Gómez Ana", "Ana Pérez de Gómez");
        pagina.Items.Select(c => c.RazonSocialONombre).Should().Equal("Gómez Ana", "Ana Pérez de Gómez");
    }

    private static Cliente CrearCliente(string nombre, string documento) =>
        Cliente.Crear(nombre, TipoDocumentoEnum.Dni, documento, CondicionIvaEnum.ConsumidorFinal);
}
