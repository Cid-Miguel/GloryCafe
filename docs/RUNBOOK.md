# Glory Cafe — Runbook

Qué hacer cuando algo pasa. Escrito para leerse a las 6am con prisa.

> ## ⚠️ Nada de esto se ha ejecutado todavía
>
> No existe la aplicación en Fly. Este runbook está escrito a partir de `fly.toml`, del
> `Dockerfile` y de lo que sí se verificó en local (la imagen arranca, las migraciones se
> aplican como las invoca `release_command`, los endpoints responden). **El primer despliegue
> hay que hacerlo mirando, no confiando en este archivo**, y corrigiéndolo con lo que
> realmente pase.
>
> Las secciones marcadas **[verificado en local]** sí se ejercitaron contra contenedores reales.

---

## Los tres números que importan

| Qué | Dónde |
|---|---|
| ¿Está viva la API? | `https://glorycafe-api.fly.dev/health` — debe decir `Healthy` |
| ¿Qué se rompió? | Sentry, proyecto `glorycafe-api` |
| ¿Qué pasó justo antes? | `flyctl logs` |

`/health` comprueba **dos** cosas: que la base de datos responde y que la zona horaria del
negocio se resuelve. Si dice `Unhealthy`, una de las dos falló.

---

## Antes del primer despliegue

Cinco cosas, y solo una toca la base de datos.

**1. Crear la aplicación y la base de datos.**

```bash
flyctl apps create glorycafe-api
# Base de datos: proyecto de Neon en aws-ap-southeast-2 (Sídney).
# La región de Neon se fija al crear el proyecto y NO se puede cambiar. Ver DECISIONS.md D-002b.
```

**2. Poner los secretos.** Doble guión bajo para la configuración anidada:

```bash
flyctl secrets set \
  ConnectionStrings__DefaultConnection="..." \
  Jwt__SigningKey="..." \
  Sentry__Dsn="..." \
  Storage__R2__BucketName="glorycafe-images" \
  Storage__R2__ServiceUrl="https://<account-id>.r2.cloudflarestorage.com" \
  Storage__R2__AccessKeyId="..." \
  Storage__R2__SecretAccessKey="..." \
  AllowedHosts="glorycafe-api.fly.dev" \
  Storage__PublicBaseUrl="https://pub-<id>.r2.dev" \
  Cors__AllowedOrigins__0="https://<el-frontend>.pages.dev"
```

`Jwt__SigningKey` debe medir 32 caracteres o más; la aplicación se niega a arrancar si no.

**`AdminSeed__Password` no aparece en esa lista a propósito: en producción no hace nada.**
El sembrador corre **solo en Development** (es la otra mitad de la corrección S5: un admin
sembrado no puede resucitar solo después de que alguien lo borre). Así que una base de producción
recién migrada tiene esquema y **ningún administrador y ningún catálogo**. Ver el punto 5.

**3. Cerrar S3 — sigue abierto y es la única compuerta de seguridad pendiente.**

`ForwardedHeaders` no confía en ningún proxy, así que detrás del de Fly cada petición comparte
una sola partición de rate limit: **el login queda a 5/min para todo internet**.

```bash
flyctl secrets set \
  ForwardedHeaders__KnownNetworks__0="<rango real del front-end de Fly>"
```

Y verificarlo, porque configurarlo no es cerrarlo:

- Mandar una petición con `X-Forwarded-For` falsificado desde fuera del proxy y comprobar que
  **no** se toma como IP del cliente.
- Fallar el login 5 veces desde una red y comprobar que desde otra red distinta todavía se puede
  entrar.

**4. Confirmar la cabecera `Host` del health check.** `fly.toml` envía
`Host: glorycafe-api.fly.dev` porque el verificador de Fly se dirige a la máquina directamente y
`AllowedHosts` rechazaría cualquier otra cosa con 400. **Si no coincide, el despliegue nunca se
pone verde**, por un motivo que no se parece en nada a un problema de filtrado de hosts. Es el
fallo más probable del primer intento.

**5. Crear el primer administrador — a mano, y no hay otra forma hoy.**

Esto es un hueco real, no un paso de configuración: **no existe ninguna vía automatizada para
crear el primer admin en producción.** Merece un comando dedicado; mientras no exista, el
procedimiento es insertar la fila directamente.

Con `psql` contra la base de producción:

```sql
CREATE EXTENSION IF NOT EXISTS pgcrypto;

INSERT INTO admin_users ("Email", "DisplayName", "PasswordHash", "MustChangePassword")
VALUES (
  'admin@glorycafe.com.au',
  'Glory Cafe Admin',
  crypt('UNA-CONTRASEÑA-TEMPORAL', gen_salt('bf', 12)),
  true
);
```

`gen_salt('bf', 12)` produce el mismo formato BCrypt y el mismo work factor que usa la
aplicación. **Está verificado con un test** (`Verify_AcceptsAHashGeneratedByPostgres`), no
supuesto: si una futura versión de BCrypt.Net dejara de aceptar ese formato, la compilación
falla en vez de descubrirse aquí.

`MustChangePassword = true` obliga a rotarla en el primer login, así que la contraseña temporal
que acabas de escribir en una consola deja de servir en cuanto entres.

El catálogo se crea desde el panel una vez dentro.

---

## Desplegar

El workflow `deploy.yml` es **manual a propósito**: Actions → Deploy → *Run workflow*, y hay que
escribir `glorycafe-api` para confirmar. Automatizarlo en cada push a `main` es una edición de
una línea que corresponde al commit que cierre las dos compuertas de arriba.

