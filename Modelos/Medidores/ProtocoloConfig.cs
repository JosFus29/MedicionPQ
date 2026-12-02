using System.ComponentModel.DataAnnotations;

namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Contenido de Jsons/ProtocoloConfig.json: cómo habla la DLL (ComsPQLibrary) con los medidores.
/// Se puede modificar en vivo con PUT /api/ConfiguracionComs/protocolo o editando el archivo;
/// el cambio se aplica a la DLL antes de la siguiente operación con un medidor (ver ComsPQClient).
/// </summary>
public class ProtocoloConfig
{
    /// <summary>Protocolo de comunicación: 1 = ComsCEC, 2 = Modbus RTU.</summary>
    [Range(1, 2, ErrorMessage = "Id debe ser 1 (ComsCEC) o 2 (Modbus RTU).")]
    public ushort Id { get; set; }

    /// <summary>
    /// Transporte: 1 = serial, 2 = Ethernet. Por ahora la API solo admite serial,
    /// porque la conexión en línea usa el dispositivo RF conectado por COM.
    /// </summary>
    [Range(1, 1, ErrorMessage = "Por ahora solo está habilitado el puerto serial: TipoTransporte debe ser 1.")]
    public ushort TipoTransporte { get; set; }

    /// <summary>
    /// Orden de bytes con que la DLL empaqueta los valores (enum ByteOrden de la DLL):
    /// 0 = BigEndian, 1 = LittleEndian, 2 = BytesSwap, 3 = WordSwap, 4 = ByteAndWordSwap.
    /// </summary>
    [Range(0, 4, ErrorMessage = "DataPacker debe estar entre 0 y 4 (orden de bytes de la DLL).")]
    public ushort DataPacker { get; set; }

    /// <summary>Si es true, la DLL envía primero la dirección RF (MAC) del medidor antes de cada solicitud.</summary>
    public bool UsarRF { get; set; }

    /// <summary>Si es true, la DLL publica cada trama enviada/recibida; la API las escribe en el log.</summary>
    public bool PubTramasRxTx { get; set; }

    /// <summary>
    /// Milisegundos que la DLL espera la respuesta del medidor en cada intento.
    /// Es opcional en el JSON: si no viene se usa 5000, el mismo valor que la DLL usa por defecto.
    /// La DLL ignora valores de 100 ms o menos, por eso el mínimo es 101.
    /// </summary>
    [Range(101, 120000, ErrorMessage = "TimeoutRx debe estar entre 101 y 120000 ms.")]
    public int TimeoutRx { get; set; } = 5000;
}
