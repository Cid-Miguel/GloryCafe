# Glory Cafe — Estado actual

Fecha: 2026-08-08
Rol: Auditor técnico (solo lectura) + Implementer para la Fase 0
Alcance: auditoría completa de backend, frontend y documentación, contrastada con una
revisión independiente de Codex.

Reemplaza por completo la auditoría del 2026-08-02, que quedó obsoleta en tres puntos
centrales (afirmaba un solo commit, ningún proyecto de tests, y `dotnet test` sin encontrar
nada — las tres cosas ya no son ciertas).

No se modificó código de producción. No se aplicaron migraciones. No se levantaron servidores.

---

## Cómo leer este archivo

- **Funciona** — verificado en esta sesión o previamente y sin cambios desde entonces.
- **Falla** — roto o ausente contra un objetivo declarado del proyecto.
- **No verificado** — presente en el código pero no ejercitado en esta sesión.
- **Riesgo** — funciona hoy, falla al desplegar o bajo condiciones reales.

Los identificadores `S#` (seguridad), `C#` (corrección) e `I#` (infraestructura) son los mismos
que usa el plan de finalización.

---

## 1. Repositorio y git — **Funciona**

- Rama `main`, **1 commit por delante de `origin/main`** (`1b8d77b` sin publicar).
- Seis commits. El primero (`b63317a`) trajo el producto entero en 195 archivos y 17.381
  líneas, así que **no hay historial por funcionalidad de las Fases 1–6**; los documentos de
  fase son el único registro de cómo evolucionó el código.
- Árbol limpio salvo `task1.md` (sin trackear, es la petición del dueño que originó esta
  auditoría).
- Sin artefactos de build ni de IDE trackeados (`git ls-files` no devuelve nada bajo `.vs/`,
  `bin/`, `obj/`, `node_modules/`, `dist/`).
- Sin secretos commiteados. `appsettings.json` tiene los cuatro valores sensibles como cadenas
  vacías; `appsettings.Development.json` y `.env` están correctamente ignorados y confirmados
  como no trackeados.

## 2. Estructura — **Funciona**

Monorepo: `glorycafe-api/` (6 proyectos: Domain, Application, Infrastructure, API, Tests,
IntegrationTests) + `glorycafe-frontend/` + `docs/`. Las rutas de `AGENTS.md` ya coinciden con
las carpetas reales (se corrigió en `5edccb8`).

## 3. Backend — **Funciona** (no reconstruido en esta sesión)

Build y tests **no se re-ejecutaron en esta sesión** por estar en modo de solo lectura. La
revisión independiente de Codex reporta `dotnet test` con **23 tests en verde**, y el conteo
estático coincide (17 unitarios + 6 de integración). Tratar como "verificado por terceros, no
re-ejecutado aquí".

Implementado y leído en código: menú público, carrito, creación de pedido con precios de
servidor, numeración diaria con advisory lock, email de confirmación, login admin, rotación
forzada de contraseña, CRUD de productos y categorías, subida de imágenes, tablero de pedidos
con máquina de estados `Pending → Preparing → Ready → Completed`, y push por SignalR del evento
`orderCreated`.

## 4. Frontend — **Funciona** (no reconstruido en esta sesión)

30 archivos fuente. Rutas públicas y de admin completas salvo pago. Lint y build pasaban en la
auditoría anterior y no hubo cambios de código desde entonces.

## 5. Tests — **Funciona parcialmente**

Existen dos proyectos y cubren bien lo que cubren: `OrderPricingTests` (9 casos sobre precios,
snapshots y consolidación de duplicados), `CreateOrderCommandValidatorTests`,
`BcryptPasswordHasherTests`, y `CreateOrderIntegrationTests` (6 casos contra PostgreSQL real vía
Testcontainers).

**Lo que no cubren, y es lo que importa (I7):**

- Cero tests a nivel HTTP. No hay `WebApplicationFactory` ni `Microsoft.AspNetCore.Mvc.Testing`.
- **Cero tests de autenticación o autorización.** Nada afirma que `/api/admin/*` devuelva 401
  sin token.
