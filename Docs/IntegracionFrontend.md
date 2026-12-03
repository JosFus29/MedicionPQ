# Integración del frontend con medidores

Esta API permite que el frontend inicie sesión, consulte los medidores registrados y solicite conexión por el identificador del medidor. El frontend no envía `dirRed`, `dirRF` ni configuración serial; la API obtiene esos datos de la base de datos y de los JSON del servidor.

## Direcciones locales de la API

En el perfil de desarrollo actual:

- HTTPS: `https://localhost:7090`
- HTTP: `http://localhost:5201` (la API redirige a HTTPS)

Usa HTTPS desde el navegador y confía el certificado local de desarrollo de .NET si el navegador lo solicita.

## Autenticación

1. Llama `POST /api/Auth/login` con correo y contraseña:

   ```json
   {
     "correo": "admin@ejemplo.com",
     "contrasena": "contraseña"
   }
   ```

2. Guarda el campo `token` de la respuesta y envíalo como `Authorization: Bearer <token>` en las rutas protegidas.
3. Todas las rutas de `/api/ConexionMedidor` (conectar, sincronizar y lecturas en línea) están disponibles para cualquier usuario autenticado: `SuperAdministrador`, `Administrador` o `Usuario`.
4. `GET /api/MedidoresQP` sigue requiriendo rol `Administrador` o `SuperAdministrador`. Para que un `Usuario` elija el medidor, el frontend puede usar `GET /api/ControladorRF`, que está abierto a cualquier usuario autenticado y trae los medidores de cada controlador en la propiedad `medidores`.

## Mostrar medidores para seleccionar

`GET /api/MedidoresQP`

Encabezado requerido:

```text
Authorization: Bearer <token>
```

Respuesta `200 OK`:

```json
[
  {
    "idMedidor": 1,
    "descripcion": "Medidor principal",
    "edo": 10,
    "idCtrlRF": 2
  }
]
```

El frontend debe conservar `idMedidor` como valor seleccionado. Estados actuales: `0` inactivo, `10` activo, `11` en uso y `20` en mantenimiento. La API devuelve el catálogo completo; el frontend puede mostrar el estado y deshabilitar los que no deba ofrecer.

## Solicitar conexión

`POST /api/ConexionMedidor/conectar`

Encabezados requeridos:

```text
Authorization: Bearer <token>
Content-Type: application/json
```

Cuerpo:

```json
{
  "idMedidor": 1
}
```

Respuestas principales:

- `200 OK`: `{"conectado":true,"mensaje":"Conexión establecida."}`
- `400 Bad Request`: solicitud o datos de dirección inválidos.
- `401 Unauthorized`: falta el token o expiró.
- `404 Not Found`: no existe ese `idMedidor`.
- `503 Service Unavailable`: la DLL no consiguió establecer comunicación con el medidor, lanzó una excepción al conectar, el `dirRed` del medidor no cabe en el `ushort` de la DLL, o el puerto estuvo ocupado por otra solicitud más de 30 s (en ese caso conviene reintentar).

Ejemplo JavaScript:

```js
const respuesta = await fetch(`${API_URL}/api/ConexionMedidor/conectar`, {
  method: "POST",
  headers: {
    "Authorization": `Bearer ${token}`,
    "Content-Type": "application/json"
  },
  body: JSON.stringify({ idMedidor: medidorSeleccionado.idMedidor })
});

const resultado = await respuesta.json();
```

## CORS

La política `Frontend` ya lee la lista permitida desde `Frontend:AllowedOrigins`. Agrega el origen exacto donde se ejecuta el frontend (esquema, host y puerto), por ejemplo en configuración local:

```json
"Frontend": {
  "AllowedOrigins": [
    "http://localhost:5173"
  ]
}
```

Para producción, configura el dominio publicado del frontend mediante configuración del entorno. También puede usarse la variable de entorno `Frontend__AllowedOrigins__0`. No uses `*` para el despliegue; configura únicamente los orígenes que alojan el frontend.

## Comunicación con el medidor

El servidor donde corre la API debe tener conectado el dispositivo RF en el COM configurado en `Jsons/TransporteConfig.json`. `Jsons/ProtocoloConfig.json` controla `UsarRF`. La dirección RF del medidor se obtiene de la base de datos mediante `idMedidor`.

Los dos archivos se pueden cambiar **en vivo**, sin reiniciar la API (ver la sección siguiente).

## Configuración de comunicación en vivo

Rutas para `SuperAdministrador` y `Administrador` (un `Usuario` recibe `403`):

