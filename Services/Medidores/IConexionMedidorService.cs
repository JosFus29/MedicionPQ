using MedicionPQ.Modelos.Medidores;

namespace MedicionPQ.Services.Medidores;

/// <summary>Define las operaciones de conexión con un medidor.</summary>
public interface IConexionMedidorService
{
    /// <summary>Intenta conectar con el medidor indicado.</summary>
    /// <param name="request">Datos de la solicitud de conexión.</param>
    /// <returns>True si la conexión se establece; de lo contrario, false.</returns>
    Task<bool> ConectarAsync(ConexionMedidorRequest request);

    /// <summary>
    /// Conecta con el medidor y, únicamente si la DLL confirma la conexión,
    /// solicita la sincronización con el punto configurado en el servidor.
    /// </summary>
    /// <param name="request">Identificador del medidor a conectar y sincronizar.</param>
    /// <returns>Resultados independientes de conexión y sincronización.</returns>
    Task<SincronizacionMedidorResult> SincronizarAsync(ConexionMedidorRequest request);

    /// <summary>
    /// Conecta con el medidor y solicita los puntos activos (Edo = 1) del grupo indicado;
    /// el valor del enum es el IdGF que se filtra en PuntosIO.
    /// </summary>
    /// <param name="request">Identificador del medidor que se consultará.</param>
    /// <param name="grupo">Grupo funcional que se leerá.</param>
    /// <returns>Estado de conexión y los puntos con los valores obtenidos.</returns>
    Task<LecturaGrupoMedidorResult> SolicitarGrupoAsync(ConexionMedidorRequest request, GrupoLectura grupo);

    /// <summary>
    /// Conecta con el medidor y solicita los puntos activos (Edo = 1) de una sección de puntos de ajuste
    /// (multiplicadores, límites de alarmas, identificadores, fecha y hora o firmware), filtrados por su IdGF e IdGE.
    /// </summary>
    /// <param name="request">Identificador del medidor que se consultará.</param>
    /// <param name="seccion">Sección de puntos de ajuste que se leerá.</param>
    /// <returns>Estado de conexión y los puntos con los valores obtenidos y su TipoDato.</returns>
    Task<LecturaGrupoMedidorResult> SolicitarPuntosAjusteAsync(ConexionMedidorRequest request, SeccionPuntosAjuste seccion);

    /// <summary>
    /// Conecta con el medidor y solicita solo los armónicos pedidos: los puntos activos de PuntosIO con
    /// IdGF = 6 de la variable indicada (ARM_V* o ARM_I*) y con IdGE en las fases indicadas (1 = A, 2 = B, 3 = C).
    /// </summary>
    /// <param name="request">Medidor, variable (V o I) y fases que se consultarán.</param>
    /// <returns>Estado de conexión y los armónicos obtenidos por punto.</returns>
    Task<LecturaArmonicosResult> SolicitarArmonicosAsync(SolicitudArmonicosRequest request);

    /// <summary>
    /// Conecta con el medidor, lee en vivo (SolInstT) todos los instantáneos (IdGF = 1), toma de ellos
    /// P, PR, FP, V e I de cada fase y calcula el fasor de corriente de cada fase.
    /// </summary>
    /// <param name="request">Identificador del medidor que se consultará.</param>
    /// <returns>Estado de conexión, los fasores de las fases A, B y C y los puntos leídos.</returns>
    Task<LecturaFasoresResult> SolicitarFasoresAsync(ConexionMedidorRequest request);
}
