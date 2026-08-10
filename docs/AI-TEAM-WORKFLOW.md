# AI Team Workflow — Glory Cafe

## La regla

> Un agente implementa. El otro revisa. El repositorio es la fuente de verdad compartida.

Dos agentes no editan el mismo árbol de trabajo a la vez.

## El ciclo

1. **Definir la tarea** y sus criterios de aceptación. Un sub-bloque que quepa en una revisión.
2. **Implementar.** Un solo agente. Sin ampliar el alcance, sin arreglar cosas no relacionadas.
3. **Verificar.** Build, tests, y lo que corresponda ejecutar de verdad (ver abajo).
4. **Escribir el resumen para el revisor** antes de commitear, no después.
5. **Revisar.** El agente que no implementó. Hallazgos ordenados por severidad.
6. **Corregir** lo confirmado, o argumentar por qué no. Nunca descartar en silencio.
7. **Repetir 4–6** hasta que el revisor dé el visto bueno.
8. **Commitear.** Lo hace el dueño del proyecto.

Los roles pueden intercambiarse entre tareas.

## Lo que esta fase enseñó y conviene no reaprender

Seis cosas costaron caro. Están aquí porque ninguna es evidente.

**Un defecto de despliegue no se cierra leyendo código ni pasando tests. Se cierra ejecutando el
artefacto.** Tres defectos de la Fase 2 pasaron una suite entera en verde y solo aparecieron al
correr el contenedor: la imagen sin tzdata (la app arrancaba sana y todo pedido fallaba), un
`null` que impedía arrancar con R2, y `release_command` reemplazando `CMD` y no `ENTRYPOINT`.
Ninguna máquina de desarrollo puede reproducirlos.

**Un test que no falla sin su arreglo no prueba nada.** Ha pasado tres veces en este proyecto:
un test que tomaba una rama distinta de la que decía, otro que comparaba dos suposiciones, otro
que medía el mismo caso trivial dos veces. Antes de dar un test por bueno, quítale el arreglo y
comprueba que se pone rojo por el motivo correcto.

**Los archivos nuevos no aparecen en `git diff`.** Tres veces estuvo a punto de irse un commit
sin la pieza principal: `global.json`, la carpeta de tests de seguridad, los documentos de
observabilidad. Revisar `git status --short` antes de cada commit, no `git diff`.

**Los comentarios que justifican algo son donde se esconden los errores.** Varias veces el
comentario afirmaba exactamente lo que el código no hacía. Si un comentario explica por qué algo
es correcto, esa es la línea que hay que verificar primero.

**`CURRENT-STATE.md` se actualiza en el mismo cambio que lo desactualiza.** Se quedó obsoleto
tres veces en un día, siempre igual: se escribe una vez y el trabajo sigue. Como es el archivo que
responde "qué sigue", desfasado manda al siguiente agente a rehacer algo ya terminado.

**Arreglar la línea señalada no agota la clase de defecto.** Una revisión encuentra una
instancia; el resto sigue ahí, en archivos que nadie abrió porque nadie los señaló. La
documentación de este proyecto necesitó cuatro rondas de a un hallazgo antes de que un barrido
sobre *todos* los archivos encontrara veintidós de golpe.

Corolario que costó su propia ronda: **un barrido verifica el estado en que se ejecuta.** Si
corre antes de tus cambios, no los cubre — y las referencias que rompes al arreglar algo son
justo las que nadie va a buscar.

## Roles

**Arquitecto** — antes de implementar, cuando el requisito o la arquitectura no están claros.
No edita. Define comportamiento esperado, criterios de aceptación, capas afectadas, riesgos, y
solo las decisiones que realmente bloquean.

**Implementador** — inspecciona el código actual y `git status` antes de tocar nada, expone el
plan, implementa la tarea acordada, ejecuta la verificación y reporta lo que cambió. No commitea.

**Revisor** — normalmente el agente que no implementó. Busca errores funcionales, regresiones,
criterios incumplidos, validación ausente, problemas de concurrencia, contratos rotos entre
backend y frontend, tests débiles y cambios fuera de alcance.

Cada hallazgo lleva **evidencia, escenario de fallo, archivo afectado y el arreglo más pequeño**,
ordenados: Crítico, Alto, Medio, Bajo. Si no hay hallazgos, decir qué se verificó.

**Revisor de seguridad** — obligatorio para autenticación, autorización, pagos, subidas de
archivos, datos personales, despliegue y cambios de dependencias. Evalúa además sesiones y
secretos, XSS/CSRF/inyección/SSRF, manipulación de precios o de estado, firmas de webhook,
reproducción e idempotencia, y configuración de producción. Cada hallazgo con su mitigación y
cómo verificarla.

## Honestidad en los informes

- No declarar éxito de una comprobación que no se ejecutó o que falló.
- Separar lo verificado de lo supuesto, siempre.
- Si algo quedó sin verificar, decir **qué** y **por qué**, no omitirlo.

Esto no es cortesía: la mitad de los defectos graves de este proyecto se encontraron porque
alguien dijo "esto no lo probé" en vez de dejarlo pasar.

## Subagentes

Útiles para lectura o análisis independiente: localizar dónde se calcula algo, revisar backend y
frontend por separado, analizar logs largos, evaluar el impacto de una migración.

No usarlos para editar los mismos archivos, para compensar una tarea mal definida, para producir
varias implementaciones completas que compitan, ni para decisiones de producto sin resolver.

## Git

Un solo árbol de trabajo. Worktrees solo si dos tareas son genuinamente independientes: cada uno
con su rama, una tarea clara, un agente, y sin archivos solapados.

Las ramas de trabajo se publican pronto. Doce commits vivieron en un solo disco más tiempo del
razonable.
