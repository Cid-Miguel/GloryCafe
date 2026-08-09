# Glory Cafe — Arquitectura

Lo que el código no dice por sí solo: por qué las cosas están donde están, y qué invariantes no
se pueden romper.

Jerarquía de fuentes de verdad (de `AGENTS.md`): **código > tests > migraciones > docs**. Este
archivo es "docs". Si contradice al código, gana el código y hay que corregir este archivo.

---

## Forma general

Monorepo con dos aplicaciones desplegadas por separado:

```
glorycafe-api/        .NET 10, ASP.NET Core → Fly.io (Sídney)
glorycafe-frontend/   React 19 + Vite       → Cloudflare Pages
```

No comparten origen. Eso importa más de lo que parece: **una ruta relativa devuelta por la API
se resuelve contra el origen del frontend**, no contra el suyo. Ese fue exactamente el bug que
mantuvo rotas las fotos de producto (§ Imágenes).

El backend son cuatro proyectos:

| Proyecto | Contiene | No puede referenciar |
|---|---|---|
| `Domain` | Entidades e invariantes de negocio | Nada |
| `Application` | Casos de uso, DTOs, validación, interfaces | Infrastructure, API |
| `Infrastructure` | EF Core, R2, email, JWT, reloj | API |
| `API` | HTTP, middleware, composición de dependencias | — |

Las costuras (`IClock`, `IFileStorage`, `IOrderNumberAllocator`, `IApplicationDbContext`,
`IImageUrlBuilder`) cargan peso real: los fakes de los tests las sustituyen, y varios defectos
se cazaron precisamente porque se podía inyectar un reloj roto o un almacenamiento distinto.

**El modelo de dominio es anémico a propósito.** Con cinco entidades y un agregado hay
exactamente un sitio de llamada por invariante; DDD completo aquí sería ceremonia sobre
ceremonia. La única excepción está abajo: la tabla de transiciones vive en `Order` porque Stripe
va a añadir sitios de llamada.

---

## El dinero se calcula en el servidor. Sin excepciones.

`OrderPricing.Calculate` **ignora cualquier precio que envíe el cliente**. `OrderItem` congela
`ProductNameSnapshot` y `UnitPrice` en el momento del pedido, así que cambiar el precio de un
producto no reescribe la historia. `decimal` en C#, `numeric(10,2)` en Postgres.

El carrito del navegador es **solo presentación** y sus precios pueden estar obsoletos. Caduca a
las 12 horas y se revalida contra el catálogo vivo antes de permitir el envío.

Ninguna fase futura puede romper esto. Está también en `DECISIONS.md` D-006.

---

## Ciclo de vida del pedido

```
Pending → Preparing → Ready → Completed
```

La tabla de transiciones vive en `Order.AllowedTransitions` y se aplica con
`Order.TransitionTo(next)`, que lanza si el salto no está permitido. Estaba en un diccionario
privado dentro de un handler; se bajó al dominio porque Stripe añadirá `AwaitingPayment → Paid`,
los reembolsos `→ Refunded` y la expiración `→ Expired`, y ahí un solo sitio de llamada deja de
ser suficiente.

`OrderStatus.Paid` existe en el enum y **es inalcanzable** hasta que existan los pagos. Está
listado en la tabla con destinos vacíos para que describa el enum entero en vez de omitirlo en
silencio.

---

## El número de pedido diario

Es el producto: un número que un barista grita en voz alta. Tiene que ser **denso y único por
día**, y se asigna en `PostgresOrderNumberAllocator`:

1. Advisory lock de Postgres sobre la fecha del negocio.
2. `MAX(DailyOrderNumber)` del día + 1.
3. `INSERT`.
4. Commit, que libera el lock.

Todo dentro de una transacción envuelta en la *execution strategy* de EF, y con un índice único
`(OrderDate, DailyOrderNumber)` como respaldo en la base de datos. Dos capas: el lock evita la
colisión, el índice la hace imposible.

La fecha es `IClock.TodayInBusinessTimeZone`, no la del servidor. Ver § Tiempo.

---

## Idempotencia de la creación de pedidos

`POST /api/orders` acepta una cabecera `Idempotency-Key`. El filtro
`IdempotencyKeyFilterAttribute` reserva la clave antes de ejecutar la acción y guarda la
respuesta al terminar.

Dos detalles que parecen menores y no lo son:

- **La reserva solo se libera si falla la acción.** Si el pedido se creó pero guardar la
  respuesta falla, la reserva se mantiene: liberarla permitiría que un reintento creara un
  duplicado.
- **Guardar la respuesta nunca relanza.** Un pedido ya commiteado no se convierte en un 500 por
  un fallo de contabilidad.

El frontend genera la clave una vez por intento de pedido y la conserva ante errores de red o
5xx, precisamente para que el reintento la reutilice. La descarta al recibir un 400, porque una
petición rechazada nunca creó nada.

---

## Tiempo

El negocio vive en `Australia/Brisbane` (UTC+10, sin horario de verano) y los servidores en UTC.

