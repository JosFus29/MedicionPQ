namespace MedicionPQ.Modelos.Medidores;

using System.ComponentModel.DataAnnotations;

/// <summary>Datos que envía el front para pedir armónicos: el medidor, la variable (V o I) y las fases.</summary>
public class SolicitudArmonicosRequest : IValidatableObject
{
    /// <summary>Identificador de MedidorQP; se usa para buscar dirRF si RF está habilitado.</summary>
    [Range(1, int.MaxValue)]
    public int IdMedidor { get; set; }

    /// <summary>"V" para armónicos de voltaje (ARM_V*) o "I" para corriente (ARM_I*).</summary>
    [Required]
    [RegularExpression("^[VI]$", ErrorMessage = "La variable debe ser \"V\" (voltaje) o \"I\" (corriente).")]
    public string Variable { get; set; } = string.Empty;

    /// <summary>Fases que se piden, como IdGE: 1 = A, 2 = B, 3 = C. Sin repetir y al menos una.</summary>
    [Required]
    [MinLength(1, ErrorMessage = "Se debe pedir al menos una fase.")]
    public List<int> Fases { get; set; } = new();

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Fases.Any(fase => fase is < 1 or > 3))
            yield return new ValidationResult(
                "Las fases deben ser 1 (A), 2 (B) o 3 (C).",
                new[] { nameof(Fases) });

        if (Fases.Distinct().Count() != Fases.Count)
            yield return new ValidationResult(
                "Las fases no se deben repetir.",
                new[] { nameof(Fases) });
    }
}
