# Glory Cafe — Decisiones vigentes

Última actualización: 2026-08-09

Este archivo registra decisiones **vigentes** de producto y arquitectura, con su razón y su
fecha. Es corto a propósito. Si una decisión cambia, se edita aquí — no se agrega un documento
nuevo.

Jerarquía de fuentes de verdad (de `AGENTS.md`): código > tests > migraciones > docs > supuestos.
Este archivo es "docs". Si contradice al código, gana el código y hay que corregir este archivo.

---

## D-001 · Lanzar como piloto de pedido anticipado con pago en mostrador

**Fecha:** 2026-08-08 · **Estado:** Vigente

El primer lanzamiento es pedido anticipado; el cliente paga en el datáfono que la cafetería ya
tiene. Stripe queda para la Fase 5.

**Por qué:**

- En una cafetería de paso el producto es **saltarse la fila**, no pagar online. El pago no es
  la fricción; los dos minutos de cola sí.
- Stripe AU cuesta ~1.7% + A$0.30. Sobre un café de $6.00 eso es ~6.7% — **más caro por
  transacción que el terminal físico** (~1.1–1.6%). El pago online solo se paga solo cuando los
  no-shows o el arranque anticipado de bebidas superan esa diferencia, y hoy no hay datos de
  ninguno de los dos.
- El menú actual no tiene tallas ni tipo de leche. Si el cliente pre-paga $5.50 y al llegar pide
  "grande con avena", queda un cobro parcial o un cobro adicional. El pago en mostrador absorbe
  ese desajuste gratis.

**Gatillo para empezar Stripe** — las tres condiciones a la vez:

1. ≥10 pedidos anticipados por día sostenidos durante dos semanas.
2. El dueño quiere que los baristas empiecen las bebidas antes de que llegue el cliente.
3. El dueño acepta el ~1.7% + A$0.30.

Por debajo de ese umbral, Stripe es un centro de costo.

---

## D-002 · Infraestructura: Fly.io Sídney + Neon Sídney + Cloudflare R2 + Cloudflare Pages

**Fecha:** 2026-08-08 · **Estado:** Vigente

Durante la planeación esta decisión osciló a Railway (Singapur) por familiaridad del desarrollador
y volvió a Fly. La razón del regreso está abajo; se deja registrada porque el argumento importa
más que la conclusión.

| Capa | Elección | Costo |
|---|---|---|
| Frontend | Cloudflare Pages | $0 |
| API | Fly.io `primary_region = "syd"`, shared-cpu-1x 512MB, `min_machines_running = 1`, sin scale-to-zero | ~US$5/mes |
| Base de datos | Neon `aws-ap-southeast-2` (Sídney) — co-ubicada con la API | $0 en piloto → US$19/mes |
| Imágenes | Cloudflare R2 (S3-compatible, egress gratis) | ~$0 |
| Email | Resend | $0 (3k/mes) |

**Regiones (verificado 2026-08-08):** Railway tiene cuatro (California, Virginia, Ámsterdam,
Singapur) y Render cinco (Oregón, Ohio, Virginia, Frankfurt, Singapur). **Ninguno de los dos tiene
Sídney.** Fly sí. Brisbane→Sídney son ~20ms de RTT; Brisbane→Singapur ~100ms.

**Por qué Sídney gana pese a que la familiaridad con Railway es real:**

1. **La familiaridad es un costo único; la latencia es recurrente.** Aprender `fly.toml` y
   `flyctl` se paga una vez al configurar. Los 80ms se pagan en cada interacción, para siempre.
2. **El usuario que importa es el barista, no el cliente.** El cliente toca la API 2–3 veces y se
   va. El dueño vive en el tablero durante toda la hora pico: 15 pedidos × 3 avances de estado son
   ~45 viajes de ida y vuelta. Si la herramienta se siente lenta a las 7am, dejan de usarla — y
   ese es el modo de falla real de este proyecto.
