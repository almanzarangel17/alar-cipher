# Como correr Cipher en modo offline

Esta guia explica como ejecutar la parte offline del sistema y como demostrar que una licencia funciona aunque la aplicacion no tenga conexion constante con el servidor.

## Idea simple

El modo offline no significa que la licencia aparece de la nada. Primero necesita una preparacion:

1. El servidor emite la licencia `.pql`.
2. La app desktop o SDK descarga/importa claves publicas.
3. Descarga/importa revocaciones.
4. Activa el dispositivo y guarda un recibo firmado.
5. Despues de eso puede validar sin internet mientras los paquetes sigan vigentes.

## Requisitos previos

- Windows.
- Visual Studio 2022 con soporte para .NET.
- .NET 9 SDK.
- SQL Server Express disponible como `.\SQLEXPRESS`.
- Scripts de base de datos ejecutados en orden desde `database/sqlserver`.
- Cadena de conexion configurada en `web/connectionstring.json`.

Base local esperada:

```text
Servidor: .\SQLEXPRESS
Base de datos: PostQuantumLicensing
```

Si otra persona recibe el proyecto en ZIP, solo debe abrir:

```text
web/connectionstring.json
```

y cambiar el valor:

```text
ConnectionStrings:LicensingDatabase
```

## Opcion A: correr la app desktop desde Visual Studio

Esta es la forma mas comoda para la presentacion.

1. Abre `SistemaLicencias.sln`.
2. En el explorador de soluciones, busca `Cipher.Desktop`.
3. Clic derecho sobre `Cipher.Desktop`.
4. Selecciona **Set as Startup Project** o **Establecer como proyecto de inicio**.
5. Presiona **F5** o el boton de compilar/iniciar.

La ventana desktop abrira con el servidor configurado normalmente como:

```text
http://127.0.0.1:5209/
```

Si la web esta corriendo desde Visual Studio con el perfil normal, tambien puede verse como:

```text
http://localhost:5209/
```

## Opcion B: correr desde terminal

Desde la raiz del proyecto:

```powershell
dotnet run --project src\Cipher.Desktop
```

## Preparar una licencia para usar offline

### 1. Ejecutar Cipher Web

En Visual Studio:

1. Establece `LicensePortal` como proyecto de inicio.
2. Presiona F5.
3. Entra a:

```text
http://localhost:5209/
```

Usuario demo:

```text
Usuario: admin
Contrasena: 0000
```

### 2. Crear o usar un cliente

Desde el panel administrativo:

1. Ve a **Usuarios**.
2. Crea un usuario cliente.
3. Ese usuario queda asociado a un cliente en la base de datos.

Tambien existe el usuario de prueba si ya fue creado:

```text
Usuario: clienteprueba
Contrasena: 1234
```

### 3. Revisar o crear un plan

Un plan es la modalidad comercial/técnica de la licencia.

Ejemplos:

- Basico: 1 usuario, 1 dispositivo, vencimiento corto.
- Estandar: 1 usuario, 2 dispositivos.
- Empresarial: mas usuarios, mas dispositivos o mas tiempo offline.

En Cipher, el plan define principalmente:

- producto al que pertenece;
- nombre/codigo del plan;
- dias de vigencia;
- cantidad maxima de usuarios;
- cantidad maxima de dispositivos por usuario;
- horas de gracia offline.

### 4. Emitir una licencia

Desde **Licencias**:

1. Clic en **Emitir licencia**.
2. Selecciona cliente.
3. Selecciona plan.
4. Define fecha de inicio.
5. Define fecha de vencimiento o deja que use la duracion del plan.
6. Configura el destino.

Ejemplo de destino para la app web de editor de video:

```text
http://127.0.0.1:5128
```

Para el trabajo universitario se permiten paginas HTTP/HTTPS generales. Se bloquean esquemas peligrosos como:

```text
javascript:
file:
data:
```

### 5. Descargar la licencia `.pql`

Entra como cliente y ve a **Mis licencias**.

Desde ahi puedes:

- descargar el archivo `.pql`;
- descargar claves publicas;
- descargar revocaciones;
- abrir el enlace `/license/{numero}`.

## Sincronizar la licencia en Cipher Desktop

Con `LicensePortal` encendido:

1. Abre `Cipher.Desktop`.
2. Verifica que el servidor sea:

```text
http://127.0.0.1:5209/
```

3. Importa el archivo `.pql`.
4. Clic en sincronizar.

La sincronizacion hace esto:

- descarga `trust-bundle.json`;
- descarga `revocations.json`;
- llama `POST /api/licenses/activate`;
- registra el dispositivo si hay cupo;
- guarda `activation.json`;
- valida que todo pertenezca a la misma licencia y dispositivo.

Los archivos locales se guardan en:

```text
%LOCALAPPDATA%\Cipher\Licensing
```

Normalmente eso equivale a:

```text
%LOCALAPPDATA%\Cipher\Licensing
```

