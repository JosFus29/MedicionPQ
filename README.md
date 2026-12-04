# MedicionPQ API

Backend ASP.NET Core para iniciar sesión y administrar usuarios. La API usa SQL Server con Entity Framework Core, JWT Bearer para autenticación y roles para autorizar las operaciones administrativas.

## Requisitos y configuración

- .NET SDK 10.
- SQL Server o LocalDB.
- Configura `ConnectionStrings:DefaultConnection` en `appsettings.json` o mediante variables de entorno.
- El proyecto ya incluye un `UserSecretsId`. En este entorno de desarrollo la clave JWT aleatoria ya está guardada fuera del repositorio. Para generar una en otra máquina, desde la carpeta del proyecto:

```powershell
$bytes = New-Object byte[] 48
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:Key" $key
```

La clave puede generarse con un gestor de secretos. En despliegues configura `Jwt__Key` como variable de entorno, y define también `Jwt__Issuer` y `Jwt__Audience`. La aplicación falla al arrancar si falta una clave de 32 bytes o más, el emisor o la audiencia.

En desarrollo, `appsettings.Development.json` permite el origen Vite `http://localhost:5173`. Si el front usa otra dirección, reemplázala por su origen exacto (esquema, host y puerto, sin barra final):

```json
{
  "Frontend": {
    "AllowedOrigins": ["http://localhost:5173"]
  }
}
```

No uses `*` con credenciales. La API no habilita CORS para ningún origen mientras la lista esté vacía. CORS aplica a navegadores; no reemplaza la autenticación.

En Windows y solo en desarrollo, ASP.NET Core guarda las llaves de Data Protection en `.dataprotection-keys/` dentro del proyecto. La carpeta está excluida de Git y evita reutilizar llaves heredadas de otra cuenta de Windows. Se guardan sin cifrado de reposo; conserva los permisos locales y configura un almacén persistente y cifrado para producción. Los logs de desarrollo se envían a la consola. Serilog escribe en consola y en `Logs/log-AAAAMMDD.txt`. El archivo cambia solo a medianoche aunque la API no se reinicie (cada entrada se escribe en el archivo de su día) y solo se crea archivo los días con actividad. Se conservan los últimos `Logs:DiasRetenidos` días de calendario (90 por defecto en `appsettings.json`; `0` = no borrar nunca); los más viejos se borran al cambiar de día. Los logs se consultan por API (ver *Consulta de logs*). `RegistroSolicitudesMiddleware` registra cada petición HTTP, incluidos login/registro, Swagger/OpenAPI, redirecciones HTTPS y respuestas CORS/401/403: usuario y rol si están autenticados, método, ruta, código HTTP y duración. No registra cuerpos, contraseñas ni tokens. Si una petición falla por un error conocido de SQL Server (columna o tabla que falta, sin conexión, registro duplicado, restricción, etc.), el log lo registra una sola vez como `Error de base de datos`, con la causa y qué hacer en español (`ExplicacionErrores`) y el mensaje original de SQL Server; los demás errores se registran con su detalle técnico completo.

## Ejecutar

```powershell
dotnet run
```

En Development, Swagger UI está en `/swagger` y OpenAPI en `/openapi/v1.json`. La API usa redirección HTTPS. La base de datos debe existir y tener la tabla `Usuario` antes de llamar a los endpoints; el proyecto no aplica migraciones automáticamente al arrancar.

Para permitir el rol 3 (SuperAdministrador) en `dbo.Usuario`, ejecuta `Database/Scripts/20261027_ActualizarRolesUsuario.sql` en la base de datos de destino. Este repositorio no aplica migraciones SQL automáticamente al arrancar.

## Endpoints

Los roles son `SuperAdministrador` (`3`), `Administrador` (`1`) y `Usuario` (`2`). Las rutas marcadas para Administrador aceptan tanto Administrador como SuperAdministrador. El SuperAdministrador conserva todos los permisos administrativos, incluido editar PuntosIO; Administrador no puede editar PuntosIO. Usuario conserva permisos de consulta.

La serialización JSON usa camel case para propiedades PascalCase (por ejemplo `IdUsuario` se devuelve como `idUsuario`). Los nombres ya escritos en camel case, como `correo` e `idUsuario`, conservan ese formato. Las solicitudes JSON deben enviarse con `Content-Type: application/json`.

