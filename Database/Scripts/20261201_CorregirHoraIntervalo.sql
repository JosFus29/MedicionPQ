/*
  Corrige el cálculo de la hora en las vistas que agrupan las lecturas de 5 minutos por hora:

      vw_Medicion5M_PromedioHora   (promedio por hora; de ella dependen PromedioDia, PromedioSemana,
                                    PromedioMes y PromedioAnio, que se corrigen solas)
      vw_Medicion5M_EnergiaHora    (total de energía por hora y acumulado del día)

  Motivo: Medicion5M.intervalo va de 1 a 288 (1 = 00:00-00:05, 288 = 23:55-24:00), pero las vistas
  calculaban hora = intervalo / 12, como si fuera de 0 a 287. Así el último bloque de cada hora caía en
  la hora siguiente y el intervalo 288 generaba una "hora 24". La fórmula correcta es
  hora = (intervalo - 1) / 12, que da 0 a 23 con 12 intervalos por hora.

  Las definiciones son las mismas de 20261118_VistasMedicion5MConFase.sql y
  20261028_VistaEnergiaHora.sql, solo con la fórmula de la hora corregida.
  No modifica datos. Se puede ejecutar varias veces.
*/
USE MedicionQP;
GO
SET NOCOUNT ON;
GO

/* PROMEDIO POR HORA: 24 valores por día y fase (promedia las 12 lecturas de cada hora). */
CREATE OR ALTER VIEW dbo.vw_Medicion5M_PromedioHora
AS
    SELECT
        idMedidor,
        idVar5M,
        fecha,
        fase,
        ((intervalo - 1) / 12) AS hora,     -- 0 a 23 (intervalo va de 1 a 288)
        AVG(valor)             AS valorPromedio
    FROM dbo.Medicion5M
    GROUP BY idMedidor, idVar5M, fecha, fase, ((intervalo - 1) / 12);
GO

/* ENERGÍA POR HORA: total de cada hora y acumulado del día de las variables P5M de energía. */
CREATE OR ALTER VIEW dbo.vw_Medicion5M_EnergiaHora
AS
WITH PorHora AS
(
    SELECT
        m.idMedidor,
        m.idVar5M,
        v.simbolo,
        m.fecha,
        m.fase,
        CAST((m.intervalo - 1) / 12 AS int) AS hora,
        SUM(m.valor)                        AS totalHora,
        COUNT(*)                            AS intervalos
    FROM dbo.Medicion5M AS m
    INNER JOIN dbo.Vars5M AS v ON v.idVar5M = m.idVar5M
    WHERE v.simbolo LIKE 'P5M[_]E%'   -- [_] = guion bajo literal; deja fuera P5M_F, P5M_FP, etc.
    GROUP BY m.idMedidor, m.idVar5M, v.simbolo, m.fecha, m.fase, (m.intervalo - 1) / 12
)
SELECT
    idMedidor,
    idVar5M,
    simbolo,
    fecha,
    fase,
    hora,
    totalHora,
    intervalos,
    SUM(totalHora) OVER (
        PARTITION BY idMedidor, idVar5M, fecha, fase
        ORDER BY hora
        ROWS UNBOUNDED PRECEDING
    ) AS acumuladoDia
FROM PorHora;
GO

/* Verificación: ninguna hora fuera de 0 a 23 y ninguna hora con más de 12 intervalos. */
SELECT 'vw_Medicion5M_PromedioHora' AS vista, MIN(hora) AS horaMin, MAX(hora) AS horaMax
FROM dbo.vw_Medicion5M_PromedioHora
UNION ALL
SELECT 'vw_Medicion5M_EnergiaHora', MIN(hora), MAX(hora)
FROM dbo.vw_Medicion5M_EnergiaHora;

SELECT COUNT(*) AS horasConMasDe12Intervalos
FROM dbo.vw_Medicion5M_EnergiaHora
WHERE intervalos > 12;
GO
