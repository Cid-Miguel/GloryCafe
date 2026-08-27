# Glory Cafe — Estado actual

Fecha: 2026-08-27
Alcance: estado del proyecto tras la **Fase 2** y los sub-bloques hechos de la Fase 3 (purga
documental, comando de administrador, tests de frontend, procedimiento de despliegue del
frontend, seguimiento del pedido en vivo, pausa de pedidos, endurecimiento del login y
concurrencia del catálogo y la línea de totales del día).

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

**Este archivo se actualiza con el cambio que lo desactualiza, no después.** Se quedó obsoleto
tres veces en un solo día porque se escribió una vez y el trabajo siguió — y es el archivo que
responde "qué sigue", así que desfasado manda a alguien a rehacer trabajo terminado.

**La distinción entre "Funciona" y "No verificado" es la parte importante de este archivo.**
La Fase 2 produjo tres defectos que pasaron una suite de tests entera en verde y solo
aparecieron al ejecutar el artefacto real. Están descritos en la sección 6 porque explican por
qué esa columna existe.

---

## 1. Repositorio — **Funciona**

- Rama de trabajo: `develop`, publicada en `origin`. `main` va por detrás.
- 21 commits. Las Fases 1 y 2 sí tienen historial por funcionalidad, a diferencia de las
  Fases 1–6 originales que llegaron en un único commit de 195 archivos.
- Sin secretos commiteados (verificado por búsqueda antes del primer push).
- El repositorio es **público** en `github.com/Cid-Miguel/GloryCafe`.

## 2. Backend — **Funciona**

.NET 10 LTS, SDK fijado en `global.json` (10.0.204). EF Core 10, Npgsql 10, PostgreSQL 18.
Build limpio en Release con `-warnaserror`.

9 migraciones. La compuerta `has-pending-model-changes` está en verde y se ejecuta en CI.

La última **no toca el esquema y está vacía a propósito**: mapea `xmin` —la columna de sistema
que PostgreSQL ya mantiene en toda tabla— como token de concurrencia de productos (C2). El
andamiaje generó `AddColumn<uint>(name: "xmin")`, que habría abortado el despliegue dentro de
`release_command`: comprobado contra la base real, `ALTER TABLE ... ADD COLUMN xmin` responde
*column name "xmin" conflicts with a system column name*. La migración existe solo para que el
snapshot avance y la compuerta del CI siga en verde.

La anterior añade a `admin_users` el contador de fallos y la fecha de desbloqueo (S4). Antes de esa
añade `shop_settings`: una fila única, fijada a `Id = 1` por una restricción CHECK, con
el estado de **pausa de pedidos**. Vive en la base y no en configuración ni en memoria porque
configuración exigiría un redespliegue para pulsar un botón de pánico, y memoria significaría que
un redespliegue reanuda los pedidos en silencio. El validador de pedidos y `GET /api/shop/status`
leen ambos de `IShopAvailability`, así que la página no puede decir "abierto" sobre un pedido que
el servidor va a rechazar.

## 3. Frontend — **Funciona**

React 19, TypeScript con `strict` **y** `noUncheckedIndexedAccess`, Vite 8, Tailwind v4.
Lint, type check y build en verde. `npm audit`: **0 vulnerabilidades**.

Carga inicial del cliente: **353 kB** (112 kB comprimido), frente a 436 kB antes de la Fase 2.
`@microsoft/signalr` sigue fuera de esa carga pese a que ahora lo usa también la página de
confirmación: vive en un chunk propio que solo se descarga al llegar a esa página o al panel.
Verificado sobre el bundle construido — los internos de la librería aparecen **cero veces** en el
paquete inicial.

## 4. Tests — **Funciona**

**357 tests en verde**: 309 de backend (80 unitarios, 6 de integración, 223 a nivel HTTP) y
48 de frontend.

Al empezar la Fase 1 eran 23, y ninguno tocaba HTTP, autenticación ni la máquina de estados.
`GloryCafeApiFixture` arranca el `Program.cs` real con el `AddInfrastructure` de producción
contra PostgreSQL en Testcontainers — el cableado de DI, que era lo único sin ejercitar, ahora
es lo que más se ejercita.

Frontend: **48 tests** en vitest sobre jsdom, y la elección de qué cubrir no fue "lo fácil"
sino dónde el dinero puede desalinearse — la caducidad del carrito y la reconciliación de precios
(las dos mitades de C14), el gate de verificación que bloquea el checkout, el formateo de
moneda, qué palabra ve el cliente para cada estado de su pedido, y qué se le dice cuando la
cafetería no está tomando pedidos. El primer suite encontró un bug real: un producto renombrado
conservaba el nombre viejo en el carrito porque `reconcile` calculaba el nuevo y lo descartaba.