| Método y ruta | Acceso | Descripción |
| --- | --- | --- |
| `POST /api/Auth/login` | Público | Valida correo **o nombre de usuario** y contraseña; devuelve JWT e ID de usuario. |
| `POST /api/Auth/register` | Público | Registra una cuenta nueva con rol Usuario, inactiva hasta que un administrador la apruebe; no acepta roles desde el cliente. Devuelve `201`. |
| `POST /api/Auth/renew` | Usuario autenticado | Renueva el JWT cuando quedan 60 segundos o menos. |
| `POST /api/Contrasena/solicitar-codigo` | Público | Envía un código de verificación de 6 dígitos al correo de una cuenta activa (cualquier rol). |
| `POST /api/Contrasena/verificar-codigo` | Público | Comprueba el código de verificación sin usarlo (`200` código válido, `400` código inválido o vencido). |
| `POST /api/Contrasena/restablecer` | Público | Vuelve a validar el código y cambia la contraseña con el correo, el código y la contraseña nueva. |
| `GET /api/Users` | Administrador | Lista usuarios sin exponer hashes de contraseña. |
| `GET /api/Users/admins` | Administrador | Lista usuarios con rol Administrador o SuperAdministrador. |
| `PUT /api/Users/{id}` | Administrador | Actualiza correo, nombre, rol, estado y duración de sesión; no cambia contraseña. |
| `GET /api/ControladorRF` | Usuario autenticado | Lista los controladores RF. |
| `GET /api/ControladorRF/{id}` | Usuario autenticado | Consulta el detalle de un controlador RF. |
| `POST /api/ControladorRF` | Administrador | Registra un controlador RF y devuelve `201`. |
| `PUT /api/ControladorRF/{id}` | Administrador | Actualiza los datos de un controlador RF. |
| `POST /api/MedidoresQP` | Administrador | Registra un medidor asociado a un controlador RF. |
| `PUT /api/MedidoresQP/{id}` | Administrador | Actualiza todos los campos editables de un medidor. |
| `POST /api/ConexionMedidor/...` | Usuario autenticado | Conexión en línea con el medidor: `conectar`, `sincronizar`, `instantaneos`, `variables5min`, `consumos`, `calidadpotencia`, `armonicos`, `fasores` y los puntos de ajuste `multiplicadores`, `limitesalarmas`, `identificadores`, `fechahora` y `firmware` (ver `Docs/IntegracionFrontend.md`). |
| `GET`/`PUT /api/ConfiguracionComs/protocolo` | Administrador | Consulta o reemplaza `Jsons/ProtocoloConfig.json`. Se aplica a la DLL antes de la siguiente operación con un medidor, sin reiniciar la API (ver `Docs/IntegracionFrontend.md`). |
| `GET`/`PUT /api/ConfiguracionComs/transporte` | Administrador | Consulta o reemplaza `Jsons/TransporteConfig.json` (COM, baudrate, etc.). Se aplica igual que el protocolo. |
| `GET /api/Logs/archivos` | Administrador | Lista los archivos de log disponibles, del más reciente al más antiguo. |
| `GET /api/Logs?fecha=&nivel=&maximo=` | Administrador | Últimas entradas (hasta 2000) de un día. |
| `GET /api/Logs/buscar` | Administrador | Busca en varios días con filtro de nivel y texto, con páginas para recorrer todas las entradas (ver *Consulta de logs*). |
| `GET /api/ResumenRecoleccion?fecha=` | Administrador | Bitácora de Recolección: filas de `ResumenRecoleccion` de un día; `idCtrlRF`, `idMedidor` e `idVar5M` llevan el nombre de controlador, medidor y variable (ver *Bitácora de Recolección*). |
| `GET /api/ResumenRecoleccion/fechas` | Administrador | Fechas con recolección, de la más reciente a la más antigua. |
| `GET /api/EventosConfig` | Usuario autenticado | Lista los eventos configurados. |
| `GET /api/EventosConfig/{id}` | Usuario autenticado | Consulta el detalle de un evento. |
| `POST /api/EventosConfig` | Administrador | Agrega un evento y devuelve `201`. |
| `PUT /api/EventosConfig/{id}` | Administrador | Actualiza los datos de un evento. |
| `GET /api/Unidades` | Usuario autenticado | Lista las unidades. |
| `GET /api/Unidades/{id}` | Usuario autenticado | Consulta el detalle de una unidad. |
| `POST /api/Unidades` | Administrador | Agrega una unidad y devuelve `201`. |
| `PUT /api/Unidades/{id}` | Administrador | Actualiza los datos de una unidad. |
| `GET /api/IO_GrupoElectrico` | Usuario autenticado | Lista grupos eléctricos. |
| `GET /api/IO_GrupoElectrico/{id}` | Usuario autenticado | Consulta un grupo eléctrico. |
| `POST /api/IO_GrupoElectrico` | Administrador | Agrega un grupo eléctrico. |
| `PUT /api/IO_GrupoElectrico/{id}` | Administrador | Actualiza un grupo eléctrico. |
| `GET /api/IO_GrupoFuncional` | Usuario autenticado | Lista grupos funcionales. |
| `GET /api/IO_GrupoFuncional/{id}` | Usuario autenticado | Consulta un grupo funcional. |
| `POST /api/IO_GrupoFuncional` | Administrador | Agrega un grupo funcional. |
| `PUT /api/IO_GrupoFuncional/{id}` | Administrador | Actualiza un grupo funcional. |
| `GET /api/PuntosIO` | Usuario autenticado | Lista puntos IO. |
| `GET /api/PuntosIO/{id}` | Usuario autenticado | Consulta un punto IO. |
| `PUT /api/PuntosIO/{id}` | SuperAdministrador | Edita un punto después de verificar nuevamente su contraseña. |
| `GET /api/Medicion5M/crudo` | Usuario autenticado | Consulta lecturas de cinco minutos por medidor, variable, fechas y fase. |
| `GET /api/Medicion5M/promedio-hora` | Usuario autenticado | Consulta promedios horarios. |
| `GET /api/Medicion5M/promedio-dia` | Usuario autenticado | Consulta promedios diarios. |
| `GET /api/Medicion5M/promedio-semana` | Usuario autenticado | Consulta valores diarios etiquetados por semana. |
| `GET /api/Medicion5M/promedio-mes` | Usuario autenticado | Consulta valores diarios etiquetados por mes. |
| `GET /api/Medicion5M/promedio-anio` | Usuario autenticado | Consulta promedios mensuales agrupados por año. |
| `GET /api/Medicion5M/energia-hora` | Usuario autenticado | Total de energía por hora y acumulado del día, solo variables de energía y fase A. |
| `GET /api/Medicion5M/energia-dia`, `energia-semana`, `energia-mes`, `energia-anio` | Usuario autenticado | Total de energía (fase A) por día, semana de lunes a domingo, mes o año, con las lecturas que entraron y las esperadas. |
| `GET /api/EventosReg` | Usuario autenticado | Lista los registros de eventos. |
| `GET /api/EventosReg/{idMedidor}/{idCtrlRF}/{idEvento}/{fecha}` | Usuario autenticado | Consulta un registro por su clave compuesta. |
| `POST /api/EventosReg` | Administrador | Agrega un registro de evento. |
| `PUT /api/EventosReg/{idMedidor}/{idCtrlRF}/{idEvento}/{fecha}` | Administrador | Actualiza el consumo del registro. |