## Probar el modo offline de verdad

Despues de sincronizar:

1. Cierra `LicensePortal` o apaga la conexion.
2. Deja abierta o vuelve a abrir `Cipher.Desktop`.
3. Pulsa **Validar offline**.

Si la licencia esta activa, no vencida, no revocada, con firmas validas y activada en ese dispositivo, debe indicar que es valida.

## Abrir una aplicacion protegida desde Cipher Desktop

Cipher Desktop tambien puede funcionar como launcher seguro.

Flujo:

1. Importa y sincroniza la licencia.
2. Valida offline.
3. En **Aplicacion protegida**, selecciona una carpeta, un `.exe`, escribe una URL `http://` / `https://`, o usa el destino configurado desde la web.
4. Si la licencia es valida, se habilita **Abrir aplicacion**.
5. Si la licencia vence, se revoca o falla la validacion, Cipher bloquea el acceso y no abre la aplicacion.

Para una demo web local puedes escribir:

```text
http://127.0.0.1:5128
```

Para una demo desktop puedes elegir un ejecutable `.exe`.

Si seleccionas una carpeta, Cipher busca un `.exe` dentro de esa carpeta. Si hay varios ejecutables, te pedira seleccionar el `.exe` exacto.

Desde el panel web tambien se puede guardar un destino sugerido para la licencia. Ese destino puede ser:

- una URL web;
- un protocolo de escritorio, por ejemplo `cipher://launch`;
- una ruta o carpeta local que el usuario podra usar desde Cipher Desktop.

## Que pasa si falla

| Mensaje o codigo | Significado | Solucion |
|---|---|---|
| `LICENSE_REQUIRED` | No hay licencia instalada. | Importar archivo `.pql`. |
| `TRUST_BUNDLE_REQUIRED` | No hay claves publicas. | Sincronizar o importar `trust-bundle.json`. |
| `REVOCATION_PACKAGE_REQUIRED` | No hay revocaciones. | Sincronizar o importar `revocations.json`. |
| `REVOCATION_PACKAGE_EXPIRED` | El paquete de revocaciones vencio. | Sincronizar o importar uno nuevo. |
| `ACTIVATION_REQUIRED` | Falta recibo de activacion del dispositivo. | Sincronizar con el servidor. |
| `ACTIVATION_EXPIRED` | El recibo vencio. | Sincronizar nuevamente. |
| `DEVICE_MISMATCH` | La licencia/activacion se copio a otra PC. | Activar en el dispositivo correcto. |
| `REVOKED` | La licencia fue revocada. | Crear/renovar licencia. |
| `EXPIRED` | La licencia vencio. | Renovar licencia. |
| `INVALID_SIGNATURE` | El archivo fue modificado o firmado con claves incorrectas. | Descargar una licencia valida. |

## Ejecutar el ejemplo SDK

El proyecto `samples/Cipher.Sdk.Sample` muestra como una app externa puede integrarse.

Ejemplo:

```powershell
dotnet run --project samples\Cipher.Sdk.Sample -- ruta\licencia.pql
```

Despues de instalar una licencia una primera vez, puede ejecutarse sin pasar la ruta:

```powershell
dotnet run --project samples\Cipher.Sdk.Sample
```

El ejemplo:

1. instala la licencia si se pasa por argumento;
2. sincroniza con Cipher Web;
3. valida offline;
4. permite o bloquea el arranque segun el resultado.

## Validacion offline por CLI

Tambien existe una herramienta de linea de comandos:

```powershell
dotnet run --project src\LicenseValidator.Cli -- licencia.pql trust-bundle.json revocations.json
```

Codigos de salida:

- `0`: licencia valida.
- `1`: licencia rechazada.
- `2`: archivos o argumentos invalidos.

## Si Visual Studio no compila

Puede pasar si `LicensePortal.exe` quedo abierto de una ejecucion anterior.

Solucion:

1. En Visual Studio, presiona **Shift + F5**.
2. Si sigue igual, abre el Administrador de tareas y cierra `LicensePortal`.
3. Vuelve a compilar.

Tambien puedes revisar en PowerShell:

```powershell
Get-Process LicensePortal -ErrorAction SilentlyContinue
```

## Demo recomendada para la exposicion

1. Mostrar admin entrando con `admin / 0000`.
2. Crear cliente.
3. Crear licencia con destino `http://127.0.0.1:5128`.
4. Entrar como cliente y descargar `.pql`.
5. Abrir Cipher Desktop.
6. Importar licencia.
7. Sincronizar.
8. Validar offline.
9. Seleccionar la aplicacion protegida.
10. Abrir la aplicacion desde Cipher.
11. Apagar el servidor web.
12. Validar offline otra vez.
13. Volver al admin, revocar licencia.
14. Sincronizar revocaciones.
15. Mostrar que ahora se bloquea.
13. Mostrar que ahora se bloquea.
