using System.Globalization;
using System.Text;
using MedicionPQ.Modelos;
using Microsoft.Extensions.Options;

namespace MedicionPQ.Services;

/// <summary>
/// Lee los logs que el recolector escribe en RecolectorPQ:CarpetaLogs (un archivo Log_AAAA-MM-DD.txt por día).
/// Solo lectura: nunca crea, modifica ni borra archivos.
/// </summary>
public class LogsRecolectorService : ILogsRecolectorService
{
    private const string FormatoNombre = "'Log_'yyyy-MM-dd";

    private readonly string _carpeta;

    /// <summary>Toma la carpeta de logs de la configuración.</summary>
    public LogsRecolectorService(IOptions<RecolectorPQOptions> opciones)
    {
        _carpeta = opciones.Value.CarpetaLogs;
    }

    /// <inheritdoc/>
    public IReadOnlyList<DateOnly> ObtenerFechas()
    {
        if (string.IsNullOrWhiteSpace(_carpeta) || !Directory.Exists(_carpeta))
            return [];

        return new DirectoryInfo(_carpeta)
            .GetFiles("Log_*.txt")
            // En Windows "*.txt" también coincide con extensiones más largas (.txt1, .txtx…); se descartan aquí.
            .Where(archivo => archivo.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
            .Select(archivo => DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(archivo.Name), FormatoNombre,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) ? fecha : (DateOnly?)null)
            .OfType<DateOnly>()
            .OrderByDescending(fecha => fecha)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<string?> LeerAsync(DateOnly fecha)
    {
        if (string.IsNullOrWhiteSpace(_carpeta))
            return null;

        // El nombre se arma solo con la fecha ya validada: nunca entra texto libre en la ruta.
        var ruta = Path.Combine(_carpeta, $"Log_{fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.txt");

        try
        {
            // FileShare.ReadWrite | Delete: se puede leer mientras el recolector escribe (o rota) el archivo.
            // Se lee completo antes de responder para que, si el archivo crece durante el envío, no cambie la
            // longitud de la respuesta a la mitad.
            await using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var lector = new StreamReader(flujo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return await lector.ReadToEndAsync();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
