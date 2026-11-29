using System.ComponentModel.DataAnnotations;
using System.Data;
using MedicionPQ.Modelos;
using MedicionPQ.Services;
using Microsoft.EntityFrameworkCore;

namespace MedicionPQ.Data;

/// <summary>
/// Crea un SuperAdministrador inicial una sola vez cuando se configura BootstrapAdmin:Password.
/// La contraseña se obtiene de configuración externa y se guarda únicamente como hash.
/// </summary>
public static class BootstrapAdminSeeder
{
    /// <summary>
    /// Si la base aún no tiene SuperAdministrador, crea el primero. En reinicios posteriores
    /// detecta la cuenta existente y no cambia sus datos ni su contraseña.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var configuredPassword = configuration["BootstrapAdmin:Password"];
        var configuredEmail = configuration["BootstrapAdmin:Email"];

        // Sin credencial de bootstrap, la API arranca normalmente y no crea cuentas implícitas.
        if (configuredPassword is null && configuredEmail is null)
            return;

        var db = services.GetRequiredService<AppDbContext>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("BootstrapAdminSeeder");

        // Serializa el arranque de varias instancias para evitar que creen administradores a la vez.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        if (await db.Usuarios.AnyAsync(user => user.rol == Usuario.TipoRol.SuperAdministrador))
        {
            await transaction.RollbackAsync();
            logger.LogInformation("Ya existe un SuperAdministrador; se omite la creación de la cuenta inicial.");
            return;
        }

        if (string.IsNullOrWhiteSpace(configuredPassword))
            throw new InvalidOperationException("BootstrapAdmin:Password debe configurarse para crear el administrador inicial.");

        var email = string.IsNullOrWhiteSpace(configuredEmail)
            ? "admin@gmail.com"
            : configuredEmail.Trim().ToLowerInvariant();

        if (!new EmailAddressAttribute().IsValid(email))
            throw new InvalidOperationException("BootstrapAdmin:Email no contiene un correo válido.");
        if (!PasswordPolicy.IsValid(configuredPassword))
            throw new InvalidOperationException($"BootstrapAdmin:Password no cumple la política. {PasswordPolicy.ErrorMessage}");

        if (await db.Usuarios.AnyAsync(user => user.correo == email))
            throw new InvalidOperationException("El correo configurado para el administrador inicial ya pertenece a otra cuenta.");

        // El nombre de usuario no se puede repetir: si "SuperAdministrador" ya existe se usa "SuperAdministrador 2", etc.
        var nombreUsuario = "SuperAdministrador";
        for (var numero = 2; await db.Usuarios.AnyAsync(user => user.nombreUsuario.ToLower() == nombreUsuario.ToLower()); numero++)
            nombreUsuario = $"SuperAdministrador {numero}";

        var passwordService = services.GetRequiredService<IPasswordService>();
        db.Usuarios.Add(new Usuario
        {
            correo = email,
            contrasena = passwordService.HashPassword(configuredPassword),
            tiempoSesion = 60,
            edo = true,
            nombreUsuario = nombreUsuario,
            nombreCompleto = "Super Administrador",
            rol = Usuario.TipoRol.SuperAdministrador
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        logger.LogInformation("Se creó el administrador inicial. El secreto de bootstrap puede retirarse de la configuración.");
    }
}
