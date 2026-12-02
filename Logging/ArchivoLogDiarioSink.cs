using System.Text;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Events;
using Serilog.Formatting;

namespace MedicionPQ.Logging;

/// <summary>
/// Escribe los logs en un archivo por día (<c>log-AAAAMMDD.txt</c>) sin dejarlo abierto.
/// Serilog.Sinks.File mantiene el archivo abierto para escritura mientras la API corre, y Windows
/// impide que lo abran los programas que piden acceso exclusivo de escritura (Bloc de notas, Excel, etc.).
/// Este sink abre el archivo, agrega la entrada y lo cierra, así se puede abrir en cualquier momento.
/// </summary>
/// <remarks>
/// <para><b>Un archivo por día aunque la API no se reinicie.</b> El archivo no se elige al arrancar: en cada entrada se
/// calcula el día con la hora local del evento, así que la primera entrada después de medianoche ya cae en el archivo
/// del día nuevo. Solo se crea archivo los días en que hubo alguna entrada.</para>
/// <para><b>Retención.</b> Cada vez que cambia el día (y con la primera entrada después de arrancar) se borran los
/// archivos cuya fecha, tomada del nombre, sea anterior a hoy menos <c>diasRetenidos</c>. Se cuentan días de
/// calendario, no archivos. Con <c>diasRetenidos</c> en 0 no se borra nada.</para>
/// </remarks>
public sealed class ArchivoLogDiarioSink : ILogEventSink, IDisposable
{
    /// <summary>Tamaño máximo de texto pendiente cuando el archivo no se pudo escribir; evita crecer sin límite.</summary>
    private const int MaximoCaracteresPendientes = 1_000_000;

    private const int IntentosEscritura = 3;

    private static readonly Encoding Utf8SinBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _carpeta;
    private readonly ITextFormatter _formato;
    private readonly int _diasRetenidos;
    private readonly object _candado = new();

    /// <summary>Entradas que no se pudieron escribir porque otro programa bloqueaba el archivo; se reintentan con la siguiente.</summary>
    private readonly StringBuilder _pendiente = new();
    private string? _diaActual;

    /// <summary>Configura la carpeta, el formato de cada entrada y cuántos días de logs se conservan.</summary>
    /// <param name="carpeta">Carpeta donde se escriben los archivos log-AAAAMMDD.txt.</param>
    /// <param name="formato">Formato de cada entrada.</param>
    /// <param name="diasRetenidos">Días de calendario que se conservan (contando hoy); 0 = no borrar nunca.</param>
    public ArchivoLogDiarioSink(string carpeta, ITextFormatter formato, int diasRetenidos)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(diasRetenidos);

        _carpeta = carpeta;
        _formato = formato;
        _diasRetenidos = diasRetenidos;
        Directory.CreateDirectory(_carpeta);
    }

    /// <inheritdoc/>
    public void Emit(LogEvent logEvent)
    {
        using var texto = new StringWriter();
        _formato.Format(logEvent, texto);
        var dia = logEvent.Timestamp.ToLocalTime().ToString("yyyyMMdd");

        lock (_candado)
        {
            if (_diaActual != dia)
            {
                _diaActual = dia;
                BorrarArchivosAntiguos(DateOnly.FromDateTime(logEvent.Timestamp.ToLocalTime().DateTime));
            }

            _pendiente.Append(texto.ToString());
            EscribirPendiente(Path.Combine(_carpeta, $"log-{dia}.txt"), IntentosEscritura);
        }
    }

    /// <summary>Al cerrar la API intenta escribir lo que haya quedado pendiente.</summary>
    public void Dispose()
    {
        lock (_candado)
        {
            if (_pendiente.Length > 0 && _diaActual is not null)
                EscribirPendiente(Path.Combine(_carpeta, $"log-{_diaActual}.txt"), IntentosEscritura * 3);
        }
    }

    private void EscribirPendiente(string ruta, int intentos)
    {
        var bytes = Utf8SinBom.GetBytes(_pendiente.ToString());

        for (var intento = 1; intento <= intentos; intento++)
        {
            try
            {
                // FileShare.ReadWrite | Delete: mientras escribe, otros pueden leer, escribir o borrar el archivo.
                using var flujo = new FileStream(
                    ruta,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete);
                flujo.Write(bytes, 0, bytes.Length);
                _pendiente.Clear();
                return;
            }
            catch (IOException ex) when (intento < intentos)
            {
                // Otro programa tiene el archivo abierto en este instante; se espera un momento y se reintenta.
                SelfLog.WriteLine("No se pudo escribir {0} (intento {1}): {2}", ruta, intento, ex.Message);
                Thread.Sleep(20);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SelfLog.WriteLine("No se pudo escribir {0}; se reintentará con la siguiente entrada: {1}", ruta, ex.Message);
                break;
            }
        }

        // Se conservan las entradas para el siguiente intento, descartando las más viejas si se acumulan demasiadas.
        if (_pendiente.Length > MaximoCaracteresPendientes)
            _pendiente.Remove(0, _pendiente.Length - MaximoCaracteresPendientes);
    }

    /// <summary>
    /// Borra los archivos con fecha anterior al primer día que se conserva. Con 90 días y hoy = 2026-12-02,
    /// se conservan del 2026-09-04 al 2026-12-02. Los archivos cuyo nombre no es log-AAAAMMDD.txt no se tocan.
    /// </summary>
    private void BorrarArchivosAntiguos(DateOnly hoy)
    {
        if (_diasRetenidos == 0)
            return;

        var primerDiaConservado = hoy.AddDays(-(_diasRetenidos - 1));

        try
        {
            foreach (var archivo in new DirectoryInfo(_carpeta).GetFiles("log-*.txt"))
            {
                if (FechaDelArchivo(archivo.Name) is { } fecha && fecha < primerDiaConservado)
                    archivo.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SelfLog.WriteLine("No se pudieron borrar logs antiguos: {0}", ex.Message);
        }
    }

    /// <summary>Fecha de un archivo log-AAAAMMDD.txt, o null si el nombre no tiene ese formato.</summary>
    public static DateOnly? FechaDelArchivo(string nombreArchivo) =>
        nombreArchivo.Length == "log-AAAAMMDD.txt".Length
        && nombreArchivo.StartsWith("log-", StringComparison.OrdinalIgnoreCase)
        && nombreArchivo.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
        && DateOnly.TryParseExact(nombreArchivo.AsSpan(4, 8), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var fecha)
            ? fecha
            : null;
}
