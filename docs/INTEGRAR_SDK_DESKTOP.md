# Integrar Cipher en una aplicacion desktop

Esta guia explica como una aplicacion .NET puede usar `Cipher.Licensing.Sdk` para validar una licencia antes de permitir acceso.

## Referencia al SDK

Durante desarrollo, se puede referenciar el proyecto:

```xml
<ProjectReference Include="..\Cipher.Licensing.Sdk\Cipher.Licensing.Sdk.csproj" />
```

Para distribuirlo internamente, usar el paquete:

```text
artifacts/Cipher.Licensing.Sdk.1.0.0.nupkg
```

## Flujo recomendado

1. Al primer uso, el usuario instala una licencia `.pql`.
2. La aplicacion sincroniza con Cipher Web.
3. El SDK descarga claves publicas y revocaciones.
4. El SDK activa el dispositivo y guarda un recibo firmado.
5. En cada arranque, la app valida offline.
6. Si la validacion falla, la app bloquea el acceso.

## Codigo minimo

```csharp
using Cipher.Licensing.Sdk;

var client = new CipherLicenseClient(new CipherLicenseOptions
{
    StorageDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cipher", "MiAplicacion"),
    ServerBaseUri = new Uri("http://127.0.0.1:5209/"),
    RequireRevocationPackage = true,
    RequireActivationReceipt = true
});

await client.SynchronizeAsync();
var result = await client.ValidateOfflineAsync();

if (!result.IsValid)
{
    Console.WriteLine(result.Message);
    return;
}

// Abrir la ventana principal o permitir funcionalidades.
```

## Instalar una licencia

```csharp
await client.InstallLicenseAsync(rutaDelArchivoPql);
```

Esto copia la licencia al almacenamiento local configurado.

## Sincronizar

```csharp
await client.SynchronizeAsync();
```

La sincronizacion:

- descarga `trust-bundle.json`;
- descarga `revocations.json`;
- verifica que el paquete de revocaciones este firmado;
- activa el dispositivo;
- guarda `activation.json`;
- actualiza estado local.

## Validar offline

```csharp
var result = await client.ValidateOfflineAsync();

if (result.IsValid)
{
    // Permitir acceso.
}
else
{
    // Bloquear.
}
```

## Codigos importantes

| Codigo | Significado | Accion recomendada |
|---|---|---|
| `VALID` | Licencia valida. | Permitir acceso. |
| `EXPIRED` | Licencia vencida. | Pedir renovacion. |
| `REVOKED` | Licencia revocada. | Bloquear acceso. |
| `DEVICE_MISMATCH` | El recibo no corresponde a este equipo. | Activar en el equipo correcto. |
| `ACTIVATION_REQUIRED` | Falta activacion desktop. | Sincronizar con servidor. |
| `ACTIVATION_EXPIRED` | Recibo vencido. | Sincronizar otra vez. |
| `REVOCATION_PACKAGE_REQUIRED` | Falta paquete de revocaciones. | Sincronizar o importar. |
| `REVOCATION_PACKAGE_EXPIRED` | Revocaciones vencidas. | Descargar/importar paquete nuevo. |
| `INVALID_SIGNATURE` | Archivo modificado o firma invalida. | Rechazar licencia. |

## Donde guardar datos

Recomendado:

```csharp
Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Cipher",
    "NombreDeTuApp")
```

No se recomienda guardar estos archivos en una carpeta compartida entre usuarios.

## Ejemplo completo

Proyecto:

```text
samples/Cipher.Sdk.Sample
```

Ejecutar:

```powershell
dotnet run --project samples\Cipher.Sdk.Sample -- ruta\licencia.pql
```

Despues:

```powershell
dotnet run --project samples\Cipher.Sdk.Sample
```

## Como se bloquea una app protegida

La aplicacion debe validar antes de abrir su pantalla principal.

Patron recomendado:

```text
Inicio de app
  -> cargar SDK
  -> validar licencia
  -> si es valida, abrir app
  -> si no es valida, mostrar error y cerrar/bloquear
```

## Importante para presentacion

El SDK demuestra que Cipher no solo protege su propio portal. Tambien sirve como sistema de licencias para otras aplicaciones desktop, por ejemplo un editor de video local.
