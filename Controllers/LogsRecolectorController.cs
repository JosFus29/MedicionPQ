using System.Globalization;
using MedicionPQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicionPQ.Controllers;

/// <summary>
/// "Ver logs" de la Bitácora de Recolección: entrega, en crudo y solo para lectura, los archivos de log del
/// programa recolector (carpeta RecolectorPQ:CarpetaLogs). Disponible para SuperAdministrador y Administrador.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdministrador,Administrador")]
public class LogsRecolectorController : ControllerBase
{
    private readonly ILogsRecolectorService _servicio;

    /// <summary>Inicializa el controlador con el servicio que lee los logs del recolector.</summary>
    public LogsRecolectorController(ILogsRecolectorService servicio)
    {
        _servicio = servicio;
    }

    /// <summary>
    /// GET /api/LogsRecolector/fechas
    /// Días que tienen archivo de log, del más reciente al más antiguo.
    /// </summary>
    /// <response code="200">Fechas en formato AAAA-MM-DD; arreglo vacío si la carpeta no existe o no tiene logs.</response>
    [HttpGet("fechas")]
    [ProducesResponseType(typeof(IReadOnlyList<DateOnly>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult ObtenerFechas()
    {
        return Ok(_servicio.ObtenerFechas());
    }

    /// <summary>
    /// GET /api/LogsRecolector?fecha=2026-12-02
    /// Contenido completo de Log_2026-12-02.txt, sin procesar, como texto plano UTF-8.
    /// </summary>
    /// <param name="fecha">Día a consultar, exactamente en formato AAAA-MM-DD. Obligatorio.</param>
    /// <response code="200">Texto del archivo tal cual.</response>
    /// <response code="400">Falta <paramref name="fecha"/> o no tiene el formato AAAA-MM-DD.</response>
    /// <response code="404">No existe archivo de log para ese día.</response>
    [HttpGet]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/plain")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obtener([FromQuery] string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha)
            || !DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return BadRequest(new { mensaje = "El parámetro fecha es obligatorio y debe tener el formato AAAA-MM-DD." });

        var contenido = await _servicio.LeerAsync(dia);
        if (contenido is null)
            return NotFound(new { mensaje = $"No hay archivo de log del recolector para el {dia:yyyy-MM-dd}." });

        return Content(contenido, "text/plain; charset=utf-8");
    }
}
