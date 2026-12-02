using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using MedicionPQ.Modelos.Medidores;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace MedicionPQ.Services.Medidores;

/// <summary>
/// Lee y escribe los archivos JSON de configuración de comunicación con los medidores
/// (ProtocoloConfig.json y TransporteConfig.json, dentro de FuenteDatos:CarpetaJson).
/// </summary>
/// <remarks>
/// <para>
/// Cada lectura va al disco: no hay caché. Así ComsPQClient detecta en cada operación con el medidor
/// si alguien cambió los archivos, ya sea con la API (PUT /api/ConfiguracionComs/...) o editándolos a mano.
/// </para>
/// <para>
/// Toda configuración se valida con las anotaciones de los modelos (también los objetos anidados)
/// tanto al leer como al guardar. Un archivo inválido nunca se aplica a la DLL.
/// </para>
/// </remarks>
public class JsonStore
{
    /// <summary>
    /// Lectura tolerante a mayúsculas/minúsculas para archivos editados a mano.
    /// La escritura conserva los nombres en PascalCase, igual que los archivos originales.
    /// </summary>
    private static readonly JsonSerializerOptions OpcionesLectura = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions OpcionesEscritura = new()
    {
        WriteIndented = true
    };

    private readonly FuenteDatosOptions _fuenteDatos;
    private readonly string _contentRootPath;

    /// <summary>Evita que dos PUT simultáneos escriban el mismo archivo a la vez.</summary>
    private readonly object _bloqueoEscritura = new();

    /// <summary>Inicializa el almacén con las rutas configuradas y la raíz de la aplicación.</summary>
    /// <param name="opciones">Opciones con la carpeta y los nombres de los archivos JSON.</param>
    /// <param name="env">Entorno de ASP.NET Core, usado para obtener la ruta raíz de la aplicación.</param>
    public JsonStore(
        IOptions<FuenteDatosOptions> opciones,
        IWebHostEnvironment env)
    {
        _fuenteDatos = opciones.Value;
        _contentRootPath = env.ContentRootPath;
    }

    /// <summary>Ruta completa de un archivo dentro de la carpeta configurada (no comprueba que exista).</summary>
    private string ConstruirRuta(string nombreArchivo) =>
        Path.Combine(_contentRootPath, _fuenteDatos.CarpetaJson, nombreArchivo);

    /// <summary>
    /// Construye la ruta completa de un archivo dentro de la carpeta configurada
    /// y comprueba que el archivo exista.
    /// </summary>
    /// <exception cref="FileNotFoundException">Se lanza si el archivo no existe en la ruta construida.</exception>
    private string ObtenerRutaArchivo(string nombreArchivo)
    {
        var ruta = ConstruirRuta(nombreArchivo);

        if (!File.Exists(ruta))
            throw new FileNotFoundException(
                $"No se encontró el archivo JSON: {ruta}",
                ruta);

        return ruta;
    }

    /// <summary>Lee, convierte y valida el archivo JSON del protocolo.</summary>
    /// <returns>La configuración del protocolo.</returns>
    /// <exception cref="FileNotFoundException">Si el archivo no existe.</exception>
    /// <exception cref="InvalidDataException">
    /// Si el JSON está mal formado o no cumple las reglas de <see cref="ProtocoloConfig"/>.
    /// </exception>
    public ProtocoloConfig CargarProtocolo() =>
        Cargar<ProtocoloConfig>(_fuenteDatos.Archivos.Protocolo, "protocolo");

    /// <summary>Lee, convierte y valida el archivo JSON del transporte.</summary>
    /// <returns>La configuración del transporte.</returns>
    /// <exception cref="FileNotFoundException">Si el archivo no existe.</exception>
    /// <exception cref="InvalidDataException">
    /// Si el JSON está mal formado o no cumple las reglas de <see cref="TransporteConfig"/>.
    /// </exception>
    public TransporteConfig CargarTransporte() =>
        Cargar<TransporteConfig>(_fuenteDatos.Archivos.Transporte, "transporte");

