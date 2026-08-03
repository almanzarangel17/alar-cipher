# Guia para preparar la presentacion de Cipher

Esta guia esta pensada como libreto para exponer el reto. Puedes convertir cada seccion en una diapositiva.

## 1. Titulo

**Cipher: Sistema de validacion de licencias postcuantico**

Idea para decir:

> Cipher es una plataforma de licenciamiento que protege software distribuido usando firmas hibridas: una firma clasica y una firma postcuantica. Permite validar licencias online y offline, revocarlas y controlar el acceso a una aplicacion protegida.

## 2. Problema

Los sistemas tradicionales de licencias suelen usar RSA o ECC. Con computacion cuantica, algoritmos como Shor pueden poner en riesgo esas firmas.

Riesgos:

- falsificar licencias;
- romper firmas digitales;
- crear activaciones ilegales;
- piratear software sin deteccion;
- comprometer licencias de larga duracion.

Frase clave:

> El problema no es solo validar una clave hoy, sino que una licencia emitida por varios anos debe seguir siendo confiable en un futuro donde la criptografia clasica podria romperse.

## 3. Objetivo

Objetivo del sistema:

- resistir ataques clasicos y cuanticos;
- garantizar autenticidad e integridad;
- validar online y offline;
- evitar falsificacion;
- permitir revocacion;
- redirigir al software protegido si la licencia es valida.

## 4. Solucion propuesta

Cipher se divide en tres componentes:

1. **Cipher Web**: administra usuarios, planes, licencias, activaciones y revocaciones.
2. **Cipher Desktop**: permite instalar y validar licencias sin conexion.
3. **Cipher Licensing SDK**: permite que otra aplicacion desktop use el mismo sistema de licencias.

## 5. Arquitectura visual

```mermaid
flowchart LR
    Admin["Administrador"] --> Web["Cipher Web"]
    Web --> DB["SQL Server"]
    Web --> API["API de Licencias"]
    Cliente["Cliente"] --> Portal["Portal del Cliente"]
    Portal --> PQL["Archivo .pql"]
    PQL --> Desktop["Cipher Desktop"]
    API --> Desktop
    Desktop --> Offline["Validacion offline"]
    SDK["Cipher SDK"] --> App["Aplicacion protegida"]
    API --> SDK
```

## 6. Firma hibrida

Cipher firma cada licencia con:

- ECDSA P-256: algoritmo clasico.
- ML-DSA-65: algoritmo postcuantico.

Mensaje para explicar:

> No reemplazamos completamente lo clasico; lo combinamos. La licencia solo es valida si las dos firmas pasan. Eso da compatibilidad actual y resistencia postcuantica.

## 7. Como se genera una licencia

Pasos:

1. El administrador crea una licencia.
2. Selecciona cliente y plan.
3. Define destino de acceso.
4. El sistema genera un payload canonico.
5. Calcula hash.
6. Firma con ECDSA P-256.
7. Firma con ML-DSA-65.
8. Guarda la licencia y firmas en SQL Server.
9. El cliente descarga el `.pql`.

Demo:

- abrir panel admin;
- crear licencia;
- mostrar que aparece en la lista;
- entrar como cliente;
- descargar `.pql`.

## 8. Como se valida online

La validacion online ocurre contra la API.

Pasos:

1. Se envia la licencia a `/api/licenses/validate`.
2. Se verifican firmas.
3. Se revisa estado en base de datos.
4. Se revisa vencimiento.
5. Se revisa revocacion.
6. Si es valida, se devuelve el enlace autorizado.
7. Si no, se redirige a error.

Demo:

- usar el enlace `/license/{numero}`;
- mostrar que si esta activa abre el destino;
- revocar o vencer licencia;
- mostrar que va a error.

## 9. Como se valida offline

Offline no significa sin seguridad. La app necesita datos firmados previamente:

- licencia `.pql`;
- claves publicas `trust-bundle.json`;
- revocaciones `revocations.json`;
- recibo de activacion `activation.json`.

Frase clave:

> La app offline no confia en la base de datos en ese momento; confia en documentos firmados que no puede modificar el cliente.

Demo:

1. Abrir `Cipher.Desktop`.
2. Importar licencia.
3. Sincronizar.
4. Apagar la web.
5. Validar offline.
6. Seleccionar una carpeta o `.exe` de la aplicacion protegida, o usar el destino configurado desde la web.
7. Mostrar que Cipher solo habilita **Abrir aplicacion** cuando la licencia es valida.

