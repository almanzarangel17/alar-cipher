# Cumplimiento del reto: Sistema de Validacion Postcuantico Cipher

Este documento resume como la aplicacion cumple el reto universitario descrito en el PDF "Reto - Sistema de Valicacion PostCuantico.pdf".

La idea central del reto es proteger licencias digitales frente a ataques clasicos y futuros ataques cuanticos, permitiendo validacion online, validacion offline, revocacion, redireccion a una aplicacion protegida y una pagina de error cuando la licencia no sea valida.

## Resumen ejecutivo

Cipher implementa una plataforma de licenciamiento con tres piezas:

1. **Cipher Web**: portal administrativo, portal de cliente y API.
2. **Cipher Desktop**: aplicacion Windows para instalar, sincronizar y validar licencias offline.
3. **Cipher Licensing SDK**: biblioteca reutilizable para que otras aplicaciones desktop puedan proteger su arranque con el sistema de licencias.

La licencia se emite como un documento `.pql` firmado de forma hibrida:

- Firma clasica: **ECDSA P-256**.
- Firma postcuantica: **ML-DSA-65**, familia Dilithium.

La licencia solo se considera valida si pasan ambas firmas. Esto mantiene compatibilidad con criptografia actual y agrega resistencia postcuantica.

## Matriz de cumplimiento de requisitos funcionales

| Requisito del reto | Estado | Como se cumple | Donde esta implementado |
|---|---:|---|---|
| 1. Generar licencias validas | Cumple | El administrador crea una licencia, el sistema genera un payload canonico, calcula hash SHA-256 y firma con ECDSA P-256 y ML-DSA-65. La licencia queda descargable como `.pql`. | `web/Controllers/AdminController.cs`, `web/Services/LicenseRepository.cs`, `web/Services/LicenseCryptoService.cs`, `src/LicenseValidator.Core/HybridSignatureProvider.cs` |
| 2. Validar licencias online | Cumple | La API recibe la licencia, verifica firmas, vigencia, asignacion, estado en base de datos y revocacion. Si es valida devuelve `Valid=true` y el enlace de acceso. | `web/Controllers/LicensesApiController.cs`, endpoint `POST /api/licenses/validate` |
| 2. Validar licencias offline | Cumple | El validador offline verifica el `.pql`, el paquete de confianza, el paquete de revocaciones firmado y, para desktop, el recibo de activacion ligado al dispositivo. | `src/LicenseValidator.Core/OfflineLicenseValidator.cs`, `src/Cipher.Licensing.Sdk/CipherLicenseClient.cs`, `src/Cipher.Desktop` |
| 3. Cancelar licencias manualmente | Cumple | Desde el panel administrativo se puede revocar una licencia activa. Al revocar, se genera un nuevo paquete de revocaciones firmado. | `web/Controllers/AdminController.cs`, accion `RevokeLicense`; `web/Services/LicenseRepository.cs` |
| 3. Cancelar licencias automaticamente | Cumple | Un servicio en segundo plano revisa licencias vencidas, las marca como expiradas/revocadas automaticamente y publica revocaciones. | `web/Services/LicenseLifecycleWorker.cs` |
| 4. Redireccion a link parametrico | Cumple | Cada licencia puede tener un destino configurable. El enlace publico `/license/{numero}` valida la licencia antes de redirigir. Soporta parametros como numero de licencia, usuario y producto. | `web/Controllers/PortalController.cs`, `web/Services/RedirectPolicy.cs`, vistas de administracion |
| 5. Redireccion a pagina de error | Cumple | Si la licencia esta vencida, revocada, no asignada, inactiva, sin firma valida o con redireccion insegura, se envia a una pantalla de error clara. | `web/Controllers/LicenseErrorController.cs`, `web/Views/LicenseError/Index.cshtml` |

## Cumplimiento de los subproblemas tecnicos del reto

### 1. Algoritmos postcuanticos adecuados para firmas de licencias

Se usa **ML-DSA-65**, el nombre estandarizado de la familia Dilithium para firmas digitales postcuanticas. Es adecuado porque:

- esta disenado para firmas digitales;
- permite verificar autenticidad e integridad;
- tiene mejor equilibrio practico que opciones muy grandes como SPHINCS+;
- es viable para licencias porque el tamano de firma es aceptable para archivos `.pql`.

La implementacion esta en:

- `src/LicenseValidator.Core/HybridSignatureProvider.cs`
- dependencia `BouncyCastle.Cryptography` en `src/LicenseValidator.Core/LicenseValidator.Core.csproj`

### 2. Implementacion de validacion hibrida clasica + postcuantica