- La máquina de estados de pedidos — la regla de negocio más crítica — no tiene ningún test.
- Sin tests de concurrencia del asignador de número diario.
- `IntegrationTestBase` arma un `ServiceCollection` a mano en vez de llamar a `AddInfrastructure`,
  así que **el cableado de DI de producción es lo único que nunca se ejercita** — justo lo que
  más probable se rompe al subir de versión.

Frontend: **cero tests.** Sin vitest, sin testing-library, sin playwright.

## 6. Dependencias — **Riesgo**

`npm audit` (ejecutado 2026-08-08): **10 vulnerabilidades (1 baja, 9 altas).** La relevante en
producción es `react-router` 7.14.2 — DoS no autenticado por route matching ineficiente.
`vite` y `ws` son solo de desarrollo. Hay corrección disponible vía `npm audit fix`.

## 7. Seguridad — **Riesgo**

No hay un hueco catastrófico. Hay **un** agujero de autenticación real y un grupo de problemas
que **se activan exactamente al desplegar** — hoy son inofensivos porque todo corre en localhost.

| ID | Hallazgo |
|---|---|
| S1 | `MustChangePassword` se valida **solo en React** (`RequireAuth.tsx`). El JWT del login es plenamente privilegiado y ningún endpoint admin comprueba el flag. Es el único hueco de auth real. |
| S3 | `UseForwardedHeaders()` sin limpiar `KnownProxies`/`KnownNetworks`. Detrás de cualquier proxy real los tres rate limiters colapsan en un solo cubo → el login queda a 5/min para todo internet. |
| S5 | `InitializeDatabaseAsync()` migra y siembra un admin en **todos** los entornos, incluido producción, en cada arranque. |
| S6 | El chequeo de WebP solo valida `"RIFF"` en los bytes 0–3, no el FourCC `WEBP` del offset 8 → un AVI o WAV pasa como `.webp`. La extensión sale del `Content-Type` declarado por el cliente. |
| S7 | `/uploads` se sirve antes de `UseRouting`/`UseCors`/`UseRateLimiter`/`UseAuthentication`, y `Cross-Origin-Resource-Policy: same-origin` es global → **las fotos de productos no se verán en producción.** |
| S8 | `LoggingEmailSender`, que es el proveedor **por defecto**, loguea nombre del cliente y contenido del pedido en nivel Information. PII en los logs. |
| S9 | Cualquier `Email:Provider` distinto de `"resend"` cae en silencio a modo log — una errata en producción apaga el correo sin avisar. |
| S2 | JWT en `localStorage`, sin refresh, sin revocación (`jti` se emite y se descarta), 60 min de vida. |
| S4 | Oráculo de tiempo en el login (no se calcula un hash señuelo cuando el usuario no existe) y sin bloqueo por intentos fallidos. |
| S10 | `AllowedHosts: "*"`, sin CSP, 401 sin `WWW-Authenticate`, `ValidAlgorithms` sin fijar. |
| S11 | `UseExceptionHandler` corre antes de `UseSecurityHeaders` y limpia la respuesta → los 500 pierden todas las cabeceras de seguridad. |

**Buenas prácticas ya presentes:** precios recalculados en servidor con snapshots de nombre y
precio, rate limiting por política, CORS con lista explícita (no `*`), HSTS, middleware de
cabeceras de seguridad, fallo rápido si `Jwt:SigningKey` mide menos de 32 caracteres, BCrypt con
work factor 12, validación de subida en tres capas, guardas contra path traversal en
`LocalFileStorage`, y secretos fuera del repositorio.

## 8. Corrección — **Riesgo**

