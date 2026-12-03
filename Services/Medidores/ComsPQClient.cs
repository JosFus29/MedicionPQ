using MedicionPQ.Modelos.Medidores;
using ComsProtocoloConfig = ComsPQLibrary.Modelos.ProtocoloConfig;
using ParametroComs = ComsPQLibrary.Modelos.ParamT;
using MedidorComs = ComsPQLibrary.Modelos.MedidorPQ;
using PuntoIODtoComs = ComsPQLibrary.Modelos.PuntoIODto;
using ServicioComs = ComsPQLibrary.ComsPQServicio.ComsPQService;

namespace MedicionPQ.Services.Medidores;

/// <summary>
/// Mantiene una instancia de ComsPQService para reutilizar el transporte serial entre solicitudes.
/// La DLL abre y opera el puerto; esta clase solo le pasa configuración y medidores.
/// </summary>
/// <remarks>
/// <para><b>Configuración en vivo.</b> ProtocoloConfig.json y TransporteConfig.json se pueden cambiar sin reiniciar la API,
/// con PUT /api/ConfiguracionComs/... o editando los archivos. Cada operación con el medidor (Conectar, Sincronizar
/// y las solicitudes Sol*) obtiene primero el turno exclusivo del puerto y, ya dentro de él, llama a
/// <see cref="AplicarConfiguracionSiCambio"/>: relee los dos archivos y, si su contenido es distinto del que tiene
/// aplicado la DLL, se lo aplica antes de hablar con el medidor. Por estar dentro del turno, nunca cambia el puerto
/// a la mitad de una lectura.</para>
/// <para>Cómo se aplica (comportamiento revisado en el código decompilado de ComsPQLibrary):</para>
/// <list type="bullet">
/// <item><description>Cambió ProtocoloConfig: <c>CambiarProtocolo(cfg, parametros)</c>. La DLL finaliza el protocolo
/// anterior (cierra el COM y detiene sus tareas) y crea transporte y protocolo nuevos con los dos archivos.</description></item>
/// <item><description>Solo cambió SerialParams: <c>ActParamsTransporte(parametros)</c>. La DLL cierra el COM, aplica los
/// parámetros y lo vuelve a abrir.</description></item>
/// <item><description>Solo cambió EthernetParams: no se llama a la DLL, porque hoy solo se usa transporte serial.</description></item>
/// </list>
/// <para>Si un archivo no se puede leer o no es válido, no se toca la DLL y se lanza
/// <see cref="ConfiguracionComsException"/> (503 en los controladores). Si la DLL lanza una excepción al aplicar,
/// tampoco se marca como aplicada, así que la siguiente operación lo vuelve a intentar.
/// Ojo: la DLL atrapa los errores al abrir el COM (por ejemplo, un COM que no existe) y solo los publica por
/// ErrorComsEvent; esos errores aparecen en el log y la operación termina con Conectar = false.</para>
/// </remarks>
public sealed class ComsPQClient
{
    private readonly ServicioComs _servicioComs;
    private readonly JsonStore _jsonStore;
    private readonly ILogger<ComsPQClient> _logger;
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    /// <summary>
    /// Tiempo máximo que una solicitud espera a que se libere el puerto. Si otra operación lo ocupa más tiempo,
    /// se lanza <see cref="PuertoOcupadoException"/> en lugar de acumular peticiones indefinidamente.
    /// </summary>
    private static readonly TimeSpan EsperaMaximaPuerto = TimeSpan.FromSeconds(30);

    // Huellas (JSON serializado) de la configuración que tiene aplicada la DLL. Se comparan con las de los
    // archivos para saber si cambiaron. Solo se leen y escriben dentro del turno del puerto (_semaforo).
    private string _huellaProtocolo;
    private string _huellaSerial;
    private string _huellaEthernet;

    /// <summary>
    /// Indica si la configuración aplicada a la DLL activa el envío por radiofrecuencia.
    /// Se actualiza cuando se aplica un ProtocoloConfig.json nuevo; hoy solo se usa en los logs.
    /// </summary>
    public bool UsarRF { get; private set; }

