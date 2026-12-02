# Plan: Interfaz Terminal.Gui estilo Postman en ApiTuiApp

Fecha: 2026-12-02
Estado: implementado y verificado.

## Objetivo
Implementar en `ApiTuiApp` (hoy un esqueleto vacío que implementa `IApiTuiApp`) la interfaz de terminal con Terminal.Gui 2.5.0, con una distribución al estilo de Postman.

Primera versión funcional (MVP):
- Navegar por colecciones, carpetas y peticiones.
- Elegir el entorno.
- Editar método, URL, cabeceras, cuerpo y VarsOut de una petición.
- Enviarla con `SendApiRequestUseCase`, poder cancelarla, y ver la respuesta: estado, tiempo, tamaño, cuerpo, cabeceras y resultado de VarsOut.

Distribución (inspirada en Postman):
```text
┌ Archivo  Entorno  Ayuda ─────────────────────────────── Entorno: [Demo ▼] ┐
│┌ Colecciones ──────┐┌ Petición ───────────────────────────────────────────┐│
││ ▼ TodoApi         ││ [POST ▼] [{{url}}/login                  ] [Enviar] ││
││   • POST Login    ││ ┌ Cabeceras │ Cuerpo │ Vars Out ┐                   ││
││   • GET  Tasks    ││ │ Content-Type: application/json                  │ ││
││                   ││ └─────────────────────────────────────────────────┘ ││
││                   │├ Respuesta ── 200 OK · 123 ms · 1,2 KB ──────────────┤│
││                   ││ ┌ Cuerpo │ Cabeceras │ Vars Out ┐                   ││
││                   ││ │ {"token":"…"}                                   │ ││
│└───────────────────┘└─────────────────────────────────────────────────────┘│
└ F5 Enviar · F6 Cancelar · F2 Colecciones · Esc Salir ──────────────────────┘
```

## Contexto
- **`ApiTUI/ApiTUI/ApiTuiApp.cs`:** es un esqueleto (`RunAsync` devuelve `Task.CompletedTask`) registrado como `IApiTuiApp` en `ServiceCollectionExtensions.AddApiTui()`. `Program.cs` lo ejecuta con `lifetime.ApplicationStopping`.
- **`SendApiRequestConsoleDemo.cs`:** contiene la demo por consola (login + `/tasks` con VarsOut `token = Bearer {{response.json.token}}`). Su `PrepareSample()` ya sabe crear la colección, el entorno y las peticiones de la TodoApi.
- **Tests rotos:** `tests/ApiTUI.Domain.Tests/ApiTuiAppTests.cs` sigue construyendo `new ApiTuiApp(useCase, …)` y usa `ApiTuiApp.LoginUrl` y otras constantes. **Desde el commit `f8a5aca` no compila.**
- **Terminal.Gui 2.5.0** ya está referenciado en `ApiTUI.csproj` (lib `net10.0`). Incluye `Application.Create()` → `IApplication` (`Init`, `Run`, `Invoke`, `RequestStop`), y las vistas `Window`, `FrameView`, `MenuBar`, `StatusBar`, `Shortcut`, `TreeView`, `Tabs`, `TextField`, `TextView`, `DropDownList`, `Button`, `Label`, `TableView` y `MessageBox`.
- **Dominio:** las entidades son inmutables y se crean con factorías que devuelven `Result<T>`:
  - `ApiRequest.CreateInCollection` / `CreateInFolder` (`Method`, `Url`, `Headers`, `Body`, `VarsOut`).
  - `HeaderName` / `HeaderValue`, `VarName` / `VarValue`.
- **Almacén:** `InMemoryApiStore` guarda entornos, colecciones y carpetas, pero **no peticiones**, y no permite listar nada.
- **Respuesta:** `SendApiRequestUseCase.ExecuteAsync(request, environmentId, ct)` devuelve `ApiResponse`, que incluye `AssignedVars` y `VarOutErrors`. Los errores se traducen con `Messages.Format(error)`. Los textos de la UI van en `UiMessageKeys` + `Messages.resx` / `Messages.en.resx`, y `MessagesTests` exige que estén en los dos idiomas.
- **Restricciones de `AGENTS.md`:**
  - Native AOT.
  - La UI entera debe poder usarse con teclado y adaptarse al tamaño de la terminal.
  - Atajos según las convenciones de Terminal.Gui.
  - Las peticiones deben poder cancelarse.
  - Los errores se muestran en la UI y no rompen la app.
  - La UI no se acopla a HTTP ni a la persistencia.