**Todo *tiempo de negocio* pasa por `IClock`** — cualquier instante que un cliente o un barista
lea, o del que dependa una regla: horarios de apertura, ventana de recogida, la fecha del número
diario, la hora en el email de confirmación. Un `DateTime.Now` o un `ToLocalTime()` en cualquiera
de esos sitios es correcto solo por accidente de dónde está desplegado.

`DateTime.UtcNow` directo **sí** aparece fuera de `IClock`, y es legítimo donde el instante no es
de negocio sino de registro o de protocolo: la expiración del JWT, los `CreatedAt` de las
entidades, las marcas de la tabla de idempotencia. Ninguno de esos se convierte nunca a hora de
Brisbane ni decide nada.

`IClock.ToBusinessTime` normaliza `Unspecified` como UTC en vez de como hora local de la máquina,
y los tres relojes falsos de los tests copian esa normalización exactamente.

Los horarios de apertura viven en `Shop:OpeningHours` y los aplica `PickupWindow`. Una lista de
días **vacía** significa "horarios desconocidos" y deja pasar todo: es lo que permite que la
suite de tests no dependa del día en que se ejecute.

> La imagen de runtime **debe** incluir tzdata. Sin ella `FindSystemTimeZoneById` lanza dentro
> del inicializador estático de `SystemClock`, la aplicación arranca, `/health` reporta sana
> porque solo consulta la base de datos, y **todo pedido falla**. Por eso el health check
> comprueba también la zona horaria.

---

## Imágenes

La base de datos guarda **claves**, no URLs: `products/4f3a….jpg` en `Product.ImageStorageKey`.
La URL pública absoluta se compone al salir, desde `Storage:PublicBaseUrl`.

El motivo es concreto: el origen público es configuración de despliegue. Guardar URLs absolutas
significaría que mover las imágenes a otro dominio es una migración de datos; guardando claves
es **una línea de configuración** y ninguna fila se entera.

`Storage:Provider` elige entre `local` (disco, solo desarrollo y tests) y `r2` (Cloudflare R2 por
la API de S3). Local está prohibido fuera de esos entornos: no falla, funciona perfectamente
hasta el siguiente redespliegue y entonces todas las fotos desaparecen mientras la base sigue
apuntando a ellas.

Con R2, esta aplicación **no sirve ninguna imagen**: el bucket sirve sus propios objetos y el
bloque de archivos estáticos ni se ejecuta.

---

## Autorización

JWT HS256, algoritmo fijado explícitamente. El token lleva el claim `must_change_password`, y
`AdminControllerBase` rechaza con 403 cualquier token marcado — un admin recién sembrado no
puede hacer nada hasta rotar su contraseña, y esa comprobación es del servidor, no de React.

`AdminAuthController` hereda de `ApiControllerBase` y no de `AdminControllerBase`, así que
`change-password` queda exento sin necesidad de una lista de excepciones.

**Dos URLs de esta aplicación son credenciales:**

- `/api/orders/{token}` — el token público **es** la autorización. No hay sesión ni login; el
  cliente demuestra que el pedido es suyo sabiendo el token.
- `/hubs/orders?access_token=…` — SignalR no puede poner cabecera `Authorization` en un handshake
  de WebSocket, así que el JWT de admin viaja en la query string.

Ambas se redactan antes de llegar a un log o a Sentry. Ver § Observabilidad.

---

## Observabilidad

Serilog a stdout: JSON fuera de desarrollo, legible dentro. Una línea por petición.
`/health` se registra a nivel Verbose para que el sondeo de la plataforma cada 15 segundos no
entierre la señal real bajo 5.760 líneas diarias.

**La redacción se hace al enriquecer, no en el middleware.** Redactar en el middleware del log de
peticiones no basta: Serilog y ASP.NET adjuntan su propio `RequestPath` crudo a *todos* los
eventos de la petición, así que escribir una copia limpia al lado deja la sucia intacta. El
enricher es la única capa que ve todos los eventos venga de donde venga.

Sentry se activa solo si hay DSN. `SendDefaultPii = false` y sin cuerpos de petición — un pedido
lleva nombre, teléfono y email completos. Las URLs, la query string y las cabeceras pasan por el
mismo redactor; `Authorization` y `Cookie` se eliminan enteras.

Cada respuesta lleva `X-Trace-Id`, puesto vía `OnStarting` porque el manejador de excepciones
limpia la respuesta y la que falla es justo la que hay que correlacionar.

---

## Lo que deliberadamente no existe

Escrito para que nadie lo proponga otra vez:

- **Backplane de SignalR.** Una cafetería, una máquina, siempre encendida (`DECISIONS.md` D-004).
- **Cuentas de cliente e historial.** Checkout de invitado para siempre (D-005).
- **Multi-tenancy.** No antes de que un negocio real use el producto con éxito.
- **Log de auditoría y dashboards con gráficas.** En vez del dashboard, una línea en el tablero:
  "hoy: N pedidos / $X".
