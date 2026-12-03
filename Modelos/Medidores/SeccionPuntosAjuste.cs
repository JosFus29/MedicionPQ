namespace MedicionPQ.Modelos.Medidores;

/// <summary>
/// Secciones de "Puntos de ajuste" que el front solicita al medidor. A diferencia de <see cref="GrupoLectura"/>,
/// varias secciones comparten el mismo IdGF (4 = Setpoints), así que cada una se distingue por su IdGF y sus IdGE
/// (tablas IO_GrupoFuncional e IO_GrupoElectrico).
/// </summary>
public enum SeccionPuntosAjuste
{
    /// <summary>Multiplicadores de corriente y voltaje (IdGF = 4, IdGE = 6 "MULT"); la DLL los lee con SolMult.</summary>
    Multiplicadores,

    /// <summary>Límites de alarmas (IdGF = 4, IdGE = 7 "LIMITE"); la DLL los lee con SolLimAlarms.</summary>
    LimitesAlarmas,

    /// <summary>Identificadores (IdGF = 4, IdGE = 8 "ID" y 9 "TMED"); la DLL los lee con SolIDs.</summary>
    Identificadores,

    /// <summary>Fecha y hora del medidor (IdGF = 4, IdGE = 10 "FH"), un solo punto; la DLL la lee con SolFechaHora.</summary>
    FechaHora,

    /// <summary>Versión del firmware (IdGF = 8 "Varios", IdGE = 13), un solo punto; la DLL la lee con SolFirmware.</summary>
    Firmware
}

/// <summary>Datos de cada sección: de qué puntos de PuntosIO se forma y textos para mensajes y logs.</summary>
public static class SeccionPuntosAjusteExtensions
{
    /// <summary>idGF de "Setpoints" en IO_GrupoFuncional.</summary>
    private const int IdGFSetpoints = 4;

    /// <summary>idGF de "Varios" en IO_GrupoFuncional (ahí está el punto FIRMWARE).</summary>
    private const int IdGFVarios = 8;

    /// <summary>IdGF de los puntos de la sección.</summary>
    public static int IdGF(this SeccionPuntosAjuste seccion) =>
        seccion == SeccionPuntosAjuste.Firmware ? IdGFVarios : IdGFSetpoints;

    /// <summary>IdGE de los puntos de la sección.</summary>
    public static IReadOnlyList<int> IdGEs(this SeccionPuntosAjuste seccion) => seccion switch
    {
        SeccionPuntosAjuste.Multiplicadores => [6],
        SeccionPuntosAjuste.LimitesAlarmas => [7],
        SeccionPuntosAjuste.Identificadores => [8, 9],
        SeccionPuntosAjuste.FechaHora => [10],
        SeccionPuntosAjuste.Firmware => [13],
        _ => throw new ArgumentOutOfRangeException(nameof(seccion), seccion, "Sección de puntos de ajuste no reconocida.")
    };

    /// <summary>
    /// True si el método de la DLL recibe un solo PuntoIODto (SolFechaHora y SolFirmware);
    /// en ese caso la sección debe tener exactamente un punto activo.
    /// </summary>
    public static bool EsPuntoUnico(this SeccionPuntosAjuste seccion) =>
        seccion is SeccionPuntosAjuste.FechaHora or SeccionPuntosAjuste.Firmware;

    /// <summary>Nombre legible de la sección, en minúsculas, para armar mensajes.</summary>
    public static string Descripcion(this SeccionPuntosAjuste seccion) => seccion switch
    {
        SeccionPuntosAjuste.Multiplicadores => "multiplicadores",
        SeccionPuntosAjuste.LimitesAlarmas => "límites de alarmas",
        SeccionPuntosAjuste.Identificadores => "identificadores",
        SeccionPuntosAjuste.FechaHora => "fecha y hora",
        SeccionPuntosAjuste.Firmware => "firmware",
        _ => seccion.ToString()
    };
}
