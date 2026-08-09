# Glory Cafe — Estado actual

Fecha: 2026-08-09
Alcance: estado del proyecto al cierre de la **Fase 2**.

Reemplaza por completo la auditoría del 2026-08-08, que describía el proyecto antes de las
Fases 1 y 2 y hoy estaría equivocada en casi todos sus puntos.

---

## Cómo leer este archivo

- **Funciona** — verificado ejecutándolo, no leyéndolo.
- **Falla** — roto o ausente contra un objetivo declarado.
- **No verificado** — implementado y con tests, pero nunca ejercitado contra la cosa real.
- **Riesgo** — funciona hoy, falla al desplegar o bajo condiciones reales.

Los identificadores `S#` (seguridad), `C#` (corrección) e `I#` (infraestructura) son los de la
auditoría original y del plan de finalización.

**La distinción entre "Funciona" y "No verificado" es la parte importante de este archivo.**
La Fase 2 produjo tres defectos que pasaron una suite de tests entera en verde y solo
aparecieron al ejecutar el artefacto real. Están descritos en la sección 6 porque explican por
qué esa columna existe.

---

## 1. Repositorio — **Funciona**

- Rama de trabajo: `develop`, publicada en `origin`. `main` va por detrás.
- 13 commits. Las Fases 1 y 2 sí tienen historial por funcionalidad, a diferencia de las
  Fases 1–6 originales que llegaron en un único commit de 195 archivos.
- Sin secretos commiteados (verificado por búsqueda antes del primer push).
- El repositorio es **público** en `github.com/Cid-Miguel/GloryCafe`.

## 2. Backend — **Funciona**

.NET 10 LTS, SDK fijado en `global.json` (10.0.204). EF Core 10, Npgsql 10, PostgreSQL 18.
Build limpio en Release con `-warnaserror`.

6 migraciones. La compuerta `has-pending-model-changes` está en verde y se ejecuta en CI.

## 3. Frontend — **Funciona**

React 19, TypeScript con `strict` **y** `noUncheckedIndexedAccess`, Vite 8, Tailwind v4.
Lint, type check y build en verde. `npm audit`: **0 vulnerabilidades**.

Carga inicial del cliente: **349 kB** (111 kB comprimido), frente a 436 kB antes de la Fase 2.
`@microsoft/signalr` y todo el panel de administración se cargan bajo demanda.

## 4. Tests — **Funciona**

**230 tests en verde**: 74 unitarios, 6 de integración, 150 a nivel HTTP.

Al empezar la Fase 1 eran 23, y ninguno tocaba HTTP, autenticación ni la máquina de estados.
`GloryCafeApiFixture` arranca el `Program.cs` real con el `AddInfrastructure` de producción
contra PostgreSQL en Testcontainers — el cableado de DI, que era lo único sin ejercitar, ahora
es lo que más se ejercita.

Frontend: **cero tests**. Sin vitest, sin testing-library, sin Playwright. Planificado para la
Fase 3.

## 5. CI — **Funciona**

`.github/workflows/ci.yml`, en cada push y PR a `main` y `develop`. Primera ejecución en verde.

Tres jobs: backend (build con `-warnaserror`, suite, compuerta de migraciones), frontend
(`npm ci`, lint, build, audit bloqueante en `high`), y **contenedor** — que construye la imagen,
aplica las migraciones tal como las invoca `release_command`, arranca contra un PostgreSQL real y
comprueba que `/health`, `/api/products` y `/api/shop/status` responden 200.

Ese tercer job existe por los defectos de la sección 6.

## 6. Lo que solo apareció al ejecutar — **léase antes de confiar en un test en verde**

Tres defectos de la Fase 2 pasaron la suite completa y habrían llegado a producción:

| Defecto | Qué habría pasado |
|---|---|
| La imagen chiseled no trae **tzdata** | La app arranca, `/health` dice *Healthy* porque solo consulta la base de datos, el menú se ve — y **todo pedido, ventana de recogida y email falla**, porque todos leen el reloj. Ninguna máquina de desarrollo ni runner de CI puede reproducirlo: todos tienen tzdata. |
| `null` pasado a `UseMiddleware` | Con almacenamiento R2 la aplicación **no arrancaba**. 179 tests en verde y ninguno arrancaba la app configurada con R2. |
| `release_command` reemplaza `CMD`, no `ENTRYPOINT` | El paso de migraciones habría ejecutado la API con un argumento suelto, y el despliegue habría continuado contra una base sin migrar. |

De ahí salieron dos guardas permanentes: el health check comprueba la zona horaria del negocio
además de la base de datos, y el job de contenedor del CI arranca la imagen de verdad.

Y de ahí sale la regla que conviene heredar: **un defecto de despliegue no se cierra leyendo
código ni pasando tests, se cierra ejecutando el artefacto.**

## 7. Hallazgos de la auditoría — cerrados

