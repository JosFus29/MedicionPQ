using System.ComponentModel.DataAnnotations;

namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Parámetros del puerto serial (sección SerialParams de Jsons/TransporteConfig.json).
/// ComsPQClient los convierte en los ParamT que recibe la DLL (COM, BaudRate, Parity, DataBits, StopBits, Timeout).
/// </summary>
public class SerialParams
{
    /// <summary>Nombre del puerto en Windows, por ejemplo "COM7".</summary>
    [Required(ErrorMessage = "COM es obligatorio.")]
    [RegularExpression("^COM[1-9][0-9]{0,2}$", ErrorMessage = "COM debe tener la forma COM1 … COM999.")]
    public string COM { get; set; } = string.Empty;

    /// <summary>Velocidad en baudios, por ejemplo 115200.</summary>
    [Range(300, 4000000, ErrorMessage = "BaudRate debe estar entre 300 y 4000000.")]
    public int BaudRate { get; set; }

    /// <summary>Paridad (System.IO.Ports.Parity): 0 = None, 1 = Odd, 2 = Even, 3 = Mark, 4 = Space.</summary>
    [Range(0, 4, ErrorMessage = "Paridad debe estar entre 0 y 4 (0 = None, 1 = Odd, 2 = Even, 3 = Mark, 4 = Space).")]
    public int Paridad { get; set; }

    /// <summary>Bits de datos por byte: de 5 a 8.</summary>
    [Range(5, 8, ErrorMessage = "BitsDatos debe estar entre 5 y 8.")]
    public int BitsDatos { get; set; }

    /// <summary>
    /// Bits de paro (System.IO.Ports.StopBits): 1 = One, 2 = Two, 3 = OnePointFive.
    /// 0 (None) no se admite porque SerialPort lo rechaza.
    /// </summary>
    [Range(1, 3, ErrorMessage = "BitsParo debe estar entre 1 y 3 (1 = One, 2 = Two, 3 = OnePointFive).")]
    public int BitsParo { get; set; }

    /// <summary>Timeout de lectura y escritura del puerto, en milisegundos.</summary>
    [Range(1, 120000, ErrorMessage = "Timeout debe estar entre 1 y 120000 ms.")]
    public int Timeout { get; set; }
}
