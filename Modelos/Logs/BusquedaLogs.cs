namespace MedicionPQ.Modelos.Logs;

/// <summary>Orden en que GET /api/Logs/buscar devuelve las entradas.</summary>
public enum OrdenLogs
{
    /// <summary>De la más reciente a la más antigua (la página 1 trae lo último que pasó).</summary>
    Recientes,

    /// <summary>De la más antigua a la más reciente (para leer una secuencia en el orden en que ocurrió).</summary>
    Antiguos
}

/// <summary>Filtros de GET /api/Logs/buscar, ya validados por LogsController.</summary>
/// <param name="Desde">Primer día incluido.</param>
/// <param name="Hasta">Último día incluido.</param>
/// <param name="Nivel">INF, WRN, ERR o FTL; null para todos.</param>
/// <param name="Buscar">Texto que debe aparecer en la entrada (sin distinguir mayúsculas); null para no filtrar.</param>
/// <param name="Pagina">Número de página, desde 1.</param>
/// <param name="TamanoPagina">Entradas por página.</param>
/// <param name="Orden">Orden de las entradas.</param>
public sealed record FiltroBusquedaLogs(
    DateOnly Desde,
    DateOnly Hasta,
    string? Nivel,
    string? Buscar,
    int Pagina,
    int TamanoPagina,
    OrdenLogs Orden);

/// <summary>Una entrada del log. Si trae excepción, <see cref="Texto"/> incluye también las líneas del detalle.</summary>
/// <param name="FechaHora">Fecha y hora local de la entrada, con el formato "yyyy-MM-dd HH:mm:ss".</param>
/// <param name="Nivel">INF, WRN, ERR o FTL.</param>
/// <param name="Texto">La entrada completa tal como está en el archivo.</param>
public sealed record EntradaLog(string FechaHora, string Nivel, string Texto);

/// <summary>Respuesta de GET /api/Logs/buscar.</summary>
/// <param name="Desde">Primer día consultado (yyyy-MM-dd).</param>
/// <param name="Hasta">Último día consultado (yyyy-MM-dd).</param>
/// <param name="Pagina">Página devuelta.</param>
/// <param name="TamanoPagina">Entradas por página.</param>
/// <param name="Total">Entradas que cumplen los filtros, en todas las páginas.</param>
/// <param name="TotalPaginas">Páginas disponibles con ese tamaño de página (0 si no hubo coincidencias).</param>
/// <param name="Entradas">Entradas de la página pedida.</param>
public sealed record ResultadoBusquedaLogs(
    string Desde,
    string Hasta,
    int Pagina,
    int TamanoPagina,
    int Total,
    int TotalPaginas,
    IReadOnlyList<EntradaLog> Entradas);
