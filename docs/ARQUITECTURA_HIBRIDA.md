# Arquitectura hibrida de Cipher

Cipher usa una arquitectura hibrida en dos sentidos:

1. **Criptografia hibrida**: cada licencia se firma con un algoritmo clasico y uno postcuantico.
2. **Operacion hibrida**: puede validar online contra el servidor y offline desde una aplicacion desktop.

## Componentes principales

```mermaid
flowchart TD
    Web["Cipher Web"]
    DB["SQL Server - PostQuantumLicensing"]
    Core["LicenseValidator.Core"]
    SDK["Cipher Licensing SDK"]
    Desktop["Cipher Desktop"]
    CLI["LicenseValidator CLI"]
    App["Aplicacion protegida"]

    Web --> DB
    Web --> Core
    SDK --> Core
    Desktop --> SDK
    CLI --> Core
    App --> SDK
```

## 1. Cipher Web

Ubicacion:

```text
web/
```

Es el centro administrativo y de sincronizacion.

Responsabilidades:

- autenticar usuarios;
- administrar usuarios;
- administrar planes;
- emitir licencias;
- firmar licencias;
- editar destino de acceso;
- revocar licencias;
- generar paquetes de revocacion;
- publicar claves publicas;
- validar licencias online;
- activar dispositivos desktop.

Endpoints principales:

| Endpoint | Uso |
|---|---|
| `POST /api/licenses/validate` | Validacion online. |
| `POST /api/licenses/activate` | Activacion desktop y recibo firmado. |
| `GET /api/licenses/trust-bundle` | Claves publicas confiables. |
| `GET /api/licenses/revocations/latest` | Revocaciones firmadas. |
| `GET /api/licenses/{id}/document` | Documento `.pql`. |

## 2. Core criptografico

Ubicacion:

```text
src/LicenseValidator.Core/
```

Es la pieza compartida por web, desktop, SDK y CLI. Asi se evita que cada componente tenga reglas distintas.

Incluye:

- modelos de licencia;
- serializacion canonica;
- firmas ECDSA P-256;
- firmas ML-DSA-65;
- verificacion hibrida;
- validacion de revocaciones;
- validacion de recibos de activacion.

## 3. Cipher Licensing SDK

Ubicacion:

```text
src/Cipher.Licensing.Sdk/
```

Es la biblioteca para integrar el sistema de licencias en aplicaciones .NET.

Permite:

- instalar una licencia `.pql`;
- sincronizar con Cipher Web;
- guardar archivos locales;
- activar dispositivo;
- validar offline;
- bloquear si la licencia fue copiada a otra maquina.

Archivos locales:

```text
license.pql
trust-bundle.json
revocations.json
activation.json
state.json
```

## 4. Cipher Desktop

Ubicacion:

```text
src/Cipher.Desktop/
```

Es una aplicacion WPF para demostrar y usar el modo offline.

Permite:

- configurar servidor;
- importar licencia;
- sincronizar;
- importar claves y revocaciones manualmente;
- validar offline;
- ver producto, plan, vencimiento y estado.

Almacenamiento local:

```text
%LOCALAPPDATA%\Cipher\Licensing
```

## 5. CLI

Ubicacion:

```text
src/LicenseValidator.Cli/
```

Sirve para validar por consola:

```powershell
dotnet run --project src\LicenseValidator.Cli -- licencia.pql trust-bundle.json revocations.json
```

Tambien permite ejecutar benchmark:

```powershell
dotnet run --project src\LicenseValidator.Cli -- benchmark
```

## Flujo de emision

```mermaid
sequenceDiagram
    actor Admin
    participant Web as Cipher Web
    participant DB as SQL Server
    participant Crypto as LicenseValidator.Core

    Admin->>Web: Crear licencia
    Web->>DB: Obtener cliente, plan y producto
    Web->>Crypto: Crear payload canonico
    Crypto->>Crypto: Firmar ECDSA P-256
    Crypto->>Crypto: Firmar ML-DSA-65
    Web->>DB: Guardar licencia, hash y firmas
    Web-->>Admin: Licencia emitida
```

## Flujo online

```mermaid
sequenceDiagram
    participant Cliente
    participant API as API Cipher
    participant DB as SQL Server
    participant Crypto as Core

    Cliente->>API: POST /api/licenses/validate
    API->>Crypto: Verificar firmas
    API->>DB: Consultar estado, asignacion y revocacion
    API-->>Cliente: Valida + redirectUrl / error
```

## Flujo offline desktop

```mermaid
sequenceDiagram
    participant Desktop
    participant API as Cipher Web API
    participant SDK
    participant Core

    Desktop->>SDK: Importar licencia .pql
    Desktop->>SDK: Sincronizar
    SDK->>API: Descargar trust-bundle
    SDK->>API: Descargar revocaciones
    SDK->>API: Activar dispositivo
    API-->>SDK: Recibo de activacion firmado
    Desktop->>SDK: Validar offline
    SDK->>Core: Verificar licencia, revocaciones y recibo
    Core-->>SDK: Resultado
    SDK-->>Desktop: Permitir o bloquear
```

## Por que esta arquitectura cumple el reto

- La web centraliza emision, administracion y revocacion.
- El core garantiza que online y offline validen con las mismas reglas.
- El SDK hace posible integrar otras aplicaciones desktop.
- La app desktop demuestra validacion sin conexion.
- Los paquetes firmados permiten revocacion offline.
- La firma hibrida protege contra ataques clasicos y cuanticos.
