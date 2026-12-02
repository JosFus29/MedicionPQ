using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MedicionPQ.Logging;
using MedicionPQ.Modelos.Logs;
using MedicionPQ.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Serilog.Events;
using Serilog.Formatting.Display;
using Serilog.Parsing;
using Xunit;

namespace MedicionPQ.Tests;

/// <summary>
/// Pruebas de los logs: búsqueda por rango de días con filtros y páginas (LogService.BuscarAsync)
/// y retención por días de calendario en ArchivoLogDiarioSink. Cada prueba usa una carpeta temporal propia.
/// </summary>
public class LogsTests : IDisposable
{
    private const string Formato = "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "LogsTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _carpetaLogs;
    private readonly LogService _servicio;

    public LogsTests()
    {
        _carpetaLogs = Path.Combine(_raiz, "Logs");
        Directory.CreateDirectory(_carpetaLogs);
        _servicio = new LogService(new EntornoFalso(_raiz));
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
            Directory.Delete(_raiz, recursive: true);
    }

    private void Escribir(string dia, params string[] lineas) =>
        File.WriteAllLines(Path.Combine(_carpetaLogs, $"log-{dia}.txt"), lineas);

    private static FiltroBusquedaLogs Filtro(
        string desde, string hasta, string? nivel = null, string? buscar = null,
        int pagina = 1, int tamano = 100, OrdenLogs orden = OrdenLogs.Recientes) =>
        new(DateOnly.Parse(desde), DateOnly.Parse(hasta), nivel, buscar, pagina, tamano, orden);

    [Fact]
    public async Task Buscar_VariosDias_JuntaLosArchivosYOmiteDiasSinArchivo()
    {
        Escribir("20261201", "2026-12-01 10:00:00 [INF] uno");
        // 2026-12-02 sin archivo
        Escribir("20261203", "2026-12-03 09:00:00 [INF] dos", "2026-12-03 09:00:01 [INF] tres");

        var r = await _servicio.BuscarAsync(Filtro("2026-12-01", "2026-12-03", orden: OrdenLogs.Antiguos));

        Assert.Equal(3, r.Total);
        Assert.Equal(["uno", "dos", "tres"], r.Entradas.Select(e => e.Texto.Split(' ')[^1]));
    }

    [Fact]
    public async Task Buscar_OrdenRecientes_DevuelveLoUltimoPrimero()
    {
        Escribir("20261201", "2026-12-01 10:00:00 [INF] primero");
        Escribir("20261202", "2026-12-02 10:00:00 [INF] ultimo");

        var r = await _servicio.BuscarAsync(Filtro("2026-12-01", "2026-12-02"));

        Assert.Equal("2026-12-02 10:00:00", r.Entradas[0].FechaHora);
        Assert.Equal("2026-12-01 10:00:00", r.Entradas[1].FechaHora);
    }

    [Fact]
    public async Task Buscar_FiltraPorNivelYTextoSinDistinguirMayusculas()
    {
        Escribir("20261202",
            "2026-12-02 10:00:00 [INF] Conectado IdMedidor=3002",
            "2026-12-02 10:00:01 [ERR] Falló IdMedidor=3002",
            "2026-12-02 10:00:02 [ERR] Falló IdMedidor=4000");

        var r = await _servicio.BuscarAsync(Filtro("2026-12-02", "2026-12-02", nivel: "err", buscar: "idmedidor=3002"));

        var entrada = Assert.Single(r.Entradas);
        Assert.Equal("ERR", entrada.Nivel);
        Assert.Contains("3002", entrada.Texto);
    }

    [Fact]
    public async Task Buscar_ExcepcionEnVariasLineas_EsUnaSolaEntrada()
    {
        Escribir("20261202",
            "2026-12-02 10:00:00 [ERR] Algo falló",
            "System.Exception: detalle",
            "   at Clase.Metodo()",
            "2026-12-02 10:00:01 [INF] siguiente");

        var r = await _servicio.BuscarAsync(Filtro("2026-12-02", "2026-12-02", buscar: "Clase.Metodo"));

        var entrada = Assert.Single(r.Entradas);
        Assert.StartsWith("2026-12-02 10:00:00 [ERR] Algo falló", entrada.Texto);
    }

