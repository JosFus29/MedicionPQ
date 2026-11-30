namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Resultado interno de pedir armónicos al medidor. Al front solo se le envía <see cref="Puntos"/>
/// cuando todo salió bien; si algo falla, solo se le envía <see cref="Mensaje"/>.
/// </summary>
public sealed class LecturaArmonicosResult
{
    /// <summary>Indica si la DLL confirmó la conexión con el medidor.</summary>
    public bool Conectado { get; init; }

    /// <summary>Indica si la DLL devolvió armónicos para todos los puntos solicitados.</summary>
    public bool LecturaExitosa { get; init; }

    /// <summary>Descripción del resultado de la operación.</summary>
    public string Mensaje { get; init; } = string.Empty;

    /// <summary>Armónicos obtenidos de cada punto pedido, ordenados por IdGE (fase A, B, C).</summary>
    public IReadOnlyList<ArmonicosPuntoResult> Puntos { get; init; } = Array.Empty<ArmonicosPuntoResult>();
}

/// <summary>Armónicos que devolvió la DLL para un punto de PuntosIO (por ejemplo ARM_VA o ARM_IA).</summary>
public sealed class ArmonicosPuntoResult
{
    /// <summary>Grupo eléctrico del punto, que identifica la fase: 1 = A, 2 = B, 3 = C.</summary>
    public int IdGE { get; init; }

    /// <summary>Etiqueta del punto.</summary>
    public string Tag { get; init; } = string.Empty;

    /// <summary>Descripción del punto en PuntosIO.</summary>
    public string Descripcion { get; init; } = string.Empty;

    /// <summary>Valores devueltos por SolArmonicos, en el mismo orden que los entrega la DLL.</summary>
    public IReadOnlyList<float> Valores { get; init; } = Array.Empty<float>();
}