### Controladores RF

Las operaciones de controladores requieren un JWT válido. Cualquier usuario autenticado puede listar (`GET /api/ControladorRF`) y consultar el detalle por `idCtrlRF` (`GET /api/ControladorRF/{id}`). Ambas consultas incluyen la propiedad `medidores` con los medidores asociados. El alta y la modificación del controlador requieren además el rol `Administrador`; usuarios sin ese rol reciben `403`.

`POST /api/ControladorRF` recibe `numSerie` (máximo 20 caracteres), `dirIP` (máximo 20), `nombre` (máximo 50) y `edo` (entero). El identificador `idCtrlRF` se genera en la base de datos. Ejemplo:

```json
{
  "numSerie": "RF-0001",
  "dirIP": "192.168.1.20",
  "nombre": "Controlador principal",
  "edo": 10
}
```

`PUT /api/ControladorRF/{id}` recibe esos mismos cuatro campos y reemplaza sus valores. `edo` es entero: `0` inactivo, `10` activo, `11` en uso o `20` en mantenimiento. Para inactivar un controlador, el administrador lo actualiza con `edo: 0`; para activarlo, usa `edo: 10`. Listados y detalles devuelven `idCtrlRF`, `numSerie`, `dirIP`, `nombre` y `edo`; un identificador inexistente produce `404`.

### Medidores QP

Cada registro de `MedidorQP` pertenece a exactamente un controlador, mediante `idCtrlRF`; un controlador puede tener varios medidores. El `idCtrlRF` enviado al crear o actualizar debe existir. No se permite borrar un controlador que tenga medidores asociados desde la relación configurada en Entity Framework.

`POST /api/MedidoresQP` y `PUT /api/MedidoresQP/{id}` requieren JWT con rol `Administrador`. Ambos reciben `idCtrlRF`, `dirRed` (entero), `dirRF` (máximo 20 caracteres), `descripcion` (máximo 80), `edo` (`0` inactivo, `10` activo, `11` en uso o `20` en mantenimiento) y `dirIP` (máximo 20). Para inactivar un medidor sin borrar el registro, el administrador lo actualiza con `edo: 0`; para activarlo, usa `edo: 10`. El `idMedidor` se genera en la base de datos. El alta devuelve `201`; una referencia a controlador inexistente o estado inválido devuelve `400`, y un ID de medidor inexistente al actualizar devuelve `404`.

Ejemplo del cuerpo para alta y actualización:

```json
{
  "idCtrlRF": 1,
  "dirRed": 25,
  "dirRF": "RF-A25",
  "descripcion": "Medidor de entrada",
  "edo": 10,
  "dirIP": "192.168.1.25"
}
```

### Eventos configurables

La API se conecta a la tabla existente `EventosConfig`; las operaciones de lectura no modifican los datos almacenados. Cualquier usuario autenticado puede listar (`GET /api/EventosConfig`) y consultar por `idEvento` (`GET /api/EventosConfig/{id}`). Solo el rol `Administrador` puede agregar, editar o dar de baja/reactivar eventos. Las actualizaciones buscan primero el registro por el ID de la ruta y devuelven `404` si no existe.

El alta (`POST /api/EventosConfig`) y la actualización (`PUT /api/EventosConfig/{id}`) reciben `descripcion` (máximo 100 caracteres), `numEvento` (entero), `edo` (booleano JSON) e `idUnidad` (entero). En `edo`, `true` representa activo (`1`) y `false` inactivo (`0`). Para quitar el evento de uso se actualiza con `edo: false`; el registro permanece guardado y puede reactivarse con `edo: true`. `idEvento` se trata como clave primaria generada por la base de datos y no se incluye en el cuerpo. No se configura una relación para `idUnidad` porque aún no se ha especificado su tabla relacionada.

Ejemplo de solicitud:

```json
{
  "descripcion": "Evento de ejemplo",
  "numEvento": 5,
  "edo": true,
  "idUnidad": 2
}
```

Las rutas de escritura requieren JWT con rol `Administrador`; los demás usuarios autenticados reciben `403`. No existe eliminación física para esta tabla.

### Unidades

La API consulta la tabla existente `Unidades`. Cualquier usuario autenticado puede listar (`GET /api/Unidades`) y consultar una unidad por `idUnidad` (`GET /api/Unidades/{id}`). Solo el rol `Administrador` puede agregar, editar o dar de baja/reactivar; las actualizaciones por ID devuelven `404` si la unidad no existe.

