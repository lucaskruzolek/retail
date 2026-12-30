using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Retail.Domain.Common;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Traducción a SQL de <see cref="ReglasBusqueda"/>: un LIKE por palabra, todas obligatorias, y orden por cercanía.
/// Los patrones viajan como parámetros y sus comodines se escapan.
/// </summary>
internal static class BusquedaSql
{
    public const string Escape = "\\";

    public static string PatronContiene(string texto) => $"%{Escapar(texto)}%";

    public static string PatronEmpiezaCon(string texto) => $"{Escapar(texto)}%";

    /// <summary>La frase escrita, con los espacios sobrantes quitados.</summary>
    public static string Frase(string termino) => string.Join(' ', ReglasBusqueda.Palabras(termino));

    /// <summary>
    /// Todas las palabras del término. <paramref name="porPalabra"/> recibe el patrón LIKE de cada una y devuelve la
    /// condición que la busca en los campos de la entidad.
    /// </summary>
    public static Expression<Func<T, bool>> Todas<T>(
        IEnumerable<string> palabras,
        Func<string, Expression<Func<T, bool>>> porPalabra)
    {
        Expression<Func<T, bool>>? resultado = null;
        foreach (var palabra in palabras)
        {
            var condicion = porPalabra(PatronContiene(palabra));
            resultado = resultado is null ? condicion : Combinar(resultado, condicion, Expression.AndAlso);
        }

        return resultado ?? (_ => true);
    }

    /// <summary>Agrega una alternativa (un código, un número) que alcanza por sí sola.</summary>
    public static Expression<Func<T, bool>> O<T>(this Expression<Func<T, bool>> condicion, Expression<Func<T, bool>> otra)
    {
        return Combinar(condicion, otra, Expression.OrElse);
    }

    /// <summary>Ordena por cercanía de <paramref name="texto"/> a lo escrito; el llamador agrega el desempate.</summary>
    public static IOrderedQueryable<T> OrdenarPorRelevancia<T>(
        this IQueryable<T> query,
        Expression<Func<T, string>> texto,
        string termino)
    {
        return query.OrderBy(Relevancia(texto, termino));
    }

    /// <summary>Igual que <see cref="OrdenarPorRelevancia"/>, como desempate de un orden anterior.</summary>
    public static IOrderedQueryable<T> LuegoPorRelevancia<T>(
        this IOrderedQueryable<T> query,
        Expression<Func<T, string>> texto,
        string termino)
    {
        return query.ThenBy(Relevancia(texto, termino));
    }

    private static Expression<Func<T, int>> Relevancia<T>(Expression<Func<T, string>> texto, string termino)
    {
        var palabras = ReglasBusqueda.Palabras(termino);
        var frase = string.Join(' ', palabras);
        var empiezaConFrase = PatronEmpiezaCon(frase);
        var contieneFrase = PatronContiene(frase);
        var empiezaConPalabra = PatronEmpiezaCon(palabras.Count > 0 ? palabras[0] : string.Empty);

        Expression<Func<string, int>> relevancia = t =>
            EF.Functions.Like(t, empiezaConFrase, Escape) ? 0
            : EF.Functions.Like(t, contieneFrase, Escape) ? 1
            : EF.Functions.Like(t, empiezaConPalabra, Escape) ? 2
            : 3;

        var cuerpo = new Reemplazo(relevancia.Parameters[0], texto.Body).Visit(relevancia.Body);
        return Expression.Lambda<Func<T, int>>(cuerpo, texto.Parameters[0]);
    }

    private static string Escapar(string texto)
    {
        return texto
            .Replace(Escape, Escape + Escape, StringComparison.Ordinal)
            .Replace("%", Escape + "%", StringComparison.Ordinal)
            .Replace("_", Escape + "_", StringComparison.Ordinal)
            .Replace("[", Escape + "[", StringComparison.Ordinal);
    }

    private static Expression<Func<T, bool>> Combinar<T>(
        Expression<Func<T, bool>> izquierda,
        Expression<Func<T, bool>> derecha,
        Func<Expression, Expression, BinaryExpression> operador)
    {
        var parametro = izquierda.Parameters[0];
        var cuerpoDerecho = new Reemplazo(derecha.Parameters[0], parametro).Visit(derecha.Body);
        return Expression.Lambda<Func<T, bool>>(operador(izquierda.Body, cuerpoDerecho), parametro);
    }

    private sealed class Reemplazo(ParameterExpression parametro, Expression valor) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parametro ? valor : node;
    }
}
