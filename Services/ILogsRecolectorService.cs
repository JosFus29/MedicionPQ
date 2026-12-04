namespace MedicionPQ.Services;

/// <summary>Lectura, sin procesar y solo de lectura, de los archivos de log del programa recolector.</summary>
public interface ILogsRecolectorService
{
    /// <summary>
    /// Días que tienen archivo Log_AAAA-MM-DD.txt, del más reciente al más antiguo.
    /// Lista vacía si la carpeta no existe o no tiene logs.
    /// </summary>
    IReadOnlyList<DateOnly> ObtenerFechas();

    /// <summary>Contenido completo, tal cual, del log de un día; null si no existe archivo para esa fecha.</summary>
    Task<string?> LeerAsync(DateOnly fecha);
}