| Método | Ruta | Archivo |
|---|---|---|
| `GET` | `/api/ConfiguracionComs/protocolo` | `Jsons/ProtocoloConfig.json` |
| `PUT` | `/api/ConfiguracionComs/protocolo` | `Jsons/ProtocoloConfig.json` |
| `GET` | `/api/ConfiguracionComs/transporte` | `Jsons/TransporteConfig.json` |
| `PUT` | `/api/ConfiguracionComs/transporte` | `Jsons/TransporteConfig.json` |

### Cuándo se aplica el cambio

1. El `PUT` valida los valores y guarda el archivo. **No** toca el puerto en ese momento.
2. La siguiente operación con cualquier medidor (`conectar`, `sincronizar`, `instantaneos`, `variables5min`, `consumos`, `calidadpotencia`, `armonicos`, `fasores`, `multiplicadores`, `limitesalarmas`, `identificadores`, `fechahora`, `firmware`) toma el turno exclusivo del puerto, detecta que el archivo cambió y aplica la configuración nueva a la DLL antes de hablar con el medidor. Si en ese momento hay una lectura en curso, el cambio espera a que termine; nunca se cambia el puerto a la mitad de una lectura.
3. Lo mismo pasa si alguien edita los archivos a mano en el servidor: también se detecta en la siguiente operación.

Si la configuración guardada no se puede aplicar (archivo inválido editado a mano, o la DLL lanza una excepción), la operación con el medidor responde `503` con `mensaje` explicando el problema y no se habla con el medidor. Si el COM configurado no existe o está ocupado, la DLL no lanza error: la operación termina con `conectado = false` y el detalle queda en el log (`GET /api/Logs`).

### Cómo editar

El `PUT` reemplaza el archivo completo. Haz `GET`, cambia los campos y envía el objeto entero. Un campo que no envíes toma su valor por defecto (por ejemplo `0` o `false`) y casi siempre hará que la validación responda `400`.

- `200 OK`: devuelve la configuración guardada.
- `400 Bad Request`: algún valor no es válido; la respuesta indica cuál. El archivo no se modifica.
- `500`: el archivo no existe, no es un JSON válido (`GET`) o no se pudo escribir (`PUT`); `mensaje` trae el detalle.

### Protocolo (`/api/ConfiguracionComs/protocolo`)

```json
{
  "id": 1,
  "tipoTransporte": 1,
  "dataPacker": 1,
  "usarRF": true,
  "pubTramasRxTx": true,
  "timeoutRx": 5000
}
```

| Campo | Valores | Significado |
|---|---|---|
| `id` | `1` o `2` | Protocolo: `1` = ComsCEC, `2` = Modbus RTU. |
| `tipoTransporte` | `1` | Por ahora solo serial (`1`). Ethernet (`2`) se rechaza con `400`. |
| `dataPacker` | `0` a `4` | Orden de bytes: `0` BigEndian, `1` LittleEndian, `2` BytesSwap, `3` WordSwap, `4` ByteAndWordSwap. |
| `usarRF` | `true` / `false` | Si la DLL envía la dirección RF del medidor antes de cada solicitud. |
| `pubTramasRxTx` | `true` / `false` | Si las tramas enviadas y recibidas se escriben en el log. |
| `timeoutRx` | `101` a `120000` | Milisegundos que la DLL espera la respuesta del medidor en cada intento. Opcional en el archivo: si falta, se usa `5000`. |

Cambiar cualquier campo del protocolo hace que la DLL recree protocolo y transporte: cierra el COM y lo vuelve a abrir.

### Transporte (`/api/ConfiguracionComs/transporte`)

```json
{
  "serialParams": {
    "com": "COM7",
    "baudRate": 115200,
    "paridad": 0,
    "bitsDatos": 8,
    "bitsParo": 1,
    "timeout": 5000
  },
  "ethernetParams": {
    "ip": "200.0.113.62",
    "port": 5000,
    "timeout": 6000
  }
}
```

| Campo | Valores | Significado |
|---|---|---|
| `serialParams.com` | `COM1` … `COM999` | Puerto serial del servidor donde está el dispositivo RF. |
| `serialParams.baudRate` | `300` a `4000000` | Velocidad en baudios. |
| `serialParams.paridad` | `0` a `4` | `0` None, `1` Odd, `2` Even, `3` Mark, `4` Space. |
| `serialParams.bitsDatos` | `5` a `8` | Bits de datos. |
| `serialParams.bitsParo` | `1` a `3` | `1` One, `2` Two, `3` OnePointFive. |
| `serialParams.timeout` | `1` a `120000` | Timeout de lectura/escritura del puerto, en ms. |
| `ethernetParams.*` | | Se guardan y validan (`ip` obligatoria, `port` `1` a `65535`, `timeout` `1` a `120000`), pero no se usan mientras `tipoTransporte` sea `1`. |

