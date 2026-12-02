# Plan: Ajustes de la revisión de la TUI estilo Postman

Fecha: 2026-12-02
Estado: implementado y verificado.

## Objetivo

Corregir los detalles menores encontrados al revisar la implementación de `plans/2026-12-02-tui-estilo-postman.md` (cambios aún sin commitear) antes del commit.

## Contexto

- `ApiTUI/ApiTUI/Ui/Views/MainWindow.cs` desactiva `CS0618` (API obsoleta) en todo el fichero con `#pragma warning disable/restore`.
- `ApiTUI/ApiTUI/Adapters/Persistence/DemoWorkspaceSeeder.cs` tiene `using static ApiTUI.SendApiRequestConsoleDemo;`, que no se usa y hace depender la persistencia de la demo de consola.
- `ApiTUI/ApiTUI/Ui/Presentation/EditorLineFormat.cs`:
  - `Parse` exige un espacio tras el separador. `Content-Type:application/json` o `token=abc` dan error de línea.
  - `Escape` escapa todos los caracteres sustitutos, así que los emojis válidos se ven como `😀` en el editor.
- Esc es la `QuitKey` por defecto de Terminal.Gui y cierra la app sin aviso, aunque haya cambios sin enviar en el editor.

## Pasos

1. **`MainWindow.cs` — `CS0618`**
   - Localizar exactamente qué miembros obsoletos se usan: compilar sin el `#pragma` y leer los avisos.
   - Si existe un sustituto no obsoleto en Terminal.Gui 2.5.0 (según el XML de documentación del paquete), usarlo y quitar el `#pragma`.
   - Si no existe, limitar el `#pragma` a las líneas concretas con un comentario que explique por qué.
2. **`DemoWorkspaceSeeder.cs`:** eliminar el `using static ApiTUI.SendApiRequestConsoleDemo;`. Comprobar que la persistencia no referencia `SendApiRequestConsoleDemo`; la dependencia debe ir de la demo al seeder, no al revés.
3. **`EditorLineFormat.Parse` — separador sin espacio**
   - Si lo que sigue al separador no empieza por espacio y no está vacío, todo el resto es el valor escapado (`Nombre:valor` → `valor`, `nombre=valor` → `valor`).
   - Se mantiene:
     - `Nombre:` exacto → null.
     - `Nombre: ` → vacío.
     - `Nombre: x` → `x` (el primer espacio es el separador).
   - `Render` no cambia: sigue escribiendo `Nombre: valor`, así que la ida y vuelta se conserva.
   - En VarsOut, el nombre sigue terminando en `=` o en ` =`.
4. **`EditorLineFormat.Escape` — emojis**
   - Escapar solo los sustitutos **desparejados**. Un par alto + bajo válido se escribe tal cual.
   - Los caracteres de control, ` ` y ` ` se siguen escapando.
5. **Esc con cambios sin enviar**
   - Al pedir la salida (Esc, menú Archivo → Salir o la `Shortcut` de salir), si el editor tiene cambios sin enviar, mostrar `MessageBox.Query` con «Hay cambios sin enviar. ¿Salir?» (Sí / No).
   - Un cambio sin enviar es un texto del editor distinto del que renderiza `RequestEditorModel.FromRequest` para la petición cargada.
   - Si no hay cambios, se sale directamente. La cancelación desde el host (`ApplicationStopping`) no pregunta.
   - Usar el mecanismo de Terminal.Gui 2.5.0 para interceptar la salida (evento de cierre o `QuitKey` del runnable, según el XML). No reasignar la tecla.
   - Textos nuevos en `UiMessageKeys`, `Messages.resx` y `Messages.en.resx`.
6. **Tests** (`TuiPresentationTests.cs`)
   - `Content-Type:application/json` → valor `application/json`.
   - `token=abc` → `abc`.
   - `Nombre:` → null y `Nombre: ` → vacío, que no cambian.
   - Una cadena con un emoji válido se renderiza literal y la ida y vuelta se conserva.
   - Un sustituto desparejado se sigue escapando y hace ida y vuelta.
   - La detección de «cambios sin enviar» vive en un método puro de `RequestEditorModel` (por ejemplo, `HasChangesComparedTo(ApiRequest)`), con su test.

## Verificación

- `dotnet build ApiTUI/ApiTUI.slnx --configuration Release` sin advertencias y sin `#pragma` de archivo completo.
- `dotnet test ApiTUI/ApiTUI.slnx -c Release`.
- `dotnet format ApiTUI/ApiTUI.slnx --verify-no-changes`.
- Publicación Native AOT para win-x64 sin advertencias IL2xxx/IL3xxx.
- Prueba manual:
  1. Escribir `Accept:application/json` y enviar: funciona.
  2. Editar la URL y pulsar Esc: aparece la confirmación.
  3. Sin cambios, Esc sale directamente.

## Riesgos / cosas a vigilar

- No romper `Parse(Render(x)) == x`.
- Interceptar Esc no debe impedir que Esc cierre menús, desplegables o diálogos abiertos: solo se pregunta al cerrar la ventana principal.

## Fuera de alcance

- Cambiar la `QuitKey`.
- Nuevas funciones de la TUI.
- El commit.

## Resultado

- CS0618 queda acotado a la construcción de TextView. La alternativa indicada por el compilador pertenece a otro paquete.
- El editor admite el separador sin espacio, conserva nulo y vacío y muestra los pares UTF-16 válidos sin escapar. Los sustitutos aislados siguen usando escapes.
- Esc, Archivo → Salir y el acceso de la barra de estado comparten la confirmación. No es la opción por defecto. Esc cierra primero los menús, los desplegables o el diálogo activo.
- Release compiló con cero advertencias. Pasaron 470 pruebas, la comprobación de formato y Native AOT para win-x64 sin avisos IL2xxx ni IL3xxx.
- En la terminal, Login con Accept:application/json devolvió HTTP 200. Se comprobó el cierre directo sin cambios y la confirmación tras editar la URL, incluido conservar la edición y salir al confirmar.
