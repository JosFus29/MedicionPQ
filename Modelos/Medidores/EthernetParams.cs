using System.ComponentModel.DataAnnotations;

namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Parámetros Ethernet (sección EthernetParams de Jsons/TransporteConfig.json).
/// Se guardan y validan, pero no se envían a la DLL mientras TipoTransporte sea 1 (serial).
/// </summary>
public class EthernetParams
{
    /// <summary>Dirección IP.</summary>
    [Required(ErrorMessage = "Ip es obligatoria.")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>Puerto TCP.</summary>
    [Range(1, 65535, ErrorMessage = "Port debe estar entre 1 y 65535.")]
    public int Port { get; set; }

    /// <summary>Timeout de la conexión, en milisegundos.</summary>
    [Range(1, 120000, ErrorMessage = "Timeout debe estar entre 1 y 120000 ms.")]
    public int Timeout { get; set; }
}