## Pasos

1. **Arreglar el estado actual de los tests y separar la demo**
   - Renombrar `ApiTuiAppTests.cs` a `SendApiRequestConsoleDemoTests.cs`.
   - Hacer que use `SendApiRequestConsoleDemo` y sus constantes. Mismos casos de prueba, solo cambia el tipo.
   - `Program.cs` / `AddApiTui()`:
     - Por defecto se registra `IApiTuiApp → ApiTuiApp`, la TUI.
     - Con `--Demo true` (configuración `Demo`) se registra `SendApiRequestConsoleDemo`, que sigue sirviendo como prueba sin terminal interactiva.

2. **Datos de ejemplo y lectura para la UI** (`Adapters/Persistence/InMemoryApiStore.cs`, `Application/Ports/`)
   - Puertos nuevos:
     - `IApiWorkspaceReader` con `GetCollections()`, `GetFolders(ApiCollectionId)`, `GetRequests(...)` y `GetEnvironments()`, que devuelven listas ordenadas por nombre.
     - `IApiRequestWriter.SaveAsync(ApiRequest, ct)`.
   - Implementarlos en `InMemoryApiStore` (añadir el diccionario de peticiones).
   - `DemoWorkspaceSeeder` (`Adapters/Persistence/`): crea la colección `TodoApi` (`url`), el entorno `Demo` (`token = ""`) y las peticiones `Login` (con su VarOut) y `Tasks`.
     - Reutiliza la lógica de `SendApiRequestConsoleDemo.PrepareSample`, que pasa a usar el seeder para no duplicarla.
   - Se registra en DI y se ejecuta al arrancar la TUI.