Cambiar solo `serialParams` reconfigura el puerto (la DLL lo cierra, aplica los valores y lo vuelve a abrir). Cambiar solo `ethernetParams` no afecta la comunicación actual.

En el archivo los nombres van en PascalCase (`SerialParams`, `BaudRate`, …); la API acepta y devuelve camelCase como el resto de las rutas. Si editas el archivo a mano, se aceptan ambos.

## Conectar y sincronizar son operaciones distintas

`POST /api/ConexionMedidor/conectar` solo solicita conexión. No sincroniza el medidor.

`POST /api/ConexionMedidor/sincronizar` ejecuta una secuencia independiente: la API llama primero a `Conectar` y, si la DLL confirma la conexión, llama a `Sincronizar` con el punto configurado en el servidor. Ambas llamadas se serializan juntas para que otra solicitud no interfiera con el puerto.

El frontend no necesita llamar antes a `/conectar` para usar `/sincronizar`: esta ruta conecta como primer paso de su propia operación. Usa `/conectar` cuando solo se quiera comprobar o establecer la conexión, y `/sincronizar` cuando se necesiten las dos etapas.

La petición del frontend es la misma y no incluye la dirección del punto:

```json
{
  "idMedidor": 1
}
```

Respuesta cuando ambas etapas tienen éxito (`200 OK`):

```json
{
  "conectado": true,
  "sincronizado": true,
  "mensaje": "Conexión y sincronización establecidas."
}
```

Si conecta pero no sincroniza, responde `503 Service Unavailable` con `conectado: true` y `sincronizado: false`. Si no conecta, no intenta sincronizar y devuelve ambos indicadores en `false`.

El servidor usa `Sincronizacion:Punto:IdPunto` (actualmente `114`) para localizar el registro de la tabla `PuntosIO`. La API toma el `Tag` y `DirCCEC` de ese registro; copia `DirCCEC` al campo `PuntoIODto.DirComsCEC` que exige la DLL para SimIV. El `IdPunto` solo selecciona el registro en la base de datos: no se envía a la DLL. `/sincronizar` responde `503` si no existe el `IdPunto` configurado o si `DirCCEC` no cabe en el `ushort` de la DLL.

## Solicitar lecturas por grupo funcional

Todas estas rutas funcionan igual: el frontend solo manda `idMedidor`, la API carga de `PuntosIO` los registros activos (`Edo = 1`) del grupo funcional (`IdGF`, tabla `IO_GrupoFuncional`), conecta con el medidor y llama al método de la DLL que corresponde al grupo.

| Ruta (`POST`) | Grupo | `IdGF` | Método de la DLL |
|---|---|---|---|
| `/api/ConexionMedidor/instantaneos` | Instantáneos | `1` | `SolInstT` |
| `/api/ConexionMedidor/variables5min` | Variables 5 minutales (UV5M) | `2` | `SolUV5M` |
| `/api/ConexionMedidor/consumos` | Consumos | `3` | `SolConsumos` |
| `/api/ConexionMedidor/calidadpotencia` | Calidad de la potencia | `5` | `SolCalPot` |

```json
{
  "idMedidor": 1
}
```

Para cada punto, la API copia `Tag`, `DirCCEC` a `PuntoIODto.DirComsCEC` y `DirMB` a `PuntoIODto.DirModbus`. La DLL escribe el valor recibido en `PuntoIODto.Valor`. Siempre se pide el grupo completo; los puntos inactivos no se piden ni aparecen en la respuesta.

Respuesta `200`: un arreglo con solo los datos para mostrar de cada punto, en el orden de sus direcciones:

```json
[
  { "idGE": 1, "tag": "VA", "descripcion": "Voltaje fase A", "valor": 127.3 },
  { "idGE": 1, "tag": "IA", "descripcion": "Corriente fase A", "valor": 4.8 }
]
```

`idGE` es el grupo eléctrico del punto (en puntos por fase: `1` = A, `2` = B, `3` = C), `descripcion` viene de `PuntosIO.Descripcion` y `valor` es lo que escribió la DLL (`null` si no devolvió valor).

