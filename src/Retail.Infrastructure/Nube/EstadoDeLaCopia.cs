using System.Security.Cryptography;
using System.Text;

namespace Retail.Infrastructure.Nube;

/// <summary>
/// Recuerda en un archivo local qué se subió a la nube: una huella por fila. Permite enviar solo lo que cambió y detectar lo
/// que se borró sin agregar columnas ni disparadores a la base. Si el archivo se pierde, se vuelve a subir todo.
/// </summary>
internal sealed class EstadoDeLaCopia
{
    private const int VersionDelFormato = 1;

    private readonly string _ruta;
    private readonly string _destino;
    private readonly Dictionary<string, Dictionary<int, long>> _tablas = new(StringComparer.Ordinal);

    private EstadoDeLaCopia(string ruta, string destino)
    {
        _ruta = ruta;
        _destino = destino;
    }

    /// <param name="destino">Proyecto de la nube: lo subido a otro no cuenta.</param>
    public static EstadoDeLaCopia Cargar(string ruta, string destino)
    {
        var estado = new EstadoDeLaCopia(ruta, destino);
        if (!File.Exists(ruta))
        {
            return estado;
        }

        try
        {
            using var lector = new BinaryReader(File.OpenRead(ruta), Encoding.UTF8);
            if (lector.ReadInt32() != VersionDelFormato || lector.ReadString() != destino)
            {
                return estado;
            }

            var cantidadTablas = lector.ReadInt32();
            for (var i = 0; i < cantidadTablas; i++)
            {
                var tabla = lector.ReadString();
                var cantidadFilas = lector.ReadInt32();
                var filas = new Dictionary<int, long>();
                for (var j = 0; j < cantidadFilas; j++)
                {
                    filas[lector.ReadInt32()] = lector.ReadInt64();
                }

                estado._tablas[tabla] = filas;
            }
        }
        catch (EndOfStreamException)
        {
            // Archivo truncado: se empieza de cero, que solo cuesta volver a subir.
            estado._tablas.Clear();
        }

        return estado;
    }

    /// <summary>Huellas de lo ya subido de una tabla, o <c>null</c> si nunca se subió.</summary>
    public Dictionary<int, long>? Obtener(string tabla)
    {
        return _tablas.GetValueOrDefault(tabla);
    }

    public Dictionary<int, long> Iniciar(string tabla)
    {
        return _tablas[tabla] = [];
    }

    public void Guardar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_ruta))!);

        // Se escribe aparte y se reemplaza al final: un corte de luz no deja el archivo a medias.
        var temporal = _ruta + ".tmp";
        using (var escritor = new BinaryWriter(File.Create(temporal), Encoding.UTF8))
        {
            escritor.Write(VersionDelFormato);
            escritor.Write(_destino);
            escritor.Write(_tablas.Count);
            foreach (var (tabla, filas) in _tablas)
            {
                escritor.Write(tabla);
                escritor.Write(filas.Count);
                foreach (var (id, huella) in filas)
                {
                    escritor.Write(id);
                    escritor.Write(huella);
                }
            }
        }

        File.Move(temporal, _ruta, overwrite: true);
    }

    public static long CalcularHuella(string fila)
    {
        return BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(fila)), 0);
    }
}
