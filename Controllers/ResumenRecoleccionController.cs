using MedicionPQ.Modelos;
using MedicionPQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicionPQ.Controllers;

/// <summary>
/// "Bitácora de Recolección": expone, solo para lectura, la tabla ResumenRecoleccion que llena el programa de recolección.
/// Disponible para SuperAdministrador y Administrador.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdministrador,Administrador")]
public class ResumenRecoleccionController : ControllerBase
{
    private readonly IResumenRecoleccionService _servicio;

    /// <summary>Inicializa el controlador con el servicio de lectura de ResumenRecoleccion.</summary>
    public ResumenRecoleccionController(IResumenRecoleccionService servicio)
    {
        _servicio = servicio;
    }

    /// <summary>
    /// GET /api/ResumenRecoleccion?fecha=2026-12-02
    /// Todas las filas de ese día con los nombres de controlador, medidor y variable, ordenadas por controlador,
    /// medidor, variable y fase. El front agrupa por controlador y medidor.
    /// </summary>
    /// <param name="fecha">Día a consultar (AAAA-MM-DD). Obligatorio.</param>
    /// <response code="200">Filas del día; arreglo vacío si ese día no hubo recolección.</response>
    /// <response code="400">Falta <paramref name="fecha"/> o no tiene el formato AAAA-MM-DD.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ResumenRecoleccionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ObtenerPorFecha([FromQuery] DateOnly? fecha)
    {
        if (fecha is null)
            return BadRequest(new { mensaje = "El parámetro fecha es obligatorio (AAAA-MM-DD)." });

        return Ok(await _servicio.ObtenerPorFechaAsync(fecha.Value));
    }

    /// <summary>
    /// GET /api/ResumenRecoleccion/fechas
    /// Fechas que tienen recolección, de la más reciente a la más antigua, para el selector de fecha del front.
    /// </summary>
    /// <response code="200">Fechas en formato AAAA-MM-DD; arreglo vacío si la tabla no tiene filas.</response>
    [HttpGet("fechas")]
    [ProducesResponseType(typeof(IReadOnlyList<DateOnly>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ObtenerFechas()
    {
        return Ok(await _servicio.ObtenerFechasAsync());
    }
}
