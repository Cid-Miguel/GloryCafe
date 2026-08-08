# GC-007 · Endurecimiento pre-producción

Estado: Planificada · Fase 1 del plan de finalización · Estimado: 5–7 días

## Objetivo

Dejar la aplicación en condiciones de recibir clientes reales en un piloto de pedido anticipado
con pago en mostrador (`docs/DECISIONS.md` D-001). **Cero pantallas nuevas.**

## Fuera de alcance

Stripe, variantes de producto, notas por línea, .NET 10, Docker, CI, purga de documentación, SEO.

## Regla de ejecución

**Un sub-bloque por rama y por commit. Nada de un diff único contra `main`.** Cada sub-bloque debe
dejar `dotnet test` y `npm run build` en verde por sí solo. El orden importa: 1A construye el arnés
de tests del que dependen 1B y 1C.

---

## 1A · Compuerta de seguridad y resiliencia del pedido (backend)

Lo que pierde dinero o rompe la seguridad. Todo backend, todo verificable localmente.

**Primero el arnés, porque es lo que hace verificable el resto.** Nuevo proyecto
`GloryCafe.ApiTests` con `Microsoft.AspNetCore.Mvc.Testing` y `WebApplicationFactory` sobre el
PostgreSQL de Testcontainers, llamando al **`AddInfrastructure` real** — hoy `IntegrationTestBase`
arma un `ServiceCollection` a mano, así que el cableado de DI de producción nunca se ejercita, y
es justo lo que más probable se rompe en la migración a .NET 10 de la Fase 2.

- **S1** — Emitir un claim `must_change_password` en el JWT y añadir un filtro de autorización
  sobre `AdminControllerBase` que solo permita `ChangePassword` cuando esté activo.
- **C1** — Envolver `NotifyOrderCreatedAsync` en try/catch espejando `TrySendConfirmationEmailAsync`
  (`CreateOrderCommandHandler.cs:79`), y añadir tabla `idempotency_keys` + filtro sobre
  `POST /api/orders`.
- **S5** — Restringir `InitializeDatabaseAsync()` a Development (`Program.cs:177`).
- **S8** — Dejar de loguear el cuerpo del email en `LoggingEmailSender.cs`.

Tests: `/api/admin/*` sin token → 401; con token de contraseña temporal → 403; misma
`Idempotency-Key` dos veces → un solo pedido; un fallo del notificador no propaga error al cliente.

## 1B · Que el pedido del cliente sobreviva

- **C10** — `Order.PublicToken` + `GET /api/orders/{token}` anónimo, rate-limited y **sin PII**.
  `OrderConfirm.tsx` consulta por token en vez de leer `useLocation().state`.
- **C8** — `IClock.ToBusinessTime()` en `OrderConfirmationEmailBuilder` en vez de `ToLocalTime()`.
  Tres líneas, pero es P0: en un servidor UTC todos los correos salen con 10 horas de diferencia.
- **C7 + C6** — `Shop:OpeningHours` en configuración, validado con `IClock` (no `DateTime.UtcNow`),
  y `GET /api/shop/status`.
- **C14** — TTL de 12 h en `cartStore.ts` y revalidación contra el catálogo vivo al montar `Cart`
  y `Checkout`, con aviso de "precios actualizados" o "artículo no disponible".

Tests: pedido fuera de horario → 400; `GET /api/orders/{token}` no devuelve **ningún** dato
personal; la confirmación sobrevive a F5 y a compartir el link.

**Deuda declarada al cerrar 1B:** la compuerta de verificación del carrito
(`reconciledAgainst === dataUpdatedAt`, que es lo que impide enviar un pedido con precios sin
comprobar), el TTL de 12 h y el ciclo de vida de la `Idempotency-Key` en `Checkout.tsx` no
tienen ningún test. Es la lógica de frontend de mayor valor del proyecto y sigue sin cubrir
porque vitest está programado en la Fase 3. Revisado y aceptado como no bloqueante para el
piloto; es el primer objetivo cuando llegue esa fase.

## 1C · Higiene y preparación de despliegue

- **S6** — Validar el FourCC `WEBP` en el offset 8, derivar la extensión de los bytes olfateados
  (no del `Content-Type` del cliente) y acotar dimensiones, en `ImageUploadValidator.cs`.
