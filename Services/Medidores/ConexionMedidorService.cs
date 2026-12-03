using MedicionPQ.Data;
using MedicionPQ.Modelos.Medidores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Globalization;
using MedidorComs = ComsPQLibrary.Modelos.MedidorPQ;
using PuntoIODtoComs = ComsPQLibrary.Modelos.PuntoIODto;

namespace MedicionPQ.Services.Medidores;

/// <summary>Adapta registros de la base de datos a los DTO de ComsPQLibrary y coordina las operaciones del medidor.</summary>
public class ConexionMedidorService : IConexionMedidorService
{
    private sealed record PuntoSincronizacionDb(int IdPunto, string Tag, int DirCCEC);

    /// <summary>idGF de los armónicos en IO_GrupoFuncional; la fase de cada punto se toma de su IdGE.</summary>
    private const int IdGFArmonicos = 6;

    private readonly AppDbContext _db;
    private readonly ComsPQClient _comsClient;
    private readonly ILogger<ConexionMedidorService> _logger;
    private readonly PuntoSincronizarOptions _puntoSincronizar;

    /// <summary>Inicializa el servicio con la base de datos, el cliente DLL, el logger y la configuración del punto de sincronización.</summary>
    public ConexionMedidorService(
        AppDbContext db,
        ComsPQClient comsClient,
        ILogger<ConexionMedidorService> logger,
        IOptions<PuntoSincronizarOptions> puntoSincronizar)
    {
        _db = db;
        _comsClient = comsClient;
        _logger = logger;
        _puntoSincronizar = puntoSincronizar.Value;
    }

    /// <summary>Conecta con el medidor identificado por su ID en la base de datos. No lo sincroniza.</summary>
    public async Task<bool> ConectarAsync(ConexionMedidorRequest request)
    {
        var (idMedidor, medidorComs) = await ObtenerMedidorComsAsync(request.IdMedidor);

        var cronometro = Stopwatch.StartNew();
        _logger.LogInformation(
            "Iniciando solo conexión: IdMedidor={IdMedidor}, DirRed={DirRed}, UsarRF={UsarRF}",
            idMedidor,
            medidorComs.DirRed,
            _comsClient.UsarRF);

        var conectado = await _comsClient.ConectarAsync(medidorComs);
        cronometro.Stop();

        _logger.LogInformation(
            "Terminó la operación de solo conexión: IdMedidor={IdMedidor}, Conectado={Conectado}, DuracionMs={DuracionMs}",
            idMedidor,
            conectado,
            cronometro.ElapsedMilliseconds);

        return conectado;
    }

    /// <summary>
    /// Primero conecta y después llama al método de sincronización de la DLL con el punto seleccionado por IdPunto.
    /// Es una operación distinta de ConectarAsync, que únicamente establece la conexión.
    /// </summary>
    public async Task<SincronizacionMedidorResult> SincronizarAsync(ConexionMedidorRequest request)
    {
        var (idMedidor, medidorComs) = await ObtenerMedidorComsAsync(request.IdMedidor);

        // IdPunto selecciona el registro PuntosIO; la DLL recibe el Tag y la dirección CEC de ese registro.
        _logger.LogInformation(
            "Buscando punto de sincronización en PuntosIO: IdMedidor={IdMedidor}, IdPunto={IdPunto}",
            idMedidor,
            _puntoSincronizar.IdPunto);

        var cronometroBusqueda = Stopwatch.StartNew();
        PuntoSincronizacionDb? puntoBd;
        try
        {
            puntoBd = await _db.PuntosIO
                .AsNoTracking()
                .Where(punto => punto.IdPunto == _puntoSincronizar.IdPunto)
                .Select(punto => new PuntoSincronizacionDb(
                    punto.IdPunto,
                    punto.Tag,
                    punto.DirCCEC))
                .SingleOrDefaultAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Falló la consulta del punto de sincronización en PuntosIO: IdMedidor={IdMedidor}, IdPunto={IdPunto}",
                idMedidor,
                _puntoSincronizar.IdPunto);
            throw;
        }
        finally
        {
            cronometroBusqueda.Stop();
        }

