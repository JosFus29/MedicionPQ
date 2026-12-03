using MedicionPQ.Modelos.Medidores;
using MedicionPQ.Services.Medidores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicionPQ.Controllers;

/// <summary>
/// Expone la conexión en línea con un medidor (conectar, sincronizar y lecturas).
/// Disponible para cualquier usuario autenticado (SuperAdministrador, Administrador o Usuario).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ConexionMedidorController : ControllerBase
{
    private readonly IConexionMedidorService _servicio;

    /// <summary>Inicializa el controlador con el servicio de conexión.</summary>
    public ConexionMedidorController(IConexionMedidorService servicio)
    {
        _servicio = servicio;
    }

    /// <summary>Conecta con el medidor identificado por idMedidor.</summary>
    [HttpPost("conectar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Conectar(
        [FromBody] ConexionMedidorRequest request)
    {
        bool conectado;
        try
        {
            conectado = await _servicio.ConectarAsync(request);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { mensaje = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }
        catch (PuertoOcupadoException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { conectado = false, mensaje = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // Por ejemplo, un dirRed que no cabe en el ushort de la DLL.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { conectado = false, mensaje = ex.Message });
        }

        if (!conectado)
            return StatusCode(503, new { conectado = false, mensaje = "No se pudo conectar con el medidor." });

        return Ok(new { conectado = true, mensaje = "Conexión establecida." });
    }

    /// <summary>
    /// Ejecuta una operación distinta de conectar: prepara la conexión y, si la DLL
    /// confirma que conectó, llama a Sincronizar con el punto configurado en el servidor.
    /// </summary>
    [HttpPost("sincronizar")]
    [ProducesResponseType(typeof(SincronizacionMedidorResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(SincronizacionMedidorResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Sincronizar([FromBody] ConexionMedidorRequest request)
    {
        SincronizacionMedidorResult resultado;
        try
        {
            resultado = await _servicio.SincronizarAsync(request);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { mensaje = ex.Message });
        }
        catch (PuertoOcupadoException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                conectado = false,
                sincronizado = false,
                mensaje = ex.Message
            });
        }
        catch (InvalidOperationException ex)
        {
            // Incluye configuración del punto ausente/inválida y direcciones inválidas.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                conectado = false,
                sincronizado = false,
                mensaje = ex.Message
            });
        }

        if (!resultado.Conectado || !resultado.Sincronizado)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, resultado);

        return Ok(resultado);
    }

    /// <summary>Conecta con el medidor y solicita los valores instantáneos (puntos activos con IdGF = 1, SolInstT).</summary>
    [HttpPost("instantaneos")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarInstantaneos([FromBody] ConexionMedidorRequest request)
        => SolicitarGrupo(request, GrupoLectura.Instantaneos);

    /// <summary>Conecta con el medidor y solicita las variables 5 minutales (puntos activos con IdGF = 2, SolUV5M).</summary>
    [HttpPost("variables5min")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarVariables5Min([FromBody] ConexionMedidorRequest request)
        => SolicitarGrupo(request, GrupoLectura.Variables5Min);

    /// <summary>Conecta con el medidor y solicita los consumos (puntos activos con IdGF = 3, SolConsumos).</summary>
    [HttpPost("consumos")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarConsumos([FromBody] ConexionMedidorRequest request)
        => SolicitarGrupo(request, GrupoLectura.Consumos);

    /// <summary>Conecta con el medidor y solicita la calidad de la potencia (puntos activos con IdGF = 5, SolCalPot).</summary>
    [HttpPost("calidadpotencia")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarCalidadPotencia([FromBody] ConexionMedidorRequest request)
        => SolicitarGrupo(request, GrupoLectura.CalidadPotencia);

    /// <summary>Conecta con el medidor y solicita los multiplicadores (puntos activos con IdGF = 4 e IdGE = 6, SolMult).</summary>
    [HttpPost("multiplicadores")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarMultiplicadores([FromBody] ConexionMedidorRequest request)
        => SolicitarPuntosAjuste(request, SeccionPuntosAjuste.Multiplicadores);

    /// <summary>Conecta con el medidor y solicita los límites de alarmas (puntos activos con IdGF = 4 e IdGE = 7, SolLimAlarms).</summary>
    [HttpPost("limitesalarmas")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarLimitesAlarmas([FromBody] ConexionMedidorRequest request)
        => SolicitarPuntosAjuste(request, SeccionPuntosAjuste.LimitesAlarmas);

    /// <summary>Conecta con el medidor y solicita los identificadores (puntos activos con IdGF = 4 e IdGE = 8 o 9, SolIDs).</summary>
    [HttpPost("identificadores")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarIdentificadores([FromBody] ConexionMedidorRequest request)
        => SolicitarPuntosAjuste(request, SeccionPuntosAjuste.Identificadores);

    /// <summary>Conecta con el medidor y solicita su fecha y hora (único punto activo con IdGF = 4 e IdGE = 10, SolFechaHora).</summary>
    [HttpPost("fechahora")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarFechaHora([FromBody] ConexionMedidorRequest request)
        => SolicitarPuntosAjuste(request, SeccionPuntosAjuste.FechaHora);

    /// <summary>Conecta con el medidor y solicita la versión del firmware (único punto activo con IdGF = 8 e IdGE = 13, SolFirmware).</summary>
    [HttpPost("firmware")]
    [ProducesResponseType(typeof(IReadOnlyList<LecturaPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> SolicitarFirmware([FromBody] ConexionMedidorRequest request)
        => SolicitarPuntosAjuste(request, SeccionPuntosAjuste.Firmware);

    /// <summary>
    /// Conecta con el medidor y solicita solo los armónicos pedidos: la variable ("V" o "I") en las fases indicadas
    /// (IdGE 1 = A, 2 = B, 3 = C), con SolArmonicos. Devuelve únicamente IdGE, Tag, Descripcion y los valores de la DLL.
    /// 200 si conectó y se obtuvieron todos los puntos, 400 si la solicitud no es válida, 404 si el medidor no existe
    /// y 503 en cualquier otro caso (con solo un mensaje).
    /// </summary>
    [HttpPost("armonicos")]
    [ProducesResponseType(typeof(IReadOnlyList<ArmonicosPuntoResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SolicitarArmonicos([FromBody] SolicitudArmonicosRequest request)
    {
        LecturaArmonicosResult resultado;
        try
        {
            resultado = await _servicio.SolicitarArmonicosAsync(request);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { mensaje = ex.Message });
        }
        catch (Exception ex) when (ex is PuertoOcupadoException or InvalidOperationException)
        {
            // Puerto ocupado, alguna fase pedida sin punto activo o direcciones incompatibles con la DLL.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = ex.Message });
        }

        if (!resultado.Conectado || !resultado.LecturaExitosa)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = resultado.Mensaje });

        return Ok(resultado.Puntos);
    }

    /// <summary>
    /// Conecta con el medidor, lee en vivo los instantáneos P, PR, FP, V e I de cada fase (IdGF = 1, SolInstT)
    /// y devuelve por fase el voltaje, la corriente y el fasor de corriente para graficar el diagrama fasorial.
    /// 200 si conectó y llegaron los 15 valores, 404 si el medidor no existe y 503 en cualquier otro caso.
    /// </summary>
    [HttpPost("fasores")]
    [ProducesResponseType(typeof(LecturaFasoresResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(LecturaFasoresResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SolicitarFasores([FromBody] ConexionMedidorRequest request)
    {
        LecturaFasoresResult resultado;
        try
        {
            resultado = await _servicio.SolicitarFasoresAsync(request);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { mensaje = ex.Message });
        }
        catch (Exception ex) when (ex is PuertoOcupadoException or InvalidOperationException)
        {
            // Puerto ocupado, faltan puntos PA..FPC activos o direcciones incompatibles con la DLL.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new LecturaFasoresResult
            {
                IdMedidor = request.IdMedidor,
                IdGF = (int)GrupoLectura.Instantaneos,
                Conectado = false,
                LecturaExitosa = false,
                Mensaje = ex.Message
            });
        }

        if (!resultado.Conectado || !resultado.LecturaExitosa)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, resultado);

        return Ok(resultado);
    }

    /// <summary>
    /// Lógica común de las lecturas por grupo: 200 con solo los puntos (IdGE, Tag, Descripcion, Valor) si conectó
    /// y la DLL confirmó la lectura, 404 si el medidor no existe y 503 en cualquier otro caso (con solo un mensaje).
    /// </summary>
    private Task<IActionResult> SolicitarGrupo(ConexionMedidorRequest request, GrupoLectura grupo)
        => ResponderLectura(() => _servicio.SolicitarGrupoAsync(request, grupo));

    /// <summary>
    /// Lógica común de los puntos de ajuste: mismas respuestas que <see cref="SolicitarGrupo"/>; cada punto
    /// incluye además su tipoDato de PuntosIO.
    /// </summary>
    private Task<IActionResult> SolicitarPuntosAjuste(ConexionMedidorRequest request, SeccionPuntosAjuste seccion)
        => ResponderLectura(() => _servicio.SolicitarPuntosAjusteAsync(request, seccion));

    /// <summary>
    /// Convierte una lectura con lista de puntos en la respuesta HTTP: 200 con solo los puntos, 404 si el medidor
    /// no existe y 503 en cualquier otro caso (con solo un mensaje).
    /// </summary>
    private async Task<IActionResult> ResponderLectura(Func<Task<LecturaGrupoMedidorResult>> leer)
    {
        LecturaGrupoMedidorResult resultado;
        try
        {
            resultado = await leer();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { mensaje = ex.Message });
        }
        catch (Exception ex) when (ex is PuertoOcupadoException or InvalidOperationException)
        {
            // Puerto ocupado, grupo sin puntos activos o direcciones incompatibles con el DTO de la DLL.
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = ex.Message });
        }

        if (!resultado.Conectado || !resultado.LecturaExitosa)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = resultado.Mensaje });

        return Ok(resultado.Puntos);
    }
}
