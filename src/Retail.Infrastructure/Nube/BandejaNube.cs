using System.Text.Json;
using System.Text.Json.Serialization;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.Nube;

/// <summary>Lee los pendientes de la nube e informa su resultado. Los permisos de la base no le dejan cambiar lo cotizado.</summary>
public sealed class BandejaNube : IBandejaNube
{
    // El cajero espera esta respuesta (en segundo plano): si la nube tarda más, se sigue con lo que ya está en Retail.
    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(15);

    private const int LargoMaximoMotivo = 500;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly ClienteNube _cliente;

    public BandejaNube(ClienteNube cliente)
    {
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
    }

    public bool EstaConfigurada => _cliente.EstaConfigurada;

    public async Task<IReadOnlyList<ListaPendienteDto>> ObtenerListasAsync(CancellationToken cancellationToken = default)
    {
        var filas = await LeerAsync<ListaFila>(
            "listas_pendientes?select=id,nombre,renglones:renglones_lista_pendientes(id_articulo,cantidad)&estado=eq.Pendiente&order=creado_en&renglones.order=orden&limit=100",
            cancellationToken);
        return filas.Select(f => new ListaPendienteDto(f.Id, f.Nombre, f.Renglones)).ToList();
    }

    public async Task<IReadOnlyList<PresupuestoPendienteDto>> ObtenerPresupuestosAsync(CancellationToken cancellationToken = default)
    {
        var filas = await LeerAsync<PresupuestoFila>(
            "presupuestos_pendientes?select=id,titulo,id_cliente,fecha_emision,fecha_vencimiento,total,"
            + "renglones:detalle_presupuestos_pendientes(id_articulo,descripcion,cantidad,precio_unitario)&estado=eq.Pendiente&order=fecha_emision&renglones.order=orden&limit=100",
            cancellationToken);
        return filas.Select(f => new PresupuestoPendienteDto
        {
            Id = f.Id,
            Titulo = f.Titulo,
            IdCliente = f.IdCliente,
            FechaEmisionUtc = f.FechaEmision.UtcDateTime,
            FechaVencimiento = f.FechaVencimiento,
            Total = f.Total,
            Renglones = f.Renglones
        }).ToList();
    }

    public Task MarcarListaImportadaAsync(Guid id, int idLista, CancellationToken cancellationToken = default)
    {
        return InformarAsync("listas_pendientes", id, new() { ["estado"] = "Importado", ["id_lista"] = idLista }, cancellationToken);
    }

    public Task RechazarListaAsync(Guid id, string motivo, CancellationToken cancellationToken = default)
    {
        return InformarAsync("listas_pendientes", id, Rechazo(motivo), cancellationToken);
    }

    public Task MarcarPresupuestoImportadoAsync(Guid id, int idPresupuesto, CancellationToken cancellationToken = default)
    {
        return InformarAsync("presupuestos_pendientes", id, new() { ["estado"] = "Importado", ["id_presupuesto"] = idPresupuesto }, cancellationToken);
    }

    public Task RechazarPresupuestoAsync(Guid id, string motivo, CancellationToken cancellationToken = default)
    {
        return InformarAsync("presupuestos_pendientes", id, Rechazo(motivo), cancellationToken);
    }

    private static Dictionary<string, object> Rechazo(string motivo)
    {
        return new()
        {
            ["estado"] = "Rechazado",
            ["motivo_rechazo"] = motivo.Length > LargoMaximoMotivo ? motivo[..LargoMaximoMotivo] : motivo
        };
    }

    private async Task InformarAsync(string tabla, Guid id, Dictionary<string, object> cambios, CancellationToken cancellationToken)
    {
        cambios["procesado_en"] = DateTime.UtcNow;
        await _cliente.EnviarAsync(
            HttpMethod.Patch,
            $"{tabla}?id=eq.{id}&estado=eq.Pendiente",
            JsonSerializer.Serialize(cambios),
            "return=minimal",
            Plazo,
            cancellationToken);
    }

    private async Task<List<T>> LeerAsync<T>(string recurso, CancellationToken cancellationToken)
    {
        var cuerpo = await _cliente.EnviarAsync(HttpMethod.Get, recurso, json: null, preferencia: null, Plazo, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<List<T>>(cuerpo, Json) ?? [];
        }
        catch (JsonException ex)
        {
            // Por ejemplo, el portal de una red wifi que responde su propia página.
            throw new NubeNoDisponibleException("La nube devolvió una respuesta inesperada.", ex);
        }
    }

    private sealed record ListaFila(
        [property: JsonRequired] Guid Id,
        [property: JsonRequired] string Nombre,
        [property: JsonRequired] List<RenglonListaPendienteDto> Renglones);

    private sealed record PresupuestoFila(
        [property: JsonRequired] Guid Id,
        string? Titulo,
        int? IdCliente,
        [property: JsonRequired] DateTimeOffset FechaEmision,
        [property: JsonRequired] DateOnly FechaVencimiento,
        [property: JsonRequired] decimal Total,
        [property: JsonRequired] List<RenglonPresupuestoPendienteDto> Renglones);
}
