namespace MedicionPQ.Modelos;

/// <summary>
/// Fila de ResumenRecoleccion con los nombres ya unidos, para la "Bitácora de Recolección" del front.
/// Los nombres quedan null si el controlador, el medidor o la variable ya no existen (la tabla no tiene llaves foráneas).
/// </summary>
public sealed class ResumenRecoleccionDto
{
    /// <summary>Controlador RF del medidor.</summary>
    public int IdCtrlRF { get; init; }

    /// <summary>ControladorRF.nombre.</summary>
    public string? NombreControlador { get; init; }

    /// <summary>Medidor recolectado.</summary>
    public int IdMedidor { get; init; }

    /// <summary>MedidorQP.descripcion.</summary>
    public string? DescripcionMedidor { get; init; }

    /// <summary>MedidorQP.dirRed.</summary>
    public int? DirRed { get; init; }

    /// <summary>Variable recolectada.</summary>
    public int IdVar5M { get; init; }

    /// <summary>Vars5M.nombre.</summary>
    public string? Variable { get; init; }

    /// <summary>Vars5M.simbolo.</summary>
    public string? Simbolo { get; init; }

    /// <summary>Fase de la variable.</summary>
    public int Fase { get; init; }

    /// <summary>Hora de inicio de la recolección, "HH:mm:ss".</summary>
    public string HoraInicioRec { get; init; } = string.Empty;

    /// <summary>Hora de fin de la recolección, "HH:mm:ss".</summary>
    public string HoraFinRec { get; init; } = string.Empty;

    /// <summary>Duración de la recolección, "hh:mm:ss"; null si la tabla no la tiene.</summary>
    public string? DuracionRec { get; init; }

    /// <summary>"Completo", "Incompleto" o "SinDatos".</summary>
    public string Resultado { get; init; } = string.Empty;
}
