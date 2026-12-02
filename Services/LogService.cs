using System.Text.RegularExpressions;
using MedicionPQ.Modelos.Logs;

namespace MedicionPQ.Services;

/// <summary>
/// Lee los archivos de log que Serilog escribe en la carpeta <c>Logs</c> del proyecto.
/// Cada día tiene su propio archivo con el nombre <c>log-AAAAMMDD.txt</c> (ver ArchivoLogDiarioSink).
/// </summary>
public class LogService : ILogService
{
    /// <summary>
    /// Detecta el inicio de una entrada nueva: toda entrada empieza con fecha y hora, seguida del nivel.
    /// Formato del sink: "yyyy-MM-dd HH:mm:ss [NIV] mensaje".
    /// </summary>
    private static readonly Regex InicioEntrada = new(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", RegexOptions.Compiled);

    private static readonly Regex Cabecera = new(
        @"^(?<fecha>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}) \[(?<nivel>[A-Z]{3})\]",
        RegexOptions.Compiled);

    private readonly string _carpetaLogs;

    /// <summary>Calcula la ruta de la carpeta Logs a partir de la raíz del proyecto.</summary>
    /// <param name="environment">Información del entorno donde corre la API.</param>
    public LogService(IWebHostEnvironment environment)
    {
        _carpetaLogs = Path.Combine(environment.ContentRootPath, "Logs");
    }

    /// <inheritdoc/>
    public List<string> ObtenerArchivos()
    {
        if (!Directory.Exists(_carpetaLogs))
            return [];

        return new DirectoryInfo(_carpetaLogs)
            .GetFiles("log-*.txt")
            .Select(archivo => archivo.Name)
            .OrderByDescending(nombre => nombre)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<List<string>?> LeerAsync(DateOnly fecha, string? nivel, int maximo)
    {
        var ruta = RutaDelDia(fecha);
        if (!File.Exists(ruta))
            return null;

        var entradas = await LeerEntradasAsync(ruta);

        if (!string.IsNullOrWhiteSpace(nivel))
        {
            var etiqueta = $"[{nivel.Trim().ToUpperInvariant()}]";
            entradas = entradas.Where(entrada => entrada.Contains(etiqueta)).ToList();
        }

        return entradas.TakeLast(maximo).ToList();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Lee completos los archivos del rango y filtra en memoria. Con el volumen actual (decenas de KB por día)
    /// es inmediato; LogsController limita el rango a 366 días para acotar el trabajo.
    /// </remarks>
    public async Task<ResultadoBusquedaLogs> BuscarAsync(FiltroBusquedaLogs filtro)
    {
        var nivel = string.IsNullOrWhiteSpace(filtro.Nivel) ? null : filtro.Nivel.Trim().ToUpperInvariant();
        var buscar = string.IsNullOrWhiteSpace(filtro.Buscar) ? null : filtro.Buscar.Trim();

        // Se recorre del día más antiguo al más reciente, así la lista queda en orden cronológico.
        var coincidencias = new List<EntradaLog>();
        for (var dia = filtro.Desde; dia <= filtro.Hasta; dia = dia.AddDays(1))
        {
            var ruta = RutaDelDia(dia);
            if (!File.Exists(ruta))
                continue;

            foreach (var texto in await LeerEntradasAsync(ruta))
            {
                var entrada = AEntrada(texto);
                if (nivel is not null && entrada.Nivel != nivel)
                    continue;
                if (buscar is not null && !texto.Contains(buscar, StringComparison.OrdinalIgnoreCase))
                    continue;

                coincidencias.Add(entrada);
            }
        }

        if (filtro.Orden == OrdenLogs.Recientes)
            coincidencias.Reverse();

        var total = coincidencias.Count;
        var totalPaginas = (int)Math.Ceiling(total / (double)filtro.TamanoPagina);
        var pagina = coincidencias
            .Skip((filtro.Pagina - 1) * filtro.TamanoPagina)
            .Take(filtro.TamanoPagina)
            .ToList();

        return new ResultadoBusquedaLogs(
            filtro.Desde.ToString("yyyy-MM-dd"),
            filtro.Hasta.ToString("yyyy-MM-dd"),
            filtro.Pagina,
            filtro.TamanoPagina,
            total,
            totalPaginas,
            pagina);
    }

    private string RutaDelDia(DateOnly fecha) => Path.Combine(_carpetaLogs, $"log-{fecha:yyyyMMdd}.txt");

    /// <summary>
    /// Lee un archivo y junta en una sola entrada las líneas que pertenecen a ella
    /// (un error ocupa varias líneas: mensaje + detalle de la excepción).
    /// </summary>
    private static async Task<List<string>> LeerEntradasAsync(string ruta)
    {
        // FileShare.ReadWrite | Delete permite leer mientras el sink sigue escribiendo o borrando archivos viejos.
        using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var lector = new StreamReader(flujo);

        var entradas = new List<string>();
        string? linea;
        while ((linea = await lector.ReadLineAsync()) != null)
        {
            if (InicioEntrada.IsMatch(linea) || entradas.Count == 0)
                entradas.Add(linea);
            else
                entradas[^1] += Environment.NewLine + linea;
        }

        return entradas;
    }

    /// <summary>Separa fecha/hora y nivel del texto de una entrada; si no tiene cabecera, quedan vacíos.</summary>
    private static EntradaLog AEntrada(string texto)
    {
        var cabecera = Cabecera.Match(texto);
        return cabecera.Success
            ? new EntradaLog(cabecera.Groups["fecha"].Value, cabecera.Groups["nivel"].Value, texto)
            : new EntradaLog(string.Empty, string.Empty, texto);
    }
}
