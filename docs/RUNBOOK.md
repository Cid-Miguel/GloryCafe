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

Cuatro cosas, y ninguna toca la base de datos — el esquema todavía no existe.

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
  Cors__AllowedOrigins__0="https://<el-frontend>.pages.dev" \
  Cors__AllowedOrigins__1="https://<el-frontend>.pages.dev"
```

`Jwt__SigningKey` debe medir 32 caracteres o más; la aplicación se niega a arrancar si no.

**El origen va repetido a propósito, y omitirlo deja un agujero.** Una variable de entorno
sobrescribe el elemento del array *en ese índice*; no reemplaza el array. `appsettings.json` trae
dos orígenes de desarrollo, así que fijar solo el índice 0 deja vivo el 1:

```
$ Cors__AllowedOrigins__0=https://glorycafe.pages.dev  (con appsettings.json cargado)
Orígenes que la API aceptaría (2):
  - https://glorycafe.pages.dev
  - https://localhost:5173      <-- sigue ahí
```

**[verificado en local]**, con el mismo orden de proveedores que usa `Program.cs`. Pisar los dos
índices con el mismo valor es la forma más corta de dejar la lista en un solo origen real.

**`AdminSeed__Password` no aparece en esa lista a propósito: en producción no hace nada.**
El sembrador corre **solo en Development** (es la otra mitad de la corrección S5: un admin
sembrado no puede resucitar solo después de que alguien lo borre). Así que una base de producción
recién migrada tiene esquema y **ningún administrador y ningún catálogo**. Se crea después de
desplegar; ver § Crear el primer administrador.

**3. Preparar S3 — se configura aquí y solo se cierra después de desplegar.**

`ForwardedHeaders` no confía en ningún proxy, así que detrás del de Fly cada petición comparte
una sola partición de rate limit: **el login queda a 5/min para todo internet**.

```bash
flyctl secrets set \
  ForwardedHeaders__KnownNetworks__0="<rango real del front-end de Fly>"
```

**Configurarlo no es cerrarlo.** Las dos pruebas que lo cierran necesitan la aplicación
corriendo detrás del proxy de Fly, así que van después del despliegue:

- Mandar una petición con `X-Forwarded-For` falsificado desde fuera del proxy y comprobar que
  **no** se toma como IP del cliente.
- Fallar el login 5 veces desde una red y comprobar que desde otra red distinta todavía se puede
  entrar.

**4. Confirmar la cabecera `Host` del health check.** `fly.toml` envía
`Host: glorycafe-api.fly.dev` porque el verificador de Fly se dirige a la máquina directamente y
`AllowedHosts` rechazaría cualquier otra cosa con 400. **Si no coincide, el despliegue nunca se
pone verde**, por un motivo que no se parece en nada a un problema de filtrado de hosts. Es el
fallo más probable del primer intento.


**Todavía no hay administrador, y no puede haberlo:** las migraciones corren durante el
despliegue, así que la tabla `admin_users` aún no existe. Ese paso va después, y está al
final de la sección siguiente.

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

### Crear el primer administrador

Ahora sí: el esquema existe y la aplicación responde.

La imagen trae un comando para esto. Se ejecuta como una máquina de un solo uso —el mismo
mecanismo que usa `release_command`— así que no hace falta shell ni acceso a `psql`:

```bash
flyctl machine run . --command "dotnet GloryCafe.API.dll create-admin owner@glorycafe.com.au 'Glory Cafe Owner'"
```

Imprime una contraseña temporal **una sola vez**. No se acepta como argumento a propósito: una
contraseña en la línea de comandos sobrevive en el historial del shell, en la lista de procesos y
en lo que la plataforma registre del comando que ejecutó. Generándola no hay nada que filtrar
antes de que exista, y `MustChangePassword` la deja inservible en cuanto entres.

**Vas a ver una línea `Error: libgssapi_krb5.so.2` antes de la contraseña.** Es inofensiva: el
driver de PostgreSQL busca Kerberos y la imagen no lo trae. Va a **stderr**, así que
`2>/dev/null` deja la salida limpia si molesta.

Códigos de salida, para automatizar sin adivinar: **0** creado, **1** ya existe o no existe,
**2** uso incorrecto.

**En local hay que darle la cadena de conexión a mano, y no es obvio.** El comando es lo primero
que hace `Program.cs`, **antes** de que se construya la configuración — por eso puede tocar la
base sin arrancar la aplicación entera. La consecuencia es que **no ve los User Secrets**: solo
lee la variable de entorno. En Fly está puesta por `flyctl secrets` y no se nota; ensayando esto en una
máquina de desarrollo, falla con "ConnectionStrings__DefaultConnection is not set" y el motivo no
se parece a su causa.

```powershell
$cs = (dotnet user-secrets list | Select-String '^ConnectionStrings:DefaultConnection = ').Line -replace '^ConnectionStrings:DefaultConnection = ',''
$env:ConnectionStrings__DefaultConnection = $cs
dotnet run reset-admin-password admin@glorycafe.local
```

Sacar el valor así evita que la cadena quede en el historial del shell. **[verificado en local]**
— el 2026-08-26, estrellándose primero contra ese mismo error.

**Último recurso, si `flyctl machine run` no funciona.** Ese mecanismo no se ha probado contra
Fly real —solo contra la imagen en local— así que conviene tener una salida. Con `psql` directo:

```sql
CREATE EXTENSION IF NOT EXISTS pgcrypto;