| ID | Hallazgo |
|---|---|
| C1 | `NotifyOrderCreatedAsync` se llama tras el commit **sin try/catch** (el email sí está protegido). Un fallo del hub devuelve 500 con el pedido ya creado → el cliente reintenta → pedido duplicado. No hay idempotencia en `POST /api/orders`. |
| C8 | El email de confirmación usa `ToLocalTime()` — zona horaria del servidor, no `Australia/Brisbane`. Hoy es latente solo porque la máquina de desarrollo está en Brisbane; en un servidor UTC todos los correos salen con 10 horas de diferencia. |
| C10 | No existe `GET /api/orders/{id}` público. `OrderConfirm.tsx` lee el total y el número de `useLocation().state`, así que F5 o compartir el link deja la confirmación en blanco. |
| C14 | El carrito persiste **precios** en localStorage sin caducidad. El total mostrado puede diferir del que cobra el servidor, y la discrepancia solo aparece tras confirmar. Tampoco se revalida disponibilidad antes de enviar. |
| C7 | Sin validación de horarios de apertura: solo se acota el retiro a +10 min .. +24 h. Se acepta un pedido para domingo a las 3am. |
| C2 | Sin token de concurrencia en `Order` ni `Product`. El toggle de disponibilidad hace un PUT completo de lectura-modificación-escritura que pisa ediciones concurrentes y **convierte una descripción null en `""`**. |
| C9 | Solo existe el evento `orderCreated`. No hay notificación ni email al cambiar de estado: el cliente nunca se entera de que su pedido está listo. |
| C5 | Sin paginación en ningún lado. `GET /api/admin/orders` devuelve el historial completo. |
| C3 | El validador de nombre de producto permite 200 caracteres; la columna es `varchar(150)` → 500 en vez de 400. |
| C6 | `CreateOrderCommandValidator` usa `DateTime.UtcNow` mientras el handler usa `IClock`. |
| C13 | Faltan validadores en `DeleteCategory`, `DeleteProduct`, `SetProductImage` y `UpdateOrderStatus`. |
| C11 | `OrderStatus.Paid` es inalcanzable: no está en la tabla de transiciones ni en `NEXT_STATUS`. Se resuelve al integrar Stripe, no antes. |
| C12 | La consolidación de productos duplicados en `OrderPricing` puede superar el tope de 99 por línea que impone el validador. |
| C4 | `GET /api/products` no filtra `IsAvailable`. Es cosmético: **el servidor ya rechaza productos no disponibles al ordenar** (`OrderPricing.cs:63-82`). |

## 9. Infraestructura y proceso — **Falla**

- **I1 — Sin CI y sin despliegue.** `glorycafe-api/.github/workflows/` es un directorio **vacío**
  (y por tanto ni siquiera trackeado). No hay Dockerfile, docker-compose ni manifiesto de
  despliegue en ningún punto del repositorio.
- **I3 — .NET 9 pierde soporte el 2026-11-10**, dentro de tres meses. .NET 10 es LTS.
- **I2 — Sin `global.json`**: la selección de SDK es ambiental (hay 9.0.312, 9.0.316 y 10.0.204
  instalados).
- **I8 — Sin observabilidad**: sin logging estructurado, sin métricas, sin rastreo de errores, y
  **sin endpoint de health** (`/health` es una página de React, no un endpoint de API — y hace
  falta para que cualquier PaaS enrute tráfico).
- **I4 — Almacenamiento local** en `wwwroot/uploads`, que no sobrevive a un redeploy en un PaaS
  con filesystem efímero. `IFileStorage` existe pero no hay implementación de S3/R2.
- **I10 — `strict` está desactivado** en el tsconfig del frontend (se quitó de la plantilla de
  Vite). Sin code splitting: `@microsoft/signalr` y todas las páginas de admin viajan en el
  bundle inicial del cliente.
- **I12 — Sin SEO**: un solo título y meta para toda la SPA, sin Open Graph (y el canal principal
  del negocio es Instagram, donde el link renderiza una tarjeta vacía), sin JSON-LD de negocio
  local pese a tener dirección, horarios y menú a mano.
- **I13** — La ruta `/health` de React es pública, indexable, y muestra `Error.message` crudo.

## 10. Documentación — **Riesgo**

27 archivos markdown, ~6.350 líneas, contra 12 archivos de test. Varios documentos **mienten de
forma accionable**:

- `glorycafe-api/docs/SETUP.md` y `PHASE4-AUTH.md` indican poner la cadena de conexión, una clave
  JWT real y la contraseña del admin dentro de `appsettings.Development.json`, y referencian un
  `appsettings.Development.example.json` **que no existe**. Seguirlos reintroduce secretos en
  configuración. Lo revirtió `PHASE6-FORCED-PASSWORD-ROTATION.md`, pero los originales siguen ahí.
