using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedicionPQ.Modelos;

/// <summary>
/// Fila de la tabla ResumenRecoleccion: resultado de la recolección de una variable y fase de un medidor en un día.
/// La llena el programa de recolección (es su bitácora); esta API solo la lee, nunca escribe en ella.
/// La tabla no tiene llaves foráneas hacia ControladorRF, MedidorQP ni Vars5M.
/// </summary>
[Table("ResumenRecoleccion")]
public class ResumenRecoleccion
{
    /// <summary>Clave primaria.</summary>
    [Key]
    public int id { get; set; }

    /// <summary>Controlador RF del medidor (ControladorRF.idCtrlRF).</summary>
    public int idCtrlRF { get; set; }

    /// <summary>Medidor recolectado (MedidorQP.idMedidor).</summary>
    public int idMedidor { get; set; }

    /// <summary>Día de la recolección.</summary>
    public DateOnly fecha { get; set; }

    /// <summary>Variable recolectada (Vars5M.idVar5M).</summary>
    public int idVar5M { get; set; }

    /// <summary>Fase de la variable (columna tinyint).</summary>
    public byte fase { get; set; }

    /// <summary>Hora en que empezó la recolección (time(0)).</summary>
    public TimeSpan HoraInicioRec { get; set; }

    /// <summary>Hora en que terminó la recolección (time(0)).</summary>
    public TimeSpan HoraFinRec { get; set; }

    /// <summary>Duración de la recolección (time(0)); puede ser NULL.</summary>
    public TimeSpan? DuracionRec { get; set; }

    /// <summary>Resultado: "Completo", "Incompleto" o "SinDatos" (varchar(15)).</summary>
    [StringLength(15), Column(TypeName = "varchar(15)")]
    public string Resultado { get; set; } = string.Empty;
}