INSERT INTO admin_users ("Email", "DisplayName", "PasswordHash", "MustChangePassword")
VALUES ('owner@glorycafe.com.au', 'Glory Cafe Owner',
        crypt('UNA-CONTRASEÑA-TEMPORAL', gen_salt('bf', 12)), true);
```

`gen_salt('bf', 12)` produce el mismo formato y work factor que la aplicación, y eso **está
cubierto por un test** (`Verify_AcceptsAHashGeneratedByPostgres`): si una versión futura de
BCrypt.Net dejara de aceptarlo, rompe la compilación en vez de descubrirse aquí. La contraseña sí
queda en el historial de la consola, que es justo lo que el comando evita — por eso es el
segundo camino y no el primero.

El catálogo se crea desde el panel una vez dentro.

---

## Desplegar el frontend

La API en Fly no sirve ninguna página. Lo que abre el cliente es un build estático de Vite en
Cloudflare Pages, y es **un segundo despliegue con sus propias trampas** — ninguna de ellas
compartida con el de la API.

Parece circular (el frontend necesita la URL de la API, y la API necesita el origen del frontend
para el CORS), pero los dos nombres los eliges tú al crear cada proyecto, así que se saben antes
de empezar.

### 1. Crear el proyecto en Pages

Cloudflare → Workers & Pages → Create → Pages → conectar el repositorio.

| Ajuste | Valor |
|---|---|
| Production branch | `main` |
| Root directory | `glorycafe-frontend` |
| Build command | `npm run build` |
| Build output directory | `dist` |

Y dos variables **de build**:

| Variable | Valor |
|---|---|
| `VITE_API_BASE_URL` | `https://glorycafe-api.fly.dev` |
| `NODE_VERSION` | `22.22.2` |

`NODE_VERSION` está porque `package.json` declara un rango en `engines` que la versión elegida por
Pages no tiene por qué cumplir. Fijarla evita descubrir un build roto por una versión de Node que
nadie escogió. **El valor sale de `engines`, no de aquí** — si ese rango cambia, este número lo
sigue.

### 2. `VITE_API_BASE_URL` se hornea en el build; no se lee al arrancar

Es la diferencia que más confunde viniendo de `flyctl secrets`, que sí son de runtime. Vite
sustituye la variable **al construir**, y lo que se sube al CDN es el literal ya incrustado:

```
$ VITE_API_BASE_URL=https://glorycafe-api.fly.dev npm run build
$ grep -o 'baseURL:`[^`]*`' dist/assets/index-*.js
baseURL:`https://glorycafe-api.fly.dev`
```

**[verificado en local]** — y aparece en los dos bundles, porque el panel de administración lleva
además la URL del hub de SignalR.

Dos consecuencias:

- **Cambiar la URL de la API obliga a reconstruir y redesplegar el frontend.** No hay ajuste que
  tocar en caliente, ni variable de entorno que valga en el navegador.
- **Nada secreto cabe en una variable `VITE_`.** Termina en un archivo público. Ahí solo van
  cosas que ya lo son, como la URL de la API.

### 3. Sin barra final, y el fallo no se parece a su causa

`useOrderNotifications.ts` compone el hub concatenando: `` `${VITE_API_BASE_URL}/hubs/orders` ``.
Con barra final eso queda `//hubs/orders`, también horneado:

```
sin barra  → `https://glorycafe-api.fly.dev/hubs/orders`
con barra  → `https://glorycafe-api.fly.dev//hubs/orders`
```

Lo desagradable es que **axios sí normaliza la barra y SignalR no** — comprobados los dos con la
misma URL base: **[verificado en local]**

```
"https://glorycafe-api.fly.dev"   -> https://glorycafe-api.fly.dev/api/products
"https://glorycafe-api.fly.dev/"  -> https://glorycafe-api.fly.dev/api/products
```

Así que con una barra de más el menú, el carrito y el checkout funcionan perfectamente, y lo
único que falla en silencio es que **al barista dejan de aparecerle los pedidos nuevos en vivo**
— el fallo más caro del sistema, disfrazado de nada.

### 4. El fallback de SPA: no hay que configurarlo, hay que no romperlo

React Router navega con `history.pushState`, así que `/shop`, `/order/<token>` y `/admin/*` solo
existen dentro del navegador: no hay ningún archivo con ese nombre. Refrescar con F5 o abrir un
enlace compartido le pide al CDN un archivo que nunca se construyó.

**Pages ya lo resuelve solo, y la condición es la que importa:**

> "If your project does not include a top-level `404.html` file, Pages assumes that you are
> deploying a single-page application."
> — [Serving Pages](https://developers.cloudflare.com/pages/configuration/serving-pages/)

Así que no hace falta ningún `_redirects`. **Lo que hace falta es que nadie añada un `404.html`
a `glorycafe-frontend/public/`**: el día que aparezca, Pages deja de tratar el sitio como SPA y
`/order/<token>` vuelve a dar 404 al refrescarse — que es exactamente lo que C10 existe para
arreglar, roto un nivel por encima del servidor, y sin ningún error que lo delate.

**Y no "por si acaso" tampoco.** Un `_redirects` con `/* /index.html 200` **rompe el sitio
entero**, porque en Pages las reglas ganan a los archivos:

> "Redirects are always followed, regardless of whether or not an asset matches the incoming
> request." — [Redirects](https://developers.cloudflare.com/pages/configuration/redirects/)

El catch-all se traga también `/assets/index-*.js` y `/assets/index-*.css`, que llegan al
navegador como `text/html`. Síntoma: página en blanco.

> Este apartado empezó siendo justo ese archivo, con un comentario que explicaba por qué era
> seguro. Lo encontró la revisión, y la documentación de Cloudflare dice lo contrario en las dos
> mitades. Queda anotado porque el modo de falla —desplegar "protección" que rompe el
> despliegue— es más caro que el que pretendía evitar.

### 5. Abrir el CORS hacia el origen de Pages

Una vez conocido el subdominio de Pages, en el lado de la API — **los dos índices**, por el motivo
explicado en § "Antes del primer despliegue":

```bash
flyctl secrets set \
  Cors__AllowedOrigins__0="https://<proyecto>.pages.dev" \
  Cors__AllowedOrigins__1="https://<proyecto>.pages.dev"
```

La política usa `AllowCredentials()`, y eso **prohíbe comodines**: la comparación es de cadena
exacta, con esquema y sin barra final. `https://glorycafe.pages.dev/` no coincide con
`https://glorycafe.pages.dev`.

**La trampa son los despliegues de vista previa.** Pages publica cada rama y cada commit en un
subdominio propio (`<hash>.<proyecto>.pages.dev`). Ninguno está en la lista, así que en una vista
previa **todas las llamadas fallan por CORS** — y el navegador lo reporta como error de red, que
se parece muchísimo a que la API esté caída. Para enseñarle el sitio a alguien, usa siempre la URL
de producción.

### 6. Comprobar desde el móvil, en este orden

El último paso es el que prueba el sistema entero. Los anteriores están para que, si falla, ya
sepas en qué capa.

1. Abrir la raíz. Si carga, Pages y el build están bien.
2. Ver el menú con fotos. Si el texto sale y las imágenes no, el problema es
   `Storage__PublicBaseUrl`, no Pages.
3. Ir a `/shop` y **refrescar**. Si da 404, es el paso 4 de arriba.
4. Hacer un pedido de verdad.
5. En la confirmación, **refrescar** y luego **mandarse el enlace por WhatsApp y abrirlo**. Si el
   número de pedido sigue ahí las dos veces, funcionan a la vez el fallback de SPA, el CORS, el
   token público y la API.

### 7. Lo que no va a funcionar todavía, y conviene saberlo antes de enseñarlo

Ninguna de estas cuatro es un fallo: es lo que hay configurado hoy.

- **Nadie recibe email de confirmación.** `Email:Provider` es `log` hasta que haya dominio y
  Resend. La página de confirmación sí funciona, por su token.
- **S3 sigue abierto**, así que el límite de login son 5 intentos por minuto **para todo el
  tráfico junto**. Dos personas probando a la vez pueden bloquearse entre sí.
- **Las imágenes salen por `r2.dev`**, que Cloudflare limita por tasa y desaconseja para
  producción. Para una demo va bien; para el negocio hace falta el dominio propio.
- **El sitio es públicamente alcanzable y los pedidos son reales**: caen en la base de datos y en
  el tablero del barista. Enseñárselo a alguien está bien; anunciar la URL, todavía no.

---

## Volver atrás

```bash
flyctl releases            # listar
flyctl deploy --image <imagen-de-la-version-anterior>
```

**El código vuelve atrás; la base de datos no.** Las migraciones ya se aplicaron, así que la
pregunta antes de revertir es si la versión anterior funciona contra el esquema **nuevo**.

Hoy la respuesta es **no** para cualquier reversión que cruce
`RenameProductImageUrlToStorageKey`: esa migración renombró `ImageUrl` a `ImageStorageKey`, y un
binario anterior consultaría una columna que ya no existe — 500 en cada producto. Un renombrado
rompe hacia atrás igual que un borrado; solo lo parece menos.

Como nada se ha desplegado todavía, no hay ninguna pareja de versiones desplegadas que cruce esa
migración. En cuanto la haya, revertir más allá de ella exige revertir también el esquema.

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
- **200** → la API está bien; el problema es el frontend o la red. Mira Cloudflare Pages, y en
  concreto las dos cosas que fallan sin dar la cara: un origen de Pages que ya no coincide con
  `Cors__AllowedOrigins__0` — el navegador lo reporta como error de red, no como CORS — y un
  frontend construido contra una URL de API vieja, que solo se arregla reconstruyendo porque va
  horneada en el bundle. Ver § Desplegar el frontend.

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

**Antes de dar por perdida una contraseña, mira si la cuenta está bloqueada.** Tras 10 fallos
seguidos el acceso se cierra 15 minutos, y en ese estado **la contraseña correcta tampoco entra**.
La pantalla lo dice y da los minutos que faltan; si no la has visto, en los logs está la línea:

```bash
flyctl logs | grep "locked until"
```

**Hay dos frenos distintos y es fácil confundirlos** — medido contra la aplicación corriendo, no
deducido:

| Qué pasa | Respuesta | Qué significa |
|---|---|---|
| 6.º intento dentro del mismo minuto | **429** | El limitador de tasa, 5/min **por IP**. Se despeja solo en un minuto y **no toca el contador de la cuenta**: la petición no llega al handler. |
| 10.º fallo acumulado en la cuenta | **423** | El bloqueo de cuenta, 15 minutos. La contraseña correcta tampoco entra. |

**Desde una sola IP se ve el 429 mucho antes que el 423.** Alcanzar diez fallos exige más de dos
minutos, porque el limitador corta a los cinco por minuto. Eso es deliberado: el limitador frena
la ráfaga y el bloqueo frena la tanda lenta y distribuida, que es la que el limitador no ve.
Consecuencia práctica: **un dueño tecleando mal a las 5am casi siempre encontrará el 429**, que se
despeja solo — el bloqueo largo hay que buscarlo a propósito.

Los dos números del bloqueo se ajustan con `Auth__Login__MaxFailedAttempts` y
`Auth__Login__LockoutMinutes`; los del limitador, con `RateLimiting__LoginPerMinute`.

Para una contraseña nueva, se rota desde el propio panel. **Si nadie puede entrar**, el mismo
comando de § Crear el primer administrador tiene un segundo verbo:

```bash
flyctl machine run . --command "dotnet GloryCafe.API.dll reset-admin-password owner@glorycafe.com.au"
```

Emite una contraseña temporal nueva y vuelve a exigir rotación en el siguiente login. Sale con
**1** si esa dirección no existe, en vez de crear una cuenta silenciosamente.

Corriéndolo en una máquina de desarrollo hace falta la variable de entorno de § Crear el primer
administrador: este comando comparte el mecanismo, y por tanto la trampa.