## 10. Revocacion

Hay dos tipos:

- manual: el administrador revoca una licencia;
- automatica: el sistema detecta licencias vencidas.

Para offline:

- se genera un paquete de revocaciones firmado;
- el desktop/SDK lo sincroniza o importa;
- si la licencia esta en el paquete, se bloquea.

## 11. Redireccion al software protegido

El reto pide que, si la licencia es valida, se proporcione el link de acceso a la app.

Cipher lo hace asi:

- cada licencia tiene un destino editable;
- el enlace de licencia es `/license/{numero}`;
- antes de redirigir, se valida todo;
- si es valida, redirige al destino;
- si falla, muestra error.
- para aplicaciones desktop, el destino puede quedar guardado como sugerencia y Cipher Desktop lo abre despues de validar offline.

Ejemplo de destino:

```text
http://127.0.0.1:5128
```

Ejemplo de destino desktop:

```text
C:\Apps\MiEditor
cipher://launch
```

## 12. Planes

Un plan define las reglas de una licencia nueva.

Ejemplos:

- Basico.
- Estandar.
- Empresarial.

Puede definir:

- dias de vigencia;
- cantidad maxima de usuarios;
- cantidad maxima de dispositivos;
- horas de gracia offline.

Frase util:

> El plan es como la modalidad de compra o contrato. La licencia es el documento emitido para un cliente especifico bajo ese plan.

## 13. Base de datos normalizada

La base de datos esta en SQL Server y se llama:

```text
PostQuantumLicensing
```

Cumple normalizacion:

- 1FN: campos atomicos, sin listas en columnas.
- 2FN: atributos dependen de la clave completa.
- 3FN: no se duplican datos de cliente, usuario, producto o algoritmo dentro de licencia.

Tablas destacadas:

- `auth.Users`
- `auth.Roles`
- `licensing.Customers`
- `licensing.LicensePlans`
- `licensing.Licenses`
- `licensing.LicenseSignatures`
- `licensing.Activations`
- `licensing.LicenseRevocations`

## 14. Seguridad adicional

Controles:

- login con roles;
- password hashing;
- rate limiting en API;
- claves privadas protegidas localmente;
- firmas separadas por algoritmo;
- hash de payload;
- auditoria;
- revocaciones firmadas;
- validacion de redireccion.

## 15. Que mostrar en vivo

Orden recomendado:

1. Login admin.
2. Dashboard.
3. Usuarios.
4. Planes.
5. Crear licencia.
6. Editar destino.
7. Login cliente.
8. Descargar `.pql`.
9. Abrir link de licencia.
10. Abrir Cipher Desktop.
11. Importar licencia.
12. Sincronizar.
13. Validar offline.
14. Configurar la aplicacion protegida.
15. Abrir la aplicacion desde Cipher.
16. Revocar licencia.
17. Mostrar bloqueo/error.

## 16. Preguntas que pueden hacerte

### Por que no usar solo RSA o ECC?

Porque el reto se enfoca en riesgo cuantico. RSA/ECC pueden ser vulnerables frente a computacion cuantica avanzada.

### Por que usar dos firmas?

Porque una firma clasica mantiene compatibilidad y una postcuantica agrega resistencia futura. Exigir ambas reduce riesgo.

### Si esta offline, como sabe que una licencia fue revocada?

Mediante paquetes de revocacion firmados que se sincronizan o importan. Si el paquete esta vencido, el sistema exige actualizarlo.

### Se puede usar en otra aplicacion?

Si. Para eso existe `Cipher.Licensing.Sdk`, que permite integrar validacion en una aplicacion .NET desktop.

### Que pasa si copio la licencia a otra PC?

El SDK usa un recibo de activacion ligado a la huella del dispositivo. Si cambia la maquina, aparece `DEVICE_MISMATCH`.

### Donde esta la base de datos?

En SQL Server Express:

```text
.\SQLEXPRESS
PostQuantumLicensing
```

Archivo MDF:

```text
C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\PostQuantumLicensing.mdf
```

## 17. Cierre

Frase final:

> Cipher cumple el reto porque implementa un sistema completo de licencias, no solo una validacion aislada. Emite, firma, valida online, valida offline, revoca, controla dispositivos, redirige al software protegido y deja una base para integrar aplicaciones desktop mediante un SDK.