El alta (`POST /api/Unidades`) y la actualización (`PUT /api/Unidades/{id}`) reciben `simbolo` (máximo 10 caracteres), `nombre` (máximo 50) y `edo` (booleano JSON). `simbolo` puede ser `null` en registros ya guardados; para altas y actualizaciones se requiere un texto. `true` representa activo (`1`) y `false` inactivo (`0`). Para quitar una unidad de uso se actualiza con `edo: false`; el registro permanece guardado y puede reactivarse con `edo: true`. `idUnidad` se trata como clave primaria generada por la base de datos y no se incluye en el cuerpo.

Ejemplo de solicitud:

```json
{
  "simbolo": "kW",
  "nombre": "Kilowatt",
  "edo": true
}
```

No existe eliminación física de unidades. El administrador las da de baja usando `edo: false` en `PUT /api/Unidades/{id}`; si la unidad está referenciada, se conserva junto con los datos relacionados.

### Grupos IO

Ambos catálogos permiten consulta a cualquier usuario autenticado y alta/edición solo a administradores. No tienen eliminación física; el administrador los inactiva actualizando `edo` a `false` y los reactiva con `true` (`bit` 0/1 en la base). `nombre` es obligatorio y acepta hasta 50 caracteres.

- `IO_GrupoElectrico`: `GET /api/IO_GrupoElectrico`, `GET /api/IO_GrupoElectrico/{idGE}`, `POST /api/IO_GrupoElectrico` y `PUT /api/IO_GrupoElectrico/{idGE}`. `idGE` es autoincremental y no se manda en el alta.
- `IO_GrupoFuncional`: `GET /api/IO_GrupoFuncional`, `GET /api/IO_GrupoFuncional/{idGF}`, `POST /api/IO_GrupoFuncional` y `PUT /api/IO_GrupoFuncional/{idGF}`. `idGF` es autoincremental y no se manda en el alta.

Ambos `POST` reciben este formato:

```json
{
  "nombre": "Grupo principal",
  "edo": true
}
```

El `PUT` recibe los mismos campos. El detalle de un ID inexistente devuelve `404`.

### Puntos IO

Cualquier usuario autenticado puede consultar `GET /api/PuntosIO` y `GET /api/PuntosIO/{id}`. Solo SuperAdministrador puede editar con `PUT /api/PuntosIO/{id}`. Antes de guardar, la API vuelve a verificar `contrasenaActual` contra el hash de la cuenta autenticada; una contraseña incorrecta devuelve `401`. La contraseña se usa solo para la verificación y nunca forma parte de la respuesta ni se guarda en `PuntosIO`.

El cuerpo del `PUT` contiene `idGF`, `idGE`, `idUnidad`, `tag` (máximo 30 caracteres), `descripcion` (máximo 150), `tipoDato` (máximo 20), `tipoReg` (máximo 5), `dirCCEC`, `dirMB`, `edo`, `limMin`, `limMax` y `contrasenaActual`. Los IDs de grupo y unidad deben existir; si alguna referencia no existe, responde `400`. Un punto inexistente devuelve `404`.

En la tabla, los límites están almacenados en las columnas `Min` y `Max`. La API las mapea a sus propiedades y campos de solicitud `limMin` y `limMax`.

Ejemplo:

```json
{
  "idGF": 1,
  "idGE": 2,
  "idUnidad": 3,
  "tag": "PRESION_01",
  "descripcion": "Sensor de presión principal",
  "tipoDato": "int",
  "tipoReg": "HR",
  "dirCCEC": 10,
  "dirMB": 100,
  "edo": true,
  "limMin": 0,
  "limMax": 500,
  "contrasenaActual": "contraseña-del-admin"
}
```

### Mediciones de cinco minutos

Las seis vistas `vw_Medicion5M`, `vw_Medicion5M_PromedioHora`, `vw_Medicion5M_PromedioDia`, `vw_Medicion5M_PromedioSemana`, `vw_Medicion5M_PromedioMes` y `vw_Medicion5M_PromedioAnio` son de solo lectura y están disponibles para cualquier usuario autenticado. Cada consulta filtra por `idMedidor`, `idVar5M`, `fechaInicio`, `fechaFin` y `fase`; el rango de fechas incluye ambos extremos. Las fases son `1` A, `2` B y `3` C.

Primero el frontend obtiene controladores con `GET /api/ControladorRF`, elige un medidor de la propiedad `medidores` y después envía el ID de variable. La API de `Vars5M` se agregará posteriormente; cuando esté disponible, deberá relacionar cada variable con `Unidades` para que el frontend muestre su símbolo o nombre. Las vistas de medición no incluyen la unidad.

Rutas de lectura:

