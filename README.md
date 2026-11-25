# Cosmos Monitor

Monitor de infraestructura: servidores, sitios web, bases de datos y la red (DNS, internet y certificados).
Corre **solo en el equipo donde se instala** y **solo observa**: no instala nada en los servidores vigilados ni les cambia nada.

> Las notas de trabajo con datos propios de la red (IP, nombres de servidores, hallazgos) están en `NOTAS-LOCALES.md`.
> Ese archivo **no se sube a GitHub** (está en `.gitignore`).

---

## 1. Qué hace

Cada cierto tiempo pregunta a cada recurso "¿estás vivo?", decide si está **Activo**, **Lento** o **Caído** y avisa si algo se cae.
Guarda el historial: las caídas confirmadas se conservan para siempre.

| Tipo de recurso | Cómo se revisa |
|---|---|
| **Servidor** | Ping + un puerto TCP (normalmente RDP 3389). Si el ping está bloqueado pero el puerto responde, el servidor está **arriba**. |
| **Sitio web** | HTTP/HTTPS GET, como un navegador. Comprueba el código esperado (200) y, si se pide, un texto en la página. |
| **Base de datos** | Conexión TCP al puerto de SQL Server. |

### Las tres pruebas

| Prueba | Qué hace | Qué NO hace |
|---|---|---|
| Ping | Pregunta si el equipo está encendido | — |
| Puerto (TCP) | Abre la conexión y la cierra al instante | No inicia sesión ni envía datos (con RDP no entra al escritorio) |
| Página (HTTP) | Pide la página y lee la respuesta | No envía usuario, contraseña ni cookies |

Las páginas se piden presentándose como un navegador normal, porque algunos firewalls web rechazan (HTTP 470) a cualquier programa que no lo sea, aunque el sitio esté arriba.

## 2. Cómo evita los falsos positivos

| Problema | Solución |
|---|---|
| Solo ping (muchos servidores lo bloquean) | Varias pruebas por recurso; basta que responda **una**, salvo las marcadas como críticas. |
| Un fallo suelto | `Activo → Sospechoso → reintentos cada 5 s → Caído` solo tras **4 fallos seguidos**. Los cortes breves se guardan en "Fallas breves", sin alarma. |
| Estado que oscila | `Caído → Recuperándose → Activo` tras **2 éxitos seguidos**. |
| Se cae la red de este equipo | Antes de juzgar se revisa la red propia; si está caída, no se culpa a los servidores. |
| No se sabe por qué | Cada revisión guarda el detalle de cada prueba y una **causa probable** en palabras. |

### Diagnóstico por capas

Cada sitio o base puede pertenecer a un servidor, y Cosmos combina las dos capas:

| Servidor | Sitio | Mensaje |
|---|---|---|
| ✅ | ✅ | En línea |
| ✅ | ❌ | "El sitio está caído; el servidor X sigue en línea" + causa probable |
| ✅ sin ping | ✅ | "En línea · el ping está bloqueado" (no es caída) |
| ❌ | ❌ | "El servidor no responde por ninguna vía. Afecta a N recursos" (una sola alerta) |

Causas que reconoce: conexión rechazada (servicio detenido), sin respuesta (apagado o firewall), nombre que no resuelve (DNS),
el servidor cortó la conexión al iniciar HTTPS (sitio detenido o sin certificado en ese puerto), errores HTTP 4xx/5xx, lentitud, etc.

## 3. Red de la empresa

Además de los recursos, vigila la red completa desde este equipo. Todo en memoria, sin tablas nuevas.

| Qué | Cómo | Cada cuánto |
|---|---|---|
| **DNS interno** | Consulta directa (UDP 53, sin la caché de Windows) a cada DNS que usa este equipo, preguntando por su dominio. Se detectan solos. | 30 s |
| **Internet** | Pregunta a los DNS públicos configurados; si no contestan, prueba su puerto 443. | 30 s |
| **Certificados HTTPS** | Lee el certificado de cada sitio (solo el saludo TLS, sin petición HTTP). Avisa a 30 días, a 7 días y vencido. | 1 h |
| **Publicado en internet** | Pregunta a un DNS público si el nombre de cada sitio existe en internet. | 1 h |

Contra falsas alarmas: espera hasta 5 s, reintenta una vez y solo avisa tras **2 revisiones seguidas** con fallo
(los DNS a veces tardan más de 2 s en contestar).

"Publicado en internet" indica si el **nombre existe** en internet, no si la página abre desde fuera; eso solo se confirma probando desde fuera de la red.

## 4. Indicadores de la barra superior

| Indicador | Verde | Ámbar | Rojo parpadeando |
|---|---|---|---|
| **Red** | DNS e internet bien | "DNS parcial" o "N certificados" vencidos o por vencer | "DNS caído", "Sin internet", "Sin red" |
| **En vivo** | Conectado, la base responde y el monitor trabaja (el punto late) | "Conectando" | "Sin conexión", "Base de datos sin conexión", "Monitor detenido" |

