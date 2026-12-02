using System.ComponentModel.DataAnnotations;

namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Contenido de Jsons/TransporteConfig.json: parámetros del medio físico con que la DLL llega al medidor.
/// Se puede modificar en vivo con PUT /api/ConfiguracionComs/transporte o editando el archivo;
/// el cambio se aplica a la DLL antes de la siguiente operación con un medidor (ver ComsPQClient).
/// </summary>
public class TransporteConfig
{
    /// <summary>Parámetros del puerto serial; son los que se usan mientras TipoTransporte = 1.</summary>
    [Required(ErrorMessage = "SerialParams es obligatorio.")]
    public SerialParams SerialParams { get; set; } = new();

    /// <summary>Parámetros Ethernet; se conservan en el archivo pero hoy no se envían a la DLL.</summary>
    [Required(ErrorMessage = "EthernetParams es obligatorio.")]
    public EthernetParams EthernetParams { get; set; } = new();
}