Si algo falla, la respuesta trae solo `{ "mensaje": "..." }`.

Ejemplo de llamada desde el frontend:

```js
// ruta: "instantaneos", "variables5min", "consumos" o "calidadpotencia"
async function solicitarGrupo(apiUrl, token, ruta, idMedidor) {
  const respuesta = await fetch(`${apiUrl}/api/ConexionMedidor/${ruta}`, {
    method: "POST",
    headers: {
      "Authorization": `Bearer ${token}`,
      "Content-Type": "application/json"
    },
    body: JSON.stringify({ idMedidor })
  });

  const resultado = await respuesta.json();

  if (!respuesta.ok) {
    throw new Error(resultado.mensaje ?? `Error HTTP ${respuesta.status}`);
  }

  return resultado; // arreglo de { idGE, tag, descripcion, valor }
}
```

La operación completa (conexión y solicitud) se mantiene serializada para evitar que otra petición use el puerto COM al mismo tiempo. Responde `503` si no se pudo conectar, la DLL no confirmó la lectura, no hay puntos activos con ese `IdGF`, el puerto estuvo ocupado por otra solicitud más de 30 s o alguna dirección no cabe en el `ushort` que requiere la DLL.

## Solicitar puntos de ajuste

El apartado "Puntos de ajuste" del front se llena con una ruta por sección; cada una es una conexión aparte con el medidor. Funcionan igual que las lecturas por grupo funcional (mismo cuerpo `{ "idMedidor": 1 }`, mismos códigos de respuesta), con dos diferencias: los puntos se filtran por `IdGF` **e** `IdGE`, porque varias secciones comparten `IdGF = 4` (Setpoints), y cada punto de la respuesta trae además su `tipoDato` de `PuntosIO`.

| Ruta (`POST`) | Sección | `IdGF` | `IdGE` | Puntos actuales | Método de la DLL |
|---|---|---|---|---|---|
| `/api/ConexionMedidor/multiplicadores` | Multiplicadores | `4` | `6` | `MULT_IA`, `MULT_IB`, `MULT_IC`, `MULT_VA`, `MULT_VB`, `MULT_VC` (FLOAT32) | `SolMult` |
| `/api/ConexionMedidor/limitesalarmas` | Límites de alarmas | `4` | `7` | `ALTO_V`, `BAJO_V`, `MAX_I`, `DESB_V`, `DESB_I`, `THD_V`, `THD_I` (FLOAT32) | `SolLimAlarms` |
| `/api/ConexionMedidor/identificadores` | Identificadores | `4` | `8` y `9` | `DIR_RED` (Int16), `NUM_SERIE1` (STRING), `TIPO_MED` (Int16) | `SolIDs` |
| `/api/ConexionMedidor/fechahora` | Fecha y hora | `4` | `10` | `FECHA_HORA` (BCD) | `SolFechaHora` |
| `/api/ConexionMedidor/firmware` | Firmware | — | — | `FIRMWARE` (STRING), se busca por `Tag` | `SolFirmware` |

Los puntos se piden en el orden de su `DirCCEC`. El firmware no se busca por `IdGF`/`IdGE` sino por su `Tag`: el punto activo con `Tag = FIRMWARE`. `fechahora` y `firmware` envían a la DLL un solo punto: si hay más de un punto activo que cumple el filtro (mismo `IdGF`/`IdGE`, o el mismo `Tag`), la API responde `503` sin llamar a la DLL.

Respuesta `200` (ejemplo de `/multiplicadores`):

```json
[
  { "idGE": 6, "tag": "MULT_IA", "descripcion": "Multiplicador de corriente, fase A", "tipoDato": "FLOAT32", "valor": 1.0 },
  { "idGE": 6, "tag": "MULT_IB", "descripcion": "Multiplicador de corriente, fase B", "tipoDato": "FLOAT32", "valor": 1.0 }
]
```

`valor` es lo que escribió la DLL, sin conversión (`null` si no devolvió valor); `tipoDato` indica cómo interpretarlo. Las lecturas por grupo funcional no incluyen `tipoDato`. El ejemplo `solicitarGrupo` de la sección anterior sirve igual, pasando como `ruta` `"multiplicadores"`, `"limitesalarmas"`, `"identificadores"`, `"fechahora"` o `"firmware"`.

## Solicitar armónicos

`POST /api/ConexionMedidor/armonicos` lee, en una sola conexión, **solo** los armónicos que pide el front: una variable (voltaje o corriente) en las fases indicadas.

