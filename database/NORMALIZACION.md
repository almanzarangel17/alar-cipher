# Normalizacion del modelo

El esquema esta llevado a **tercera forma normal (3FN)**. Las relaciones de muchos-a-muchos y las firmas hibridas tambien quedan en una forma compatible con BCNF para las dependencias declaradas.

## Primera forma normal (1FN)

- Cada columna contiene un valor atomico.
- No hay listas de roles, usuarios, dispositivos, funciones o firmas dentro de una columna.
- Las colecciones se representan con tablas de detalle: `UserRoles`, `CustomerUsers`, `PlanFeatures`, `LicenseAssignments` y `LicenseSignatures`.

`PayloadJson` y `DetailsJson` no son la fuente maestra de atributos relacionales: son instantaneos firmados o evidencia de auditoria. Los datos consultables y sujetos a integridad referencial permanecen en columnas y tablas normalizadas.

## Segunda forma normal (2FN)

- Todas las tablas tienen una clave primaria.
- En claves compuestas, cada atributo depende de la clave completa. Por ejemplo, `PlanFeatures.LimitValue` depende del par plan-funcion, no solo del plan ni solo de la funcion.
- Los datos propios de usuario, rol, producto y cliente se guardan una sola vez en sus tablas maestras.

## Tercera forma normal (3FN)

- No se duplican nombre del cliente, correo del usuario, nombre del producto o algoritmo dentro de `Licenses`.
- `Licenses` referencia `Customer`, `LicensePlan` y `User` mediante llaves foraneas.
- El producto se obtiene a traves del plan; no se repite `ProductId` en `Licenses`, evitando una dependencia transitiva y posibles inconsistencias.
- La familia criptografica pertenece al algoritmo; la licencia solo conserva firmas asociadas a claves, y cada clave referencia su algoritmo.
- Los roles se separan de usuarios y se asignan mediante la tabla puente `UserRoles`.

## Integridad y seguridad

- `UNIQUE`: correo, numero de licencia, codigos de catalogo, huellas/token hashes.
- `FOREIGN KEY`: evita asignaciones, activaciones o firmas huerfanas.
- `CHECK`: limita estados, fechas, cantidades y JSON valido.
- Indices filtrados: impiden dos asignaciones o activaciones activas equivalentes.
- `ROWVERSION`: evita perder cambios concurrentes en usuarios y licencias.
- Fechas en UTC con `DATETIME2`.

## Datos que no deben almacenarse

- Contrasenas en texto plano.
- Refresh tokens, tokens de recuperacion o activacion sin hash.
- Claves privadas postcuanticas o clasicas dentro de SQL Server.
- URL de redireccion libre proporcionada por el usuario.

