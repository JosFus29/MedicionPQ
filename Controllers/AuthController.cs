using Microsoft.AspNetCore.Mvc;
using MedicionPQ.Modelos;
using MedicionPQ.Services;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;

namespace MedicionPQ.Controllers;

/// <summary>
/// Controlador de autenticación (API).
/// Responsabilidad: recibir peticiones HTTP, validar la entrada y delegar la lógica de negocio
/// al servicio IAuthService / AuthService. No debe contener lógica de acceso a datos.
/// Referencias:
/// - Services/IAuthService.cs: contrato del servicio de autenticación.
/// - Services/AuthService.cs: implementación que valida credenciales y genera token.
/// - Services/TokenService.cs: generación del JWT.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IUserService _userService;
    private readonly ILogger<AuthController> _logger;

    /// <summary>Inicializa el controlador con el servicio de autenticación y el logger.</summary>
    public AuthController(IAuthService authService, IUserService userService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _userService = userService;
        _logger = logger;
    }

    /// <summary>Registra una cuenta pública con rol Usuario. El cliente no puede elegir el rol.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegistroRequest request)
    {
        var (exito, mensaje, usuario) = await _userService.RegisterAsync(
            request.Correo,
            request.Contrasena,
            request.NombreUsuario,
            request.NombreCompleto);

        if (!exito)
        {
            if (mensaje.StartsWith("Ya existe un usuario", StringComparison.Ordinal))
                return Conflict(new { mensaje });

            return BadRequest(new { mensaje });
        }

        return StatusCode(StatusCodes.Status201Created, new { mensaje, usuario });
    }

    /// <summary>
    /// Endpoint POST /api/Auth/login
    /// Recibe el correo o el nombre de usuario y la contraseña, valida mediante IAuthService y devuelve token y datos mínimos del usuario.
    /// </summary>
    /// <param name="request">LoginRequest con Usuario (correo o nombre de usuario) y Contrasena; Correo se acepta por compatibilidad.</param>
    /// <returns>LoginResponse con token y datos públicos del usuario.</returns>
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var cuenta = request.ObtenerCuenta();
        var resultado = await _authService.ValidarLoginAsync(cuenta, request.Contrasena);

        if (!resultado.Exito)
        {
            // Registra el correo del intento fallido (nunca la contraseña) para detectar accesos sospechosos.
            _logger.LogWarning("Inicio de sesión fallido para {Cuenta}: {Motivo}", cuenta, resultado.Mensaje);
            return Unauthorized(new { mensaje = resultado.Mensaje });
        }

        _logger.LogInformation("Inicio de sesión exitoso: {Correo} ({Rol})", resultado.UsuarioInfo!.correo, resultado.UsuarioInfo.rol.ToString());

        var response = new LoginResponse
        {
            Mensaje = resultado.Mensaje,
            Token = resultado.Token,
            TokenType = "Bearer",
            ExpiresIn = resultado.ExpiresIn,
            ExpiresAtUtc = resultado.ExpiresAtUtc!.Value,
            IdUsuario = resultado.UsuarioInfo!.idUsuario
        };

        return Ok(response);
    }

    /// <summary>Renueva el JWT si al token vigente le resta un minuto o menos y la cuenta sigue activa.</summary>
    [HttpPost("renew")]
    [Authorize]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Renew()
    {
        var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(idClaim, out var idUsuario))
            return Unauthorized(new { mensaje = "El token no contiene una identidad o expiración válida." });

        // La autenticación Bearer ya validó este JWT; se lee su exp firmado para medir el tiempo restante.
        var authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Unauthorized(new { mensaje = "No se encontró el token Bearer." });
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(authorization["Bearer ".Length..]);
        var expiresAtUtc = new DateTimeOffset(jwt.ValidTo, TimeSpan.Zero);
        if (expiresAtUtc - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(1))
            return BadRequest(new { mensaje = "La renovación estará disponible cuando reste un minuto o menos de sesión." });

        var resultado = await _authService.RenovarTokenAsync(idUsuario);
        if (!resultado.Exito)
            return Unauthorized(new { mensaje = resultado.Mensaje });

        var token = resultado.Token!;
        return Ok(new LoginResponse
        {
            Mensaje = resultado.Mensaje,
            Token = token.Token,
            TokenType = "Bearer",
            ExpiresIn = token.ExpiresIn,
            ExpiresAtUtc = token.ExpiresAtUtc,
            IdUsuario = resultado.UsuarioInfo!.idUsuario
        });
    }
}
