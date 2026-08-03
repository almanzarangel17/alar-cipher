# Mapa tecnico completo de Cipher

Este documento sirve para entender que tiene la aplicacion, donde esta cada parte y como se relaciona con el reto.

## Estructura de la solucion

```text
SistemaLicencias.sln
├── web/                          Portal web MVC, API y servicios de negocio
├── src/LicenseValidator.Core/    Criptografia, modelos y validador offline
├── src/LicenseValidator.Cli/     Herramienta de validacion por consola
├── src/Cipher.Licensing.Sdk/     SDK para integrar apps desktop
├── src/Cipher.Desktop/           Aplicacion Windows offline
├── samples/Cipher.Sdk.Sample/    Ejemplo minimo de uso del SDK
├── tests/LicenseValidator.Tests/ Pruebas automatizadas
├── database/sqlserver/           Scripts SQL Server
├── database/NORMALIZACION.md     Explicacion de normalizacion
├── docs/                         Documentacion tecnica y de presentacion
└── artifacts/                    Paquetes generados, incluido NuGet del SDK
```

## Portal web

Ubicacion:

```text
web/
```

Responsabilidades:

- login;
- dashboard;
- gestion de usuarios;
- gestion de planes;
- emision de licencias;
- edicion del destino de una licencia;
- revocacion;
- portal del cliente;
- descarga de licencias `.pql`;
- API de validacion online;
- API para activacion desktop;
- publicacion de claves publicas;
- publicacion de revocaciones.

Archivos clave:

| Archivo | Funcion |
|---|---|
| `web/Program.cs` | Configura MVC, autenticacion, rate limiter, servicios y rutas. |
| `web/Controllers/AuthController.cs` | Login/logout. |
| `web/Controllers/AdminController.cs` | Panel administrativo. |
| `web/Controllers/PortalController.cs` | Portal del cliente y acceso por enlace. |
| `web/Controllers/LicensesApiController.cs` | API de licencias. |
| `web/Controllers/LicenseErrorController.cs` | Pantalla de error. |
| `web/Services/LicenseRepository.cs` | Acceso a SQL Server y operaciones de negocio. |
| `web/Services/LicenseCryptoService.cs` | Firma, validacion, trust bundle y revocaciones. |
| `web/Services/LicenseLifecycleWorker.cs` | Revocacion/vencimiento automatico. |
| `web/Services/RedirectPolicy.cs` | Valida destinos permitidos. |
| `web/Services/LocalKeyVault.cs` | Protege claves privadas localmente. |
| `web/UiText.cs` | Traduccion de estados para la UI. |

## API de licencias

Base:

```text
/api/licenses
```

| Metodo | Ruta | Para que sirve |
|---|---|---|
| `POST` | `/api/licenses/validate` | Validar licencia online. |
| `POST` | `/api/licenses/activate` | Activar una licencia desktop en un dispositivo. |
| `GET` | `/api/licenses/trust-bundle` | Descargar claves publicas confiables. |
| `GET` | `/api/licenses/revocations/latest` | Descargar ultimo paquete de revocaciones. |
| `GET` | `/api/licenses/{licenseId}/document` | Descargar documento firmado `.pql` si el usuario tiene permiso. |

## Portal del cliente

Ubicacion:

```text
web/Views/Portal/Index.cshtml
```

Permite al cliente:

- ver sus licencias;
- revisar estado, vencimiento y cantidad de dispositivos;
- descargar archivo `.pql`;
- descargar claves publicas;
- descargar revocaciones;
- activar/desactivar dispositivos;
- abrir la licencia por enlace.

## Panel administrativo

Vistas principales:

| Vista | Funcion |
|---|---|
| `web/Views/Admin/Dashboard.cshtml` | Resumen general. |
| `web/Views/Admin/Users.cshtml` | Lista de usuarios. |
| `web/Views/Admin/CreateUser.cshtml` | Crear administradores, gestores o clientes. |
| `web/Views/Admin/Plans.cshtml` | Lista de planes. |
| `web/Views/Admin/CreatePlan.cshtml` | Crear planes. |
| `web/Views/Admin/EditPlan.cshtml` | Editar planes. |
| `web/Views/Admin/Licenses.cshtml` | Lista de licencias. |
| `web/Views/Admin/CreateLicense.cshtml` | Emitir licencia. |
| `web/Views/Admin/EditLicenseRedirect.cshtml` | Cambiar destino de una licencia. |

## Base de datos

Base:

```text
PostQuantumLicensing
```

Esquemas:

| Esquema | Contenido |
|---|---|
| `auth` | Usuarios, roles, sesiones, intentos de login, tokens. |
| `licensing` | Clientes, productos, planes, licencias, firmas, activaciones, revocaciones. |
| `audit` | Eventos de auditoria administrativa. |

Tablas importantes:

| Tabla | Funcion |
|---|---|
| `auth.Users` | Usuarios del sistema. |
| `auth.Roles` | Roles disponibles. |
| `auth.UserRoles` | Relacion usuarios-roles. |
| `licensing.Customers` | Clientes empresariales o individuales. |
| `licensing.CustomerUsers` | Relacion clientes-usuarios. |
| `licensing.Products` | Productos protegidos. |
| `licensing.LicensePlans` | Planes de licencia. |
| `licensing.Licenses` | Licencias emitidas. |
| `licensing.LicenseSignatures` | Firmas asociadas a cada licencia. |
| `licensing.SignatureAlgorithms` | Algoritmos clasicos y postcuanticos. |
| `licensing.SigningKeys` | Claves publicas y referencias a privadas. |
| `licensing.LicenseAssignments` | Asignacion de licencias a usuarios. |
| `licensing.Devices` | Dispositivos registrados. |
| `licensing.Activations` | Activaciones por dispositivo. |
| `licensing.LicenseRevocations` | Revocaciones manuales y automaticas. |
| `licensing.RevocationPackages` | Paquetes offline de revocacion. |
| `licensing.ValidationEvents` | Historial de validaciones. |

## Que es un plan

Un plan es la definicion comercial y tecnica que determina como se comporta una licencia nueva.

Incluye:

- producto;
- codigo;
- nombre;
- dias de vigencia;
- maximo de usuarios;
- maximo de dispositivos por usuario;
- tiempo de gracia offline;
- estado activo/inactivo.

Importante: cuando una licencia se emite, sus limites quedan firmados en el payload. Si luego se edita el plan, el cambio aplica a licencias nuevas; las licencias ya emitidas conservan lo firmado.

## Que es una licencia

Una licencia es un documento firmado que contiene:

- identificador de licencia;
- numero legible de licencia;
- cliente;
- usuario asignado;
- producto;
- plan;
- fecha de emision;
- inicio;
- vencimiento;
- maximo de dispositivos;
- caracteristicas;
- destino/redireccion.

Se guarda en base de datos y se puede descargar como `.pql`.

## Que es una activacion

Una activacion vincula una licencia con un dispositivo.

El servidor guarda:

- licencia asignada;
- dispositivo;
- hash de huella del dispositivo;
- token de activacion;
- fecha de activacion;
- ultima validacion;
- desactivacion, si existe.

Para desktop, el servidor tambien entrega un recibo de activacion firmado. Ese recibo no debe funcionar en otra maquina.

## Criptografia

Proyecto:

```text
src/LicenseValidator.Core
```

Elementos:

| Elemento | Funcion |
|---|---|
| `LicenseModels.cs` | Modelos de licencia, firmas, trust bundle, revocaciones y activaciones. |
| `CanonicalJson.cs` | Serializacion canonica estable para firmar/verificar. |
| `HybridSignatureProvider.cs` | Generacion de claves, firmas ECDSA/ML-DSA y verificacion hibrida. |
| `OfflineLicenseValidator.cs` | Reglas de validacion offline. |

## SDK

Proyecto:

```text
src/Cipher.Licensing.Sdk
```

Sirve para proteger cualquier aplicacion .NET.

Funciones principales:

- instalar licencia;
- importar trust bundle;
- importar revocaciones;
- sincronizar con servidor;
- activar dispositivo;
- validar offline;
- leer licencia instalada.

El paquete NuGet generado esta en:

```text
artifacts/Cipher.Licensing.Sdk.1.0.0.nupkg
```

## App desktop

Proyecto:

```text
src/Cipher.Desktop
```

Sirve como cliente visual offline.

Permite:

- importar licencia `.pql`;
- sincronizar con el portal;
- importar claves y revocaciones manualmente;
- validar offline;
- abrir una aplicacion protegida solo cuando la licencia es valida;
- usar un destino configurado localmente o sugerido desde la licencia web;
- ver datos de licencia;
- probar el flujo de escritorio para la exposicion.

Almacenamiento local:

```text
%LOCALAPPDATA%\Cipher\Licensing
```

## CLI

Proyecto:

```text
src/LicenseValidator.Cli
```

Permite validar desde terminal:

```powershell
dotnet run --project src\LicenseValidator.Cli -- licencia.pql trust-bundle.json revocations.json
```

Tambien tiene benchmark:

```powershell
dotnet run --project src\LicenseValidator.Cli -- benchmark
```

## Pruebas

Proyecto:

```text
tests/LicenseValidator.Tests
```

Tipos de pruebas:

- criptografia;
- firmas invalidas;
- revocaciones;
- activacion desktop;
- API;
- redireccion;
- ciclo de vida de licencias;
- SDK offline.

## UI y marca

Nombre:

```text
Cipher
```

Logo:

```text
web/wwwroot/images/cipher-logo.png
src/Cipher.Desktop/Assets/cipher-logo.png
```

Estilo:

- minimalista;
- colores basados en logo blanco/negro;
- tarjetas flotantes;
- textos cortos;
- estados en espanol.

## Archivos de documentacion

| Archivo | Uso |
|---|---|
| `README.md` | Entrada rapida al proyecto. |
| `docs/CUMPLIMIENTO_RETO.md` | Matriz de cumplimiento del reto. |
| `docs/COMO_CORRER_OFFLINE.md` | Guia paso a paso para modo offline. |
| `docs/ARQUITECTURA_HIBRIDA.md` | Explicacion web + desktop + SDK. |
| `docs/INTEGRAR_SDK_DESKTOP.md` | Como integrar el SDK en otra app. |
| `docs/GUIA_PRESENTACION.md` | Guion sugerido para exponer. |
| `database/NORMALIZACION.md` | Justificacion de normalizacion. |
