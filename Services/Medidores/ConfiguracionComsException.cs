namespace MedicionPQ.Services.Medidores;

/// <summary>
/// Se lanza cuando ProtocoloConfig.json o TransporteConfig.json cambiaron, pero la nueva configuración
/// no se pudo leer, no es válida o la DLL la rechazó al aplicarla.
/// </summary>
/// <remarks>
/// Hereda de <see cref="InvalidOperationException"/> para que ConexionMedidorController, que ya
/// convierte esa excepción en 503 con un mensaje, la maneje sin cambios. La operación con el medidor
/// no se intenta; ComsPQClient vuelve a leer los archivos en la siguiente solicitud.
/// </remarks>
public sealed class ConfiguracionComsException : InvalidOperationException
{
    /// <summary>Crea la excepción con el motivo y la excepción original.</summary>
    public ConfiguracionComsException(string mensaje, Exception? interna = null)
        : base(mensaje, interna)
    {
    }
}