- **S9 + deuda de 1A** — Fallar rápido ante un `Email:Provider` desconocido, y en el mismo
  archivo (`ResendEmailSender.cs`) dejar en `Error` solo el status y el request id del
  proveedor, moviendo el cuerpo completo a `Debug`. Hoy ese cuerpo va a `Error` y puede
  contener el correo del cliente; se aceptó como deuda explícita al cerrar 1A porque
  diagnosticar un rechazo del proveedor sin él es inviable y el proveedor `resend` todavía
  no está configurado.
- **I1** — `AddHealthChecks().AddDbContextCheck<>()` + `MapHealthChecks("/health")`.
- **I13** — Borrar la ruta `/health` de React.
- **C3, C12, C13** — Alinear el validador de nombre a 150; acotar la consolidación de duplicados
  a 99; añadir los cuatro validadores faltantes.
- Mover la tabla de transiciones de `UpdateOrderStatusCommandHandler.cs:11-16` a
  `Order.TransitionTo(next)` en Domain, antes de que Stripe añada tres sitios de llamada más.
- **S3** — Ver la advertencia de abajo. Se implementa aquí, **se valida en la Fase 2.**

Tests: máquina de estados completa incluidas las transiciones ilegales → 409.

---

## Advertencia sobre S3 (cabeceras de proxy): no aplicar la receta de internet

La receta habitual para este problema es `KnownProxies.Clear(); KnownNetworks.Clear();`. **No la
apliques a ciegas.** Por defecto ASP.NET Core solo procesa `X-Forwarded-*` si el peer inmediato
está en `KnownProxies`/`KnownNetworks` (que arrancan en loopback). Limpiar ambos hace que el
middleware confíe en la cabecera **venga de donde venga**: cualquiera que alcance la aplicación sin
pasar por el proxy puede falsificar su IP, envenenar los logs y evadir el rate limiting — que es
exactamente lo contrario de lo que este hallazgo pretende arreglar.

**Resuelto en 1C con la opción 1**, y con el conjunto de confianza en configuración:
`ForwardLimit = 1` fijo, más `ForwardedHeaders:KnownProxies` y `ForwardedHeaders:KnownNetworks`
que por defecto están **vacíos**. Vacío conserva el comportamiento del framework (confiar solo
en loopback): seguro en cualquier sitio, correcto en desarrollo y deliberadamente **todavía no
correcto detrás de un proxy**.

### ⚠️ S3 sigue ABIERTO — acción requerida en el despliegue

El código está escrito; el hallazgo **no está cerrado**. Con la configuración vacía que se
entrega, detrás de Fly el rate limiter sigue metiendo todo el tráfico en un solo cubo. Para
cerrarlo hacen falta dos cosas, ambas en la Fase 2:

1. **Poblar** `ForwardedHeaders:KnownProxies` o `KnownNetworks` con el rango real del
   front-end de la plataforma. Va al RUNBOOK.
2. **Verificar** con dos pruebas contra el despliegue real:
   - enviar `X-Forwarded-For: 1.2.3.4` falsificado y confirmar que la partición del rate
     limiter **no cambia**;
   - golpear el login desde dos redes distintas y confirmar que reciben cubos separados.

Hasta que esas dos pruebas pasen, S3 se considera abierto.

---

## Criterios de aceptación

- Un carrito viejo no puede producir un total distinto al que cobra el servidor.
- Una confirmación de pedido sobrevive a F5 y a compartir el link.
- El arranque en producción ni migra ni siembra.
- Autenticación y máquina de estados cubiertas a nivel HTTP, sobre el `AddInfrastructure` real.
- `dotnet build`, `dotnet test`, `npm run lint` y `npm run build` en verde **en cada sub-bloque**.
- S3 queda implementado pero marcado como abierto hasta su validación en la Fase 2.

## Verificación manual

```bash
# idempotencia
curl -X POST .../api/orders -H "Idempotency-Key: abc" -d @order.json   # x2 → un pedido
# gate de contraseña temporal
curl .../api/admin/orders -H "Authorization: Bearer <token-recien-sembrado>"  # → 403
# horarios
# pedir para un domingo 3am → 400
```