    [Fact]
    public async Task Buscar_Paginacion_RecorreTodasLasEntradas()
    {
        Escribir("20261202", Enumerable.Range(0, 25)
            .Select(i => $"2026-12-02 10:00:{i:00} [INF] entrada {i}")
            .ToArray());

        var p1 = await _servicio.BuscarAsync(Filtro("2026-12-02", "2026-12-02", pagina: 1, tamano: 10, orden: OrdenLogs.Antiguos));
        var p3 = await _servicio.BuscarAsync(Filtro("2026-12-02", "2026-12-02", pagina: 3, tamano: 10, orden: OrdenLogs.Antiguos));
        var p4 = await _servicio.BuscarAsync(Filtro("2026-12-02", "2026-12-02", pagina: 4, tamano: 10, orden: OrdenLogs.Antiguos));

        Assert.Equal(25, p1.Total);
        Assert.Equal(3, p1.TotalPaginas);
        Assert.Equal(10, p1.Entradas.Count);
        Assert.EndsWith("entrada 0", p1.Entradas[0].Texto);
        Assert.Equal(5, p3.Entradas.Count);
        Assert.EndsWith("entrada 24", p3.Entradas[^1].Texto);
        Assert.Empty(p4.Entradas);
    }

    [Fact]
    public async Task Buscar_SinArchivos_DevuelveTotalCero()
    {
        var r = await _servicio.BuscarAsync(Filtro("2026-01-01", "2026-01-31"));

        Assert.Equal(0, r.Total);
        Assert.Equal(0, r.TotalPaginas);
        Assert.Empty(r.Entradas);
    }

    [Fact]
    public void Sink_BorraSoloLosArchivosFueraDeLosDiasRetenidos()
    {
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        string Nombre(int diasAtras) => $"log-{hoy.AddDays(-diasAtras):yyyyMMdd}.txt";

        // Con 3 días se conservan hoy, ayer y anteayer.
        foreach (var dias in new[] { 1, 2, 3, 40 })
            File.WriteAllText(Path.Combine(_carpetaLogs, Nombre(dias)), "x");
        File.WriteAllText(Path.Combine(_carpetaLogs, "log-otro.txt"), "no es de fecha");

        using (var sink = new ArchivoLogDiarioSink(_carpetaLogs, new MessageTemplateTextFormatter(Formato), diasRetenidos: 3))
        {
            sink.Emit(new LogEvent(DateTimeOffset.Now, LogEventLevel.Information, null,
                new MessageTemplateParser().Parse("hola"), []));
        }

        var archivos = Directory.GetFiles(_carpetaLogs).Select(Path.GetFileName).ToHashSet();
        Assert.Contains(Nombre(0), archivos);
        Assert.Contains(Nombre(1), archivos);
        Assert.Contains(Nombre(2), archivos);
        Assert.DoesNotContain(Nombre(3), archivos);
        Assert.DoesNotContain(Nombre(40), archivos);
        Assert.Contains("log-otro.txt", archivos);
    }

    [Fact]
    public void Sink_ConCeroDias_NoBorraNada()
    {
        var viejo = Path.Combine(_carpetaLogs, "log-20200101.txt");
        File.WriteAllText(viejo, "x");

        using (var sink = new ArchivoLogDiarioSink(_carpetaLogs, new MessageTemplateTextFormatter(Formato), diasRetenidos: 0))
        {
            sink.Emit(new LogEvent(DateTimeOffset.Now, LogEventLevel.Information, null,
                new MessageTemplateParser().Parse("hola"), []));
        }

        Assert.True(File.Exists(viejo));
    }

    [Theory]
    [InlineData("log-20261202.txt", "2026-12-02")]
    [InlineData("log-20261302.txt", null)]
    [InlineData("log-otro.txt", null)]
    [InlineData("log-20261202_001.txt", null)]
    public void FechaDelArchivo_SoloAceptaElFormatoDelSink(string nombre, string? esperada)
    {
        Assert.Equal(esperada is null ? null : DateOnly.Parse(esperada), ArchivoLogDiarioSink.FechaDelArchivo(nombre));
    }

    /// <summary>IWebHostEnvironment mínimo: LogService solo usa ContentRootPath.</summary>
    private sealed class EntornoFalso(string raiz) : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = raiz;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "MedicionPQ.Tests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = raiz;
        public string EnvironmentName { get; set; } = "Development";
    }
}
