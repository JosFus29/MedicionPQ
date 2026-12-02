using System;
using System.IO;
using System.ComponentModel.DataAnnotations;
using MedicionPQ.Modelos.Medidores;
using MedicionPQ.Services.Medidores;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Xunit;

namespace MedicionPQ.Tests;

/// <summary>
/// Pruebas de JsonStore para la configuración en vivo: lectura con validación (incluidos los objetos anidados),
/// guardado que valida antes de escribir y no deja archivos temporales, y compatibilidad con los JSON existentes
/// (TimeoutRx es opcional). Cada prueba trabaja en una carpeta temporal propia.
/// </summary>
public class JsonStoreTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "JsonStoreTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _carpeta;
    private readonly JsonStore _store;

    public JsonStoreTests()
    {
        _carpeta = Path.Combine(_raiz, "Jsons");
        Directory.CreateDirectory(_carpeta);

        var opciones = Options.Create(new FuenteDatosOptions
        {
            CarpetaJson = "Jsons",
            Archivos = new ArchivosJson { Protocolo = "ProtocoloConfig.json", Transporte = "TransporteConfig.json" }
        });
        _store = new JsonStore(opciones, new EntornoFalso(_raiz));
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
            Directory.Delete(_raiz, recursive: true);
    }

    private string RutaProtocolo => Path.Combine(_carpeta, "ProtocoloConfig.json");
    private string RutaTransporte => Path.Combine(_carpeta, "TransporteConfig.json");

    private static ProtocoloConfig ProtocoloValido() => new()
    {
        Id = 1, TipoTransporte = 1, DataPacker = 1, UsarRF = true, PubTramasRxTx = true, TimeoutRx = 5000
    };

    private static TransporteConfig TransporteValido() => new()
    {
        SerialParams = new SerialParams { COM = "COM7", BaudRate = 115200, Paridad = 0, BitsDatos = 8, BitsParo = 1, Timeout = 5000 },
        EthernetParams = new EthernetParams { Ip = "200.0.113.62", Port = 5000, Timeout = 6000 }
    };

    [Fact]
    public void CargarProtocolo_SinTimeoutRx_UsaElValorPorDefecto()
    {
        // Igual que el ProtocoloConfig.json que ya existe en el repositorio, que no trae TimeoutRx.
        File.WriteAllText(RutaProtocolo,
            """{ "Id": 1, "TipoTransporte": 1, "DataPacker": 1, "UsarRF": true, "PubTramasRxTx": true }""");

        var protocolo = _store.CargarProtocolo();

        Assert.Equal(5000, protocolo.TimeoutRx);
        Assert.True(protocolo.UsarRF);
    }

    [Fact]
    public void CargarProtocolo_TipoTransporteEthernet_SeRechaza()
    {
        File.WriteAllText(RutaProtocolo,
            """{ "Id": 1, "TipoTransporte": 2, "DataPacker": 1, "UsarRF": true, "PubTramasRxTx": true }""");

        var ex = Assert.Throws<InvalidDataException>(() => _store.CargarProtocolo());
        Assert.Contains("TipoTransporte", ex.Message);
    }

    [Fact]
    public void CargarProtocolo_JsonMalFormado_LanzaInvalidData()
    {
        File.WriteAllText(RutaProtocolo, """{ "Id": 1, "TipoTransporte": """);

        Assert.Throws<InvalidDataException>(() => _store.CargarProtocolo());
    }

    [Fact]
    public void CargarTransporte_ValidaLosObjetosAnidados()
    {
        // Validator no entra solo a SerialParams; JsonStore debe hacerlo.
        File.WriteAllText(RutaTransporte, """
            {
              "SerialParams": { "COM": "puerto7", "BaudRate": 115200, "Paridad": 0, "BitsDatos": 8, "BitsParo": 1, "Timeout": 5000 },
              "EthernetParams": { "Ip": "200.0.113.62", "Port": 5000, "Timeout": 6000 }
            }
            """);

        var ex = Assert.Throws<InvalidDataException>(() => _store.CargarTransporte());
        Assert.Contains("COM", ex.Message);
    }

    [Fact]
    public void CargarTransporte_NombresEnMinusculas_SeAceptan()
    {
        // Un archivo editado a mano con camelCase debe leerse igual.
        File.WriteAllText(RutaTransporte, """
            {
              "serialParams": { "com": "COM3", "baudRate": 9600, "paridad": 0, "bitsDatos": 8, "bitsParo": 1, "timeout": 1000 },
              "ethernetParams": { "ip": "10.0.0.1", "port": 502, "timeout": 1000 }
            }
            """);

        var transporte = _store.CargarTransporte();

        Assert.Equal("COM3", transporte.SerialParams.COM);
        Assert.Equal(9600, transporte.SerialParams.BaudRate);
    }

    [Fact]
    public void GuardarYCargarTransporte_ConservaLosValores_SinDejarTemporales()
    {
        var original = TransporteValido();
        original.SerialParams.COM = "COM12";

        _store.GuardarTransporte(original);
        var leido = _store.CargarTransporte();

        Assert.Equal("COM12", leido.SerialParams.COM);
        Assert.Equal(115200, leido.SerialParams.BaudRate);
        Assert.Equal("200.0.113.62", leido.EthernetParams.Ip);
        Assert.Single(Directory.GetFiles(_carpeta));
    }

    [Fact]
    public void GuardarProtocolo_Invalido_NoModificaElArchivo()
    {
        _store.GuardarProtocolo(ProtocoloValido());
        var antes = File.ReadAllText(RutaProtocolo);

        var invalido = ProtocoloValido();
        invalido.DataPacker = 9;

        Assert.Throws<ValidationException>(() => _store.GuardarProtocolo(invalido));
        Assert.Equal(antes, File.ReadAllText(RutaProtocolo));
        Assert.Single(Directory.GetFiles(_carpeta));
    }

    [Fact]
    public void Validar_TransporteValido_SinErrores()
    {
        Assert.Empty(JsonStore.Validar(TransporteValido()));
        Assert.Empty(JsonStore.Validar(ProtocoloValido()));
    }

    /// <summary>IWebHostEnvironment mínimo: JsonStore solo usa ContentRootPath.</summary>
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