| ID | Cerrado en | Verificación |
|---|---|---|
| S1 | 1A | Claim `must_change_password` en el token y filtro de autorización sobre `AdminControllerBase`. Tests HTTP. |
| S5 | 1A | El arranque no migra fuera de Development. El fixture lo afirma comprobando que `__EFMigrationsHistory` no existe; confirmado también en contenedor. |
| C1 | 1A | Tabla `idempotency_keys` + filtro sobre `POST /api/orders`, y `try/catch` alrededor de la notificación. |
| S8 | 1A y 2D | `Redact.Email` en los emisores, y en 2D la redacción de credenciales en logs y Sentry. |
| C7 | 1B | `Shop:OpeningHours` + `PickupWindow`, con relojes fijados para que la suite no dependa del día. |
| C8 | 1B | `IClock.ToBusinessTime`. Confirmado en contenedor: Brisbane 12:29 con UTC 02:29. |
| C10 | 1B | `Order.PublicToken` + `GET /api/orders/{token}` anónimo y sin datos personales. |
| C14 | 1B | Carrito con caducidad de 12 h y revalidación contra el catálogo vivo antes de enviar. |
| C6, I13 | 1B | Validador usando `IClock`; página `/health` de React eliminada. |
| S6 | 1C | Formato detectado por bytes, FourCC de WebP en el offset 8, extensión derivada de los bytes, dimensiones como `uint`. |
| S9 | 1C | `Email:Provider` desconocido falla al arranque. |
| C3, C12, C13 | 1C | Longitudes desde el dominio, tope de cantidad por producto con `long`, cuatro validadores nuevos. |
| I3, I2 | 2A | .NET 10 y `global.json`. Los tests de auth de 1A validaron el salto de `IdentityModel` de veinte versiones menores. |
| S10, S11 | 2B | HS256 fijado, `AllowedHosts` con fallo al arranque, `WWW-Authenticate` en el 401 del login, y cabeceras de seguridad que **sobreviven** al `Response.Clear()` del manejador de excepciones. |
| S7 | 2C | Desaparecido de raíz: con R2 esta aplicación no sirve ninguna imagen y el bloque de archivos estáticos no se ejecuta. |
| I4 | 2C | `R2FileStorage`. Verificado contra el bucket real subiendo, reemplazando y borrando. |
| I8 | 2D | Serilog en JSON, Sentry, identificador de traza en cada respuesta. |
| I1 | 1C y 2E | `/health` con comprobación de base de datos y zona horaria, y CI en cada push. |
| I10 | 2F | `strict` + `noUncheckedIndexedAccess`, y el panel de administración diferido. |

**Además, dos credenciales que la auditoría original no vio** (encontradas en 2D): el token
público del pedido viaja en la ruta `/api/orders/{token}` y **es** la autorización de ese
endpoint, y el JWT de administrador viaja en la query string de SignalR porque un handshake de
WebSocket no admite cabecera `Authorization`. Ambas se redactan ahora en logs y en Sentry.
Verificado en contenedor: **cero apariciones** de cualquiera de las dos en el log completo.

## 8. Hallazgos abiertos — **Riesgo**, ninguno era P0

| ID | Estado |
|---|---|
| S2 | JWT en `localStorage` vía `persist`, sin refresh ni revocación. Fase 3. |
| S4 | Sin bloqueo por intentos fallidos ni hash señuelo en el login. Fase 3. |
| C2 | Sin token de concurrencia. El toggle de disponibilidad sigue pisando ediciones concurrentes. Fase 3. |
| C5 | Sin paginación en ningún endpoint. Fase 3. |
| C9 | Solo existe el evento `orderCreated`; el cliente no se entera de que su pedido está listo. Fase 3. |
| C4 | `GET /api/products` no filtra `IsAvailable`. Cosmético: el servidor **ya rechaza** productos no disponibles al ordenar. |
| C11 | `OrderStatus.Paid` inalcanzable. Se resuelve **con** Stripe, no antes. |
| I12 | Sin SEO ni Open Graph ni JSON-LD. Fase 3, y **depende del dominio**. |

## 9. Compuertas de despliegue — **Falla hasta que se desplieguen**

Ninguna se puede cerrar sin desplegar de verdad. Están anotadas también en `fly.toml`.

- **S3 — sigue abierto.** `ForwardedHeaders` no confía en ningún proxy, así que detrás del de
  Fly cada petición compartiría una sola partición de rate limit y el login quedaría a 5/min
  para todo internet. Hay que poblar `ForwardedHeaders__KnownProxies` con el rango real de Fly y
  verificarlo con un `X-Forwarded-For` falsificado.
- **La cabecera `Host` del health check** de `fly.toml` es una suposición razonada. Si no coincide
  con la que envía el verificador de Fly, `AllowedHosts` la rechaza con 400 y el despliegue nunca
  se pone verde — por un motivo que no se parece en nada a un problema de filtrado de hosts.
- **`deploy.yml` nunca se ha ejecutado.** No existe la aplicación en Fly ni el token. Es
  `workflow_dispatch` a propósito: automatizar un push a producción antes de que alguien haya
  visto ocurrir un despliegue es cómo el primero se convierte en el primer incidente.