3. **Los dolores reales de Fly son los que este proyecto no usa.** Fly se complica con volúmenes,
   multi-región y clustering. Aquí las imágenes van a R2 (sin volúmenes), D-004 fija una sola
   instancia (sin multi-región) y no hay backplane. Queda una máquina encendida con un contenedor:
   la configuración más simple posible en Fly.

**Seguridad: la plataforma no fue un criterio.** Ninguno de los hallazgos de la auditoría lo causa
ni lo arregla la plataforma; todos están en el código. La única excepción se resuelve con R2, que
hace falta en las tres opciones porque las tres tienen filesystem efímero.

**Confiabilidad: empate con formas distintas de fallar, y no fue el criterio.** Railway tuvo una
caída de 8 horas en mayo de 2026 (Google Cloud suspendió su cuenta de producción, tumbando API,
control plane y bases de datos) y cinco caídas mayores desde noviembre de 2025. Los incidentes de
Fly son más frecuentes pero más cortos y acotados a una región. Ninguno ofrece SLA contractual en
plan estándar. Con la base en Neon, la exposición a una caída del PaaS se limita a la API en
ambos casos. Para una cafetería, caerse significa volver a la fila normal: costo acotado.

**Vercel: descartado por licencia, no por técnica.** Su plan Hobby prohíbe explícitamente el uso
comercial y esto es un negocio real cobrando pedidos, así que exigiría Pro (US$20/mes/asiento =
US$240/año). Para una SPA de Vite pura no aporta nada sobre Cloudflare Pages — su ventaja es
específica de Next.js, y aquí no hay Next.js.

### D-002a · La API y la base de datos van en la misma región (no negociable)

`CreateOrderCommandHandler.PersistOrderAsync` hace 4+ viajes de ida y vuelta dentro de una sola
transacción (advisory lock, `MAX`, `INSERT`, commit). Cruzar regiones costaría ~400ms solo en esa
transacción. API en Sídney → Neon en Sídney.

### D-002b · Lo que queda amarrado es el *par* de regiones, no la plataforma

**La región de un proyecto de Neon se fija al crearlo y no se puede cambiar**: mover exige crear
un proyecto nuevo y migrar los datos. Cloudflare Pages y R2 no tienen región, y el Dockerfile hace
portable la API — pero por D-002a la región de la API arrastra a la de la base. Es decir: el par
(región de API, región de base) es lo único de este stack que no se deshace barato, y por eso se
decide una sola vez y ahora.

El Dockerfile igual se mantiene **sin dependencias específicas de plataforma**, para que cambiar
de PaaS *dentro de la misma región* siga siendo un día de trabajo.

---

## D-003 · Migrar a .NET 10 LTS en la Fase 2

**Fecha:** 2026-08-08 · **Estado: HECHO** (sub-bloque 2A, 2026-08-09) ·
Fecha límite original: 2026-11-10, cumplida con tres meses de margen.

.NET 9 perdía soporte el 10 de noviembre de 2026. La migración fue **antes** de construir el
Dockerfile y el CI, para no montar la infraestructura sobre un runtime que muere.

**El prerrequisito funcionó.** El riesgo del salto estaba en `Microsoft.IdentityModel.Tokens`,
porque `JwtTokenGenerator` usa el `JwtSecurityTokenHandler` legado mientras `Program.cs` pone
`MapInboundClaims = false` — la interacción donde un cambio de versión altera el comportamiento
en silencio. Ese paquete subió **veinte versiones menores (8.2.0 → 8.22.0)** y los tests HTTP de
autenticación construidos en 1A pasaron sin modificar nada. Sin ellos, el salto habría sido a
ciegas.

**Estado final:** SDK fijado en `global.json` (10.0.204, `rollForward: latestFeature`), los 7
proyectos en `net10.0`, EF Core y Npgsql en 10.x, `dotnet-ef` en 10.0.10, 116/116 tests en verde,
cero vulnerabilidades y sin cambios pendientes de modelo.

