For any game-development task, load the `router` skill first and follow the skill it points to.

## Godot en esta máquina

- Proyecto Godot 4.8 (build .NET/mono) escrito en C# (.NET 10, `Circuito Roto.csproj`). Solo el plugin `addons/godot_ai`, el script de importación `tools/megakit_import.gd` y las explosiones de `assets/vfx` (BinbunVFX) están en GDScript.
- Godot no compila C# al ejecutar: haz `dotnet build "Circuito Roto.csproj"` (con `~/dotnet10` en el PATH) antes de cualquier ejecución sin ventana.
- Lanza Godot siempre con `~/godot/godot.sh`, nunca con el binario directamente (exporta `DOTNET_ROOT=~/dotnet10`).
- Pruebas: `~/godot/godot.sh --headless --path . --script res://tests/GodotTestRunner.cs` (skill `godot-csharp-headless-testing`).
- La ciudad se genera con `~/godot/godot.sh --headless --path . --script res://tools/CityBuilder.cs`; regenerarla sobrescribe `level/city.tscn`.
- Con el editor abierto, cambia `project.godot` (autoloads, ajustes) a través del MCP `godot-ai`: el editor reescribe el archivo y pisaría los cambios hechos a mano.
- Android: preset "Android" en `export_presets.cfg` (incluye `*.vox` y `*.json`, que no son recursos). Exportar necesita las plantillas 4.8.stable.mono y `Circuito Roto.sln`. Sin ventana la vista raíz mide 64x64: las pruebas de toques fijan `Root.Size` y entregan los eventos con `PushInput`.