3. **Modelo de presentación sin Terminal.Gui** (`Ui/Presentation/`, testeable)
   - `RequestEditorModel`: estado editable (`Method`, `Url`, `HeadersText`, `BodyText`, `VarsOutText`).
     - `FromRequest(ApiRequest)`: crea el modelo a partir de una petición.
     - `ToRequest(ApiRequest original)`: devuelve `Result<ApiRequest>` con el mismo Id y la misma ubicación.
   - **Formato de texto sin pérdidas** para cabeceras y VarsOut, en un serializador puro `EditorLineFormat` con `Render` y `Parse`. Requisito: `Parse(Render(x)) == x` para cualquier lista válida del dominio, incluidos nombres con `#`, valores multilínea, null frente a vacío y espacios al principio o al final.
     - **Una entrada por línea.** Las líneas vacías o que solo contienen espacios se ignoran.
     - **Deshabilitar:** el prefijo `//` al inicio de la línea, sin espacios delante, marca la entrada como deshabilitada. No es ambiguo, porque `/` no está permitido ni en `HeaderName` (caracteres token RFC 9110: `HeaderName.cs`) ni en `VarName` (alfanuméricos, `-`, `_` y `.`).
       - Se descarta `#`, porque `#` es un carácter token válido: `#Trace: x` es la cabecera `#Trace`, habilitada.
     - **Cabecera:** `Nombre:` seguido de un valor opcional.
       - El nombre va hasta el primer `:`, que no es un carácter token.
       - Exactamente `Nombre:`, sin nada después → valor `null`.
       - `Nombre: ` + valor escapado (un solo espacio de separación, que no forma parte del valor) → ese valor. `Nombre: ` sin nada más → cadena vacía.
       - El resto de la línea es el valor, sin recortar.
     - **VarOut:** `nombre =` (null) o `nombre = ` + plantilla escapada, con las mismas reglas.
       - El nombre va hasta el primer ` =` o `=`; `VarName` no admite espacios ni `=`.
     - **Escapes dentro del valor:**
       - `\\` → `\`
       - `\n` → LF
       - `\r` → CR
       - `\t` → TAB
       - `\uXXXX` → cualquier otro carácter de control
       - `Render` escapa siempre esos caracteres, así que un valor multilínea ocupa una sola línea del editor.
       - Cualquier otra secuencia `\x` es un error.
     - **Errores** localizables, siempre con el número de línea:
       - `Ui.HeaderLineInvalid`: no hay `:`, o el nombre es inválido.
       - `Ui.VarOutLineInvalid`: no hay `=`, o el nombre es inválido.
       - `Ui.EditorEscapeInvalid`: escape desconocido o `\u` mal formado.
       - Los errores del dominio (por ejemplo, VarsOut duplicadas) se propagan tal cual.
     - **Red de seguridad:** `RequestEditorModel` guarda el texto renderizado original de cada campo. Si al enviar el texto no ha cambiado, `ToRequest` reutiliza las listas originales (`Headers` / `VarsOut`, incluido `VarsOut == null`) sin volver a parsear. Así, enviar sin editar nunca modifica la petición.
     - **Distinción null / vacía en `VarsOut`:** si la lista original era `null` y el texto sigue vacío, se conserva `null`. Si el usuario borra todas las líneas de una lista no nula, queda vacía.
     - La pestaña de cada editor muestra una línea de ayuda con el formato, por ejemplo: `// deshabilita · \n salto de línea · Nombre: valor`.
   - `ResponseViewModel`: a partir de `Result<ApiResponse>` genera:
     - Línea de estado (`200 OK · 123 ms · 1,2 KB`).
     - Cuerpo formateado: JSON indentado con `JsonDocument` + `Utf8JsonWriter` (compatible con AOT); si no es JSON, tal cual.
     - Cabeceras (`Nombre: valor`).
     - Resumen de VarsOut: asignadas (`nombre = valor`) y errores traducidos.
     - Ante un `Error`, mensaje traducido.
   - `WorkspaceTreeBuilder`: construye nodos colección → carpetas → peticiones (texto `MÉTODO Nombre`) a partir de `IApiWorkspaceReader`.
   - `SendController`:
     - Coordina el envío: guarda la petición editada con `IApiRequestWriter` y llama a `ExecuteAsync`.
     - Gestiona un `CancellationTokenSource` por envío, enlazado con el token de la app.
     - Impide envíos simultáneos y permite cancelar.
     - La cancelación muestra «Petición cancelada» (`Ui.RequestCancelled`), no un error.

4. **Vistas Terminal.Gui** (`Ui/Views/`, solo presentación)
   - `MainWindow : Window` con:
     - **Barra de menús:** `Archivo` (Salir), `Petición` (Enviar F5, Cancelar F6), `Ayuda` (Atajos).
     - **Selector de entorno:** `DropDownList` con la opción «Sin entorno».
     - **Panel izquierdo:** `FrameView` «Colecciones» con un `TreeView`, ancho `Dim.Percent(25)` con mínimo razonable.
     - **Panel de petición:** `DropDownList` de métodos (`RequestMethod`), `TextField` de la URL, botón Enviar, y `Tabs` con tres `TextView`: Cabeceras, Cuerpo y Vars Out.
     - **Panel de respuesta:** `Label` de estado, coloreado según el código (2xx verde, 4xx/5xx rojo, error rojo), y `Tabs` (Cuerpo, Cabeceras, Vars Out) con `TextView` de solo lectura.
     - **Barra de estado:** `StatusBar` con `Shortcut`: F5 Enviar, F6 Cancelar, F2 foco en Colecciones, y la tecla de salida de Terminal.Gui.
   - **Diseño adaptable:** se usan `Pos` / `Dim` relativos (`Dim.Fill()`, `Dim.Percent`); los paneles de petición y respuesta se reparten la altura al 50 %. Todo es accesible con Tab / Shift+Tab y con los atajos.
   - Seleccionar una petición en el árbol la carga en el editor. Si hay cambios sin guardar, se guardan automáticamente al enviar; no hay diálogo «¿descartar?» en el MVP.
   - **Hilos:** el envío corre fuera del hilo de la UI, que se actualiza siempre con `app.Invoke(...)`.
   - Durante el envío, el botón muestra «Enviando…» y F6 cancela.

