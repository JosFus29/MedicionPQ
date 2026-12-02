using MedicionPQ.Modelos.Logs;
using MedicionPQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicionPQ.Controllers;

/// <summary>
/// Permite a los administradores consultar el log de la API desde Swagger o el frontend,
/// sin tener que abrir los archivos .txt en el servidor.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdministrador,Administrador")]
public class LogsController : ControllerBase
{
    /// <summary>Niveles que se pueden usar como filtro.</summary>
    private static readonly string[] NivelesValidos = ["INF", "WRN", "ERR", "FTL"];

    private readonly ILogService _logService;

    /// <summary>Inicializa el controlador con el servicio que lee los archivos de log.</summary>
    public LogsController(ILogService logService)
    {
        _logService = logService;
    }

    /// <summary>
    /// GET /api/Logs/archivos
    /// Lista los archivos de log disponibles (uno por día), del más reciente al más antiguo.
    /// </summary>
    [HttpGet("archivos")]
    public IActionResult GetArchivos()
    {
        return Ok(_logService.ObtenerArchivos());
    }

    /// <summary>
    /// GET /api/Logs/buscar?desde=2026-11-01&amp;hasta=2026-12-02&amp;nivel=ERR&amp;buscar=IdMedidor=3002&amp;pagina=1&amp;tamanoPagina=100&amp;orden=recientes
    /// Busca en todos los archivos de un rango de días y devuelve una página de resultados. Permite recorrer todas las
    /// entradas que se generaron (no solo las últimas), pidiendo las páginas 1, 2, … hasta <c>totalPaginas</c>.
    /// </summary>
    /// <param name="desde">Primer día (AAAA-MM-DD). Si no se envía, es igual a <paramref name="hasta"/>.</param>
    /// <param name="hasta">Último día (AAAA-MM-DD). Si no se envía, es hoy.</param>
    /// <param name="nivel">Filtro opcional: INF, WRN, ERR o FTL.</param>
    /// <param name="buscar">Texto opcional (hasta 200 caracteres) que debe aparecer en la entrada; no distingue mayúsculas.</param>
    /// <param name="pagina">Página, desde 1. Por defecto 1.</param>
    /// <param name="tamanoPagina">Entradas por página, entre 1 y 500. Por defecto 100.</param>
    /// <param name="orden">"recientes" (por defecto, lo último primero) o "antiguos" (en el orden en que ocurrió).</param>
    /// <response code="200">Página de resultados; <c>total = 0</c> si no hubo coincidencias o no hay archivos en el rango.</response>
    /// <response code="400">Algún parámetro no es válido (rango invertido o mayor a 366 días, nivel, página, etc.).</response>
    [HttpGet("buscar")]
    [ProducesResponseType(typeof(ResultadoBusquedaLogs), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Buscar(
        [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta,
        [FromQuery] string? nivel,
        [FromQuery] string? buscar,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanoPagina = 100,
        [FromQuery] string? orden = null)
    {
        const int MaximoDiasRango = 366;

        if (!string.IsNullOrWhiteSpace(nivel) && !NivelesValidos.Contains(nivel.Trim().ToUpperInvariant()))
            return BadRequest(new { mensaje = "Nivel inválido. Usa INF, WRN, ERR o FTL." });

        if (pagina < 1)
            return BadRequest(new { mensaje = "La página debe ser 1 o mayor." });

        if (tamanoPagina is < 1 or > 500)
            return BadRequest(new { mensaje = "El tamaño de página debe estar entre 1 y 500." });

        if (buscar is { Length: > 200 })
            return BadRequest(new { mensaje = "El texto a buscar admite hasta 200 caracteres." });

        OrdenLogs ordenLogs;
        switch (orden?.Trim().ToLowerInvariant())
        {
            case null or "" or "recientes":
                ordenLogs = OrdenLogs.Recientes;
                break;
            case "antiguos":
                ordenLogs = OrdenLogs.Antiguos;
                break;
            default:
                return BadRequest(new { mensaje = "Orden inválido. Usa \"recientes\" o \"antiguos\"." });
        }

        var diaHasta = hasta ?? DateOnly.FromDateTime(DateTime.Now);
        var diaDesde = desde ?? diaHasta;

        if (diaDesde > diaHasta)
            return BadRequest(new { mensaje = "La fecha 'desde' no puede ser posterior a 'hasta'." });

        if (diaHasta.DayNumber - diaDesde.DayNumber + 1 > MaximoDiasRango)
            return BadRequest(new { mensaje = $"El rango puede abarcar como máximo {MaximoDiasRango} días." });

        var resultado = await _logService.BuscarAsync(new FiltroBusquedaLogs(
            diaDesde, diaHasta, nivel, buscar, pagina, tamanoPagina, ordenLogs));

        return Ok(resultado);
    }

    /// <summary>
    /// GET /api/Logs?fecha=2026-10-15&amp;nivel=WRN&amp;maximo=200
    /// Devuelve las entradas más recientes del log de un día.
    /// </summary>
    /// <param name="fecha">Día a consultar (AAAA-MM-DD). Si no se envía, se usa el día de hoy.</param>
    /// <param name="nivel">Filtro opcional: INF (información), WRN (advertencias), ERR (errores) o FTL (fatales).</param>
    /// <param name="maximo">Cantidad máxima de entradas, entre 1 y 2000. Por defecto 200.</param>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? fecha, [FromQuery] string? nivel, [FromQuery] int maximo = 200)
    {
        if (!string.IsNullOrWhiteSpace(nivel) && !NivelesValidos.Contains(nivel.Trim().ToUpperInvariant()))
            return BadRequest(new { mensaje = "Nivel inválido. Usa INF, WRN, ERR o FTL." });

        if (maximo is < 1 or > 2000)
            return BadRequest(new { mensaje = "El máximo debe estar entre 1 y 2000." });

        var dia = fecha ?? DateOnly.FromDateTime(DateTime.Now);
        var entradas = await _logService.LeerAsync(dia, nivel, maximo);

        if (entradas is null)
            return NotFound(new { mensaje = $"No hay registros para el {dia:yyyy-MM-dd}." });

        return Ok(new { fecha = dia.ToString("yyyy-MM-dd"), total = entradas.Count, entradas });
    }
}