**Los tests de 3E a 3H se validaron rompiendo el código a propósito**, uno por uno: publicar a
`Clients.All` en vez de al grupo, quitar el `try/catch` de la notificación, quitar el convertidor
de enums de SignalR, quitar el tope de suscripciones, desactivar la compuerta de pausa, hacer que
`isAcceptingOrders` ignore la pausa, dejar que reanudar conserve el motivo anterior, hacer que el
banner recalcule el estado en vez de confiar en el servidor, devolver la clave de error vacía, y
volver a buscar los errores por coincidencia exacta, dejar entrar a una cuenta bloqueada, no
reiniciar el contador tras un acceso correcto, quitar la guarda de CORS, quitar el token de
concurrencia, y hacer que el interruptor de disponibilidad volviera a escribir la fila entera.
Todos se pusieron
rojos, y cada uno por su motivo — no por un timeout genérico.

**Dos defectos que ninguna mutación podía encontrar, porque el test que faltaba no existía.**
La revisión de 3H encontró que el formulario de edición **se daba un 409 a sí mismo**: la imagen
vive en la fila del producto, así que subirla mueve `xmin`, y el modal seguía con la versión que
capturó al abrirse. La secuencia más normal del mundo —abrir un producto, añadir la foto, corregir
el precio, guardar— respondía "alguien más cambió este producto", nombrando a quien lo estaba
haciendo. Las operaciones de imagen devuelven ahora la versión que ellas mismas produjeron, y el
modal la adopta; la concurrencia optimista tiene que ser sobre lo que hicieron **otros**.

 La
revisión de 3G vio que un bloqueo expirado no reiniciaba el contador: se dejaba en diez, así que
el primer error tras esperar los quince minutos subía a once y volvía a bloquear al instante — un
dueño que espera, se equivoca una vez y queda fuera otra vez, indefinidamente. Los tests cubrían
"expiró + contraseña correcta" y no "expiró + contraseña incorrecta". La mutación es una
herramienta para comprobar que un test sirve; no inventa el test que nadie escribió.

**Una de esas mutaciones pasó en verde, y ahí estuvo su valor.** El primer test del hash señuelo
contaba llamadas a `Verify`; sustituir el señuelo por `""` **también** es una llamada, y BCrypt la
rechaza al instante, restaurando entero el oráculo de tiempo que el señuelo existe para cerrar. El
test afirma ahora la propiedad real —que el valor verificado es un hash BCrypt al mismo coste que
uno almacenado— y con eso sí se pone rojo. Es la segunda lección del `AI-TEAM-WORKFLOW` cobrándose
una pieza escrita el mismo día.

**Los mensajes de validación por campo nunca se habían mostrado**, y se descubrió verificando un
hallazgo de revisión sobre otra cosa. El servidor nombra los errores como sus propiedades de C#
(`CustomerFirstName`); el formulario buscaba por el nombre del JSON que envía
(`customerFirstName`). No coincidían, así que un cliente con un teléfono mal escrito veía un
formulario que se negaba a enviarse y no decía por qué. Cubierto ahora por
`lib/validationErrors.ts` y sus tests, escritos contra la forma real capturada de un 400.

**Nota para quien toque `CreateOrderCommandValidator`: ya es asíncrono.** La regla de pausa lee
la base de datos, así que llamarlo con `Validate` en vez de `ValidateAsync` lanza
`AsyncValidatorInvokedSynchronouslyException`. Producción nunca lo hizo —`ValidationBehavior`
siempre usó `ValidateAsync`— pero 24 tests unitarios sí, y ejercitaban una ruta que la aplicación
no toma. Ahora usan la misma que producción.

Sin tests de componentes ni Playwright, a propósito: renderizar una página afirmaría sobre todo
maquetación, y lo que puede costar dinero es la lógica.

## 5. CI — **Funciona**

`.github/workflows/ci.yml`, en cada push y PR a `main` y `develop`. Primera ejecución en verde.