## 10. No verificado

- **El error boundary del frontend nunca ha renderizado.** Nada en la aplicación lanza a
  demanda, así que verlo exige romper algo a propósito.
- **El frontend no tiene tests.** Lint, tipos y build coinciden, y las clases de Tailwind se
  comprobaron contra el CSS compilado, pero nada afirma comportamiento.

Sentry **sí** quedó verificado de punta a punta el 2026-08-09: se detuvo PostgreSQL, se provocó
un 500 real en `/api/orders/{token}`, y el evento llegó a Sentry con la URL como
`/api/orders/REDACTED`. Eso confirma las dos mitades que faltaban — que el SDK envía y que
`BeforeSend` se ejecuta sobre un evento real.

## 11. Documentación — **Funciona**

Purgada el 2026-08-09. **18 archivos, 4.500 líneas eliminadas** — el markdown del repositorio
pasó de 7.253 a unas 2.750 líneas.

Se borraron los 10 `PHASE*.md` del backend, los 7 del frontend y `SETUP.md`. Describían un
código que ya no existe: un `OrderStatus.Cancelled` eliminado, cinco documentos que daban Stripe
por hecho, y —lo peor— `SETUP.md` y `PHASE4-AUTH.md` **indicaban poner secretos en
`appsettings.Development.json`**. Llevaban un aviso desde la Fase 0, pero el contenido dañino
seguía ahí y un aviso no impide que alguien siga leyendo. El historial de git los conserva.

En su lugar hay dos documentos que el código no puede sustituir:

- **`docs/ARCHITECTURE.md`** — las fronteras entre capas, el ciclo de vida del pedido, el
  mecanismo del número diario, las reglas del dinero, por qué la base guarda claves y no URLs, y
  qué se decidió deliberadamente no construir.
- **`docs/RUNBOOK.md`** — desplegar, volver atrás, migraciones, secretos, dónde están los logs y
  qué hacer a las 6am. Encabezado con un aviso de que **nada de él se ha ejecutado todavía**,
  porque un runbook que finge estar probado es peligroso justo a la hora en que se usa.

Los README de backend y frontend ya no apuntan a archivos borrados, y sus datos de stack están
al día.

Las tareas 003–005 ya no dicen `Status: Planned`: dicen `Entregada` con su commit.

**Queda pendiente:** `AI-TEAM-WORKFLOW.md` sigue en 256 líneas cuando el propio plan sugería
recortarlo a unas 60 — los cuatro prompts enlatados son la parte que menos aporta. Y las cuatro
tareas de `docs/tasks/003-006` suman ~1.140 líneas de proceso para justificar unos tests; a
diferencia de los PHASE **no mienten**, solo son largas.

---

## Resumen

| # | Área | Estado |
|---|---|---|
| 1 | Repositorio | Funciona |
| 2 | Backend | Funciona |
| 3 | Frontend | Funciona |
| 4 | Tests | Funciona (230; frontend sin cobertura) |
| 5 | CI | Funciona |
| 7 | Hallazgos P0 | Cerrados (11 de 12; S3 es compuerta de despliegue) |
| 8 | Hallazgos P1 | Riesgo, ninguno bloquea el lanzamiento |
| 9 | Compuertas de despliegue | Falla hasta desplegar |
| 10 | Verificación | Sentry y R2 cerrados; error boundary y frontend sin ejercitar |
| 11 | Documentación | Funciona (4.500 líneas eliminadas; ARCHITECTURE y RUNBOOK escritos) |

**Veredicto:** el diagnóstico de la auditoría original —"mejor construido de lo que está
desplegado"— ya no aplica al código. Aplica ahora a **la cuenta**: el proyecto está listo para
desplegarse y no hay dónde desplegarlo. Lo que falta no es ingeniería sino trámites — el dominio,
que arrastra a Resend, al dominio propio de las imágenes y al `AllowedHosts` real.

---

## Próxima tarea recomendada

**Depende de si hay dominio.**

**Sin dominio** — la purga documental ya está hecha (sección 11). Queda: **crear el primer
administrador de producción sin `psql`**, que hoy es el hueco más concreto (ver `RUNBOOK.md`);
los tests de frontend; el seguimiento del pedido en vivo para el cliente; y el botón de **pausar
pedidos** para el barista, que es probablemente la función que decide si el dueño sigue usando el
sistema en una mañana saturada.

**Con dominio** — desplegar, y cerrar las tres compuertas de la sección 9 en el mismo movimiento.
El SEO de la Fase 3 también se desbloquea ahí: hoy el enlace en Instagram, que es el canal real
del negocio, renderiza una tarjeta vacía.

**Lo que no debe hacerse todavía:** Stripe. El gatillo está escrito en `docs/DECISIONS.md` D-001
y requiere tres condiciones a la vez, ninguna de las cuales se puede evaluar sin haber operado.

Las decisiones vigentes están en `docs/DECISIONS.md`.