- `GET /api/Medicion5M/crudo`: filas con `intervalo` de `1` a `288` (bloques de 5 minutos: `1` = `00:00`–`00:05`, `288` = `23:55`–`24:00`) y `valor`.
- `GET /api/Medicion5M/promedio-hora`: `hora` entera de `0` a `23` y `valorPromedio`.
- `GET /api/Medicion5M/promedio-dia`: promedio diario.
- `GET /api/Medicion5M/promedio-semana`: filas diarias con `anio` y `semana`.
- `GET /api/Medicion5M/promedio-mes`: filas diarias con `anio` y `mes`.
- `GET /api/Medicion5M/promedio-anio`: promedio por mes con `anio` y `mes`; devuelve los meses que intersectan el rango solicitado.
- `GET /api/Medicion5M/energia-hora`: total de energía por hora para las variables P5M de energía (`P5M_EE`, `P5M_ER`, `P5M_ERI` a `P5M_ERIV`), solo en fase A. Cada fila trae `hora` (0 a 23), `horaTexto` (por ejemplo `13:00 - 14:00`), `fechaHora` (inicio de la hora, por ejemplo `2026-10-27T13:00:00`), `totalHora` (suma de los 12 intervalos de 5 minutos), `intervalos` (registros que tuvo la hora) y `acumuladoDia` (suma desde las 00:00). Si las 12 lecturas de una hora están en `NULL`, esa hora llega con `totalHora: null` (sin datos, no 0); `acumuladoDia` no suma las horas sin datos y solo es `null` si no hay datos desde las 00:00 hasta esa hora, así que para saber si una hora tiene datos hay que revisar `totalHora`. Recibe `idMedidor`, `fechaInicio`, `fechaFin` e `idVar5M` opcional (si se omite, devuelve todas las de energía); no recibe `fase`. Usa la vista `vw_Medicion5M_EnergiaHora`, que se crea con `Database/Scripts/20261028_VistaEnergiaHora.sql`. En bases donde las vistas ya existían, `Database/Scripts/20261201_CorregirHoraIntervalo.sql` corrige el cálculo de la hora en `vw_Medicion5M_EnergiaHora` y `vw_Medicion5M_PromedioHora` (`hora = (intervalo - 1) / 12`, porque `intervalo` va de 1 a 288).
- `GET /api/Medicion5M/energia-dia`, `energia-semana`, `energia-mes` y `energia-anio`: total de energía de las mismas variables y en fase A, por día, semana ISO (lunes a domingo), mes o año. Reciben los mismos parámetros que `energia-hora`. SQL Server suma las lecturas de 5 minutos de cada día y la API junta esos días por periodo: solo suma, nunca promedia. Cada total trae `inicio` y `fin` (los días del periodo que caen dentro del rango consultado), `etiqueta` (`2026-11-18`, `2026 · semana 47`, `2026-11` o `2026`), `anio`, `mes` o `semana` según el caso, `total` (null si no hubo ninguna lectura con valor), `registros` (lecturas de 5 minutos con valor que entraron), `registrosEsperados` (288 por cada día entre `inicio` y `fin`) y `completo` (true si están todas). Se devuelven todos los periodos del rango para cada variable con datos, aunque algún periodo no tenga lecturas. Usan la vista `vw_Medicion5M`; no requieren scripts nuevos.

Todas reciben los parámetros de consulta `idMedidor`, `idVar5M`, `fechaInicio` y `fechaFin` en formato `yyyy-MM-dd`, además de `fase`. Ejemplo: `GET /api/Medicion5M/crudo?idMedidor=4&idVar5M=2&fechaInicio=2026-10-01&fechaFin=2026-10-07&fase=1`. Si hay algunos registros pero faltan días o intervalos, se devuelven las filas existentes; si no hay ningún resultado en toda la consulta, responde `404` con un mensaje controlado. Filtros inválidos responden `400`.

Las rutas de `Medicion5M` son exclusivamente de consulta para cualquier usuario autenticado. No existe una ruta para modificar, agregar o eliminar mediciones; las vistas y la tabla base permanecen sin cambios por medio de esta API.

### Registros de eventos

La API consulta la tabla existente `EventosReg`. Cualquier usuario autenticado puede listar (`GET /api/EventosReg`) y consultar el detalle mediante los cuatro componentes de la clave: `idMedidor`, `idCtrlRF`, `idEvento` y `fecha`. Solo el rol `Administrador` puede agregar o editar; un registro no encontrado devuelve `404`.

El alta (`POST /api/EventosReg`) recibe los tres IDs y `fecha` como fecha ISO (`yyyy-MM-dd`), que juntos forman la clave, además de `consumo` como número. El tipo CLR `double` representa el tipo SQL Server `float` de doble precisión. Para consultar se usa `GET /api/EventosReg/{idMedidor}/{idCtrlRF}/{idEvento}/{fecha}`. En la edición (`PUT` con esa misma ruta), la clave permanece inmutable y el cuerpo contiene solamente `consumo`. Esta tabla no tiene campo `edo`, por lo que no ofrece baja lógica; tampoco expone eliminación física.

Ejemplo de alta:

```json
{
  "idMedidor": 4,
  "idCtrlRF": 2,
  "idEvento": 8,
  "fecha": "2026-10-05",
  "consumo": 125.75
}
```

Ejemplo de cuerpo para edición:

```json
{
  "fecha": "2026-10-06",
  "consumo": 128.5
}
```

### Iniciar sesión

Solicitud:

```json
{
  "correo": "admin@ejemplo.com",
  "contrasena": "contraseña"
}
```

Respuesta `200`:

```json
{
  "mensaje": "Inicio de sesión exitoso",
  "token": "<jwt>",
  "tokenType": "Bearer",
  "expiresIn": 3600,
  "expiresAtUtc": "2026-09-29T20:00:00Z",
  "idUsuario": 1
}
```

`expiresIn` se expresa en segundos y `expiresAtUtc` es la fecha de expiración UTC. Ambos valores y el claim `exp` del JWT se calculan con `Usuario.tiempoSesion` (en minutos) leído de la base al iniciar sesión. El frontend debe guardar `token` y enviarlo en las rutas protegidas como `Authorization: Bearer <token>`; puede usar `expiresAtUtc` para cerrar la sesión visualmente, pero el servidor siempre valida la expiración firmada del JWT. Si se cambia `tiempoSesion`, el cambio aplica al siguiente inicio de sesión; los tokens ya emitidos conservan su vencimiento original.

### Renovar el token