        if (puntoBd is null)
        {
            _logger.LogWarning(
                "No se encontró el punto configurado para sincronización: IdMedidor={IdMedidor}, IdPunto={IdPunto}, DuracionConsultaMs={DuracionConsultaMs}",
                idMedidor,
                _puntoSincronizar.IdPunto,
                cronometroBusqueda.ElapsedMilliseconds);
            throw new InvalidOperationException(
                $"No existe un registro PuntosIO con el IdPunto configurado {_puntoSincronizar.IdPunto}.");
        }

        _logger.LogInformation(
            "Punto de sincronización encontrado: IdMedidor={IdMedidor}, IdPunto={IdPunto}, Tag={Tag}, DirCCEC={DirCCEC}, DuracionConsultaMs={DuracionConsultaMs}",
            idMedidor,
            puntoBd.IdPunto,
            puntoBd.Tag,
            puntoBd.DirCCEC,
            cronometroBusqueda.ElapsedMilliseconds);

        if (puntoBd.DirCCEC is < 0 or > ushort.MaxValue)
        {
            _logger.LogError(
                "DirCCEC fuera del rango ushort requerido por la DLL: IdMedidor={IdMedidor}, IdPunto={IdPunto}, DirCCEC={DirCCEC}",
                idMedidor,
                puntoBd.IdPunto,
                puntoBd.DirCCEC);
            throw new InvalidOperationException(
                $"El registro PuntosIO {puntoBd.IdPunto} tiene un DirCCEC fuera del rango que admite la DLL.");
        }

        // Para SimIV, ComsPQLibrary usa DirComsCEC. DirModbus y Valor no se utilizan aquí.
        var puntoDll = new PuntoIODtoComs
        {
            Tag = puntoBd.Tag,
            DirComsCEC = (ushort)puntoBd.DirCCEC
        };

        _logger.LogDebug(
            "Punto PuntosIO adaptado al DTO de ComsPQLibrary: IdPunto={IdPunto}, Tag={Tag}, DirCCEC={DirCCEC}, DirComsCEC={DirComsCEC}",
            puntoBd.IdPunto,
            puntoDll.Tag,
            puntoBd.DirCCEC,
            puntoDll.DirComsCEC);

        _logger.LogInformation(
            "Iniciando conexión y sincronización: IdMedidor={IdMedidor}, DirRed={DirRed}, IdPunto={IdPunto}, Tag={Tag}, DirCCEC={DirCCEC}, DirComsCEC={DirComsCEC}",
            idMedidor,
            medidorComs.DirRed,
            puntoBd.IdPunto,
            puntoDll.Tag,
            puntoBd.DirCCEC,
            puntoDll.DirComsCEC);

        var cronometro = Stopwatch.StartNew();
        var resultado = await _comsClient.ConectarYSincronizarAsync(medidorComs, puntoDll);
        cronometro.Stop();

        _logger.LogInformation(
            "Terminó la operación de conexión y sincronización: IdMedidor={IdMedidor}, Conectado={Conectado}, Sincronizado={Sincronizado}, DuracionMs={DuracionMs}",
            idMedidor,
            resultado.Conectado,
            resultado.Sincronizado,
            cronometro.ElapsedMilliseconds);

