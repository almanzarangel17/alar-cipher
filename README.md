# Cipher - Sistema de Licencias Postcuantico

Aplicacion ASP.NET Core MVC para administrar usuarios, clientes, planes, licencias y activaciones sobre SQL Server. Las licencias se firman de forma hibrida con ECDSA P-256 y ML-DSA-65, y pueden validarse online u offline.

## Inicio rapido

1. Abrir `SistemaLicencias.sln` en Visual Studio.
2. Copiar `web/connectionstring.example.json` como `web/connectionstring.json` y configurar la conexion local.
3. Ejecutar los scripts de `database/sqlserver` en orden.
4. Para el portal web, establecer `LicensePortal` como proyecto de inicio y presionar F5.
5. Para el modo offline, establecer `Cipher.Desktop` como proyecto de inicio y presionar F5.

Usuario demo local:

Las credenciales de demostracion deben definirse localmente y nunca guardarse en el repositorio.

## Componentes

| Componente | Ubicacion | Funcion |
|---|---|---|
| Cipher Web | `web/` | Portal administrativo, portal del cliente y API. |
| Core criptografico | `src/LicenseValidator.Core/` | Firmas hibridas, modelos y validacion offline. |
| CLI | `src/LicenseValidator.Cli/` | Validacion por terminal y benchmark. |
| SDK | `src/Cipher.Licensing.Sdk/` | Integracion en aplicaciones .NET desktop. |
| Desktop | `src/Cipher.Desktop/` | Cliente Windows para instalar, sincronizar y validar offline. |
| Ejemplo SDK | `samples/Cipher.Sdk.Sample/` | App minima que usa el SDK. |
| Tests | `tests/LicenseValidator.Tests/` | Pruebas criptograficas, API, SDK y ciclo de vida. |

## Documentacion importante

| Documento | Para que sirve |
|---|---|
| `docs/CUMPLIMIENTO_RETO.md` | Explica como se cumple cada requisito del reto. |
| `docs/COMO_CORRER_OFFLINE.md` | Guia paso a paso para ejecutar y demostrar modo offline. |
| `docs/MAPA_TECNICO_APLICACION.md` | Mapa completo de modulos, archivos y responsabilidades. |
| `docs/GUIA_PRESENTACION.md` | Guion sugerido para preparar la exposicion. |
| `docs/ARQUITECTURA_HIBRIDA.md` | Arquitectura web + desktop + SDK. |
| `docs/INTEGRAR_SDK_DESKTOP.md` | Como proteger otra app desktop con el SDK. |
| `database/NORMALIZACION.md` | Justificacion de normalizacion de base de datos. |

## API principal

| Metodo | Ruta | Funcion |
|---|---|---|
| `POST` | `/api/licenses/validate` | Validacion online. |
| `POST` | `/api/licenses/activate` | Activacion desktop por dispositivo. |
| `GET` | `/api/licenses/trust-bundle` | Claves publicas confiables. |
| `GET` | `/api/licenses/revocations/latest` | Ultimo paquete firmado de revocaciones. |
| `GET` | `/api/licenses/{id}/document` | Descarga del documento de licencia firmado. |

La API aplica limite de 60 solicitudes por minuto.

## Validacion offline

La validacion offline requiere:

- archivo de licencia `.pql`;
- `trust-bundle.json`;
- `revocations.json`;
- `activation.json` para aplicaciones desktop con binding de dispositivo.

La guia completa esta en:

```text
docs/COMO_CORRER_OFFLINE.md
```

## Base de datos

La cadena de conexion esta separada en:

```text
web/connectionstring.example.json
```

Cada desarrollador debe crear su propio `web/connectionstring.json`, que esta ignorado por Git.

```text
Servidor: .\SQLEXPRESS
Base de datos: PostQuantumLicensing
```

Scripts:

```text
database/sqlserver
```

Documentacion:

```text
database/README.md
database/NORMALIZACION.md
```

## Verificacion

```powershell
dotnet build SistemaLicencias.sln
dotnet test SistemaLicencias.sln
```

## Paquete SDK

El paquete NuGet puede generarse localmente con:

```powershell
dotnet pack src\Cipher.Licensing.Sdk\Cipher.Licensing.Sdk.csproj -c Release -o artifacts
```