Cada licencia contiene dos firmas independientes sobre el mismo payload canonico:

1. ECDSA P-256.
2. ML-DSA-65.

El validador exige que ambas sean correctas. Si una firma falta o falla, la licencia se rechaza.

Esto protege contra dos escenarios:

- si un atacante rompe solo la criptografia clasica, la firma postcuantica sigue protegiendo;
- si hay problemas de compatibilidad con PQC en algun entorno, la firma clasica sigue aportando interoperabilidad durante la transicion.

Ubicaciones principales:

- `src/LicenseValidator.Core/HybridSignatureProvider.cs`
- `src/LicenseValidator.Core/OfflineLicenseValidator.cs`
- `src/LicenseValidator.Core/CanonicalJson.cs`

### 3. Minimizar impacto en rendimiento y tamano de claves

El sistema reduce impacto de varias formas:

- Las claves se generan una vez y se reutilizan para firmar muchas licencias.
- Las licencias guardan solo las firmas y el payload necesario.
- El payload se serializa de forma canonica para evitar datos duplicados.
- La validacion offline usa claves publicas distribuidas en un `trust-bundle`, no consulta base de datos.
- La base de datos guarda entidades normalizadas en vez de repetir datos.

La medicion local incluida en el README indica que la firma y verificacion hibrida son suficientemente rapidas para un flujo de licencias.

### 4. Compatibilidad con sistemas existentes

Cipher mantiene compatibilidad porque:

- Las licencias son JSON UTF-8 dentro de archivos `.pql`.
- La API usa HTTP/JSON.
- El SDK es .NET y puede integrarse en aplicaciones desktop.
- El CLI permite validar sin interfaz grafica.
- La app web puede redirigir a cualquier aplicacion web HTTP/HTTPS usada en la demo universitaria.

Componentes:

- `src/Cipher.Licensing.Sdk`
- `src/LicenseValidator.Cli`
- `samples/Cipher.Sdk.Sample`
- `web/Controllers/LicensesApiController.cs`

### 5. Revocacion segura en entornos offline

El reto pide asegurar revocacion offline. Cipher lo resuelve con paquetes de revocacion firmados.

Flujo:

1. El servidor genera una lista de licencias revocadas.
2. Esa lista se firma con las mismas claves hibridas.
3. La app desktop o el SDK descargan/importan `revocations.json`.
4. En modo offline, el validador revisa si la licencia esta dentro del paquete.
5. Si el paquete esta vencido o manipulado, la validacion se rechaza.

Ubicaciones:

- `web/Services/LicenseCryptoService.cs`
- `web/Services/LicenseRepository.cs`
- `src/LicenseValidator.Core/OfflineLicenseValidator.cs`
- `src/Cipher.Licensing.Sdk/CipherLicenseClient.cs`

## Flujo completo del sistema

```mermaid
flowchart TD
    A["Administrador inicia sesion en Cipher Web"] --> B["Crea usuario cliente"]
    B --> C["Crea o selecciona un plan"]
    C --> D["Emite licencia"]
    D --> E["Sistema firma licencia con ECDSA + ML-DSA"]
    E --> F["Cliente descarga archivo .pql"]
    F --> G["Cliente instala licencia en Cipher Desktop o app con SDK"]
    G --> H["App sincroniza trust-bundle, revocaciones y activacion"]
    H --> I{"Hay conexion?"}
    I -->|"Si"| J["Validacion online contra API"]
    I -->|"No"| K["Validacion offline con archivos firmados"]
    J --> L{"Licencia valida?"}
    K --> L
    L -->|"Si"| M["Permite acceso / redirige al destino"]
    L -->|"No"| N["Bloquea acceso / muestra error"]
```

## Como se valida una licencia online

1. La aplicacion o portal envia la licencia al endpoint `POST /api/licenses/validate`.
2. El servidor reconstruye el payload canonico.
3. Verifica las firmas ECDSA P-256 y ML-DSA-65.
4. Verifica que la licencia exista en SQL Server.
5. Verifica que este asignada al usuario correcto.
6. Verifica que el estado sea activo.
7. Verifica fecha de inicio y vencimiento.
8. Verifica revocacion.
9. Si todo esta correcto, devuelve `Valid=true` y el destino autorizado.

## Como se valida una licencia offline

1. La aplicacion tiene instalado el archivo `.pql`.
2. Tiene un paquete de claves publicas confiables: `trust-bundle.json`.
3. Tiene un paquete de revocaciones firmado: `revocations.json`.
4. Tiene un recibo de activacion firmado: `activation.json`.
5. El SDK valida que el recibo pertenezca a la licencia y al dispositivo actual.
6. Luego valida firmas, vigencia y revocacion.
7. Si algo falla, bloquea el acceso.