```json
{
  "idMedidor": 1,
  "variable": "I",
  "fases": [1, 2]
}
```

| Campo | Valores |
|---|---|
| `variable` | `"V"` (voltaje, Tags `ARM_V*`) o `"I"` (corriente, Tags `ARM_I*`) |
| `fases` | `IdGE` de las fases: `1` = A, `2` = B, `3` = C. Al menos una y sin repetir |

Si `variable` o `fases` no cumplen esto, responde `400`.

La API carga de `PuntosIO` solo los registros activos (`Edo = 1`) con `IdGF = 6`, cuyo `Tag` empieza con `ARM_V` o `ARM_I` según la variable y cuyo `IdGE` está en `fases`. Envía cada uno a la DLL como `PuntoIODto` (`Tag`, `DirCCEC` → `DirComsCEC`, `DirMB` → `DirModbus`) con su `IdGE` como fase, mediante `SolArmonicos(medidor, fase, punto)`. La DLL decide qué leer a partir del `Tag` (`ARM_VA`, `ARM_VB`, `ARM_VC`, `ARM_IA`, `ARM_IB` o `ARM_IC`).

Respuesta `200`: un arreglo con solo los puntos pedidos, ordenado por `idGE`:

```json
[
  { "idGE": 1, "tag": "ARM_IA", "descripcion": "Armónicos de corriente fase A", "valores": [100.0, 2.3, 0.8] },
  { "idGE": 2, "tag": "ARM_IB", "descripcion": "Armónicos de corriente fase B", "valores": [100.0, 1.9, 0.6] }
]
```

`idGE` identifica la fase, `descripcion` viene de `PuntosIO.Descripcion` y `valores` conserva el orden en que la DLL entrega los armónicos.

Si algo falla, la respuesta trae solo un mensaje:

```json
{ "mensaje": "No hay punto activo de armónicos (ARM_I*, IdGF = 6) para la(s) fase(s): C (IdGE = 3)." }
```

- `404`: el medidor no existe.
- `503`: no se pudo conectar, alguno de los puntos no devolvió valores (el mensaje dice qué `Tag`), alguna fase pedida no tiene punto activo para esa variable (en ese caso no se llama a la DLL), el puerto estuvo ocupado más de 30 s o alguna dirección no cabe en el `ushort` de la DLL.

## Solicitar fasores

`POST /api/ConexionMedidor/fasores` lee en vivo los instantáneos y devuelve, por fase, el voltaje, la corriente, el factor de potencia y el fasor de corriente, listos para mostrar y dibujar el diagrama fasorial. Recibe el mismo cuerpo que las demás lecturas:

```json
{
  "idMedidor": 1
}
```

La API pide a la DLL con `SolInstT`, en una sola conexión, **todos** los instantáneos activos (`Edo = 1`, `IdGF = 1`), igual que `/api/ConexionMedidor/instantaneos`, y de la respuesta usa solo estos 15 `Tag`. Se pide el grupo completo porque la DLL reparte los valores en orden y no por dirección: si se le piden puntos sueltos con huecos entre sus direcciones, los valores se corren de lugar.

| Fase | Potencia activa | Potencia reactiva | Factor de potencia | Voltaje | Corriente | Voltaje de referencia (horario) |
|---|---|---|---|---|---|---|
| A | `PA` | `PRA` | `FPA` | `VA` | `IA` | 0° |
| B | `PB` | `PRB` | `FPB` | `VB` | `IB` | 120° |
| C | `PC` | `PRC` | `FPC` | `VC` | `IC` | 240° |

Si falta alguno de los 15 puntos, está inactivo o está repetido, la API no llama a la DLL y responde `503` con un `mensaje` que dice cuáles.

### Cálculo (por fase)

El fasor se calcula **solo** con P, PR y FP. El voltaje y la corriente no intervienen en el cálculo: se devuelven para mostrarlos y para dar el largo de las flechas.

1. La DLL ya entrega todos los valores en su formato final (FP entre `-1` y `1`, V en volts, I en amperes); la API no los escala. El FP solo se limita a `-1..1` por si llega con ruido (por ejemplo `1.0003`).
2. `anguloFactorPotencia` (phi) = arccos(FP), en grados.
3. Cuadrante según el signo del FP (positivo = consumo, negativo = generación) y luego el de la potencia reactiva (PR), y `anguloDesfase` (theta_lag). El signo de P no decide el cuadrante:

   | Cuadrante | Signos | Tipo | theta_lag |
   |---|---|---|---|
   | I | FP > 0, PR > 0 | Consumo inductivo | phi |
   | II | FP < 0, PR > 0 | Generación capacitiva | phi |
   | III | FP < 0, PR < 0 | Generación inductiva | 360 − phi |
   | IV | FP > 0, PR < 0 | Consumo capacitivo | 360 − phi |

