using MedicionPQ.Modelos;

namespace MedicionPQ.Services;

/// <summary>Define las operaciones disponibles para administrar cuentas de usuario.</summary>
public interface IUserService
{
    /// <summary>Obtiene todas las cuentas con rol Administrador.</summary>
    /// <returns>Lista de administradores sin hashes de contraseña.</returns>
    Task<List<UsuarioDto>> GetAdministradoresAsync();

    /// <summary>Obtiene todas las cuentas sin datos de contraseña.</summary>
    /// <returns>Lista pública de usuarios.</returns>
    Task<List<UsuarioDto>> GetAllUsersAsync();

    /// <summary>
    /// Registra públicamente una cuenta con rol Usuario. La cuenta queda inactiva (pendiente de aprobación)
    /// hasta que un Administrador o SuperAdministrador la active con <c>PUT /api/Users/{id}</c> y <c>edo = true</c>.
    /// </summary>
    /// <param name="correo">Correo de la cuenta.</param>
    /// <param name="contrasena">Contraseña inicial.</param>
    /// <param name="nombreUsuario">Nombre de usuario único con el que también podrá iniciar sesión.</param>
    /// <param name="nombreCompleto">Nombre completo de la persona (obligatorio).</param>
    Task<(bool Exito, string Mensaje, UsuarioDto? Usuario)> RegisterAsync(string correo, string contrasena, string nombreUsuario, string nombreCompleto);

    /// <summary>Actualiza los datos editables de una cuenta existente.</summary>
    /// <param name="id">Identificador de la cuenta.</param>
    /// <param name="request">Campos que se guardarán; no permite cambiar la contraseña.</param>
    /// <param name="rolSolicitante">Rol obtenido del JWT para aplicar las restricciones sobre cuentas SuperAdministrador.</param>
    /// <returns>Resultado de la operación, mensaje y DTO actualizado si tuvo éxito.</returns>
    Task<(bool Exito, bool Prohibido, string Mensaje, UsuarioDto? Usuario)> UpdateUserAsync(
        int id,
        UpdateUserRequest request,
        Usuario.TipoRol rolSolicitante);
}