    /// <summary>
    /// Construye una sola instancia de comunicación con la configuración de los JSON.
    /// Si los archivos no son válidos, la API no arranca.
    /// </summary>
    public ComsPQClient(JsonStore jsonStore, ILogger<ComsPQClient> logger)
    {
        _jsonStore = jsonStore;
        _logger = logger;

        // CargarProtocolo/CargarTransporte validan los modelos; entre otras reglas, TipoTransporte debe ser 1 (serial).
        var protocolo = jsonStore.CargarProtocolo();
        var transporte = jsonStore.CargarTransporte();

        UsarRF = protocolo.UsarRF;

        _logger.LogInformation(
            "Creando cliente serial: COM={COM}, BaudRate={BaudRate}, Parity={Parity}, DataBits={DataBits}, StopBits={StopBits}, Timeout={Timeout}, Protocolo={IdProtocolo}, DataPacker={DataPacker}, UsarRF={UsarRF}, TimeoutRx={TimeoutRx}",
            transporte.SerialParams.COM,
            transporte.SerialParams.BaudRate,
            transporte.SerialParams.Paridad,
            transporte.SerialParams.BitsDatos,
            transporte.SerialParams.BitsParo,
            transporte.SerialParams.Timeout,
            protocolo.Id,
            protocolo.DataPacker,
            UsarRF,
            protocolo.TimeoutRx);

        // La DLL configura y abre el transporte al construir ComsPQService.
        // Capturamos excepciones que puedan escapar durante esa inicialización.
        try
        {
            _servicioComs = new ServicioComs(CrearProtocoloDll(protocolo), CrearParametrosSerial(transporte.SerialParams));
        }
        catch (Exception ex)
        {
            _logger.LogCritical(
                ex,
                "La DLL lanzó una excepción al crear ComsPQService. COM={COM}, UsarRF={UsarRF}",
                transporte.SerialParams.COM,
                UsarRF);
            throw;
        }

        _huellaProtocolo = Huella(protocolo);
        _huellaSerial = Huella(transporte.SerialParams);
        _huellaEthernet = Huella(transporte.EthernetParams);

        // Los eventos permiten registrar excepciones que la DLL captura internamente.
        // Son eventos de ComsPQService: siguen enganchados aunque CambiarProtocolo recree el protocolo interno.
        _servicioComs.ErrorComsEvent += RegistrarErrorComs;
        _servicioComs.TramasTxRxEvent += trama =>
            _logger.LogInformation("Trama de comunicación: {Trama}", trama);
    }

    /// <summary>Convierte el modelo de ProtocoloConfig.json al ProtocoloConfig de la DLL.</summary>
    private static ComsProtocoloConfig CrearProtocoloDll(ProtocoloConfig protocolo) => new()
    {
        Id = protocolo.Id,
        TipoTransporte = protocolo.TipoTransporte,
        DataPacker = protocolo.DataPacker,
        UsarRF = protocolo.UsarRF,
        PubTramasRxTx = protocolo.PubTramasRxTx,
        TimeoutRx = protocolo.TimeoutRx
    };

    /// <summary>
    /// Convierte SerialParams a los ParamT que entiende el transporte serial de la DLL.
    /// Los nombres (COM, BaudRate, Parity, DataBits, StopBits, Timeout) son los que busca TSerial.ActParametros.
    /// </summary>
    private static ParametroComs[] CrearParametrosSerial(SerialParams serial) =>
    [
        new ParametroComs { Name = "COM", Valor = serial.COM },
        new ParametroComs { Name = "BaudRate", Valor = serial.BaudRate },
        new ParametroComs { Name = "Parity", Valor = serial.Paridad },
        new ParametroComs { Name = "DataBits", Valor = serial.BitsDatos },
        new ParametroComs { Name = "StopBits", Valor = serial.BitsParo },
        new ParametroComs { Name = "Timeout", Valor = serial.Timeout }
    ];

    /// <summary>Representación comparable de una configuración: su JSON (las propiedades salen siempre en el mismo orden).</summary>
    private static string Huella<T>(T configuracion) => System.Text.Json.JsonSerializer.Serialize(configuracion);