4. `anguloCorriente` = (ángulo del voltaje + theta_lag) mod 360, de 0 a menos de 360, **en sentido horario**. `anguloCorriente180` es el mismo ángulo de −180 a 180. Es la fórmula 3 del cálculo original (que mide en sentido antihorario con VB = 240° y VC = 120°) expresada en sentido horario: cada flecha queda exactamente en la misma posición del diagrama.
5. `potenciaAparente` (S) = raíz(P² + PR²), en las mismas unidades que las potencias.

Casos especiales:

- **Sin carga** (P y PR valen 0): `tipo: "Sin carga"`, ángulos de corriente y phi en `null` (no hay corriente que dibujar). `voltaje` y `corriente` sí traen su valor, para dibujar al menos la flecha de voltaje con `anguloVoltaje`.
- **Valor que no llegó**: ese campo va en `null` en su fase (mostrar "—"). Si el que falta es P, PR o FP, la fase sale con `tipo: "Sin lectura"` y los campos calculados en `null`; si falta V o I, solo ese campo queda en `null` y los ángulos se calculan normalmente.
- Si FP o PR valen 0, se toman como positivos (por ejemplo, PR = 0 con FP > 0 es cuadrante I).
- `anguloDesfase` puede valer `360` (FP = 1 con PR < 0, cuadrante IV); en el diagrama equivale a 0°.

### Respuesta

```json
{
  "idMedidor": 1,
  "idGF": 1,
  "conectado": true,
  "lecturaExitosa": true,
  "mensaje": "Se calcularon los fasores de las 3 fases.",
  "fases": [
    {
      "fase": 1,
      "nombreFase": "A",
      "voltaje": 120.5,
      "corriente": 4.23,
      "potenciaActiva": -193.909,
      "potenciaReactiva": -140.628,
      "factorPotencia": -0.809,
      "cuadrante": 3,
      "tipo": "Generación inductiva",
      "anguloVoltaje": 0,
      "anguloFactorPotencia": 144.0,
      "anguloDesfase": 216.0,
      "anguloCorriente": 216.0,
      "anguloCorriente180": -144.0,
      "potenciaAparente": 239.53
    }
  ]
}
```

`fases` siempre trae A, B y C en ese orden. `potenciaActiva` (PA, PB, PC) y `potenciaReactiva` (PRA, PRB, PRC) van tal como las entrega la DLL, sin escalar ni redondear, y en `null` si no llegaron. Los ángulos no se redondean; el frontend decide cuántos decimales mostrar. Todos los ángulos del diagrama (`anguloVoltaje`, `anguloCorriente` y `anguloCorriente180`) se miden desde el eje horizontal positivo (0° a la derecha) y crecen en **sentido horario**: VA a la derecha, VB abajo a la izquierda (120°) y VC arriba a la izquierda (240°). La flecha de voltaje va en `anguloVoltaje` con largo `voltaje`, y la de corriente en `anguloCorriente` con largo `corriente`. En SVG o canvas, donde el eje Y apunta hacia abajo, se dibujan directo sin invertir Y: `x = largo * cos(ángulo)`, `y = largo * sin(ángulo)` (ángulo en radianes).

Responde `200` si conectó y llegaron los 15 valores, `404` si el medidor no existe y `503` en cualquier otro caso (no conectó, la DLL no confirmó la lectura, algún valor no llegó, faltan puntos en `PuntosIO` o el puerto estuvo ocupado más de 30 s). En un `503` el cuerpo trae el mismo formato, con `lecturaExitosa: false`, el `mensaje` a mostrar y las tres `fases` con `null` en lo que no llegó (si no conectó, todos los valores vienen en `null`). Solo si el `503` ocurre antes de intentar la lectura (faltan puntos en `PuntosIO`, direcciones inválidas o el puerto estaba ocupado) `fases` viene vacío.

## Bitácora de Recolección

Los endpoints `GET /api/ResumenRecoleccion?fecha=AAAA-MM-DD` y `GET /api/ResumenRecoleccion/fechas` (solo SuperAdministrador y Administrador) están descritos en la sección *Bitácora de Recolección* del `README.md`. Leen la tabla `ResumenRecoleccion` del programa de recolección; no hablan con los medidores.
