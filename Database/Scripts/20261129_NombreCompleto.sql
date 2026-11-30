/*
  Agrega la columna dbo.Usuario.nombreCompleto (nombre y apellidos de la persona), separada del nombre de usuario.
  Desde este cambio el registro pide: nombre completo, nombre de usuario, correo y contraseña.

  Qué hace, en una sola transacción:
  1. Si la columna no existe, la crea como NVARCHAR(100).
  2. A las cuentas que ya existían les copia su nombre de usuario como nombre completo, para que nadie quede vacío.
     Después se puede corregir en la pantalla de Usuarios.
  3. Deja la columna como NOT NULL.

  HAY QUE CORRERLO ANTES DE USAR LA VERSIÓN NUEVA DE LA API: sin la columna, el login y la pantalla de Usuarios
  fallan con "Invalid column name 'nombreCompleto'".
  Se puede ejecutar varias veces. No toca contraseñas, correos ni nombres de usuario.
*/
USE MedicionQP;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.Usuario', N'U') IS NULL
        THROW 51020, 'No existe la tabla dbo.Usuario en la base de datos actual.', 1;

    /* 1. Crear la columna (permite NULL un momento, para poder llenarla). */
    IF COL_LENGTH(N'dbo.Usuario', N'nombreCompleto') IS NULL
        ALTER TABLE dbo.Usuario ADD nombreCompleto NVARCHAR(100) NULL;

    /* 2. Las cuentas existentes toman su nombre de usuario como nombre completo.
          Se usa EXEC porque la columna recién creada todavía no existe cuando SQL Server compila el lote. */
    EXEC (N'UPDATE dbo.Usuario
            SET nombreCompleto = LEFT(LTRIM(RTRIM(nombreUsuario)), 100)
            WHERE nombreCompleto IS NULL OR LTRIM(RTRIM(nombreCompleto)) = N'''';');

    /* 3. Obligatoria desde ahora. */
    IF EXISTS (SELECT 1 FROM sys.columns
               WHERE object_id = OBJECT_ID(N'dbo.Usuario') AND name = N'nombreCompleto' AND is_nullable = 1)
        EXEC (N'ALTER TABLE dbo.Usuario ALTER COLUMN nombreCompleto NVARCHAR(100) NOT NULL;');

    COMMIT TRANSACTION;
    PRINT 'Listo: dbo.Usuario ya tiene la columna nombreCompleto.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

/* Verificación: cada cuenta con su nombre completo y su nombre de usuario. */
SELECT idUsuario, nombreCompleto, nombreUsuario, correo, rol, edo
FROM dbo.Usuario
ORDER BY idUsuario;
GO