    /// <summary>
    /// Relee ProtocoloConfig.json y TransporteConfig.json y, si cambiaron respecto a lo que tiene la DLL,
    /// se lo aplica. Debe llamarse solo con el turno del puerto tomado (ver <see cref="EsperarTurnoAsync"/>).
    /// </summary>
    /// <exception cref="ConfiguracionComsException">
    /// Si un archivo no se puede leer, no es válido o la DLL lanza una excepción al aplicarlo.
    /// </exception>
    private void AplicarConfiguracionSiCambio(string operacion)
    {
        ProtocoloConfig protocolo;
        TransporteConfig transporte;
        try
        {
            protocolo = _jsonStore.CargarProtocolo();
            transporte = _jsonStore.CargarTransporte();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // IOException incluye FileNotFoundException y el archivo bloqueado por otro programa.
            _logger.LogError(
                ex,
                "No se pudo leer la configuración de comunicación antes de {Operacion}; no se habló con el medidor.",
                operacion);
            throw new ConfiguracionComsException(
                $"La configuración de comunicación no es válida; corrígela antes de volver a intentar. {ex.Message}", ex);
        }

        var huellaProtocolo = Huella(protocolo);
        var huellaSerial = Huella(transporte.SerialParams);
        var huellaEthernet = Huella(transporte.EthernetParams);

        var cambioProtocolo = huellaProtocolo != _huellaProtocolo;
        var cambioSerial = huellaSerial != _huellaSerial;
        var cambioEthernet = huellaEthernet != _huellaEthernet;

        if (!cambioProtocolo && !cambioSerial && !cambioEthernet)
            return;

        _logger.LogInformation(
            "Cambió la configuración de comunicación; se aplicará antes de {Operacion}. CambioProtocolo={CambioProtocolo}, CambioSerial={CambioSerial}, CambioEthernet={CambioEthernet}, Protocolo={Protocolo}, Serial={Serial}",
            operacion,
            cambioProtocolo,
            cambioSerial,
            cambioEthernet,
            huellaProtocolo,
            huellaSerial);

        try
        {
            if (cambioProtocolo)
            {
                // Recrea protocolo y transporte; incluye los SerialParams actuales aunque no hayan cambiado.
                _servicioComs.CambiarProtocolo(CrearProtocoloDll(protocolo), CrearParametrosSerial(transporte.SerialParams));
            }
            else if (cambioSerial)
            {
                // Solo reconfigura el puerto: la DLL lo cierra, aplica los parámetros y lo vuelve a abrir.
                _servicioComs.ActParamsTransporte(CrearParametrosSerial(transporte.SerialParams));
            }
            else
            {
                _logger.LogInformation(
                    "Solo cambió EthernetParams; no se envía a la DLL mientras TipoTransporte = 1 (serial).");
            }
        }
        catch (Exception ex)
        {
            // Las huellas no se actualizan: la siguiente operación vuelve a intentar aplicar la configuración.
            _logger.LogError(
                ex,
                "La DLL lanzó una excepción al aplicar la configuración nueva antes de {Operacion}.",
                operacion);
            throw new ConfiguracionComsException(
                "La DLL no pudo aplicar la nueva configuración de comunicación; revisa el log y los valores guardados.", ex);
        }

        _huellaProtocolo = huellaProtocolo;
        _huellaSerial = huellaSerial;
        _huellaEthernet = huellaEthernet;
        UsarRF = protocolo.UsarRF;

        _logger.LogInformation("Configuración de comunicación aplicada a la DLL antes de {Operacion}.", operacion);
    }

    /// <summary>Registra las excepciones que ComsPQLibrary publica mediante ErrorComsEvent.</summary>
    private void RegistrarErrorComs(Exception ex, string origen)
    {
        _logger.LogError(
            ex,
            "ComsPQLibrary reportó un error. Origen={Origen}, TipoExcepcion={TipoExcepcion}, HResult={HResult}, Mensaje={Mensaje}",
            origen,
            ex.GetType().FullName,
            ex.HResult,
            ex.Message);
    }