Dos cosas que la migración destapó y quedaron resueltas: `AspNetCore.OpenApi 10.0.10` arrastraba
`Microsoft.OpenApi 2.0.0` con un aviso de severidad alta (fijado a 2.11.0, la última de la rama
compatible), y Npgsql resolvía `EFCore.Relational` **hacia abajo** a 10.0.4 frente al 10.0.10
directo (referencia explícita para unificar hacia arriba).

**Deuda anotada, no hecha:** no hay `Directory.Packages.props`. El conflicto de `Relational` es
justo el problema que evitaría, y las versiones siguen viviendo en 6 archivos de proyecto. Recomendado antes
de la siguiente subida de framework.

---

## D-004 · Una sola instancia. Sin backplane de SignalR. Nunca.

**Fecha:** 2026-08-08 · **Estado:** Vigente

Una cafetería, una máquina, siempre encendida. El escalado horizontal queda explícitamente fuera
de alcance. **Esto se borra del backlog** — no es deuda técnica, es una decisión.

---

## D-005 · Checkout de invitado para siempre

**Fecha:** 2026-08-08 · **Estado:** Vigente

Sin cuentas de cliente, sin historial de pedidos, sin login para el público. El cliente identifica
su pedido por un token público en la URL de confirmación. **No es de un solo uso**: es una
capacidad duradera por pedido, y sirve mientras el pedido exista — por eso se redacta en logs y
en Sentry (ver `ARCHITECTURE.md` § Autorización).

También fuera de alcance permanente: multi-tenancy, log de auditoría, dashboards con gráficas.
En vez del dashboard, una línea en el tablero de pedidos: "hoy: N pedidos / $X".

---

## D-006 · El dinero se calcula en el servidor. Sin excepciones.

**Fecha:** anterior a este archivo (ya implementado) · **Estado:** Vigente

`OrderPricing.Calculate` ignora cualquier precio que envíe el cliente; `OrderItem` congela
`ProductNameSnapshot` y `UnitPrice` al momento del pedido. `decimal` en C#, `numeric(10,2)` en
Postgres. El carrito del navegador es **solo presentación** y sus precios pueden estar obsoletos.

Se registra aquí porque es el invariante que ninguna fase futura puede romper.

---

## Trámites externos

Tardan semanas y no cuestan tiempo de desarrollo. Actualizado 2026-08-09.

**Hechos:**

- [x] **Cloudflare R2.** Bucket `glorycafe-images` creado y en uso; subir, reemplazar y borrar
      verificados contra el bucket real. Sirve por el subdominio `r2.dev`, que Cloudflare limita
      y desaconseja para producción — el cambio a dominio propio es **una línea de
      configuración** (`Storage:PublicBaseUrl`) y no toca ninguna fila de la base de datos.
- [x] **Sentry.** Proyecto creado, DSN en user-secrets. Verificado de punta a punta: un 500 real
      llegó al panel con la URL redactada. Falta ponerlo como secreto de Fly al desplegar
      (`Sentry__Dsn`).
- [x] **Horarios de apertura.** En `appsettings.json`: lunes a viernes 05:30–13:30, sábado
      07:30–13:30, domingo cerrado, último pedido 15 minutos antes de cerrar.

**Pendientes — todos dependen de hablar con los dueños del negocio:**

- [ ] **Registrar el dominio.** Es el que bloquea más cosas: arrastra a Resend, al dominio propio
      de las imágenes, al `AllowedHosts` real y al SEO de la Fase 3.
- [ ] Abrir la cuenta de Stripe **a nombre del dueño de la cafetería, no del desarrollador**
      (requiere verificación de ABN y cuenta bancaria). Se inicia antes aunque Stripe sea la
      Fase 5, para que la verificación no quede en la ruta crítica.
- [ ] Crear Resend y verificar el dominio de envío (la propagación DNS de DKIM/SPF tarda de
      horas a días). **Depende del dominio.**
- [ ] Crear la aplicación en Fly y su token de despliegue. Sin esto `deploy.yml` no se ha
      ejecutado nunca.
