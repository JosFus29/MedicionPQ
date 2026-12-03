using System.Text.Json.Serialization;

namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Resultado interno de pedir al medidor los valores de un grupo de PuntosIO
/// (instantáneos, variables 5 minutales, consumos o calidad de la potencia).
/// Al front solo se le envía <see cref="Puntos"/> cuando todo salió bien; si algo falla, solo <see cref="Mensaje"/>.
/// </summary>
public sealed class LecturaGrupoMedidorResult
{
    /// <summary>Identificador del medidor consultado.</summary>
    public int IdMedidor { get; init; }

    /// <summary>idGF del grupo funcional solicitado (tabla IO_GrupoFuncional).</summary>
    public int IdGF { get; init; }

    /// <summary>Indica si la DLL confirmó la conexión con el medidor.</summary>
    public bool Conectado { get; init; }

    /// <summary>Indica si la DLL confirmó la lectura del grupo.</summary>
    public bool LecturaExitosa { get; init; }

    /// <summary>Descripción del resultado de la operación.</summary>
    public string Mensaje { get; init; } = string.Empty;

    /// <summary>Puntos consultados y los valores escritos por la DLL.</summary>
    public IReadOnlyList<LecturaPuntoResult> Puntos { get; init; } = Array.Empty<LecturaPuntoResult>();
}

/// <summary>Valor obtenido del medidor para un punto de entrada/salida; es lo que recibe el front.</summary>
public sealed class LecturaPuntoResult
{
    /// <summary>Grupo eléctrico del punto (en puntos por fase: 1 = A, 2 = B, 3 = C).</summary>
    public int IdGE { get; init; }

    /// <summary>Etiqueta del punto.</summary>
    public string Tag { get; init; } = string.Empty;

    /// <summary>Descripción del punto en PuntosIO.</summary>
    public string Descripcion { get; init; } = string.Empty;

    /// <summary>
    /// Tipo de dato del punto en PuntosIO (por ejemplo FLOAT32, Int16, STRING o BCD). Solo se llena en los puntos de
    /// ajuste; en las demás lecturas queda null y no se incluye en el JSON, así su respuesta no cambia.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TipoDato { get; init; }

    /// <summary>Valor recibido del medidor; queda null si la DLL no devolvió un valor.</summary>
    public object? Valor { get; init; }
}