Tres jobs: backend (build con `-warnaserror`, suite, compuerta de migraciones), frontend
(`npm ci`, lint, **test**, build, audit bloqueante en `high`), y **contenedor** — que construye la imagen,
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
| C2 | 3H | `xmin` como token de concurrencia en productos: una edición construida sobre una versión que otro ya reemplazó responde **409** en vez de pisarla. Y el interruptor de disponibilidad tiene su propio `PATCH .../availability`, que toca un campo — antes mandaba la fila entera desde lo que el navegador tuviera cacheado. |
| S4 | 3G | Bloqueo de cuenta tras 10 fallos seguidos (15 min), y hash señuelo para que un correo inexistente cueste el mismo BCrypt que uno real. El bloqueo responde **423**, no 429: el limitador de tasa ya usa 429 y se despeja en un minuto. |
| C9 | 3E | Hub anónimo `/hubs/order-status`, separado del de admin. La autorización es el token del pedido, igual que en `GET /api/orders/{token}`; el grupo se nombra por el **hash** del token, no por el token. La notificación sale después del commit y en best-effort. Cuatro tests validados por mutación. |

**Además, dos credenciales que la auditoría original no vio** (encontradas en 2D): el token
público del pedido viaja en la ruta `/api/orders/{token}` y **es** la autorización de ese
endpoint, y el JWT de administrador viaja en la query string de SignalR porque un handshake de
WebSocket no admite cabecera `Authorization`. Ambas se redactan ahora en logs y en Sentry.
Verificado en contenedor: **cero apariciones** de cualquiera de las dos en el log completo.

## 8. Hallazgos abiertos — **Riesgo**, ninguno era P0

| ID | Estado |
|---|---|
| S2 | JWT en `localStorage` vía `persist`, sin refresh ni revocación. Fase 3. |
| C5 | Sin paginación en ningún endpoint. Fase 3. |
| C4 | `GET /api/products` no filtra `IsAvailable`. Cosmético: el servidor **ya rechaza** productos no disponibles al ordenar. |
| C11 | `OrderStatus.Paid` inalcanzable. Se resuelve **con** Stripe, no antes. |
| — | Las filas de `idempotency_keys` no se podan nunca. A ~1 por pedido, años de margen. |
| — | El SDK compila en bandas distintas: el job `backend` usa el 10.0.204 de `global.json`, y el `container` el 10.0.302 que trae la imagen `sdk:10.0` (`rollForward: latestFeature` lo permite). Apretar el pin rompería a quien no tenga esa versión; decisión deliberada pendiente. |
| I12 | Sin SEO ni Open Graph ni JSON-LD. Fase 3, y **depende del dominio**. |

## 9. Compuertas de despliegue — **Falla hasta que se desplieguen**

Ninguna se puede cerrar sin desplegar de verdad. Las de S3 y la cabecera `Host` están anotadas en
`fly.toml`; la de `deploy.yml`, en su propia cabecera; la del frontend, en `RUNBOOK.md`. La tarea
viva es `docs/tasks/008-first-deployment.md`.

- **S3 — sigue abierto.** `ForwardedHeaders` no confía en ningún proxy, así que detrás del de
  Fly cada petición compartiría una sola partición de rate limit y el login quedaría a 5/min
  para todo internet. Hay que poblar **`ForwardedHeaders__KnownNetworks`** con el rango real de
  Fly — `KnownProxies` va por `IPAddress.Parse` y revienta al arranque con un CIDR — y verificarlo
  con un `X-Forwarded-For` falsificado.
- **La cabecera `Host` del health check** de `fly.toml` es una suposición razonada. Si no coincide
  con la que envía el verificador de Fly, `AllowedHosts` la rechaza con 400 y el despliegue nunca
  se pone verde — por un motivo que no se parece en nada a un problema de filtrado de hosts.
- **`deploy.yml` nunca se ha ejecutado.** No existe la aplicación en Fly ni el token. Es
  `workflow_dispatch` a propósito: automatizar un push a producción antes de que alguien haya
  visto ocurrir un despliegue es cómo el primero se convierte en el primer incidente.
- **El frontend tampoco se ha desplegado nunca.** El procedimiento existe desde el 2026-08-19
  (`RUNBOOK.md` § "Desplegar el frontend"), y lo que depende del build está verificado ejecutándolo:
  que `VITE_API_BASE_URL` queda horneada en el bundle, que una barra final produce `//hubs/orders`
  y rompe solo SignalR. **Nada de Cloudflare Pages está verificado ejecutándolo**, solo contra su
  documentación: que el fallback de SPA sea automático mientras no exista un `404.html` de nivel
  superior —sin él, `/order/<token>` vuelve a romperse al refrescar, que es justo lo que C10
  arregló— y el `NODE_VERSION` que necesita el `engines` del `package.json`.

## 10. No verificado

- **El error boundary del frontend nunca ha renderizado.** Nada en la aplicación lanza a
  demanda, así que verlo exige romper algo a propósito.
- **No hay tests de componentes ni de extremo a extremo.** Los tests de frontend cubren
  lógica —carrito, verificación de precios, formato de moneda, estados del pedido y de la
  tienda—; nada renderiza una página ni recorre el flujo completo de pedido en un navegador.