El cliente puede llamar a `POST /api/Auth/renew` cuando llegue a `expiresAtUtc - 60 segundos`, enviando el token todavía vigente en `Authorization: Bearer <jwt>`. La API solo acepta la renovación cuando resta un minuto o menos; si se solicita antes devuelve `400`. Si el token ya venció, la autenticación responde `401` y el usuario debe iniciar sesión de nuevo. La cuenta se consulta nuevamente y debe seguir activa. La respuesta `200` usa el mismo formato que el login y contiene un JWT nuevo con vigencia basada en el `tiempoSesion` actual. El frontend debe reemplazar el token guardado por el nuevo.

Las credenciales inválidas y las cuentas inactivas devuelven `401`. Los campos requeridos, formato de correo y mínimo de 8 caracteres se validan automáticamente y producen `400` si no son válidos.

### Usar rutas protegidas

Envía el token obtenido en cada solicitud administrativa:

```http
Authorization: Bearer <jwt>
```

El token incluye identificador, correo, nombre y rol. Expira según `tiempoSesion` del usuario, expresado en minutos. Las rutas administrativas requieren el rol `Administrador`; un usuario sin sesión válida recibe `401` y uno sin el rol recibe `403`.

### Crear y actualizar usuarios


`PUT /api/Users/{id}` recibe `correo`, `nombreUsuario`, `nombreCompleto` (si se omite, se conserva el que tenía), `rol` (3 SuperAdministrador, 1 Administrador, 2 Usuario), `edo` (`true` activo) y `tiempoSesion` (1 a 1440 minutos). Administrador recibe `403` si intenta asignar rol 3 o editar cualquier cuenta que ya tenga rol SuperAdministrador; solo SuperAdministrador puede editar esas cuentas. El frontend debería ocultar el botón Editar en las filas de SuperAdministrador, aunque la API aplica la restricción por sí misma.

Cualquier persona puede registrarse mediante `POST /api/Auth/register`, enviando `nombreCompleto`, `nombreUsuario`, `correo` y `contrasena`. La contraseña nueva debe tener de 8 a 16 caracteres, una mayúscula, una minúscula, un número y un carácter especial, sin espacios; letras acentuadas cuentan como letras. La API asigna siempre el rol `Usuario`; los correos duplicados devuelven `409` y los datos inválidos `400`. El login no aplica estas reglas a contraseñas ya guardadas. La cuenta registrada queda **inactiva** (`edo = false`): no puede iniciar sesión hasta que un Administrador o SuperAdministrador la apruebe activándola con `PUT /api/Users/{id}` y `edo: true`. Mientras tanto, el login responde `401` con el mensaje de cuenta pendiente de aprobación o desactivada.

El `nombreUsuario` también sirve para iniciar sesión, así que es único: no se distinguen mayúsculas ni espacios de más ("Ana López" y "ana  lópez" son el mismo). Puede llevar espacios, tiene de 3 a 50 caracteres y no puede llevar `@`, para que el login sepa si se escribió un correo o un nombre. La API lo guarda sin espacios al inicio o al final y con un solo espacio entre palabras. Un nombre repetido en el registro responde `409`; al editar una cuenta con el nombre de otra, `400`. `POST /api/Auth/login` recibe `{ "usuario": "<correo o nombre de usuario>", "contrasena": "..." }`; por compatibilidad también acepta el campo `correo`, que igual puede llevar un nombre de usuario. Para que la base también impida repetidos hay que correr `Database/Scripts/20261125_NombreUsuarioUnico.sql`: limpia los espacios de los nombres, muestra los repetidos si los hay (y se detiene sin cambiar nada) y crea el índice único `UX_Usuario_nombreUsuario`.

El `nombreCompleto` (nombre y apellidos) va aparte del nombre de usuario: es obligatorio en el registro, tiene de 3 a 100 caracteres, se guarda sin espacios de más y **sí se puede repetir**, porque no sirve para iniciar sesión. Es el nombre que se muestra en el sistema y en el correo del código de verificación; el JWT lo lleva en el claim `nombreCompleto` (el claim `name` sigue siendo el nombre de usuario). La columna se crea con `Database/Scripts/20261129_NombreCompleto.sql`, que a las cuentas existentes les copia su nombre de usuario como nombre completo. **Hay que correrlo antes de usar esta versión de la API**: sin la columna, el login y la pantalla de Usuarios fallan con `Invalid column name 'nombreCompleto'`.

Cambio de contraseña con código de verificación (igual para Usuario, Administrador y SuperAdministrador; es el único camino para cambiar una contraseña):

1. `POST /api/Contrasena/solicitar-codigo` con `{ "correo": "..." }`. Si el correo pertenece a una cuenta activa, envía un código de 6 dígitos. Siempre responde `200` con el mismo mensaje, exista o no la cuenta.
2. (Opcional) `POST /api/Contrasena/verificar-codigo` con `{ "correo": "...", "codigo": "123456" }`. Responde `200` con `{ "mensaje": "Código válido." }` o `400` con `{ "mensaje": "Código inválido o vencido." }`. No marca el código como usado; sirve para que el frontend muestre la pantalla de contraseña nueva solo con un código correcto. Un código incorrecto suma un intento igual que en `restablecer`.
3. `POST /api/Contrasena/restablecer` con `{ "correo": "...", "codigo": "123456", "nuevaContrasena": "..." }`. Vuelve a validar el código (aunque ya se haya verificado) y lo marca como usado. La contraseña nueva sigue la misma política que el registro y debe ser distinta de la actual.

