using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using MedicionPQ.Services;
using MedicionPQ.Data;
using MedicionPQ.Modelos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MedicionPQ.Tests;

/// <summary>Pruebas del nombre completo, que va separado del nombre de usuario.</summary>
public class NombreCompletoTests
{
    private const string Contrasena = "Segura123!";

    private static AppDbContext CrearDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static IConfiguration ConfiguracionJwt() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        { "Jwt:Key", "EstaEsUnaClaveSuperSecretaDeAlMenos32Caracteres!" },
        { "Jwt:Issuer", "MedicionPQ" },
        { "Jwt:Audience", "MedicionPQUsuarios" }
    }).Build();

    private static UpdateUserRequest Edicion(string correo, string nombreUsuario, string? nombreCompleto) => new()
    {
        Correo = correo,
        NombreUsuario = nombreUsuario,
        NombreCompleto = nombreCompleto,
        Rol = Usuario.TipoRol.Usuario,
        Edo = true,
        TiempoSesion = 60
    };

    [Fact]
    public async Task Registro_GuardaNombreCompletoYNombreDeUsuarioPorSeparado()
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());

        var (exito, _, usuario) = await servicio.RegisterAsync("ana@example.com", Contrasena, "analopez", "  Ana   María López ");

        Assert.True(exito);
        Assert.Equal("analopez", usuario!.nombreUsuario);
        Assert.Equal("Ana María López", usuario.nombreCompleto);
        Assert.Equal("Ana María López", (await db.Usuarios.SingleAsync()).nombreCompleto);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Al")]
    public async Task Registro_SinNombreCompletoValido_EsRechazado(string nombreCompleto)
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());

        var (exito, _, _) = await servicio.RegisterAsync("ana@example.com", Contrasena, "analopez", nombreCompleto);

        Assert.False(exito);
        Assert.Empty(db.Usuarios);
    }

    [Fact]
    public async Task Registro_NombreCompletoRepetido_SePermite()
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());
        await servicio.RegisterAsync("ana1@example.com", Contrasena, "ana1", "Ana López");

        var (exito, _, _) = await servicio.RegisterAsync("ana2@example.com", Contrasena, "ana2", "Ana López");

        Assert.True(exito);
        Assert.Equal(2, await db.Usuarios.CountAsync());
    }

    [Fact]
    public async Task Login_ConElNombreCompleto_NoEntra()
    {
        var db = CrearDb();
        var pwd = new PasswordService();
        await new UserService(db, pwd).CreateUserAsync("ana@example.com", Contrasena, "analopez", Usuario.TipoRol.Usuario, nombreCompleto: "Ana López");
        var auth = new AuthService(db, new TokenService(ConfiguracionJwt()), pwd);

        Assert.False((await auth.ValidarLoginAsync("Ana López", Contrasena)).Exito);
        Assert.True((await auth.ValidarLoginAsync("analopez", Contrasena)).Exito);
    }

    [Fact]
    public async Task Edicion_CambiaElNombreCompleto()
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());
        var (_, _, ana) = await servicio.CreateUserAsync("ana@example.com", Contrasena, "analopez", Usuario.TipoRol.Usuario, nombreCompleto: "Ana López");

        var (exito, _, _, usuario) = await servicio.UpdateUserAsync(ana!.idUsuario, Edicion("ana@example.com", "analopez", " Ana  López Pérez "), Usuario.TipoRol.Administrador);

        Assert.True(exito);
        Assert.Equal("Ana López Pérez", usuario!.nombreCompleto);
    }

    [Fact]
    public async Task Edicion_SinNombreCompleto_ConservaElQueTenia()
    {
        // Un cliente que todavía no envía nombreCompleto no debe borrarlo.
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());
        var (_, _, ana) = await servicio.CreateUserAsync("ana@example.com", Contrasena, "analopez", Usuario.TipoRol.Usuario, nombreCompleto: "Ana López");

        var (exito, _, _, usuario) = await servicio.UpdateUserAsync(ana!.idUsuario, Edicion("ana@example.com", "analopez", null), Usuario.TipoRol.Administrador);

        Assert.True(exito);
        Assert.Equal("Ana López", usuario!.nombreCompleto);
    }

    [Fact]
    public async Task Edicion_NombreCompletoVacio_EsRechazada()
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());
        var (_, _, ana) = await servicio.CreateUserAsync("ana@example.com", Contrasena, "analopez", Usuario.TipoRol.Usuario, nombreCompleto: "Ana López");

        var (exito, _, mensaje, _) = await servicio.UpdateUserAsync(ana!.idUsuario, Edicion("ana@example.com", "analopez", "  "), Usuario.TipoRol.Administrador);

        Assert.False(exito);
        Assert.Equal("El nombre completo es obligatorio.", mensaje);
    }

    [Fact]
    public async Task Lista_DevuelveElNombreCompleto()
    {
        var db = CrearDb();
        var servicio = new UserService(db, new PasswordService());
        await servicio.CreateUserAsync("ana@example.com", Contrasena, "analopez", Usuario.TipoRol.Usuario, nombreCompleto: "Ana López");

        var usuario = Assert.Single(await servicio.GetAllUsersAsync());

        Assert.Equal("Ana López", usuario.nombreCompleto);
    }

    [Fact]
    public void Token_LlevaElNombreCompletoYElNombreDeUsuario()
    {
        var token = new TokenService(ConfiguracionJwt()).GenerarToken(new Usuario
        {
            idUsuario = 7,
            correo = "ana@example.com",
            nombreUsuario = "analopez",
            nombreCompleto = "Ana López",
            rol = Usuario.TipoRol.Usuario,
            tiempoSesion = 60
        });

        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token.Token).Claims.ToList();

        Assert.Contains(claims, c => c.Type == TokenService.ClaimNombreCompleto && c.Value == "Ana López");
        Assert.Contains(claims, c => c.Value == "analopez");
    }

    [Fact]
    public void Politica_NombreCompleto()
    {
        Assert.Equal("Ana María López", NombreCompletoPolicy.Normalizar("  Ana   María  López "));
        Assert.Null(NombreCompletoPolicy.Validar("Ana López"));
        Assert.NotNull(NombreCompletoPolicy.Validar(""));
        Assert.NotNull(NombreCompletoPolicy.Validar("Al"));
        Assert.NotNull(NombreCompletoPolicy.Validar(new string('a', 101)));
    }
}