- **El tiempo real no se ha ejercitado contra un despliegue.** Los tests del hub usan long
  polling contra el TestServer, que no habla WebSockets sin plumbing extra; en producción el
  transporte será WebSocket a través del proxy de Fly. Misma categoría que la sección 9.

**El bloqueo de login y la concurrencia del catálogo quedaron verificados a mano el 2026-08-27**,
y la primera prueba salió mal de una forma instructiva. Fallar diez veces seguidas desde el
navegador **no bloquea la cuenta**: el limitador de tasa corta a los cinco por minuto y por IP, y
los intentos siguientes ni siquiera llegan al handler, así que el contador se queda en cinco. Lo
que se ve es un 429 que dice "espera un minuto", no el 423.

Medido después contra la aplicación corriendo: cinco fallos → 401 y contador en 5; el sexto →
429; tras esperar la ventana, el décimo fallo acumulado → **423 con `LockedOutUntil` a +15 min**,
y la contraseña correcta rechazada. El mecanismo funciona; lo que no era cierto era la instrucción
de cómo alcanzarlo.

**Los tests no podían ver esto**: el fixture pone `RateLimiting__LoginPerMinute = 100000` para que
la suite no se ahogue a sí misma, así que ejercita el bloqueo con el limitador apagado y nunca
observa cómo se componen los dos. Está documentado en `RUNBOOK.md` § Rotar credenciales, con la
tabla de qué respuesta significa qué.

También se comprobaron a mano las dos mitades de C2: dos pestañas sobre el mismo producto dan
**409** al segundo que guarda y el trabajo del primero sobrevive; y editar un precio y luego
pulsar el interruptor de disponibilidad desde la lista sin recargar **ya no revierte el precio**,
que era el defecto de todos los días.

**La pausa sí quedó verificada a mano el 2026-08-26**, y era la mitad que ningún test podía
cubrir: se pausó desde el panel con un motivo, se comprobó que el checkout se bloqueaba, se
**detuvo y rearrancó el proceso de la API**, y `GET /api/shop/status` seguía devolviendo
`ordersPaused: true` con el motivo intacto. Eso es lo que demuestra que el estado vive en la
tabla y no en memoria — es decir, que un redespliegue no reanuda los pedidos en silencio.

De paso quedó confirmada la precedencia del banner: a las 23:40 de Brisbane, con la cafetería
pausada **y** fuera de horario, el banner dijo "Closed for today." en vez del mensaje de pausa,
que es lo decidido.

Sentry **sí** quedó verificado de punta a punta el 2026-08-09: se detuvo PostgreSQL, se provocó
un 500 real en `/api/orders/{token}`, y el evento llegó a Sentry con la URL como
`/api/orders/REDACTED`. Eso confirma las dos mitades que faltaban — que el SDK envía y que
`BeforeSend` se ejecuta sobre un evento real.

## 11. Documentación — **Funciona**

Purgada el 2026-08-09 en dos pasadas: primero los 18 documentos de fase (4.500 líneas), después
`AI-TEAM-WORKFLOW.md` y las tareas entregadas. El markdown trackeado pasó de **unas 6.800 líneas
a unas 1.500**: menos de la cuarta parte.

(Las cifras de este archivo se redondean a propósito donde el número exacto no aporta. Una cifra
exacta sobre el propio repositorio caduca con la siguiente edición, incluida la que la escribe.)

Se borraron los 10 `PHASE*.md` del backend, los 7 del frontend y `SETUP.md`. Describían un
código que ya no existe: un `OrderStatus.Cancelled` eliminado, cinco documentos que daban Stripe
por hecho, y —lo peor— `SETUP.md` y `PHASE4-AUTH.md` **indicaban poner secretos en
`appsettings.Development.json`**. Llevaban un aviso desde la Fase 0, pero el contenido dañino
seguía ahí y un aviso no impide que alguien siga leyendo. El historial de git los conserva.

En su lugar hay dos documentos que el código no puede sustituir:

- **`docs/ARCHITECTURE.md`** — las fronteras entre capas, el ciclo de vida del pedido, el
  mecanismo del número diario, las reglas del dinero, por qué la base guarda claves y no URLs, y
  qué se decidió deliberadamente no construir.
- **`docs/RUNBOOK.md`** — desplegar la API, desplegar el frontend, volver atrás, migraciones,
  secretos, dónde están los logs y qué hacer a las 6am. Encabezado con un aviso de que **nada de
  él se ha ejecutado todavía**, porque un runbook que finge estar probado es peligroso justo a la
  hora en que se usa.

