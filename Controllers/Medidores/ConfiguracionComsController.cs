using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MedicionPQ.Modelos.Medidores;
using MedicionPQ.Services.Medidores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicionPQ.Controllers;

/// <summary>
/// Consulta y modifica en vivo la configuración de comunicación con los medidores:
/// Jsons/ProtocoloConfig.json (protocolo) y Jsons/TransporteConfig.json (transporte).
/// </summary>
/// <remarks>
/// <para>El PUT solo valida y guarda el archivo; no reinicia la API ni toca el puerto en ese momento.
/// ComsPQClient aplica la configuración nueva a la DLL justo antes de la siguiente operación con un medidor
/// (conectar, sincronizar o cualquier lectura en línea), dentro del turno exclusivo del puerto, para no
/// interrumpir una lectura en curso.</para>
/// <para>El PUT reemplaza el archivo completo: el frontend debe hacer GET, cambiar los campos y enviar el objeto entero.</para>
/// <para>Solo para SuperAdministrador y Administrador.</para>
/// </remarks>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdministrador,Administrador")]
public class ConfiguracionComsController : ControllerBase
{
    private readonly JsonStore _jsonStore;
    private readonly ILogger<ConfiguracionComsController> _logger;

    /// <summary>Inicializa el controlador con el almacén de los archivos JSON.</summary>
    public ConfiguracionComsController(JsonStore jsonStore, ILogger<ConfiguracionComsController> logger)
    {
        _jsonStore = jsonStore;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/ConfiguracionComs/protocolo
    /// Devuelve el contenido actual de ProtocoloConfig.json.
    /// 500 si el archivo no existe o no es válido (el mensaje indica el problema; se corrige con PUT).
    /// </summary>
    [HttpGet("protocolo")]
    [ProducesResponseType(typeof(ProtocoloConfig), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public IActionResult ObtenerProtocolo() => Leer(_jsonStore.CargarProtocolo, "protocolo");

    /// <summary>
    /// PUT /api/ConfiguracionComs/protocolo
    /// Valida y guarda ProtocoloConfig.json. 200 con la configuración guardada, 400 si algún valor no es válido.
    /// </summary>
    [HttpPut("protocolo")]
    [ProducesResponseType(typeof(ProtocoloConfig), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public IActionResult GuardarProtocolo([FromBody] ProtocoloConfig protocolo) =>
        Guardar(() => _jsonStore.GuardarProtocolo(protocolo), protocolo, "protocolo");

    /// <summary>
    /// GET /api/ConfiguracionComs/transporte
    /// Devuelve el contenido actual de TransporteConfig.json.
    /// 500 si el archivo no existe o no es válido (el mensaje indica el problema; se corrige con PUT).
    /// </summary>
    [HttpGet("transporte")]
    [ProducesResponseType(typeof(TransporteConfig), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public IActionResult ObtenerTransporte() => Leer(_jsonStore.CargarTransporte, "transporte");

    /// <summary>
    /// PUT /api/ConfiguracionComs/transporte
    /// Valida y guarda TransporteConfig.json. 200 con la configuración guardada, 400 si algún valor no es válido.
    /// </summary>
    [HttpPut("transporte")]
    [ProducesResponseType(typeof(TransporteConfig), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public IActionResult GuardarTransporte([FromBody] TransporteConfig transporte) =>
        Guardar(() => _jsonStore.GuardarTransporte(transporte), transporte, "transporte");

    /// <summary>Lectura común: 200 con el contenido o 500 con un mensaje si el archivo falta o no es válido.</summary>
    private IActionResult Leer<T>(Func<T> cargar, string descripcion)
    {
        try
        {
            return Ok(cargar());
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "No se pudo leer la configuración de {Descripcion}.", descripcion);
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Guardado común. Las anotaciones de los modelos ya se validan antes de entrar aquí ([ApiController] responde 400);
    /// JsonStore vuelve a validar por si el modelo llega por otra vía. Registra en el log quién hizo el cambio.
    /// </summary>
    private IActionResult Guardar<T>(Action guardar, T configuracion, string descripcion)
    {
        try
        {
            guardar();
        }
        catch (ValidationException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "No se pudo guardar la configuración de {Descripcion}.", descripcion);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { mensaje = $"No se pudo guardar la configuración de {descripcion}: {ex.Message}" });
        }

        _logger.LogInformation(
            "Configuración de {Descripcion} guardada por IdUsuario={IdUsuario} ({Usuario}): {Configuracion}. Se aplicará en la siguiente operación con un medidor.",
            descripcion,
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
            User.FindFirst(ClaimTypes.Name)?.Value,
            System.Text.Json.JsonSerializer.Serialize(configuracion));

        return Ok(configuracion);
    }
}