    /// <summary>
    /// Espera el turno exclusivo del puerto como máximo <see cref="EsperaMaximaPuerto"/> y, ya con el turno,
    /// aplica la configuración JSON si cambió (<see cref="AplicarConfiguracionSiCambio"/>).
    /// Si no obtiene el turno, lanza <see cref="PuertoOcupadoException"/>. Si la configuración falla, libera el turno
    /// y lanza <see cref="ConfiguracionComsException"/>. Si termina sin excepción, quien llamó debe liberar el semáforo.
    /// </summary>
    private async Task EsperarTurnoAsync(string operacion, MedidorComs medidor)
    {
        _logger.LogDebug(
            "Esperando turno del puerto para {Operacion}. DirRed={DirRed}, DirRF={DirRF}",
            operacion,
            medidor.DirRed,
            medidor.DirRF);

        if (!await _semaforo.WaitAsync(EsperaMaximaPuerto))
        {
            _logger.LogWarning(
                "No se obtuvo el turno del puerto para {Operacion} después de {EsperaSegundos} s. DirRed={DirRed}",
                operacion,
                EsperaMaximaPuerto.TotalSeconds,
                medidor.DirRed);
            throw new PuertoOcupadoException(EsperaMaximaPuerto);
        }

        try
        {
            AplicarConfiguracionSiCambio(operacion);
        }
        catch
        {
            // Quien llamó todavía no entra a su try/finally, así que aquí se devuelve el turno.
            _semaforo.Release();
            throw;
        }
    }

