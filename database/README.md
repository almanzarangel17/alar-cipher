# Base de datos del Sistema de Licencias

## Ubicacion

La definicion versionada de la base de datos esta en:

`SISTEMA_LICENCIAS/database/sqlserver/`

La base se llama `PostQuantumLicensing` y esta disenada para **SQL Server 2022 / Azure SQL / AWS RDS for SQL Server**. En SQL Server la base no es un archivo que deba copiarse dentro del proyecto: los datos viven en la instancia del servidor. Este directorio contiene los scripts reproducibles que crean su estructura.

En este equipo ya fue desplegada y verificada en la instancia local:

- Servidor: `.\SQLEXPRESS`
- Base de datos: `PostQuantumLicensing`
- Autenticacion local: Windows integrada

Cadena de conexion para desarrollo con .NET/Entity Framework:

```text
Server=.\SQLEXPRESS;Database=PostQuantumLicensing;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True
```

En la aplicacion esa cadena esta separada en:

```text
SISTEMA_LICENCIAS/web/connectionstring.json
```

Para entregar el proyecto en ZIP, la otra persona solo debe editar ese archivo y cambiar el valor de `ConnectionStrings:LicensingDatabase`. Hay una plantilla adicional en `web/connectionstring.example.json`.

## Orden de ejecucion

1. `001_create_database.sql`
2. `002_normalized_schema.sql`
3. `003_seed_catalogs.sql`
4. `004_add_username.sql` (solo para una base creada antes de incorporar el portal web)
5. `005_license_redirect.sql` (agrega destino editable por licencia)

Ejemplo con `sqlcmd`:

```powershell
sqlcmd -S localhost -E -i .\sqlserver\001_create_database.sql
sqlcmd -S localhost -E -i .\sqlserver\002_normalized_schema.sql
sqlcmd -S localhost -E -i .\sqlserver\003_seed_catalogs.sql
sqlcmd -S localhost -E -i .\sqlserver\004_add_username.sql
sqlcmd -S localhost -E -i .\sqlserver\005_license_redirect.sql
```

Para AWS RDS se reemplaza `localhost` por el endpoint y se usan `-U usuario -P contrasena`. La contrasena debe estar en un gestor de secretos o variable de entorno, nunca dentro del repositorio.

## Inicio de sesion

Las tablas principales del apartado de inicio de sesion son:

- `auth.Users`: identidad, correo normalizado, hash de contrasena y bloqueo.
- `auth.Roles` y `auth.UserRoles`: permisos sin columnas repetidas por usuario.
- `auth.Sessions`: sesiones y refresh tokens almacenados como hash.
- `auth.PasswordResetTokens`: recuperacion de cuenta con tokens de un solo uso.
- `auth.LoginAttempts`: intentos correctos e incorrectos para bloqueo y auditoria.

Reglas obligatorias en la aplicacion:

- Normalizar el correo (`Trim` + minusculas) antes de insertar o consultar.
- Hashear contrasenas con Argon2id o bcrypt; nunca guardar la contrasena original.
- Generar refresh/reset/activation tokens con un CSPRNG y guardar solo SHA-256 del token.
- Rotar el refresh token al renovarlo y revocar la sesion anterior.
- Aplicar limite de intentos y bloqueo temporal.
- Guardar las claves privadas de firma en AWS KMS/Secrets Manager o un HSM. `SigningKeys` solo conserva la referencia segura y la clave publica.

## Cobertura del reto

- Generacion y vigencia: `Licenses`, `LicensePlans`, `Features`, `PlanFeatures`.
- Licencia asignada a un usuario: `LicenseAssignments`.
- Limites por dispositivo: `Devices`, `Activations`.
- Firma hibrida: varias filas en `LicenseSignatures`, una por algoritmo/clave.
- Validacion online/offline: `ValidationEvents` y paquetes firmados en `RevocationPackages`.
- Cancelacion manual/automatica: `LicenseRevocations` y `Licenses.Status`.
- Links parametricos: plantillas por producto en `Products` y destino editable por licencia en `Licenses.RedirectTemplate`.
- Trazabilidad: `audit.AuditEvents`.

El backend construye la URL final solo despues de validar la licencia. Para el entorno universitario se permiten rutas locales y direcciones `http://` o `https://`, porque la demo puede apuntar a aplicaciones locales como `http://127.0.0.1:5128`. Se bloquean esquemas peligrosos como `javascript:`, `file:` o `data:`.

## Abrir y ejecutar con Visual Studio

1. Abrir `SISTEMA_LICENCIAS/SistemaLicencias.sln`.
2. Editar `web/connectionstring.json` si la instancia SQL Server no es `.\SQLEXPRESS`.
3. En el Explorador de soluciones, hacer clic derecho sobre `LicensePortal`.
4. Seleccionar **Establecer como proyecto de inicio**.
5. Elegir el perfil `http` y presionar **F5** o el boton verde de ejecutar.

Visual Studio abrira automaticamente `http://localhost:5209`. La instancia local `.\SQLEXPRESS` debe estar encendida para que el portal pueda iniciar.

La solucion se mantiene separada de otras aplicaciones para evitar conflictos de proyecto de inicio, puertos y paquetes. Si en el futuro ambos sistemas deben desplegarse juntos, se pueden agregar a una solucion contenedora sin mezclar sus proyectos ni sus bases de datos.