A mano:

```bash
flyctl deploy --remote-only
```

Lo que ocurre, en orden:

1. Se construye la imagen.
2. **`release_command` aplica las migraciones** con el bundle de EF incrustado, antes de que
   ninguna máquina reciba tráfico. Si falla, el despliegue se aborta y la versión anterior sigue
   sirviendo. **[verificado en local]**
3. Estrategia *blue-green*: la máquina nueva arranca y **tiene que pasar los health checks** antes
   de que el tráfico se mueva. Eso es lo que permite que una imagen sin tzdata no llegue a un
   cliente.

Después, comprobar a mano lo mismo que comprueba el CI:

```bash
curl https://glorycafe-api.fly.dev/health
curl -o /dev/null -w "%{http_code}\n" https://glorycafe-api.fly.dev/api/products
curl -o /dev/null -w "%{http_code}\n" https://glorycafe-api.fly.dev/api/shop/status
```

`/health` en verde y `/api/products` en 500 significa base de datos accesible pero **sin
esquema** — las migraciones no corrieron. **[verificado en local]**

---

## Volver atrás

```bash
flyctl releases            # listar
flyctl deploy --image <imagen-de-la-version-anterior>
```

**El código vuelve atrás; la base de datos no.** Las migraciones ya se aplicaron. Antes de
revertir hay que preguntarse si la versión anterior funciona contra el esquema nuevo. Todas las
migraciones actuales son aditivas o renombrados, así que hoy la respuesta es sí — pero eso deja
de ser cierto en cuanto alguien borre una columna.

Si una migración concreta es el problema, cada una tiene su `Down`. Revertirla es un acto
deliberado y con los datos delante, no un paso de despliegue.

---

## Migraciones

Se aplican **solo** por el paso de release. La aplicación se niega a migrar al arrancar fuera de
desarrollo, precisamente para que una migración mala no se auto-aplique en una máquina que ya
está sirviendo.

Crear una:

```bash
cd glorycafe-api
dotnet ef migrations add NombreDescriptivo \
  --project src/GloryCafe.Infrastructure --startup-project src/GloryCafe.API
```

**Hay que leer lo que genera.** El andamiaje ha estado mal más de una vez en este proyecto, y un
renombrado de columna que EF interprete como borrar-y-crear pierde los datos en silencio.

El CI comprueba `has-pending-model-changes`, así que un cambio de modelo sin su migración no
llega a `main`.

---

## Los logs

`flyctl logs` para lo que está pasando ahora. Fuera de desarrollo salen en JSON, así que se
pueden filtrar por campo: `StatusCode`, `Path`, `TraceId`, `Elapsed`.

Cada respuesta HTTP lleva `X-Trace-Id`. Si un cliente reporta un problema y puede dar ese
identificador, aparece en el log y en el evento de Sentry.

**Lo que no vas a encontrar en los logs, y es intencionado:** el token público de un pedido, el
token de acceso de SignalR, y las direcciones de email completas. Están redactados.

**Tampoco vas a encontrar el `OrderId` de un pedido que salió bien.** La línea de petición
registra `Path`, `TraceId`, `QueryString`, método, estado y duración — no el identificador del
pedido. El `OrderId` solo aparece cuando algo falla *después* de crearlo: el email de
confirmación o la notificación por SignalR. Para seguir un pedido concreto, el camino es el
`X-Trace-Id` de su petición o la base de datos.

---

## Si está caído a las 6am

En este orden.

**1. ¿Está viva?**

```bash
curl -s -o /dev/null -w "%{http_code}\n" https://glorycafe-api.fly.dev/health
```

- **Sin respuesta** → `flyctl status`. Si no hay máquinas corriendo, `flyctl machine start`.
- **503** → la aplicación está viva pero se declara enferma. Sigue al punto 2.
- **200** → la API está bien; el problema es el frontend o la red. Comprueba Cloudflare Pages.

**2. ¿Qué comprobación falla?** `flyctl logs` y busca `business-timezone` o `database`.

- **`database`** → mira el panel de Neon. Si la base está bien, es la cadena de conexión o la red.
- **`business-timezone`** → la imagen se desplegó sin tzdata. Volver atrás inmediatamente: en ese
  estado el menú se ve pero **ningún pedido funciona**.

**3. ¿Empezó con un despliegue?** `flyctl releases`. Si la hora coincide, volver atrás primero y
diagnosticar después.

**4. Mientras tanto, el negocio sigue.** El piloto es pedido anticipado con pago en mostrador,
así que la cafetería nunca depende de esto para vender: caerse significa volver a la fila normal.
Avísale al dueño con esa frase, no con un error técnico.

---

## Rotar credenciales

Cualquier secreto: cambiarlo en el proveedor, luego `flyctl secrets set`, que reinicia la
aplicación.

La contraseña del admin es distinta, y aquí es fácil equivocarse: **`AdminSeed__Password` no
tiene ningún efecto en producción.** El sembrador solo corre en Development, así que borrar la
fila y reiniciar **no** vuelve a crear el admin — deja el panel inaccesible.

Para una contraseña nueva, se rota desde el propio panel. **Si nadie puede entrar**, el único
camino es el mismo del punto 5 de la preparación: actualizar el hash con `psql`.

```sql
UPDATE admin_users
SET "PasswordHash" = crypt('UNA-CONTRASEÑA-TEMPORAL', gen_salt('bf', 12)),
    "MustChangePassword" = true
WHERE "Email" = 'admin@glorycafe.com.au';
```

`MustChangePassword = true` obliga a cambiarla en el siguiente login.
