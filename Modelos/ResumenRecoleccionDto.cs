namespace MedicionPQ.Modelos;

/// <summary>
/// Fila de ResumenRecoleccion tal como está en la tabla, para la "Bitácora de Recolección" del front.
/// Única diferencia: idCtrlRF, idMedidor e idVar5M llevan el nombre al que apuntan en lugar del número.
/// La tabla no tiene llaves foráneas: si el registro ya no existe, llevan el id como texto (p. ej. "99").
/// </summary>
public sealed class ResumenRecoleccionDto
{
    /// <summary>ResumenRecoleccion.id.</summary>
    public int Id { get; init; }

    /// <summary>ControladorRF.nombre del controlador de la fila (o su id como texto si ya no existe).</summary>
    public string IdCtrlRF { get; init; } = string.Empty;

    /// <summary>MedidorQP.descripcion del medidor de la fila (o su id como texto si ya no existe).</summary>
    public string IdMedidor { get; init; } = string.Empty;

    /// <summary>ResumenRecoleccion.fecha.</summary>
    public DateOnly Fecha { get; init; }

    /// <summary>Vars5M.nombre de la variable de la fila (o su id como texto si ya no existe).</summary>
    public string IdVar5M { get; init; } = string.Empty;

    /// <summary>ResumenRecoleccion.fase.</summary>
    public int Fase { get; init; }

    /// <summary>ResumenRecoleccion.HoraInicioRec, "HH:mm:ss".</summary>
    public string HoraInicioRec { get; init; } = string.Empty;

    /// <summary>ResumenRecoleccion.HoraFinRec, "HH:mm:ss".</summary>
    public string HoraFinRec { get; init; } = string.Empty;

    /// <summary>ResumenRecoleccion.DuracionRec, "hh:mm:ss"; null si la tabla no la tiene.</summary>
    public string? DuracionRec { get; init; }

    /// <summary>ResumenRecoleccion.Resultado: "Completo", "Incompleto" o "SinDatos".</summary>
    public string Resultado { get; init; } = string.Empty;
}
