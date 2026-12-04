namespace MedicionPQ.Modelos;

/// <summary>Configuración del programa recolector (sección "RecolectorPQ" de appsettings.json).</summary>
public class RecolectorPQOptions
{
    public const string Seccion = "RecolectorPQ";

    /// <summary>
    /// Carpeta donde el recolector escribe sus logs, un archivo por día con el nombre Log_AAAA-MM-DD.txt.
    /// </summary>
    public string CarpetaLogs { get; set; } = @"C:\ProgramData\RecolectorPQ\Logs";
}
