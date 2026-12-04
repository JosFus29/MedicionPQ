using MedicionPQ.Data;
using MedicionPQ.Modelos;
using Microsoft.EntityFrameworkCore;

namespace MedicionPQ.Services;

/// <summary>
/// Lee la tabla ResumenRecoleccion para la "Bitácora de Recolección" del front. Solo hace consultas:
/// la tabla la llena el programa de recolección y esta API nunca escribe en ella.
/// </summary>
public class ResumenRecoleccionService : IResumenRecoleccionService
{
    private const string FormatoHora = @"hh\:mm\:ss";

    private readonly AppDbContext _db;

    /// <summary>Inicializa el servicio con el contexto de base de datos.</summary>
    public ResumenRecoleccionService(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResumenRecoleccionDto>> ObtenerPorFechaAsync(DateOnly fecha)
    {
        // LEFT JOIN: la tabla no tiene llaves foráneas; si se borró el controlador, el medidor o la variable,
        // la fila se devuelve igual y en esa columna va el id como texto.
        var filas = await (
            from r in _db.ResumenRecoleccion.AsNoTracking()
            where r.fecha == fecha
            join c in _db.ControladoresRF.AsNoTracking() on r.idCtrlRF equals c.idCtrlRF into controladores
            from c in controladores.DefaultIfEmpty()
            join m in _db.MedidoresQP.AsNoTracking() on r.idMedidor equals m.idMedidor into medidores
            from m in medidores.DefaultIfEmpty()
            join v in _db.Vars5M.AsNoTracking() on r.idVar5M equals v.idVar5M into variables
            from v in variables.DefaultIfEmpty()
            orderby r.idCtrlRF, r.idMedidor, r.idVar5M, r.fase
            select new
            {
                r.id,
                r.idCtrlRF,
                Controlador = c == null ? null : c.nombre,
                r.idMedidor,
                Medidor = m == null ? null : m.descripcion,
                r.fecha,
                r.idVar5M,
                Variable = v == null ? null : v.nombre,
                r.fase,
                r.HoraInicioRec,
                r.HoraFinRec,
                r.DuracionRec,
                r.Resultado
            })
            .ToListAsync();

        // El formato de horas y el respaldo al id se aplican en memoria para no depender de la traducción a SQL.
        return filas
            .Select(f => new ResumenRecoleccionDto
            {
                Id = f.id,
                IdCtrlRF = NombreOId(f.Controlador, f.idCtrlRF),
                IdMedidor = NombreOId(f.Medidor, f.idMedidor),
                Fecha = f.fecha,
                IdVar5M = NombreOId(f.Variable, f.idVar5M),
                Fase = f.fase,
                HoraInicioRec = f.HoraInicioRec.ToString(FormatoHora),
                HoraFinRec = f.HoraFinRec.ToString(FormatoHora),
                DuracionRec = f.DuracionRec?.ToString(FormatoHora),
                Resultado = f.Resultado.Trim()
            })
            .ToList();
    }

    /// <summary>El nombre asociado sin espacios sobrantes; si el registro ya no existe, el id como texto.</summary>
    private static string NombreOId(string? nombre, int id) =>
        string.IsNullOrWhiteSpace(nombre) ? id.ToString() : nombre.Trim();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DateOnly>> ObtenerFechasAsync() =>
        await _db.ResumenRecoleccion
            .AsNoTracking()
            .Select(r => r.fecha)
            .Distinct()
            .OrderByDescending(fecha => fecha)
            .ToListAsync();
}
