Actúa como auditor técnico de Glory Cafe.

Lee AGENTS.md, CLAUDE.md y la documentación relevante.

No modifiques código de producción.

Objetivo:
Verificar el estado actual reproducible del proyecto y crear
docs/CURRENT-STATE.md.

Comprueba:

1. git status, rama actual y últimos commits;
2. estructura del repositorio;
3. versiones de .NET, Node, npm y PostgreSQL;
4. restauración y build del backend;
5. pruebas existentes del backend;
6. lint y build del frontend;
7. configuración necesaria para ejecutar ambos proyectos;
8. migraciones y estado esperado de la base de datos;
9. funcionalidades documentadas que no puedan verificarse;
10. riesgos de seguridad o despliegue visibles.

Clasifica cada resultado como:

- Working
- Failing
- Not verified
- Risk

No arregles errores todavía.
No instales dependencias nuevas.
No ejecutes operaciones destructivas.
No apliques migraciones sin autorización.

Al final crea docs/CURRENT-STATE.md y recomienda una sola siguiente tarea.