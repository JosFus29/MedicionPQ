using MedicionPQ.Modelos;

namespace MedicionPQ.Services;

/// <summary>Consultas de solo lectura sobre la tabla ResumenRecoleccion (bitácora del programa de recolección).</summary>
public interface IResumenRecoleccionService
{
    /// <summary>
    /// Todas las filas de un día, con los nombres de controlador, medidor y variable unidos,
    /// ordenadas por controlador, medidor, variable y fase. Lista vacía si ese día no hubo recolección.
    /// </summary>
    Task<IReadOnlyList<ResumenRecoleccionDto>> ObtenerPorFechaAsync(DateOnly fecha);

    /// <summary>Fechas que tienen recolección, sin repetir, de la más reciente a la más antigua.</summary>
    Task<IReadOnlyList<DateOnly>> ObtenerFechasAsync();
}
