using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Entities;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services.Monotributo;

/// <summary>Conversiones entre la escala del dominio y sus DTO. Compartidas por el monitor y el servicio de escalas.</summary>
internal static class MapeoMonotributo
{
    public static EscalaMonotributoDto ADto(EscalaMonotributo escala)
    {
        return new EscalaMonotributoDto
        {
            Id = escala.Id,
            VigenteDesde = escala.VigenteDesde,
            Fuente = escala.Fuente,
            PrecioUnitarioMaximo = escala.PrecioUnitarioMaximo,
            PorcentajeComprasExclusion = escala.PorcentajeComprasExclusion,
            Categorias = escala.Categorias
                .Select(c => new CategoriaMonotributoDto(
                    c.Letra,
                    c.TopeIngresosAnuales,
                    c.SuperficieMaximaM2,
                    c.EnergiaMaximaKwh,
                    c.AlquileresMaximosAnuales))
                .ToList()
        };
    }

    public static ValoresCategoriaMonotributo AValores(CategoriaMonotributoDto categoria)
    {
        return new ValoresCategoriaMonotributo(
            categoria.Letra,
            categoria.TopeIngresos,
            categoria.SuperficieM2,
            categoria.EnergiaKwh,
            categoria.Alquileres);
    }

    public static ValoresCategoriaMonotributo AValores(CategoriaMonotributo categoria)
    {
        return new ValoresCategoriaMonotributo(
            categoria.Letra,
            categoria.TopeIngresosAnuales,
            categoria.SuperficieMaximaM2,
            categoria.EnergiaMaximaKwh,
            categoria.AlquileresMaximosAnuales);
    }

    public static ResultadoCategoriaDto ADto(ResultadoCategoria resultado)
    {
        return new ResultadoCategoriaDto(resultado.Letra, resultado.Excluido, resultado.ParametroLimitante);
    }
}