    /// <summary>
    /// Valida y guarda la configuración del protocolo. No toca la DLL: ComsPQClient
    /// la aplica antes de la siguiente operación con un medidor.
    /// </summary>
    /// <exception cref="ValidationException">Si la configuración no es válida; el archivo no se modifica.</exception>
    public void GuardarProtocolo(ProtocoloConfig protocolo) =>
        Guardar(_fuenteDatos.Archivos.Protocolo, protocolo);

    /// <summary>
    /// Valida y guarda la configuración del transporte. No toca la DLL: ComsPQClient
    /// la aplica antes de la siguiente operación con un medidor.
    /// </summary>
    /// <exception cref="ValidationException">Si la configuración no es válida; el archivo no se modifica.</exception>
    public void GuardarTransporte(TransporteConfig transporte) =>
        Guardar(_fuenteDatos.Archivos.Transporte, transporte);

    /// <summary>
    /// Devuelve los errores de validación de una configuración, incluidos los de sus objetos anidados
    /// (por ejemplo SerialParams y EthernetParams dentro de TransporteConfig). Lista vacía si es válida.
    /// </summary>
    public static IReadOnlyList<string> Validar(object configuracion)
    {
        var errores = new List<ValidationResult>();
        ValidarRecursivo(configuracion, errores);
        return errores.Select(error => error.ErrorMessage ?? "Valor no válido.").ToList();
    }

    private static void ValidarRecursivo(object objeto, List<ValidationResult> errores)
    {
        Validator.TryValidateObject(objeto, new ValidationContext(objeto), errores, validateAllProperties: true);

        // Validator no entra a los objetos anidados; se recorren las propiedades que son modelos de este proyecto.
        foreach (var propiedad in objeto.GetType().GetProperties())
        {
            if (propiedad.PropertyType.Namespace != typeof(ProtocoloConfig).Namespace
                || !propiedad.PropertyType.IsClass
                || propiedad.PropertyType == typeof(string))
                continue;

            if (propiedad.GetValue(objeto) is { } anidado)
                ValidarRecursivo(anidado, errores);
        }
    }

    private T Cargar<T>(string nombreArchivo, string descripcion) where T : class
    {
        var ruta = ObtenerRutaArchivo(nombreArchivo);
        var contenido = File.ReadAllText(ruta);

        T? configuracion;
        try
        {
            configuracion = JsonSerializer.Deserialize<T>(contenido, OpcionesLectura);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                $"El archivo de {descripcion} no es un JSON válido ({ruta}): {ex.Message}", ex);
        }

        if (configuracion is null)
            throw new InvalidDataException(
                $"El archivo de {descripcion} NO contiene una configuración válida: {ruta}");

        var errores = Validar(configuracion);
        if (errores.Count > 0)
            throw new InvalidDataException(
                $"El archivo de {descripcion} tiene valores no válidos ({ruta}): {string.Join(" ", errores)}");

        return configuracion;
    }

    /// <summary>
    /// Escribe primero un archivo temporal en la misma carpeta y luego lo mueve sobre el original.
    /// Quien lea el archivo (ComsPQClient) ve la versión anterior completa o la nueva completa, nunca una a medias.
    /// </summary>
    private void Guardar<T>(string nombreArchivo, T configuracion) where T : class
    {
        var errores = Validar(configuracion);
        if (errores.Count > 0)
            throw new ValidationException(string.Join(" ", errores));

        var ruta = ConstruirRuta(nombreArchivo);
        var temporal = $"{ruta}.{Guid.NewGuid():N}.tmp";
        var contenido = JsonSerializer.Serialize(configuracion, OpcionesEscritura);

        lock (_bloqueoEscritura)
        {
            try
            {
                File.WriteAllText(temporal, contenido);
                File.Move(temporal, ruta, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporal))
                    File.Delete(temporal);
            }
        }
    }
}