- Un comentario en `glorycafe-api/.gitignore` y `PHASE6-FORCED-PASSWORD-ROTATION.md` §2 afirman
  que `appsettings.Development.json` "está commiteado". No lo está: el `.gitignore` raíz lo ignora.
- Cinco documentos dan Stripe por hecho o inminente. **No existe una línea de código de Stripe**,
  solo la columna `Order.StripePaymentIntentId`.
- `PHASE2.md` documenta un enum `OrderStatus` con `Cancelled` que ya no existe.
- `PHASE5-ADMIN-AUTH-ORDERS.md` y `PHASE5-ADMIN-REALTIME.md` remiten a
  `project_cafe_deploy_security_todo.md`, **archivo ausente del repositorio**.
- Las tareas 003, 004 y 005 siguen marcadas `Status: Planned` aunque las tres se entregaron.

Una documentación obsoleta es peor que ninguna, porque un agente de IA se la cree y actúa sobre
ella. La purga completa está planificada para la Fase 3, **después** de que el código y el CI
estén en verde. Como mitigación inmediata, `SETUP.md` y `PHASE4-AUTH.md` — los dos únicos que dan
instrucciones activamente dañinas sobre secretos — llevan ya un aviso al inicio que remite al
procedimiento vigente.

## 11. Higiene del entorno local — **Riesgo**

Existe una carpeta `C:\Users\Miguel S\Documents\GloryCafe` que contiene **solo un `.git` vacío**:
sin commits, sin remote, rama `master`. No es este proyecto y no tiene nada que perder. Es una
trampa: quien la abra —o un agente al que se le diga "trabaja en GloryCafe"— encuentra un
repositorio vacío y podría empezar a crear archivos ahí.

El proyecto real es `C:\Users\Miguel S\Documents\CLAUDE\GloryCafeProject`.
**Recomendación: borrar la carpeta huérfana.** No se hizo en esta sesión porque `AGENTS.md`
prohíbe borrar sin instrucción explícita.

---

## Resumen

| # | Área | Estado |
|---|---|---|
| 1 | Repositorio y git | Funciona |
| 2 | Estructura | Funciona |
| 3 | Backend | Funciona (no re-ejecutado aquí) |
| 4 | Frontend | Funciona (no re-ejecutado aquí) |
| 5 | Tests | Funciona parcialmente (sin HTTP, sin auth, sin máquina de estados) |
| 6 | Dependencias | Riesgo (9 altas, `react-router` afecta producción) |
| 7 | Seguridad | Riesgo (S1 real; S3/S5/S7 se activan al desplegar) |
| 8 | Corrección | Riesgo (C1, C8, C10, C14, C7 bloquean el lanzamiento) |
| 9 | Infraestructura | Falla (sin CI, sin despliegue, sin observabilidad) |
| 10 | Documentación | Riesgo (varias instrucciones activamente dañinas) |

**Veredicto:** el proyecto está **mejor construido de lo que está desplegado**. Lo difícil y
sutil está bien resuelto — precios de servidor con snapshots, advisory lock con índice único de
respaldo, Testcontainers. Lo aburrido y obligatorio no existe. La distancia entre "23 tests pasan
localmente" y "un cliente compra un flat white" es casi enteramente infraestructura.

---

## Próxima tarea recomendada

**Fase 1 — Endurecimiento pre-producción. Cero pantallas nuevas.**

Cerrar los P0 (S1, S3, S5, S6, S7, S8, C1, C7, C8, C10, C14, I1) y, sobre todo, crear el proyecto
de tests HTTP con `WebApplicationFactory` sobre el `AddInfrastructure` real. Ese proyecto no es
solo cobertura: es el prerrequisito que hace segura la migración a .NET 10 de la Fase 2, porque
el riesgo del salto está en la interacción entre `JwtSecurityTokenHandler` y `MapInboundClaims`
y hoy la autenticación no tiene ni un test.

Las decisiones vigentes de producto e infraestructura están en `docs/DECISIONS.md`.