5. **`ApiTuiApp.RunAsync`**
   - Crea la aplicación con `Application.Create()`, llama a `Init()`, siembra los datos de ejemplo, construye `MainWindow` y ejecuta `Run(window)`. Siempre hace `Dispose`/`Shutdown` en un `finally`.
   - Enlaza `cancellationToken` (ApplicationStopping) con `app.RequestStop()` mediante `Invoke`.
   - Las excepciones no controladas de la UI se muestran con `MessageBox.ErrorQuery` y no cierran la app.
   - Recibe por constructor `SendApiRequestUseCase`, los puertos nuevos, `Messages` y el seeder, todo registrado en DI.

6. **Localización**
   - Añadir a `UiMessageKeys` y a los dos `.resx` todos los textos de la UI: títulos de paneles, pestañas, menús, atajos, «Sin entorno», «Enviando…», «Petición cancelada», unidades (ms, B/KB/MB) y los errores de líneas inválidas.
   - Ajustar `MessagesTests` si mantiene listas explícitas de marcadores.

7. **Tests** (`tests/ApiTUI.Domain.Tests`)
   - `EditorLineFormatTests`:
     - Ida y vuelta `Parse(Render(x)) == x` (orden, duplicados de cabecera y `Enabled`) para:
       - Nombres con `#` y otros caracteres token (`#Trace`, `x-a.b_c~`).
       - Valores con LF, CR, TAB, `\` literal, otros caracteres de control, espacios al principio o al final, y `:` o `=` dentro del valor.
       - Valores `null` frente a vacíos.
     - `#Trace: x` es una cabecera habilitada llamada `#Trace`; `//Trace: x` está deshabilitada.
     - Errores con su número de línea: sin separador, nombre inválido, escape desconocido y `\u` incompleto.
     - Las líneas en blanco se ignoran.
   - `RequestEditorModelTests`:
     - `FromRequest` → `ToRequest` sin editar devuelve las mismas listas (`Assert.Same`), incluido `VarsOut == null`.
     - Editar una línea conserva el resto exactamente igual.
     - Se conservan Id y ubicación.
     - Un VarOut duplicado da el error del dominio.
   - `ResponseViewModelTests`:
     - JSON indentado.
     - Cuerpo que no es JSON, tal cual.
     - Tamaño en B, KB y MB.
     - Error traducido.
     - Resumen de VarsOut.
   - `WorkspaceTreeBuilderTests`: orden y jerarquía, y peticiones en carpeta y en colección.
   - `SendControllerTests` (con `FakeHttpSender`):
     - Envía la petición editada.
     - Cancelar produce «cancelada».
     - Un segundo envío mientras hay uno en curso se ignora.
     - El error se traduce.
   - `InMemoryApiStoreTests`: listados y `SaveAsync` de peticiones.
   - `DemoWorkspaceSeederTests`: crea la colección, el entorno y las dos peticiones.
   - **Opcional:** un test de humo que construya `MainWindow` con el driver falso de Terminal.Gui, si 2.5.0 lo ofrece (`Init("fake")` o similar). Si no existe, se omite y se documenta.

8. **README / Docker**
   - Actualizar el README: estado actual (ya hay TUI), atajos de teclado, `--Demo true` para la demo por consola y una captura en texto de la distribución.
   - Comprobar que el `Dockerfile` sigue funcionando con `-it`.

## Verificación
- `dotnet build ApiTUI/ApiTUI.slnx --configuration Release` sin advertencias.
- `dotnet test ApiTUI/ApiTUI.slnx -c Release`. Se usa Release porque la TodoApi en Debug bloquea su `.exe`.
- `dotnet format ApiTUI/ApiTUI.slnx --verify-no-changes`.
- **Publicación Native AOT para win-x64** sin advertencias IL2xxx/IL3xxx, incluyendo Terminal.Gui. Si Terminal.Gui genera advertencias, se documentan y se valida que el ejecutable AOT arranca.
- **Prueba manual:**
  1. Arrancar la TodoApi.
  2. Ejecutar `dotnet run --project ApiTUI/ApiTUI`.
  3. Seleccionar `Login`, entorno `Demo`, y enviar con F5: 200, JSON indentado, VarsOut `token = Bearer …`.
  4. Seleccionar `Tasks` y enviar con F5: 200 con las tareas.
  5. Parar la TodoApi y enviar: el error de conexión aparece traducido en el panel de respuesta y la app sigue funcionando.
  6. Redimensionar la terminal: la distribución se adapta.
  7. Cancelar con F6 una petición lenta.
  8. Probar `--Language en`.