        return resultado;
    }

    /// <summary>
    /// Obtiene de PuntosIO los puntos activos (Edo = 1) del grupo indicado y solicita sus valores a la DLL.
    /// El valor del enum <see cref="GrupoLectura"/> es el IdGF de IO_GrupoFuncional.
    /// </summary>
    public Task<LecturaGrupoMedidorResult> SolicitarGrupoAsync(ConexionMedidorRequest request, GrupoLectura grupo) =>
        LeerGrupoAsync(request, grupo, tagsQueDebenExistir: null);

    /// <summary>
    /// Obtiene de PuntosIO los puntos activos (Edo = 1) de la sección de puntos de ajuste (por su IdGF y sus IdGE,
    /// o por su Tag en el caso del firmware) y solicita sus valores a la DLL. Cada punto se devuelve con su TipoDato de PuntosIO.
    /// </summary>
    public Task<LecturaGrupoMedidorResult> SolicitarPuntosAjusteAsync(ConexionMedidorRequest request, SeccionPuntosAjuste seccion) =>
        LeerPuntosAsync(
            request,
            seccion.IdGF(),
            seccion.IdGEs(),
            seccion.Tag(),
            seccion.Descripcion(),
            tagsQueDebenExistir: null,
            puntoUnico: seccion.EsPuntoUnico(),
            incluirTipoDato: true,
            (medidor, puntos) => _comsClient.ConectarYSolicitarPuntosAjusteAsync(medidor, puntos, seccion));

    /// <summary>
    /// Lee en vivo, con SolInstT, el grupo completo de instantáneos (IdGF = 1), igual que <see cref="SolicitarGrupoAsync"/>,
    /// y de la respuesta toma solo los 15 puntos que usa el diagrama fasorial: PA, PRA, FPA, VA, IA y sus equivalentes
    /// de las fases B y C. Con P, PR y FP calcula el fasor de corriente de cada fase; V e I solo se devuelven para mostrarlos.
    /// <para>
    /// Se pide el grupo completo y no solo los 15 puntos porque la DLL lee un bloque seguido de registros y reparte
    /// los valores en orden entre los puntos que recibe, sin respetar la dirección de cada uno. Si la lista tiene
    /// huecos (por ejemplo PAA, PAB y PAC, que no se usan), los valores se corren de lugar: PRA recibía la potencia
    /// aparente de A, PB la reactiva de A, etc.
    /// </para>
    /// </summary>
    public async Task<LecturaFasoresResult> SolicitarFasoresAsync(ConexionMedidorRequest request)
    {
        // Mismo flujo que SolicitarGrupoAsync (todos los instantáneos); además revisa antes de llamar a la DLL
        // que los 15 Tags de los fasores existan, estén activos y no estén repetidos.
        var lectura = await LeerGrupoAsync(request, GrupoLectura.Instantaneos, CalculadoraFasores.TagsRequeridos);

        // De todo el grupo solo se usan los 15 Tags de los fasores.
        var tagsFasores = new HashSet<string>(CalculadoraFasores.TagsRequeridos, StringComparer.OrdinalIgnoreCase);
        var puntosFasores = lectura.Puntos
            .Where(punto => tagsFasores.Contains(punto.Tag.Trim()))
            .ToList();

        // Valor numérico de cada Tag; null si la DLL no escribió un valor o no es numérico.
        var valores = puntosFasores
            .GroupBy(punto => punto.Tag.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => ConvertirADouble(g.First().Valor), StringComparer.OrdinalIgnoreCase);

        var fases = CalculadoraFasores.Fases
            .Select(f => CalculadoraFasores.Calcular(
                f.Fase,
                valores.GetValueOrDefault(f.TagPotenciaActiva),
                valores.GetValueOrDefault(f.TagPotenciaReactiva),
                valores.GetValueOrDefault(f.TagFactorPotencia),
                valores.GetValueOrDefault(f.TagVoltaje),
                valores.GetValueOrDefault(f.TagCorriente)))
            .ToList();

        // Los valores crudos no van al frontend; quedan en el log por si hay que revisar una lectura.
        _logger.LogInformation(
            "Valores leídos para fasores: IdMedidor={IdMedidor}, Valores={Valores}",
            lectura.IdMedidor,
            string.Join(", ", puntosFasores.Select(punto => $"{punto.Tag}={punto.Valor}")));

        var tagsSinValor = CalculadoraFasores.TagsRequeridos
            .Where(tag => valores.GetValueOrDefault(tag) is null)
            .ToList();

        var lecturaExitosa = lectura.Conectado && lectura.LecturaExitosa && tagsSinValor.Count == 0;

        if (lectura.Conectado && lectura.LecturaExitosa && tagsSinValor.Count > 0)
        {
            _logger.LogWarning(
                "La DLL confirmó la lectura de instantáneos, pero faltan valores para los fasores: IdMedidor={IdMedidor}, Tags={Tags}",
                lectura.IdMedidor,
                string.Join(",", tagsSinValor));
        }

        return new LecturaFasoresResult
        {
            IdMedidor = lectura.IdMedidor,
            IdGF = lectura.IdGF,
            Conectado = lectura.Conectado,
            LecturaExitosa = lecturaExitosa,
            Mensaje = !lectura.Conectado
                ? "No se pudo conectar con el medidor."
                : !lectura.LecturaExitosa
                    ? "El medidor conectó, pero no se confirmó la lectura de los instantáneos."
                    : tagsSinValor.Count > 0
                        ? $"El medidor no devolvió un valor numérico para: {string.Join(", ", tagsSinValor)}."
                        : "Se calcularon los fasores de las 3 fases.",
            Fases = fases
        };
    }

    /// <summary>
    /// Carga de PuntosIO todos los puntos activos del grupo y los solicita a la DLL. Siempre se pide el grupo
    /// completo: la DLL reparte los valores en orden y no por dirección, así que pedir puntos sueltos con huecos
    /// entre sus direcciones corre los valores de lugar. Si se indican <paramref name="tagsQueDebenExistir"/>,
    /// antes de llamar a la DLL se revisa que esos Tags estén en el grupo (activos y sin repetir).
    /// </summary>
    private Task<LecturaGrupoMedidorResult> LeerGrupoAsync(
        ConexionMedidorRequest request,
        GrupoLectura grupo,
        IReadOnlyList<string>? tagsQueDebenExistir) =>
        LeerPuntosAsync(
            request,
            (int)grupo,
            idGEs: null,
            tag: null,
            grupo.Descripcion(),
            tagsQueDebenExistir,
            puntoUnico: false,
            incluirTipoDato: false,
            (medidor, puntos) => _comsClient.ConectarYSolicitarGrupoAsync(medidor, puntos, grupo));

    /// <summary>
    /// Flujo común de las lecturas con lista de puntos: carga de PuntosIO los puntos activos (Edo = 1) que cumplen
    /// los filtros que se den (<paramref name="idGF"/>, <paramref name="idGEs"/> y <paramref name="tag"/>), ordenados por
    /// DirCCEC; los valida, los convierte al DTO de la DLL y ejecuta <paramref name="solicitar"/> (Conectar y el Sol* que toque).
    /// Si <paramref name="puntoUnico"/> es true, debe haber exactamente un punto activo. Si <paramref name="incluirTipoDato"/>
    /// es true, cada punto del resultado lleva su TipoDato de PuntosIO.
    /// </summary>
    private async Task<LecturaGrupoMedidorResult> LeerPuntosAsync(
        ConexionMedidorRequest request,
        int? idGF,
        IReadOnlyList<int>? idGEs,
        string? tag,
        string descripcion,
        IReadOnlyList<string>? tagsQueDebenExistir,
        bool puntoUnico,
        bool incluirTipoDato,
        Func<MedidorComs, List<PuntoIODtoComs>, Task<(bool Conectado, bool LecturaExitosa)>> solicitar)
    {
        if (idGF is null && tag is null)
            throw new ArgumentException("Se necesita IdGF o Tag para seleccionar los puntos de PuntosIO.");

        var (idMedidor, medidorComs) = await ObtenerMedidorComsAsync(request.IdMedidor);

        // Texto del filtro para mensajes y logs, por ejemplo "IdGF = 4 e IdGE = 8 o 9" o "Tag = FIRMWARE".
        var condiciones = new List<string>();
        if (idGF is not null)
            condiciones.Add($"IdGF = {idGF}");
        if (idGEs is not null)
            condiciones.Add($"IdGE = {string.Join(" o ", idGEs)}");
        if (tag is not null)
            condiciones.Add($"Tag = {tag}");
        var filtroTexto = string.Join(" e ", condiciones);

        _logger.LogInformation(
            "Buscando puntos de {Grupo} en PuntosIO: IdMedidor={IdMedidor}, Filtro={Filtro}",
            descripcion,
            idMedidor,
            filtroTexto);

        // Solo se piden los puntos activos (Edo = 1) que cumplen los filtros indicados.
        var consulta = _db.PuntosIO
            .AsNoTracking()
            .Where(punto => punto.Edo);
        if (idGF is not null)
            consulta = consulta.Where(punto => punto.IdGF == idGF);
        if (idGEs is not null)
            consulta = consulta.Where(punto => idGEs.Contains(punto.IdGE));
        if (tag is not null)
            consulta = consulta.Where(punto => punto.Tag == tag);

        var puntosBd = await consulta
            .OrderBy(punto => punto.DirCCEC)
            .Select(punto => new
            {
                punto.IdPunto,
                punto.IdGF,
                punto.IdGE,
                punto.Tag,
                punto.Descripcion,
                punto.TipoDato,
                punto.DirCCEC,
                punto.DirMB
            })
            .ToListAsync();

        if (puntosBd.Count == 0)
        {
            _logger.LogWarning(
                "No hay puntos PuntosIO activos con {Filtro} ({Grupo}); no se llamará a la DLL. IdMedidor={IdMedidor}",
                filtroTexto,
                descripcion,
                idMedidor);
            throw new InvalidOperationException($"No hay puntos activos configurados con {filtroTexto} para solicitar {descripcion}.");
        }

        if (puntoUnico && puntosBd.Count > 1)
        {
            _logger.LogWarning(
                "Hay más de un punto activo para {Grupo}, que se lee con un solo punto; no se llamará a la DLL. IdMedidor={IdMedidor}, Filtro={Filtro}, Tags={Tags}",
                descripcion,
                idMedidor,
                filtroTexto,
                string.Join(",", puntosBd.Select(punto => punto.Tag)));
            throw new InvalidOperationException(
                $"La lectura de {descripcion} usa un solo punto, pero hay {puntosBd.Count} puntos activos con {filtroTexto}: " +
                $"{string.Join(", ", puntosBd.Select(punto => punto.Tag.Trim()))}.");
        }

        if (tagsQueDebenExistir is not null)
        {
            var faltantes = tagsQueDebenExistir
                .Where(tagRequerido => !puntosBd.Any(punto => string.Equals(punto.Tag.Trim(), tagRequerido, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            var repetidos = puntosBd
                .Where(punto => tagsQueDebenExistir.Contains(punto.Tag.Trim(), StringComparer.OrdinalIgnoreCase))
                .GroupBy(punto => punto.Tag.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (faltantes.Count > 0 || repetidos.Count > 0)
            {
                _logger.LogWarning(
                    "Puntos de {Grupo} incompletos para la lectura; no se llamará a la DLL. IdMedidor={IdMedidor}, Filtro={Filtro}, Faltantes={Faltantes}, Repetidos={Repetidos}",
                    descripcion,
                    idMedidor,
                    filtroTexto,
                    string.Join(",", faltantes),
                    string.Join(",", repetidos));

                var problemas = new List<string>();
                if (faltantes.Count > 0)
                    problemas.Add($"faltan o están inactivos: {string.Join(", ", faltantes)}");
                if (repetidos.Count > 0)
                    problemas.Add($"están repetidos: {string.Join(", ", repetidos)}");

                throw new InvalidOperationException(
                    $"Los puntos con {filtroTexto} necesarios para la lectura no están bien configurados en PuntosIO ({string.Join("; ", problemas)}).");
            }
        }

        var puntosInvalidos = puntosBd
            .Where(punto => punto.DirCCEC is < 0 or > ushort.MaxValue
                || punto.DirMB is < 0 or > ushort.MaxValue)
            .ToList();

        if (puntosInvalidos.Count > 0)
        {
            _logger.LogError(
                "Hay puntos de {Grupo} con direcciones fuera del rango ushort de la DLL. IdMedidor={IdMedidor}, Filtro={Filtro}, IdPuntos={IdPuntos}",
                descripcion,
                idMedidor,
                filtroTexto,
                string.Join(",", puntosInvalidos.Select(punto => punto.IdPunto)));
            throw new InvalidOperationException($"Uno o más puntos con {filtroTexto} tienen direcciones fuera del rango que admite la DLL.");
        }

        var puntosDll = puntosBd
            .Select(punto => new PuntoIODtoComs
            {
                Tag = punto.Tag,
                DirComsCEC = (ushort)punto.DirCCEC,
                DirModbus = (ushort)punto.DirMB
            })
            .ToList();

        _logger.LogInformation(
            "Se cargarán puntos de {Grupo} desde PuntosIO: IdMedidor={IdMedidor}, CantidadPuntos={CantidadPuntos}, Filtro={Filtro}, UsarRF={UsarRF}",
            descripcion,
            idMedidor,
            puntosDll.Count,
            filtroTexto,
            _comsClient.UsarRF);

        var cronometro = Stopwatch.StartNew();
        var (conectado, lecturaExitosa) = await solicitar(medidorComs, puntosDll);
        cronometro.Stop();

        var puntosResultado = puntosBd
            .Select((punto, indice) => new LecturaPuntoResult
            {
                IdGE = punto.IdGE,
                Tag = punto.Tag,
                Descripcion = punto.Descripcion,
                TipoDato = incluirTipoDato ? punto.TipoDato.Trim() : null,
                Valor = puntosDll[indice].Valor
            })
            .ToList();

        _logger.LogInformation(
            "Terminó la solicitud de {Grupo}: IdMedidor={IdMedidor}, Filtro={Filtro}, Conectado={Conectado}, LecturaExitosa={LecturaExitosa}, CantidadPuntos={CantidadPuntos}, DuracionMs={DuracionMs}",
            descripcion,
            idMedidor,
            filtroTexto,
            conectado,
            lecturaExitosa,
            puntosResultado.Count,
            cronometro.ElapsedMilliseconds);

        return new LecturaGrupoMedidorResult
        {
            IdMedidor = idMedidor,
            // Si se buscó por Tag, el IdGF es el del punto encontrado.
            IdGF = idGF ?? puntosBd[0].IdGF,
            Conectado = conectado,
            LecturaExitosa = lecturaExitosa,
            Mensaje = !conectado
                ? "No se pudo conectar con el medidor."
                : lecturaExitosa
                    ? $"Se solicitaron los puntos de {descripcion}."
                    : $"El medidor conectó, pero no se confirmó la lectura de {descripcion}.",
            Puntos = puntosResultado
        };
    }

    /// <summary>
    /// Obtiene de PuntosIO solo los puntos de armónicos (IdGF = 6) que pidió el front: activos, de la variable indicada
    /// (Tag ARM_V* para "V" o ARM_I* para "I") y con IdGE en las fases indicadas (1 = A, 2 = B, 3 = C).
    /// Envía cada uno a la DLL como PuntoIODto, con su IdGE como fase, en una sola conexión.
    /// Si alguna fase pedida no tiene punto activo, no se llama a la DLL.
    /// </summary>
    public async Task<LecturaArmonicosResult> SolicitarArmonicosAsync(SolicitudArmonicosRequest request)
    {
        var (idMedidor, medidorComs) = await ObtenerMedidorComsAsync(request.IdMedidor);

        var prefijoTag = $"ARM_{request.Variable}";
        var fases = request.Fases.Distinct().ToList();

        _logger.LogInformation(
            "Buscando puntos de armónicos en PuntosIO: IdMedidor={IdMedidor}, IdGF={IdGF}, Variable={Variable}, Fases={Fases}",
            idMedidor,
            IdGFArmonicos,
            request.Variable,
            string.Join(",", fases));

        var puntosBd = await _db.PuntosIO
            .AsNoTracking()
            .Where(punto => punto.IdGF == IdGFArmonicos
                && punto.Edo
                && fases.Contains(punto.IdGE)
                && punto.Tag.StartsWith(prefijoTag))
            .OrderBy(punto => punto.IdGE)
            .ThenBy(punto => punto.Tag)
            .Select(punto => new
            {
                punto.IdPunto,
                punto.Tag,
                punto.Descripcion,
                punto.IdGE,
                punto.DirCCEC,
                punto.DirMB
            })
            .ToListAsync();

        var fasesSinPunto = fases
            .Where(fase => puntosBd.All(punto => punto.IdGE != fase))
            .OrderBy(fase => fase)
            .ToList();
        if (fasesSinPunto.Count > 0)
        {
            _logger.LogWarning(
                "Faltan puntos de armónicos activos para algunas fases; no se llamará a la DLL. IdMedidor={IdMedidor}, Variable={Variable}, FasesSinPunto={FasesSinPunto}",
                idMedidor,
                request.Variable,
                string.Join(",", fasesSinPunto));
            throw new InvalidOperationException(
                $"No hay punto activo de armónicos ({prefijoTag}*, IdGF = {IdGFArmonicos}) para la(s) fase(s): " +
                $"{string.Join(", ", fasesSinPunto.Select(fase => $"{LetraFase(fase)} (IdGE = {fase})"))}.");
        }

        var puntosInvalidos = puntosBd
            .Where(punto => punto.DirCCEC is < 0 or > ushort.MaxValue
                || punto.DirMB is < 0 or > ushort.MaxValue)
            .ToList();
        if (puntosInvalidos.Count > 0)
        {
            _logger.LogError(
                "Hay puntos de armónicos con direcciones fuera del rango ushort de la DLL. IdMedidor={IdMedidor}, IdPuntos={IdPuntos}",
                idMedidor,
                string.Join(",", puntosInvalidos.Select(punto => punto.IdPunto)));
            throw new InvalidOperationException($"Uno o más puntos con IdGF = {IdGFArmonicos} tienen direcciones fuera del rango que admite la DLL.");
        }

        _logger.LogInformation(
            "Se solicitarán armónicos: IdMedidor={IdMedidor}, CantidadPuntos={CantidadPuntos}, Puntos={Puntos}",
            idMedidor,
            puntosBd.Count,
            string.Join(",", puntosBd.Select(punto => $"{punto.Tag}(IdGE={punto.IdGE})")));

        var puntosDll = puntosBd
            .Select(punto => (
                Fase: (ushort)punto.IdGE,
                Punto: new PuntoIODtoComs
                {
                    Tag = punto.Tag,
                    DirComsCEC = (ushort)punto.DirCCEC,
                    DirModbus = (ushort)punto.DirMB
                }))
            .ToList();

        var cronometro = Stopwatch.StartNew();
        var (conectado, valoresPorPunto) = await _comsClient.ConectarYSolicitarArmonicosAsync(medidorComs, puntosDll);
        cronometro.Stop();

        var puntosFallidos = puntosBd
            .Where((_, indice) => valoresPorPunto[indice] is null)
            .Select(punto => punto.Tag)
            .ToList();
        var lecturaExitosa = conectado && puntosFallidos.Count == 0;

        _logger.LogInformation(
            "Terminó la solicitud de armónicos: IdMedidor={IdMedidor}, Conectado={Conectado}, PuntosExitosos={PuntosExitosos}/{CantidadPuntos}, DuracionMs={DuracionMs}",
            idMedidor,
            conectado,
            puntosBd.Count - puntosFallidos.Count,
            puntosBd.Count,
            cronometro.ElapsedMilliseconds);

        var puntosResultado = puntosBd
            .Select((punto, indice) => new ArmonicosPuntoResult
            {
                IdGE = punto.IdGE,
                Tag = punto.Tag,
                Descripcion = punto.Descripcion,
                Valores = valoresPorPunto[indice] ?? Array.Empty<float>()
            })
            .ToList();

        return new LecturaArmonicosResult
        {
            Conectado = conectado,
            LecturaExitosa = lecturaExitosa,
            Mensaje = !conectado
                ? "No se pudo conectar con el medidor."
                : lecturaExitosa
                    ? $"Se solicitaron los armónicos de {puntosResultado.Count} punto(s)."
                    : $"El medidor conectó, pero no se obtuvieron los armónicos de: {string.Join(", ", puntosFallidos)}.",
            Puntos = puntosResultado
        };
    }

    /// <summary>Convierte el IdGE (1, 2 o 3) en la letra de la fase.</summary>
    private static string LetraFase(int fase) => fase switch
    {
        1 => "A",
        2 => "B",
        3 => "C",
        _ => fase.ToString()
    };

    /// <summary>Convierte el valor que escribió la DLL en double; null si no hay valor o no es un número finito.</summary>
    private static double? ConvertirADouble(object? valor)
    {
        double? numero = valor switch
        {
            null => null,
            string texto => double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null,
            IConvertible convertible => ConvertirSeguro(convertible),
            _ => null
        };
        return numero is { } n && double.IsFinite(n) ? n : null;

        static double? ConvertirSeguro(IConvertible convertible)
        {
            try { return convertible.ToDouble(CultureInfo.InvariantCulture); }
            catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) { return null; }
        }
    }

    /// <summary>
    /// Lee el medidor una vez y adapta sus direcciones al DTO de la DLL.
    /// La conexión y la sincronización reutilizan este mismo mapeo.
    /// </summary>
    private async Task<(int IdMedidor, MedidorComs Medidor)> ObtenerMedidorComsAsync(int idMedidor)
    {
        var datos = await _db.MedidoresQP
            .AsNoTracking()
            .Where(medidor => medidor.idMedidor == idMedidor)
            .Select(medidor => new
            {
                medidor.idMedidor,
                medidor.dirRed,
                medidor.dirRF
            })
            .SingleOrDefaultAsync();

        if (datos is null)
            throw new KeyNotFoundException($"No se encontró un medidor con idMedidor {idMedidor}.");

        if (datos.dirRed is < 0 or > ushort.MaxValue)
        {
            throw new InvalidOperationException(
                $"El medidor {datos.idMedidor} tiene una dirRed fuera del rango que admite la DLL.");
        }

        _logger.LogInformation(
            "Medidor seleccionado de la base de datos: IdMedidor={IdMedidor}, DirRed={DirRed}, DirRF='{DirRF}', UsarRF={UsarRF}",
            datos.idMedidor,
            datos.dirRed,
            datos.dirRF,
            _comsClient.UsarRF);

        // Se pasan los valores de la base de datos; la DLL decide si utiliza DirRF.
        var medidorComs = new MedidorComs
        {
            DirRed = (ushort)datos.dirRed,
            DirRF = datos.dirRF
        };

        return (datos.idMedidor, medidorComs);
    }
}

/*
 * Igual y le robo un beso a tu boca
 * Y dejas de creer que soy poca cosa
 * Igual y te explico
 * Igual y no entiendes que te necesito
 * 
 * Igual y te abrazo con mucha ternura
 * Y hago desaparecer toditas tus dudas
 * Igual y he fallado
 * Pero dime quién no se ha equivocado
 * 
 * Igual y de plano ya no quieres verme
 * Pero déjame besar de nuevo tu frente
 * Igual y te pido volverte a mirar
 * El próximo viernes
 */