"En vivo" se pide **sin cookie** a `/api/system/health`, para que siga avisando aunque la base esté caída
(con sesión, la API valida al usuario contra la base). Con "reducir animaciones" activado en Windows, los puntos no se mueven.

## 5. Alertas (campana) y prioridades

La prioridad **no es el estado**: dice cómo avisar **si** el recurso se cae.

| Prioridad | Avisa tras | Aviso |
|---|---|---|
| Baja | 5 min caído | Solo en el panel (amarillo) |
| Media | 2 min | + notificación de Windows (naranja) |
| Alta | 30 s | + sonido (rojo) |
| Crítica | 15 s | + insiste hasta pulsar "Enterado" (rojo intenso) |

Cada alerta dice **qué pasó**, **qué NO pasó**, la **causa probable** y la nota del recurso. Se resuelve sola al recuperarse.
Campana apagada = modo observación (se registra, no se avisa). En Ajustes se elige cada cuánto se revisa cada prioridad (30 s a 5 min).

## 6. Usuarios

- **No hay usuario ni contraseña por defecto.** La primera vez la pantalla pide crear el administrador.
- Roles: **Admin** (edita) y **Visor** (solo mira). El usuario es un correo.
- Contraseña: mínimo 8 caracteres, letras y números, y **no puede contener el usuario** (ni la parte antes de la @).
- Hash PBKDF2-SHA512, cookie HttpOnly + SameSite=Strict, bloqueo de 15 min tras 5 intentos fallidos.
- Las contraseñas no se pueden leer de la base. Si se olvida una, se restablece con el comando `reset-password` (sección 10).

## 7. Reglas de seguridad (están en el código)

- Solo pruebas **pasivas**: ping, abrir y cerrar una conexión TCP, HTTP GET y saludo TLS. Sin escaneos de puertos.
- Máximo 8 pruebas por recurso y 4 recursos revisándose a la vez.
- La API escucha **solo en 127.0.0.1**: nadie más en la red puede entrar.
- La base solo puede estar en el **SQL Server local**; si la cadena apunta a otro servidor, el monitor no arranca (`AllowRemoteDatabase`).
- **Nube con permiso pendiente**: los servicios en la nube (Azure, AWS, Google Cloud) no se contactan salvo que se agreguen a `AllowedCloudHosts`.
- Lo único externo que se contacta son los DNS públicos de `Network:PublicDnsServers`, solo con preguntas de nombres.
- El inventario, los usuarios y el historial viven en la base, **no en el repositorio**.

## 8. Requisitos

- **.NET 10 SDK**
- **SQL Server local** (instancia por defecto, autenticación de Windows)
- **Node.js 20+**, solo para compilar la pantalla

## 9. Instalación y uso

### Primera vez en un equipo nuevo

```powershell
# 1. Base de datos (opcional: la API también la crea sola al arrancar)
sqlcmd -S localhost -E -i database\CosmosMonitorDB.sql

# 2. Compilar la pantalla (queda dentro de src/CosmosMonitor.Api/wwwroot)
cd web
npm ci
npm run build
cd ..

# 3. Arrancar
dotnet run --project src/CosmosMonitor.Api
```

Abrir **http://127.0.0.1:5080**, crear el administrador y agregar recursos (o importarlos desde MonitoreoSIS).

### Uso diario

```powershell
dotnet run --project src/CosmosMonitor.Api
```

No es un servicio de Windows: si se reinicia el equipo o se cierra la consola, hay que volver a arrancarlo.

### Desarrollo

```powershell
cd web; npm run dev     # pantalla en http://127.0.0.1:5173 (reenvía /api a la API en 5080)
dotnet test             # pruebas unitarias
```

## 10. Comandos de consola

```powershell
# Restablecer contraseña (también desbloquea la cuenta). Pide la nueva dos veces.
dotnet run --project src/CosmosMonitor.Api -- reset-password <usuario>

# Importar desde MonitoreoSIS (allá solo lee; no guarda credenciales)
$env:COSMOS_SIS_URL = "http://<servidor>:<puerto>"; $env:COSMOS_SIS_USER = "<usuario>"
dotnet run --project src/CosmosMonitor.Api -- import-monitoreosis            # vista previa
dotnet run --project src/CosmosMonitor.Api -- import-monitoreosis --commit   # importar

# Comparar MonitoreoSIS contra Cosmos
dotnet run --project src/CosmosMonitor.Api -- compare-monitoreosis
```

## 11. Base de datos

- Nombre: **CosmosMonitorDB**, en el SQL Server local, autenticación de Windows, acceso con Dapper.
- Script completo: **`database/CosmosMonitorDB.sql`**. Se puede ejecutar varias veces sin dañar nada y no trae datos.
- Al arrancar, la API aplica los mismos scripts por su cuenta (`src/CosmosMonitor.Infrastructure/Persistence/Scripts/001…004`).
  Si se agrega un script nuevo allí, hay que agregarlo también a `database/CosmosMonitorDB.sql`.