    /// <summary>
    /// Solicita a la DLL conectar con un medidor. Evita llamadas concurrentes al puerto serial.
    /// Devuelve false si la DLL no conectó o lanzó una excepción (ya registrada en el log).
    /// </summary>
    public async Task<bool> ConectarAsync(MedidorComs medidor)
    {
        await EsperarTurnoAsync("Conectar", medidor);
        try
        {
            return await ConectarConLaDllAsync(medidor);
        }
        catch (Exception)
        {
            // ConectarConLaDllAsync ya registra la excepción de la DLL.
            return false;
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>
    /// Ejecuta Conectar y luego Sincronizar en una sola sección exclusiva del puerto.
    /// Esta operación es distinta de ConectarAsync: la sincronización solo se intenta
    /// después de que la DLL confirme la conexión.
    /// </summary>
    public async Task<SincronizacionMedidorResult> ConectarYSincronizarAsync(
        MedidorComs medidor,
        PuntoIODtoComs puntoSincronizar)
    {
        await EsperarTurnoAsync("Conectar y sincronizar", medidor);
        try
        {
            bool conectado;
            try
            {
                conectado = await ConectarConLaDllAsync(medidor);
            }
            catch (Exception)
            {
                // ConectarConLaDllAsync ya registra la excepción de la DLL.

                return new SincronizacionMedidorResult
                {
                    Conectado = false,
                    Sincronizado = false,
                    Mensaje = "La DLL lanzó una excepción durante la conexión."
                };
            }

            if (!conectado)
            {
                _logger.LogWarning(
                    "Se omite Sincronizar porque ComsPQService.Conectar devolvió false. DirRed={DirRed}",
                    medidor.DirRed);

                return new SincronizacionMedidorResult
                {
                    Conectado = false,
                    Sincronizado = false,
                    Mensaje = "No se pudo conectar con el medidor; no se intentó sincronizar."
                };
            }

            _logger.LogInformation(
                "Llamando a ComsPQService.Sincronizar. DirRed={DirRed}, PuntoTag={PuntoTag}, DirComsCEC={DirComsCEC}",
                medidor.DirRed,
                puntoSincronizar.Tag,
                puntoSincronizar.DirComsCEC);

            try
            {
                var sincronizado = await _servicioComs.Sincronizar(medidor, puntoSincronizar);
                if (!sincronizado)
                {
                    _logger.LogWarning(
                        "ComsPQService.Sincronizar devolvió false. DirRed={DirRed}, PuntoTag={PuntoTag}, DirComsCEC={DirComsCEC}",
                        medidor.DirRed,
                        puntoSincronizar.Tag,
                        puntoSincronizar.DirComsCEC);
                }
                else
                {
                    _logger.LogInformation(
                        "Sincronización confirmada por la DLL. DirRed={DirRed}, PuntoTag={PuntoTag}",
                        medidor.DirRed,
                        puntoSincronizar.Tag);
                }

                return new SincronizacionMedidorResult
                {
                    Conectado = true,
                    Sincronizado = sincronizado,
                    Mensaje = sincronizado
                        ? "Conexión y sincronización establecidas."
                        : "El medidor conectó, pero la DLL no confirmó la sincronización."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "ComsPQLibrary lanzó una excepción durante Sincronizar. DirRed={DirRed}, PuntoTag={PuntoTag}, DirComsCEC={DirComsCEC}",
                    medidor.DirRed,
                    puntoSincronizar.Tag,
                    puntoSincronizar.DirComsCEC);

                return new SincronizacionMedidorResult
                {
                    Conectado = true,
                    Sincronizado = false,
                    Mensaje = "El medidor conectó, pero la DLL lanzó una excepción durante la sincronización."
                };
            }
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>
    /// Conecta con el medidor y solicita los puntos de un grupo dentro del mismo turno exclusivo del puerto.
    /// El método de la DLL depende del grupo (ver <see cref="SolicitarALaDll"/>).
    /// </summary>
    public Task<(bool Conectado, bool LecturaExitosa)> ConectarYSolicitarGrupoAsync(
        MedidorComs medidor,
        List<PuntoIODtoComs> puntos,
        GrupoLectura grupo) =>
        ConectarYSolicitarAsync(
            medidor,
            puntos,
            grupo.Descripcion(),
            NombreMetodoDll(grupo),
            () => SolicitarALaDll(grupo, medidor, puntos));

    /// <summary>
    /// Conecta con el medidor y solicita los puntos de una sección de puntos de ajuste dentro del mismo turno
    /// exclusivo del puerto. El método de la DLL depende de la sección (ver <see cref="SolicitarPuntosAjusteALaDll"/>);
    /// para FechaHora y Firmware la DLL recibe un solo punto, así que <paramref name="puntos"/> debe tener exactamente uno.
    /// </summary>
    public Task<(bool Conectado, bool LecturaExitosa)> ConectarYSolicitarPuntosAjusteAsync(
        MedidorComs medidor,
        List<PuntoIODtoComs> puntos,
        SeccionPuntosAjuste seccion)
    {
        if (seccion.EsPuntoUnico() && puntos.Count != 1)
        {
            throw new ArgumentException(
                $"La lectura de {seccion.Descripcion()} recibe exactamente un punto; se recibieron {puntos.Count}.",
                nameof(puntos));
        }

        return ConectarYSolicitarAsync(
            medidor,
            puntos,
            seccion.Descripcion(),
            NombreMetodoDll(seccion),
            () => SolicitarPuntosAjusteALaDll(seccion, medidor, puntos));
    }

    /// <summary>
    /// Flujo común de las lecturas con lista de puntos: toma el turno del puerto, conecta y, solo si la DLL confirma
    /// la conexión, ejecuta <paramref name="solicitar"/> (la llamada Sol* que corresponda). La DLL escribe cada lectura
    /// en PuntoIODto.Valor. Las excepciones de la DLL se registran y se devuelven como false.
    /// </summary>
    private async Task<(bool Conectado, bool LecturaExitosa)> ConectarYSolicitarAsync(
        MedidorComs medidor,
        List<PuntoIODtoComs> puntos,
        string descripcion,
        string metodoDll,
        Func<Task<bool>> solicitar)
    {
        _logger.LogInformation(
            "Iniciando conexión y solicitud de {Grupo}: DirRed={DirRed}, CantidadPuntos={CantidadPuntos}, MetodoDll={MetodoDll}, UsarRF={UsarRF}",
            descripcion,
            medidor.DirRed,
            puntos.Count,
            metodoDll,
            UsarRF);

        await EsperarTurnoAsync($"Conectar y {metodoDll}", medidor);
        try
        {
            bool conectado;
            try
            {
                conectado = await ConectarConLaDllAsync(medidor);
            }
            catch (Exception)
            {
                // ConectarConLaDllAsync ya registra la excepción de la DLL.
                return (false, false);
            }

            if (!conectado)
            {
                _logger.LogWarning(
                    "No se llamará {MetodoDll} porque Conectar devolvió false. DirRed={DirRed}",
                    metodoDll,
                    medidor.DirRed);
                return (false, false);
            }

            try
            {
                var lecturaExitosa = await solicitar();
                if (lecturaExitosa)
                {
                    _logger.LogInformation(
                        "La DLL confirmó {MetodoDll}. DirRed={DirRed}, CantidadPuntos={CantidadPuntos}",
                        metodoDll,
                        medidor.DirRed,
                        puntos.Count);
                }
                else
                {
                    _logger.LogWarning(
                        "ComsPQService.{MetodoDll} devolvió false. DirRed={DirRed}, CantidadPuntos={CantidadPuntos}",
                        metodoDll,
                        medidor.DirRed,
                        puntos.Count);
                }

                return (true, lecturaExitosa);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "ComsPQLibrary lanzó una excepción durante {MetodoDll}. DirRed={DirRed}, CantidadPuntos={CantidadPuntos}",
                    metodoDll,
                    medidor.DirRed,
                    puntos.Count);
                return (true, false);
            }
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>
    /// Conecta con el medidor y, en el mismo turno exclusivo del puerto, llama a SolArmonicos una vez por punto (con su fase).
    /// A diferencia de los grupos, SolArmonicos recibe un solo punto y la fase, y devuelve los valores como float[].
    /// Si un punto falla se registra y se continúa con los demás; su posición en el resultado queda en null.
    /// </summary>
    /// <returns>Si conectó y, en el mismo orden que <paramref name="fases"/>, los valores de cada punto (null si falló).</returns>
    public async Task<(bool Conectado, IReadOnlyList<float[]?> ValoresPorFase)> ConectarYSolicitarArmonicosAsync(
        MedidorComs medidor,
        IReadOnlyList<(ushort Fase, PuntoIODtoComs Punto)> fases)
    {
        var sinLecturas = fases.Select(_ => (float[]?)null).ToList();

        _logger.LogInformation(
            "Iniciando conexión y solicitud de armónicos: DirRed={DirRed}, CantidadPuntos={CantidadPuntos}, UsarRF={UsarRF}",
            medidor.DirRed,
            fases.Count,
            UsarRF);

        await EsperarTurnoAsync($"Conectar y {nameof(ServicioComs.SolArmonicos)}", medidor);
        try
        {
            bool conectado;
            try
            {
                conectado = await ConectarConLaDllAsync(medidor);
            }
            catch (Exception)
            {
                // ConectarConLaDllAsync ya registra la excepción de la DLL.
                return (false, sinLecturas);
            }

            if (!conectado)
            {
                _logger.LogWarning(
                    "No se llamará SolArmonicos porque Conectar devolvió false. DirRed={DirRed}",
                    medidor.DirRed);
                return (false, sinLecturas);
            }

            var valoresPorFase = new List<float[]?>(fases.Count);
            foreach (var (fase, punto) in fases)
            {
                _logger.LogInformation(
                    "Llamando a ComsPQService.SolArmonicos. DirRed={DirRed}, Fase={Fase}, PuntoTag={PuntoTag}, DirComsCEC={DirComsCEC}",
                    medidor.DirRed,
                    fase,
                    punto.Tag,
                    punto.DirComsCEC);

                try
                {
                    var valores = await _servicioComs.SolArmonicos(medidor, fase, punto);
                    if (valores is null || valores.Length == 0)
                    {
                        _logger.LogWarning(
                            "ComsPQService.SolArmonicos no devolvió valores. DirRed={DirRed}, Fase={Fase}, PuntoTag={PuntoTag}",
                            medidor.DirRed,
                            fase,
                            punto.Tag);
                        valoresPorFase.Add(null);
                    }
                    else
                    {
                        _logger.LogInformation(
                            "La DLL devolvió armónicos. DirRed={DirRed}, Fase={Fase}, PuntoTag={PuntoTag}, CantidadValores={CantidadValores}",
                            medidor.DirRed,
                            fase,
                            punto.Tag,
                            valores.Length);
                        valoresPorFase.Add(valores);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "ComsPQLibrary lanzó una excepción durante SolArmonicos. DirRed={DirRed}, Fase={Fase}, PuntoTag={PuntoTag}, DirComsCEC={DirComsCEC}",
                        medidor.DirRed,
                        fase,
                        punto.Tag,
                        punto.DirComsCEC);
                    valoresPorFase.Add(null);
                }
            }

            return (true, valoresPorFase);
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>Llama al método de la DLL que lee el grupo; la DLL escribe cada lectura en PuntoIODto.Valor.</summary>
    private Task<bool> SolicitarALaDll(GrupoLectura grupo, MedidorComs medidor, List<PuntoIODtoComs> puntos) => grupo switch
    {
        GrupoLectura.Instantaneos => _servicioComs.SolInstT(medidor, puntos),
        GrupoLectura.Variables5Min => _servicioComs.SolUV5M(medidor, puntos),
        GrupoLectura.Consumos => _servicioComs.SolConsumos(medidor, puntos),
        GrupoLectura.CalidadPotencia => _servicioComs.SolCalPot(medidor, puntos),
        _ => throw new ArgumentOutOfRangeException(nameof(grupo), grupo, "Grupo sin método de lectura en la DLL.")
    };

    /// <summary>Nombre del método de la DLL que corresponde al grupo, para los logs.</summary>
    private static string NombreMetodoDll(GrupoLectura grupo) => grupo switch
    {
        GrupoLectura.Instantaneos => nameof(ServicioComs.SolInstT),
        GrupoLectura.Variables5Min => nameof(ServicioComs.SolUV5M),
        GrupoLectura.Consumos => nameof(ServicioComs.SolConsumos),
        GrupoLectura.CalidadPotencia => nameof(ServicioComs.SolCalPot),
        _ => grupo.ToString()
    };

    /// <summary>
    /// Llama al método de la DLL que lee la sección de puntos de ajuste; la DLL escribe cada lectura en PuntoIODto.Valor.
    /// SolFechaHora y SolFirmware reciben un solo punto (ya validado en <see cref="ConectarYSolicitarPuntosAjusteAsync"/>).
    /// </summary>
    private Task<bool> SolicitarPuntosAjusteALaDll(
        SeccionPuntosAjuste seccion,
        MedidorComs medidor,
        List<PuntoIODtoComs> puntos) => seccion switch
    {
        SeccionPuntosAjuste.Multiplicadores => _servicioComs.SolMult(medidor, puntos),
        SeccionPuntosAjuste.LimitesAlarmas => _servicioComs.SolLimAlarms(medidor, puntos),
        SeccionPuntosAjuste.Identificadores => _servicioComs.SolIDs(medidor, puntos),
        SeccionPuntosAjuste.FechaHora => _servicioComs.SolFechaHora(medidor, puntos[0]),
        SeccionPuntosAjuste.Firmware => _servicioComs.SolFirmware(medidor, puntos[0]),
        _ => throw new ArgumentOutOfRangeException(nameof(seccion), seccion, "Sección sin método de lectura en la DLL.")
    };

    /// <summary>Nombre del método de la DLL que corresponde a la sección de puntos de ajuste, para los logs.</summary>
    private static string NombreMetodoDll(SeccionPuntosAjuste seccion) => seccion switch
    {
        SeccionPuntosAjuste.Multiplicadores => nameof(ServicioComs.SolMult),
        SeccionPuntosAjuste.LimitesAlarmas => nameof(ServicioComs.SolLimAlarms),
        SeccionPuntosAjuste.Identificadores => nameof(ServicioComs.SolIDs),
        SeccionPuntosAjuste.FechaHora => nameof(ServicioComs.SolFechaHora),
        SeccionPuntosAjuste.Firmware => nameof(ServicioComs.SolFirmware),
        _ => seccion.ToString()
    };

    /// <summary>Invoca únicamente la operación Conectar de la DLL; no sincroniza el medidor.</summary>
    private async Task<bool> ConectarConLaDllAsync(MedidorComs medidor)
    {
        _logger.LogInformation(
            "Llamando a ComsPQService.Conectar. DirRed={DirRed}, UsarRF={UsarRF}, DirRF={DirRF}",
            medidor.DirRed,
            UsarRF,
            medidor.DirRF);

        try
        {
            var conectado = await _servicioComs.Conectar(medidor);
            if (!conectado)
            {
                _logger.LogWarning(
                    "ComsPQService.Conectar terminó con false; la DLL no confirmó la conexión. DirRed={DirRed}, UsarRF={UsarRF}, DirRF={DirRF}",
                    medidor.DirRed,
                    UsarRF,
                    medidor.DirRF);
            }

            return conectado;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "ComsPQLibrary lanzó una excepción durante Conectar. DirRed={DirRed}, UsarRF={UsarRF}, DirRF={DirRF}",
                medidor.DirRed,
                UsarRF,
                medidor.DirRF);
            throw;
        }
    }
}