El código vence en 15 minutos, solo se usa una vez, se invalida tras 5 intentos incorrectos (contando los de `verificar-codigo` y `restablecer`) y no se puede pedir otro antes de 60 segundos; solo se guarda su hash. Ningún Administrador ni SuperAdministrador puede cambiar la contraseña de otra cuenta, porque el código solo llega al dueño del correo. Requiere la tabla `RecuperacionContrasena` (`Database/Scripts/20261118_RecuperacionContrasena.sql`).

El correo se envía por SMTP con la sección `Email` de la configuración: `Email:Host`, `Email:Puerto` (587 por defecto), `Email:Usuario`, `Email:Contrasena`, `Email:Remitente` (por defecto el usuario), `Email:NombreRemitente` (por defecto `MedicionPQ`) y `Email:UsarSsl` (true por defecto). Con Gmail se usa `smtp.gmail.com`, puerto 587 y una contraseña de aplicación (https://myaccount.google.com/apppasswords) de la misma cuenta que `Email:Usuario`; los espacios con que Google la muestra se quitan solos. Si el envío falla, el código se invalida para que el usuario pueda pedir otro sin esperar, y el log indica qué revisar. La contraseña va en User Secrets o en variables de entorno (`Email__Contrasena`), nunca en `appsettings.json`. En desarrollo, si no hay `Email:Host`, el correo se muestra solo en la consola (modo prueba) y no se envía.

Los usuarios se devuelven como DTO con `idUsuario`, `correo`, `nombreUsuario`, `nombreCompleto`, `rol`, `edo` y `tiempoSesion`; el hash nunca se devuelve.

## Organización del código

- `Program.cs`: registra controladores, EF Core, servicios, JWT, CORS, Swagger y el orden de middlewares.
- `Controllers/`: define rutas HTTP, códigos de respuesta y autorización; delega reglas a servicios.
- `Services/`: implementa autenticación, administración de usuarios, generación de JWT y hash de contraseñas.
- `Data/AppDbContext.cs`: contexto de Entity Framework, entidades del dominio y mapeos de las vistas de medición.
- `Modelos/`: entidad persistida, solicitudes de entrada y DTOs de respuesta.
- `Tests/`: pruebas unitarias existentes para autenticación y servicios de usuarios.
- `Tools/MigrateAdminPassword/`: herramienta auxiliar para migrar la contraseña de administrador.

## Notas de integración

- El frontend debe enviar el token como `Authorization: Bearer ...` en las rutas protegidas.
- El estado inactivo impide iniciar sesión; usuarios inactivos tampoco deben conservar un token válido en el cliente.
- `GET /api/Users` y `GET /api/Users/admins` devuelven arreglos, incluso cuando no hay resultados.
- Errores de validación del modelo usan la respuesta estándar `400` de ASP.NET Core; otros errores de negocio devuelven `{ "mensaje": "..." }`.

## Inicio local para integrar el frontend

Estos pasos se ejecutan desde la carpeta del repositorio. Requieren el SDK de .NET 10 y una instancia de SQL Server/LocalDB con la base de datos y la tabla `Usuario` listas.

1. Configura la conexión `ConnectionStrings:DefaultConnection` para tu SQL Server en User Secrets (recomendado) o en una variable de entorno. No subas credenciales de base de datos al repositorio.
2. Cada desarrollador genera y guarda su propia clave JWT localmente. No copies una clave de otra persona ni la envíes al frontend:

```powershell
$bytes = New-Object byte[] 48
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$key = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:Key" $key --project .\MedicionPQ.csproj
dotnet user-secrets set "Jwt:Issuer" "MedicionPQ" --project .\MedicionPQ.csproj
dotnet user-secrets set "Jwt:Audience" "MedicionPQUsuarios" --project .\MedicionPQ.csproj
```

3. Inicia la API con el perfil HTTPS: `dotnet run --launch-profile https --project .\MedicionPQ.csproj`. La API publica `https://localhost:7090` y `http://localhost:5201`; Swagger queda en `https://localhost:7090/swagger`. Si el certificado local no estÃ¡ confiado, ejecuta `dotnet dev-certs https --trust` y acepta el diÃ¡logo del sistema.
4. Configura el front para llamar a la URL de la API. Si usa Vite, puede crear un archivo local `.env.local` (no subirlo si contiene valores privados) con, por ejemplo:

```env
VITE_API_BASE_URL=https://localhost:7090
```

El nombre `VITE_API_BASE_URL` es una convención de ejemplo: el frontend debe leer el nombre que use su código. En desarrollo, la API permite por defecto el origen `http://localhost:5173`; si el front corre en otro origen, actualiza `Frontend:AllowedOrigins` en `appsettings.Development.json` con el origen exacto (esquema, host y puerto, sin barra final).

5. El front inicia sesión con `POST /api/Auth/login`, conserva el `token` de la respuesta y lo manda en solicitudes protegidas como `Authorization: Bearer <token>`. El front nunca recibe ni configura `Jwt:Key`.

Cada integrante configura sus propios User Secrets en su equipo. Para desplegar, configura `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience` y la cadena de conexión como secretos/variables del entorno del backend; permite en CORS solo el origen HTTPS publicado del frontend. No reutilices el secreto local y no guardes secretos en Git.

## Administrador inicial

Después de crear la base de datos y la tabla `Usuario`, la API puede insertar el primer SuperAdministrador durante el arranque. Configura temporalmente `BootstrapAdmin:Password` en User Secrets para desarrollo o `BootstrapAdmin__Password` como secreto/variable del backend en el despliegue. Opcionalmente configura `BootstrapAdmin:Email` / `BootstrapAdmin__Email`; si se omite, se usa `admin@gmail.com`.

Ejemplo local, desde la carpeta del proyecto:

```powershell
dotnet user-secrets set "BootstrapAdmin:Email" "admin@gmail.com" --project .\MedicionPQ.csproj
dotnet user-secrets set "BootstrapAdmin:Password" "<contraseña inicial>" --project .\MedicionPQ.csproj
```

La contraseña configurada para el bootstrap también debe cumplir la política de 8 a 16 caracteres, mayúscula, minúscula, número, carácter especial y sin espacios. Al iniciar, la API crea la cuenta si todavía no existe ningún SuperAdministrador. Guarda la contraseña con `PasswordService`, por lo que el login puede verificarla con el mismo algoritmo. Si ya hay un SuperAdministrador, no modifica ni duplica cuentas. Retira `BootstrapAdmin:Password` de la configuración después de crear la cuenta; la API no necesita ese secreto para los siguientes arranques. Esta inicialización inserta datos en una tabla ya creada, no reemplaza la creación del esquema de la base.

## Consulta de logs

Todas las rutas de `/api/Logs` son para `Administrador` y `SuperAdministrador`.

`GET /api/Logs/buscar` recorre todos los archivos de un rango de días y devuelve una página de resultados. Para ver todo lo que se generó se piden las páginas `1`, `2`, … hasta `totalPaginas`.

| Parámetro | Por defecto | Descripción |
|---|---|---|
| `desde` | igual a `hasta` | Primer día (`AAAA-MM-DD`). |
| `hasta` | hoy | Último día (`AAAA-MM-DD`). El rango puede abarcar hasta 366 días. |
| `nivel` | todos | `INF`, `WRN`, `ERR` o `FTL`. |
| `buscar` | sin filtro | Texto que debe aparecer en la entrada (hasta 200 caracteres, sin distinguir mayúsculas). Sirve, por ejemplo, para `IdMedidor=3002`, un correo de usuario o `ConexionMedidor/armonicos`. |
| `pagina` | `1` | Página a devolver. |
| `tamanoPagina` | `100` | Entre `1` y `500`. |
| `orden` | `recientes` | `recientes` (lo último primero) o `antiguos` (en el orden en que ocurrió, útil para seguir una secuencia de tramas). |

Ejemplo: `GET /api/Logs/buscar?desde=2026-11-01&hasta=2026-12-02&nivel=ERR&buscar=IdMedidor=3002&pagina=1`

```json
{
  "desde": "2026-11-01",
  "hasta": "2026-12-02",
  "pagina": 1,
  "tamanoPagina": 100,
  "total": 2,
  "totalPaginas": 1,
  "entradas": [
    {
      "fechaHora": "2026-12-01 14:15:57",
      "nivel": "ERR",
      "texto": "2026-12-01 14:15:57 [ERR] superadmin@... POST /api/ConexionMedidor/armonicos -> 503 (676 ms)"
    }
  ]
}
```

`texto` es la entrada completa; si trae una excepción incluye también sus líneas de detalle. Los días sin archivo no generan error: simplemente no aportan entradas (`total = 0` si no hay nada). Un parámetro inválido responde `400` con `mensaje`.

`GET /api/Logs` (un solo día, últimas `maximo` entradas) y `GET /api/Logs/archivos` siguen funcionando igual que antes.

## Bitácora de Recolección

La tabla `ResumenRecoleccion` es la bitácora del programa de recolección: guarda, por día, el resultado de recolectar cada variable y fase de cada medidor. **La API solo la lee**; no tiene ninguna operación que escriba en ella (la bitácora propia de la API son los logs). Solo pueden consultarla SuperAdministrador y Administrador.

`GET /api/ResumenRecoleccion?fecha=2026-12-02` devuelve todas las filas de ese día con las columnas de la tabla, ordenadas por `idCtrlRF`, `idMedidor`, `idVar5M` y `fase` (por número). En `idCtrlRF`, `idMedidor` e `idVar5M` va el nombre al que apuntan en lugar del número: `ControladorRF.nombre`, `MedidorQP.descripcion` y `Vars5M.nombre`:

```json
[
  {
    "id": 123, "idCtrlRF": "LABElectronica", "idMedidor": "MedidorPruebaPQ1",
    "fecha": "2026-12-02", "idVar5M": "Voltaje", "fase": 1,
    "horaInicioRec": "10:18:15", "horaFinRec": "10:32:40", "duracionRec": "00:14:25",
    "resultado": "Completo"
  }
]
```

- `fecha` es obligatoria (`AAAA-MM-DD`); si falta o no es válida responde `400`. Un día sin recolección devuelve `[]`.
- No hay paginación: son pocas filas por día (194 el 2026-12-02).
- `resultado` es `Completo`, `Incompleto` o `SinDatos`. `duracionRec` es `null` cuando la tabla no la tiene.
- La tabla no tiene llaves foráneas: si un controlador, medidor o variable ya no existe, la fila sale igual y en esa columna va su id como texto (p. ej. `"idMedidor": "99"`).
- Un medidor sin filas ese día no aparece en la respuesta.

`GET /api/ResumenRecoleccion/fechas` devuelve las fechas que tienen recolección, sin repetir y de la más reciente a la más antigua (`["2026-12-02", "2026-12-01", ...]`), para el selector de fecha.