## Seguridad aplicada

| Control | Proposito |
|---|---|
| Hash SHA-256 del payload | Detectar cambios sobre el contenido firmado. |
| JSON canonico | Evitar que cambios de orden/formato alteren la firma o permitan ambiguedades. |
| Firma hibrida | Resistir ataques clasicos y futuros ataques cuanticos. |
| Trust bundle | Distribuir claves publicas confiables para validacion offline. |
| Paquete de revocaciones firmado | Permitir bloqueo offline sin depender siempre de internet. |
| Recibo de activacion por dispositivo | Evitar copiar una licencia instalada a otra maquina. |
| Base de datos normalizada | Evitar duplicidad e inconsistencias. |
| Roles y autorizacion | Separar administrador, gestor de licencias y cliente. |
| Rate limiting | Reducir abuso sobre la API de licencias. |
| Politica de redireccion | Permitir HTTP/HTTPS para el trabajo universitario y bloquear esquemas peligrosos. |

## Base de datos y normalizacion

La base de datos se llama **PostQuantumLicensing** y corre en SQL Server Express:

```text
Servidor: .\SQLEXPRESS
Base de datos: PostQuantumLicensing
Archivo MDF: C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\PostQuantumLicensing.mdf
```

El esquema principal esta en:

- `database/sqlserver/001_create_database.sql`
- `database/sqlserver/002_normalized_schema.sql`
- `database/sqlserver/003_seed_catalogs.sql`
- `database/sqlserver/004_add_username.sql`
- `database/sqlserver/005_license_redirect.sql`

La normalizacion esta explicada en:

- `database/NORMALIZACION.md`

Resumen:

- Cumple 1FN porque las columnas son atomicas y no se guardan listas en una sola columna.
- Cumple 2FN porque cada atributo depende de la clave completa.
- Cumple 3FN porque no se repiten datos de cliente, producto, plan, usuario o algoritmo dentro de `Licenses`.
- Las relaciones muchos-a-muchos usan tablas puente como `UserRoles`, `CustomerUsers`, `PlanFeatures`, `LicenseAssignments` y `LicenseSignatures`.

## Roles del sistema

| Rol | Que puede hacer |
|---|---|
| `administrator` | Gestionar usuarios, planes, licencias, destinos y revocaciones. |
| `license_manager` | Gestionar licencias desde el panel administrativo, segun autorizacion del controlador. |
| `customer` | Ver sus licencias, descargar `.pql`, activar/desactivar dispositivos y acceder por enlace. |

Usuario demo local:

```text
Usuario: admin
Contrasena: 0000
```

Esta credencial es solo para desarrollo y presentacion local. No debe usarse en produccion.

## Que pasa si una licencia se revoca o vence

Cuando una licencia se revoca manualmente:

1. Cambia su estado a `revoked`.
2. Se registra el evento en `licensing.LicenseRevocations`.
3. Se genera un nuevo paquete de revocaciones.
4. La web bloquea el acceso.
5. El SDK bloquea el acceso despues de sincronizar/importar el paquete.

Cuando una licencia vence:

1. `LicenseLifecycleWorker` la detecta.
2. Cambia el estado.
3. Registra revocacion automatica.
4. Publica nuevo paquete firmado.
5. La licencia deja de permitir acceso.

## Evidencias de pruebas

La solucion incluye pruebas automatizadas en:

- `tests/LicenseValidator.Tests`

Cobertura principal:

- firma hibrida valida;
- licencia manipulada;
- vencimiento;
- revocacion offline;
- recibo de activacion firmado;
- binding a dispositivo;
- API de validacion y activacion;
- politica de redireccion;
- ciclo de vida de licencias vencidas.

Comandos:

```powershell
dotnet build SistemaLicencias.sln
dotnet test SistemaLicencias.sln
```

## Conclusiones para la presentacion

Cipher cumple el reto porque no se limita a validar un codigo de licencia. Implementa un ciclo completo:

- emision;
- firma hibrida clasica/postcuantica;
- validacion online;
- validacion offline;
- activacion por dispositivo;
- revocacion manual;
- revocacion automatica;
- redireccion al software protegido;
- pagina de error;
- administracion de usuarios y planes;
- base de datos normalizada;
- SDK para integrar otras aplicaciones desktop.

La propuesta es escalable porque el portal administra licencias centralmente y el SDK permite que cualquier app externa use el mismo mecanismo sin copiar la logica criptografica.
