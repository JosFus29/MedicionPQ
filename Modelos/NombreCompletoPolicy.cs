namespace MedicionPQ.Modelos;

/// <summary>
/// Reglas del nombre completo de la persona (<c>nombreCompleto</c>), que se muestra en el sistema y en los correos.
/// Es distinto del nombre de usuario: no sirve para iniciar sesión y se puede repetir (dos personas pueden llamarse igual).
/// <list type="bullet">
/// <item>Se guarda sin espacios al inicio o al final y con un solo espacio entre palabras.</item>
/// <item>Tiene de 3 a 100 caracteres (la columna de la base es de 100).</item>
/// </list>
/// </summary>
public static class NombreCompletoPolicy
{
    /// <summary>Largo mínimo del nombre completo.</summary>
    public const int Minimo = 3;

    /// <summary>Largo máximo del nombre completo (tamaño de la columna nombreCompleto).</summary>
    public const int Maximo = 100;

    /// <summary>Quita los espacios de más, igual que con el nombre de usuario.</summary>
    /// <param name="nombre">Nombre tal como lo escribió la persona.</param>
    /// <returns>El nombre listo para guardarse; cadena vacía si viene nulo.</returns>
    public static string Normalizar(string? nombre) => NombreUsuarioPolicy.Normalizar(nombre);

    /// <summary>Revisa el largo de un nombre ya normalizado.</summary>
    /// <param name="nombreNormalizado">Resultado de <see cref="Normalizar"/>.</param>
    /// <returns>Mensaje de error, o null si el nombre es válido.</returns>
    public static string? Validar(string nombreNormalizado)
    {
        if (string.IsNullOrEmpty(nombreNormalizado))
            return "El nombre completo es obligatorio.";
        if (nombreNormalizado.Length is < Minimo or > Maximo)
            return $"El nombre completo debe tener entre {Minimo} y {Maximo} caracteres.";
        return null;
    }
}
