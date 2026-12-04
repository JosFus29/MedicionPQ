using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MedicionPQ.Modelos;
using MedicionPQ.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace MedicionPQ.Tests;

/// <summary>Pruebas de la lectura en crudo de los logs del recolector ("Ver logs" de la Bitácora de Recolección).</summary>
public sealed class LogsRecolectorServiceTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "LogsRecolectorTests_" + Guid.NewGuid().ToString("N"));

    public LogsRecolectorServiceTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
            Directory.Delete(_carpeta, recursive: true);
    }

    private LogsRecolectorService Servicio(string? carpeta = null) =>
        new(Options.Create(new RecolectorPQOptions { CarpetaLogs = carpeta ?? _carpeta }));

    private void Escribir(string nombre, string contenido = "x") =>
        File.WriteAllText(Path.Combine(_carpeta, nombre), contenido, new UTF8Encoding(false));

    [Fact]
    public void ObtenerFechas_DevuelveLasFechasDelMasRecienteAlMasAntiguo()
    {
        Escribir("Log_2026-11-27.txt");
        Escribir("Log_2026-12-03.txt");
        Escribir("Log_2026-12-02.txt");

        var fechas = Servicio().ObtenerFechas();

        Assert.Equal([new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 2), new DateOnly(2026, 11, 27)], fechas);
    }

    [Fact]
    public void ObtenerFechas_IgnoraArchivosQueNoSonLogsDelDia()
    {
        Escribir("Log_2026-12-02.txt");
        Escribir("Log_basura.txt");
        Escribir("Log_2026-13-01.txt");
        Escribir("Log_2026-12-02.txt.bak");
        Escribir("Log_2026-12-01.txtx");
        Escribir("otro.txt");

        var fechas = Servicio().ObtenerFechas();

        Assert.Equal([new DateOnly(2026, 12, 2)], fechas);
    }

    [Fact]
    public void ObtenerFechas_CarpetaInexistente_DevuelveVacio()
    {
        Assert.Empty(Servicio(Path.Combine(_carpeta, "no-existe")).ObtenerFechas());
    }

    [Fact]
    public void ObtenerFechas_CarpetaVacia_DevuelveVacio()
    {
        Assert.Empty(Servicio().ObtenerFechas());
    }

    [Fact]
    public async Task LeerAsync_DevuelveElContenidoTalCual()
    {
        const string contenido = "2026-12-02 10:18:15 [INF] Inicio de recolección – medidor Ñandú\r\nlínea 2\n\n  sin procesar  ";
        Escribir("Log_2026-12-02.txt", contenido);

        var leido = await Servicio().LeerAsync(new DateOnly(2026, 12, 2));

        Assert.Equal(contenido, leido);
    }

    [Fact]
    public async Task LeerAsync_ArchivoConBom_NoIncluyeElBom()
    {
        File.WriteAllText(Path.Combine(_carpeta, "Log_2026-12-02.txt"), "acción", new UTF8Encoding(true));

        Assert.Equal("acción", await Servicio().LeerAsync(new DateOnly(2026, 12, 2)));
    }

    [Fact]
    public async Task LeerAsync_DiaSinArchivo_DevuelveNull()
    {
        Escribir("Log_2026-12-02.txt");

        Assert.Null(await Servicio().LeerAsync(new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public async Task LeerAsync_CarpetaInexistente_DevuelveNull()
    {
        Assert.Null(await Servicio(Path.Combine(_carpeta, "no-existe")).LeerAsync(new DateOnly(2026, 12, 2)));
    }

    [Fact]
    public async Task LeerAsync_FuncionaMientrasElRecolectorTieneAbiertoElArchivo()
    {
        var ruta = Path.Combine(_carpeta, "Log_2026-12-02.txt");
        await using var escritor = new FileStream(ruta, FileMode.Create, FileAccess.Write, FileShare.Read);
        var bytes = Encoding.UTF8.GetBytes("escribiendo...");
        await escritor.WriteAsync(bytes);
        await escritor.FlushAsync();

        Assert.Equal("escribiendo...", await Servicio().LeerAsync(new DateOnly(2026, 12, 2)));
    }
}
