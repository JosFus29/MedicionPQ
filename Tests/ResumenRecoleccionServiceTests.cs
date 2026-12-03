using System;
using System.Linq;
using System.Threading.Tasks;
using MedicionPQ.Data;
using MedicionPQ.Modelos;
using MedicionPQ.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MedicionPQ.Tests;

/// <summary>Pruebas de la lectura de ResumenRecoleccion para la "Bitácora de Recolección".</summary>
public class ResumenRecoleccionServiceTests
{
    private static readonly DateOnly Dia1 = new(2026, 12, 1);
    private static readonly DateOnly Dia2 = new(2026, 12, 2);

    private static ResumenRecoleccion Fila(int id, DateOnly fecha, int idMedidor, int idVar5M, byte fase, string resultado,
        TimeSpan? duracion = null) => new()
    {
        id = id,
        idCtrlRF = 1,
        idMedidor = idMedidor,
        fecha = fecha,
        idVar5M = idVar5M,
        fase = fase,
        HoraInicioRec = new TimeSpan(10, 18, 15),
        HoraFinRec = new TimeSpan(10, 32, 40),
        DuracionRec = duracion,
        Resultado = resultado
    };

    private static async Task<AppDbContext> CrearDbAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(options);

        db.ControladoresRF.Add(new ControladorRF { idCtrlRF = 1, numSerie = "LAB", dirIP = "10.0.0.1", nombre = "LABElectronica", edo = EstadoEquipo.Activo });
        db.MedidoresQP.Add(new MedidorQP { idMedidor = 1, idCtrlRF = 1, dirRed = 65535, dirRF = "5C:CA:97", descripcion = "MedidorPruebaPQ1", edo = EstadoEquipo.Activo, dirIP = "10.0.0.2" });
        db.Vars5M.Add(new Vars5M { idVar5M = 9, nombre = "Voltaje", simbolo = "P5M_V", fases = 3, edo = true });

        db.ResumenRecoleccion.AddRange(
            Fila(1, Dia2, 1, 9, 2, "Incompleto"),
            Fila(2, Dia2, 1, 9, 1, "Completo", new TimeSpan(0, 14, 25)),
            // Medidor y variable que ya no existen: la fila debe salir igual, con nombres en null.
            Fila(3, Dia2, 99, 77, 1, "SinDatos"),
            Fila(4, Dia1, 1, 9, 1, "Completo"),
            Fila(5, Dia1, 1, 9, 2, "Completo"));

        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task ObtenerPorFecha_DevuelveSoloEseDia_ConNombresYOrdenado()
    {
        var servicio = new ResumenRecoleccionService(await CrearDbAsync());

        var filas = await servicio.ObtenerPorFechaAsync(Dia2);

        Assert.Equal(3, filas.Count);

        var primera = filas[0];
        Assert.Equal(1, primera.IdMedidor);
        Assert.Equal(1, primera.Fase);
        Assert.Equal("LABElectronica", primera.NombreControlador);
        Assert.Equal("MedidorPruebaPQ1", primera.DescripcionMedidor);
        Assert.Equal(65535, primera.DirRed);
        Assert.Equal("Voltaje", primera.Variable);
        Assert.Equal("P5M_V", primera.Simbolo);
        Assert.Equal("10:18:15", primera.HoraInicioRec);
        Assert.Equal("10:32:40", primera.HoraFinRec);
        Assert.Equal("00:14:25", primera.DuracionRec);
        Assert.Equal("Completo", primera.Resultado);

        Assert.Equal(2, filas[1].Fase);
        Assert.Null(filas[1].DuracionRec);
    }

    [Fact]
    public async Task ObtenerPorFecha_FilaSinMedidorNiVariable_SaleConNombresNull()
    {
        var servicio = new ResumenRecoleccionService(await CrearDbAsync());

        var filas = await servicio.ObtenerPorFechaAsync(Dia2);
        var huerfana = filas.Single(f => f.IdMedidor == 99);

        Assert.Equal("LABElectronica", huerfana.NombreControlador);
        Assert.Null(huerfana.DescripcionMedidor);
        Assert.Null(huerfana.DirRed);
        Assert.Null(huerfana.Variable);
        Assert.Null(huerfana.Simbolo);
        Assert.Equal("SinDatos", huerfana.Resultado);
    }

    [Fact]
    public async Task ObtenerPorFecha_DiaSinRecoleccion_DevuelveVacio()
    {
        var servicio = new ResumenRecoleccionService(await CrearDbAsync());

        Assert.Empty(await servicio.ObtenerPorFechaAsync(new DateOnly(2026, 11, 1)));
    }

    [Fact]
    public async Task ObtenerFechas_SinRepetir_DeLaMasRecienteALaMasAntigua()
    {
        var servicio = new ResumenRecoleccionService(await CrearDbAsync());

        var fechas = await servicio.ObtenerFechasAsync();

        Assert.Equal(new[] { Dia2, Dia1 }, fechas);
    }
}