Los README de backend y frontend ya no apuntan a archivos borrados, y sus datos de stack están
al día.

`AI-TEAM-WORKFLOW.md` se redujo a menos de la mitad: fuera los cinco prompts enlatados y las dos
secciones históricas, y **dentro las lecciones que esta fase costó caro** — verificar
ejecutando el artefacto, comprobar que un test falla sin su arreglo, mirar `git status` y no
`git diff` antes de commitear, desconfiar de los comentarios que justifican algo, y actualizar
este mismo archivo en el cambio que lo desactualiza.

También se archivaron las tareas 001–006, entregadas hace tiempo: ~1.200 líneas de proceso para
justificar unos tests. A diferencia de los PHASE no mentían, solo pesaban. `007` también se
archivó — todo su contenido salvo S3 estaba entregado — y lo único vivo de ella es ahora
`008-first-deployment.md`: el primer despliegue y el cierre de S3 con evidencia.

**El markdown trackeado quedó en unas 1.500 líneas, desde unas 6.800.**

---

## Resumen

| # | Área | Estado |
|---|---|---|
| 1 | Repositorio | Funciona |
| 2 | Backend | Funciona |
| 3 | Frontend | Funciona |
| 4 | Tests | Funciona (357: 309 backend + 48 frontend) |
| 5 | CI | Funciona |
| 6 | Defectos que solo aparecieron al ejecutar | Tres, con dos guardas permanentes |
| 7 | Hallazgos P0 | Cerrados (11 de 12; S3 es compuerta de despliegue) |
| 8 | Hallazgos P1 | Riesgo, ninguno bloquea el lanzamiento |
| 9 | Compuertas de despliegue | Falla hasta desplegar |
| 10 | Verificación | Sentry, R2 y la pausa cerrados a mano; el error boundary sigue sin renderizar nunca |
| 11 | Documentación | Funciona (4.500 líneas eliminadas; ARCHITECTURE y RUNBOOK escritos) |

**Veredicto:** el diagnóstico de la auditoría original —"mejor construido de lo que está
desplegado"— ya no aplica al código. Aplica ahora a **la cuenta**: el proyecto está listo para
desplegarse y no hay dónde desplegarlo. Lo que falta no es ingeniería sino trámites, y son **dos
distintos que conviene no confundir**: la cuenta de Fly (pide tarjeta, ~US$5/mes) desbloquea el
despliegue entero sobre subdominios gratuitos; el dominio propio desbloquea Resend, las imágenes
fuera de `r2.dev`, el `AllowedHosts` real y el SEO. **El primero no depende del segundo.**

---

## Próxima tarea recomendada

**Depende de qué trámite se destrabe primero, y son dos independientes.**

**Con cuenta de Fly, sin dominio — se puede desplegar entero.** Sobre `glorycafe-api.fly.dev` y
`<proyecto>.pages.dev`, los dos gratuitos. Es GC-008, y sirve para tener el sitio en un teléfono y
enseñarlo. Cierra de paso las compuertas de la sección 9, que solo se cierran desplegando. Las
limitaciones conocidas de operar así —sin emails, S3 abierto, imágenes por `r2.dev` y un sitio
realmente alcanzable— están enumeradas en `RUNBOOK.md` § "Desplegar el frontend".

**Sin ninguno de los dos** — ya están hechas la purga documental (sección 11), el comando para
crear el primer administrador (`create-admin`, ver `RUNBOOK.md`), los tests de frontend y el
**seguimiento del pedido en vivo** (C9, sección 7).

Queda: la paginación (C5) y S2, que es el más grande de los que quedan.

La línea de "hoy" ya está en el tablero: pedidos, total y cuántos faltan por entregar. Con pago en
mostrador el total es **lo que se pidió**, no lo que se cobró, y "sin entregar" es la diferencia
entre las dos cosas.

**C4 quedó destrabado sin hacerse.** No podía filtrar productos no disponibles del endpoint
público mientras el panel lo consumía; ahora el panel tiene su propia consulta y el filtro es un
`Where` cuando se quiera.

**Con dominio** — Resend, las imágenes fuera de `r2.dev`, el `AllowedHosts` real y el SEO de la
Fase 3: hoy el enlace en Instagram, que es el canal real del negocio, renderiza una tarjeta vacía.

**Lo que no debe hacerse todavía:** Stripe. El gatillo está escrito en `docs/DECISIONS.md` D-001
y requiere tres condiciones a la vez, ninguna de las cuales se puede evaluar sin haber operado.

Las decisiones vigentes están en `docs/DECISIONS.md`.