| Tabla | Guarda |
|---|---|
| `resources` | Inventario: nombre, host, tipo, pruebas (JSON), prioridad, campana, dependencias |
| `check_results` | Cada revisión con el detalle de cada prueba (se borra a los 7 días) |
| `hourly_stats` | Resumen por hora para disponibilidad y latencia (90 días) |
| `health_states` | Estado actual de cada recurso (máquina de estados) |
| `incidents` | Caídas confirmadas, cómo volvieron. **Se guardan para siempre**, aunque se borre el recurso |
| `alerts` | Avisos de la campana y quién los marcó como enterado |
| `users` | Usuarios, rol y hash de la contraseña |

## 12. Configuración

Archivo `src/CosmosMonitor.Api/appsettings.json`:

| Sección | Qué se ajusta |
|---|---|
| `CosmosMonitor` | Puerto, cadena de conexión, candado de base remota, nubes permitidas, retención de datos |
| `CosmosMonitor:Network` | DNS internos (vacío = los del equipo), DNS públicos, intervalo, fallos para avisar, días de aviso de certificados |
| `Monitoring` | Intervalo base, reintentos, fallos para confirmar caída, éxitos para confirmar recuperación, umbral de lentitud (1500 ms) |

Los intervalos por prioridad que se eligen en Ajustes se guardan en `%LOCALAPPDATA%\CosmosMonitor\settings.json` (fuera del repositorio).

## 13. API

Todo exige sesión salvo `/api/auth/*`, `/api/system/health` y `/health`. Las acciones de edición exigen rol Admin.

| Método | Ruta | Uso |
|---|---|---|
| GET · POST | `/api/auth/status` · `/setup` · `/login` · `/logout` | Sesión |
| POST | `/api/account/change-password` | Cambiar la contraseña propia |
| GET · POST · DELETE | `/api/users` | Usuarios (Admin) |
| GET | `/api/dashboard` | Estado de todos los recursos con diagnóstico |
| GET | `/api/resources/{id}` · `/latency?range=24h` | Detalle, disponibilidad y latencia |
| POST · PUT · DELETE | `/api/resources[/{id}]` · PUT `/{id}/alerting` | Inventario y campana (Admin) |
| GET | `/api/incidents` · `/api/brief-failures` · `/api/timeline` | Historial, fallas breves y franjas de disponibilidad |
| GET · POST | `/api/alerts` · `/api/alerts/{id}/ack` | Alertas |
| POST | `/api/monitor/run-now` | Revisar todo ya |
| GET · PUT | `/api/monitor/status` · `/api/monitor/schedule` | Red propia, política e intervalos por prioridad |
| GET | `/api/network/health` | DNS, internet, certificados y publicación en internet |
| GET | `/api/system/health` | Salud del propio Cosmos (base y monitor), anónimo |
| POST | `/api/import/monitoreosis/preview` · `/commit` · `/compare` | Importar y comparar (Admin) |
| WS | `/hubs/monitor` | En vivo: `resourceUpdated`, `incidentOpened`, `incidentClosed`, `alertRaised`, `alertChanged` |

Ejemplo de recurso:

```json
{
  "name": "Servidor de archivos",
  "host": "10.0.0.20",
  "kind": "Server",
  "probes": [ { "kind": "Icmp" }, { "kind": "Tcp", "port": 3389 }, { "kind": "Tcp", "port": 445 } ]
}
```

## 14. Arquitectura (Onion)

```
src/
  CosmosMonitor.Domain          núcleo sin dependencias: recursos, pruebas, máquina de estados, diagnóstico, alertas
  CosmosMonitor.Application     casos de uso e interfaces (revisar recursos, inventario, alertas, usuarios, importación)
  CosmosMonitor.Infrastructure  pruebas de red, vigilancia de red (DNS, internet, certificados), SQL Server con Dapper
  CosmosMonitor.Api             API REST, SignalR (en vivo), workers en segundo plano y la pantalla compilada (wwwroot)
tests/
  CosmosMonitor.UnitTests       lógica anti falsos positivos, candados de seguridad, diagnóstico, DNS
web/                            pantalla: React + Vite + TypeScript + Tailwind
database/                       script completo de la base
```

La pantalla sigue la misma línea visual que el Sistema de Tickets: azul institucional, menú lateral azul marino, letra Inter,
tabla primero, indicadores clicables y tema claro u oscuro.

## 15. Subir a GitHub (pendiente)

Todavía no se ha subido. Antes de hacerlo:

1. Cambiar por ejemplos inventados las IP internas, los nombres de servidores y de dominios que aparecen en las pruebas y en ejemplos de pantalla.
2. Decidir si el repositorio será privado o público.
3. Confirmar que `NOTAS-LOCALES.md`, `node_modules/` y `wwwroot/` quedan fuera (ya están en `.gitignore`).

Lo que no viaja con el código: inventario, usuarios, historial (están en la base) e intervalos de Ajustes. En otro equipo se empieza vacío
o se copia la base. La vigilancia de red se adapta sola al equipo donde corre.