- `dotnet run --project ApiTUI/ApiTUI -- --Demo true` mantiene la salida de la demo por consola.

## Riesgos / cosas a vigilar
- **API de Terminal.Gui 2.5.0:** la API v2 ha cambiado mucho entre versiones (`Application.Create()` / `IApplication`, `Tabs`, `DropDownList`, `Shortcut`). Hay que consultar el XML de documentación del paquete y no usar la API v1 (`Application.Init()` estático, `TabView`, `ComboBox`), que no existe en esta versión.
- **AOT y trimming:** Terminal.Gui 2.5.0 usa configuración JSON mediante `TuiConfigurationBuilder`. Hay que comprobar sus advertencias en la publicación AOT; si es necesario, desactivar las fuentes de configuración opcionales.
- **Hilos:** no tocar vistas fuera del hilo de la UI; usar siempre `app.Invoke`.
- **Tecla de salida:** la `QuitKey` por defecto de v2 es Esc. Es la convención de Terminal.Gui y se mantiene, pero ojo con que Esc dentro de un `TextView` no cierre la app con cambios sin enviar. Si pasa, se documenta.
- **Editor sin pérdidas:** el formato del editor debe ser sin pérdidas respecto al dominio. Cualquier carácter nuevo que admitan `HeaderName` o `VarName` en el futuro (en especial `/`) obliga a revisar el prefijo `//`.
- **Espacio final:** la diferencia entre `Nombre:` (null) y `Nombre: ` (vacío) depende de un espacio final que no se ve. Se acepta porque `Render` la genera de forma determinista y la red de seguridad evita cambios si no se edita. Hay que documentarlo en la ayuda del editor.
- **Acoplamiento:** las vistas solo hablan con los modelos y controladores de `Ui/Presentation`, nunca con `HttpClient` ni con el almacén directamente.
- **Tamaño de la respuesta:** con cuerpos muy grandes, `TextView` puede ir lento. Se limita la vista a, por ejemplo, 1 MB con un aviso «truncado».

## Fuera de alcance
- Crear, renombrar o borrar colecciones, carpetas, peticiones o entornos desde la UI.
- Editar variables de entorno o colección desde la UI.
- Persistencia JSON en disco: los datos siguen en memoria y se siembran al arrancar.
- Pestañas múltiples de peticiones abiertas, historial, pestaña de parámetros de consulta, autenticación dedicada, scripts y tests al estilo Postman.
- Separar en proyectos por capa.

## Resultado

- La TUI arranca por defecto y la demo de consola conserva el flujo de login y consulta con --Demo true.
- Las pestañas son botones y páginas dentro de vistas de Terminal.Gui. En la prueba interactiva, Tabs de la versión 2.5.0 ocultaba el contenido sin foco y produjo una excepción al cerrar. Se mantiene TextView para editar y consultar los cuerpos.
- Release compiló con cero advertencias. Pasaron 461 pruebas y la comprobación de formato.
- Native AOT para win-x64 se publicó sin avisos IL2xxx ni IL3xxx. El ejecutable abrió en español y salió con Esc.
- En una terminal Windows de 80 × 24 con la TUI en inglés, Login y Tasks devolvieron HTTP 200. Al parar TodoApi, el error de conexión apareció en la respuesta. Un servidor local que retenía la respuesta permitió comprobar la cancelación con F6.
- Docker Desktop construyó la imagen Linux x64 con Native AOT. La TUI abrió en español con -it, redibujó el diseño al cambiar de 80 × 24 a 100 × 30 y siguió aceptando F2 y las flechas. Esc cerró el contenedor de prueba con código 0.
