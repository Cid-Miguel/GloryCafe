Actúa como mantenedor de documentación de Glory Cafe.

Lee AGENTS.md y docs/CURRENT-STATE.md.

Objetivo:
Alinear la documentación operativa con la estructura y versiones reales
del repositorio.

Estado verificado:
- Backend: glorycafe-api/
- Frontend: glorycafe-frontend/
- La auditoría detectó referencias antiguas a GloryCafeAPI/ y glory-cafe-web/.

Antes de editar:
1. Busca todas las referencias a las rutas antiguas.
2. Clasifica cada documento como operativo actual o histórico.
3. Presenta una lista de los archivos que propones modificar.

Modifica únicamente documentación.

Reglas:
- Corrige AGENTS.md y documentación operativa.
- No reescribas documentos históricos salvo que necesiten una nota clara.
- Verifica la versión real de .NET desde los archivos del repositorio.
- No modifiques código, dependencias, migraciones ni configuración sensible.
- Revisa git diff al terminar.

Entrega:
- archivos modificados;
- referencias corregidas;
- referencias históricas conservadas;
- verificaciones realizadas.