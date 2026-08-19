# Task: GC-008 · Primer despliegue y cierre de S3

**Status:** Bloqueada — necesita una cuenta de Fly con la app creada. El `FLY_API_TOKEN` solo
hace falta para desplegar por `deploy.yml`; a mano basta con `flyctl auth login`. **No la bloquea
el dominio.**

Sustituye a GC-007, archivada: todo su contenido salvo esto se entregó en la Fase 1
(el historial de git la conserva). Lo único que quedó vivo de ella es esta tarea.

**`GC-007 · <id>` sigue siendo el esquema de identificadores de hallazgo** en los comentarios
del código (`GC-007 · S1`, `· C10`, …), y ahí no se renombra: marca por qué existe cada pieza y
apunta a la numeración de la auditoría original, no a un archivo de tarea.

## Business problem

El proyecto está listo para desplegarse y nunca se ha desplegado. Varias cosas solo pueden
verificarse contra la plataforma real, y entre ellas S3 es el único hallazgo abierto que
**bloquea el despliegue**. S2 y S4 siguen abiertos y no lo bloquean; ver `CURRENT-STATE.md` §8.

**No hace falta dominio.** `glorycafe-api.fly.dev` y `<proyecto>.pages.dev` son gratuitos y
suficientes para todo lo de aquí. Lo que el dominio desbloquea —Resend, imágenes fuera de
`r2.dev`, `AllowedHosts` real, SEO— está fuera de alcance más abajo.

## Goal

El sistema completo en vivo: la API en Fly con los tres endpoints de humo en 200, el frontend en
Cloudflare Pages hablando con ella, y S3 **cerrado con evidencia**, no solo configurado.

## Scope

Seguir `docs/RUNBOOK.md` § "Antes del primer despliegue" y § "Desplegar", que es el
procedimiento completo. En resumen:

1. Crear la app, la base en Neon (Sídney — la región no se puede cambiar después, D-002b)
   y los secretos.
2. Desplegar. Confirmar que la cabecera `Host` del health check satisface `AllowedHosts`
   — es el fallo más probable del primer intento y está anotado en `fly.toml`.
3. Crear el primer administrador con `create-admin` (RUNBOOK § "Crear el primer administrador").
   `flyctl machine run` nunca se ha probado contra Fly real; si falla, el RUNBOOK tiene el
   último recurso con `psql`.
4. **Cerrar S3**: poblar `ForwardedHeaders__KnownNetworks` con el rango real del front-end
   de Fly, y verificar con las dos pruebas de abajo.
5. Desplegar el frontend en Cloudflare Pages y abrir el CORS hacia su origen
   (RUNBOOK § "Desplegar el frontend"). Es un segundo despliegue con trampas propias: la URL de
   la API va horneada en el bundle, y el fallback de SPA de Pages depende de que no exista un
   `404.html` de nivel superior.

## Out of scope

Dominio propio, Resend, SEO (bloqueados por el trámite del dominio). Stripe (D-001).
Convertir `deploy.yml` a push-a-main — eso corresponde al commit que cierre esta tarea.

## Acceptance criteria

- `/health`, `/api/products` y `/api/shop/status` responden 200 en la URL pública.
- El primer admin puede entrar y el primer login exige rotación.
- **S3 cerrado con dos pruebas contra el despliegue real:**
  - un `X-Forwarded-For: 1.2.3.4` falsificado desde fuera del proxy **no** cambia la
    partición del rate limiter;
  - fallar el login 5 veces desde una red no bloquea el login desde otra red distinta.
- Los eventos de error llegan a Sentry etiquetados `Production`.
- **El frontend sirve el flujo entero desde un teléfono**, y en particular: un enlace directo a
  `/shop` carga tras un refresco (el fallback de SPA funciona en Pages, hoy no verificado), un
  pedido llega hasta la confirmación, y **el enlace `/order/<token>` compartido a otro dispositivo
  muestra el número de pedido**. Ese último paso ejercita a la vez el fallback, el CORS, el token
  público y la API.
- Al barista le aparecen los pedidos nuevos en vivo. Si no, sospechar antes que nada de una barra
  final en `VITE_API_BASE_URL`: rompe SignalR y **solo** SignalR.

## Security and data

S3 abierto significa que todo el tráfico comparte una partición de rate limit: el login queda
a 5/min para todo internet. No anunciar la URL hasta que las dos pruebas pasen.

**No aplicar la receta de internet** (`KnownProxies.Clear()` a secas): hace que el middleware
confíe en la cabecera venga de donde venga, que es lo contrario de lo que S3 pretende arreglar.
El razonamiento completo está en el comentario del bloque `ForwardedHeadersOptions` de
`Program.cs`.

## Verification

```bash
curl https://glorycafe-api.fly.dev/health
curl -o /dev/null -w "%{http_code}\n" https://glorycafe-api.fly.dev/api/products
curl -H "X-Forwarded-For: 1.2.3.4" https://glorycafe-api.fly.dev/api/products -v
# y las dos pruebas de rate limiting del criterio de aceptación
```

## Review notes

- El RUNBOOK entero está marcado "no ejecutado todavía"; esta tarea es la que lo estrena.
  Corregirlo con lo que realmente pase es parte del entregable.
- Riesgo conocido: la cabecera `Host` del health check es una suposición razonada.
- Al cerrar esta tarea: actualizar `CURRENT-STATE.md` (§9 compuertas) **en el mismo commit**.
