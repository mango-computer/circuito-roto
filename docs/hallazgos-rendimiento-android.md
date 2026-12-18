# Hallazgos de rendimiento: Circuito Roto en Android

Registro vivo de lo aprendido al llevar la demo (Godot 4.8 .NET, C#, 3D ortogonal) a un móvil real.
Material de partida para un futuro skill de rendimiento. Cada hallazgo lleva la evidencia que lo
sostiene; las hipótesis descartadas también se apuntan.

## Dispositivo de prueba

- Xiaomi 24094RAD4G, MediaTek mt6855, GPU **PowerVR B-Series BXM-8-256**, Android 16 (MIUI/HyperOS).
- Pantalla 2400x1080 (apaisada), 7,6 GB de RAM casi llena (3 GB de swap en uso durante las pruebas).
- Godot: renderer Mobile (Vulkan 1.3). En escritorio, Forward+.

## Síntomas iniciales (reportados por el usuario)

1. "Va súper lento": el título se movía a saltos.
2. "Al darle Nueva partida vuelve a reiniciar": nunca llegaba a la partida.
3. "Una demo de 150 MB es súper pesada".

## Herramientas y comandos que funcionaron

| Necesidad | Cómo | Nota |
|---|---|---|
| Conectar por Wi-Fi sin mDNS | `adb pair IP:puerto` y luego `adb connect IP:puerto` | `ufw` activo bloquea mDNS y Android Studio no ve el móvil. El puerto de conexión no sale en la pantalla de vinculación: se encontró con `nc -zv IP 30000-49999`. |
| adb correcto | `~/Android/Sdk/platform-tools/adb` | `/usr/bin/adb` (Debian, v28) no tiene `mdns` y pelea con el servidor del SDK (v37). |
| FPS reales de pantalla | `adb logcat \| grep "hwcomposer.*updateFps"` | En MediaTek, `fps:` y `dur:` del compositor. Un `dur` de 22000 ms delató un fotograma de 22 s. |
| Captura | `adb exec-out screencap -p > f.png` | |
| Datos de la app (`user://`) | `adb shell run-as <paquete> ls -la files/...` | Solo con APK de depuración. Ahí están `shader_cache/` y `vulkan/pipelines.*.cache`. |
| Quién usa la CPU | `adb shell simpleperf record --app <paquete> -e cpu-clock -f 1000 --duration 12 -o /data/local/tmp/x.data` y `simpleperf report -i ... --sort comm,dso` | Sin root, con APK depurable. **Fue la prueba decisiva** (ver hallazgo 7). `top -H` en MIUI da cifras inútiles. |
| Por qué murió el proceso | `adb shell dumpsys activity exit-info <paquete>` | Da `reason` (SIGNALED, EXIT_SELF…) y la señal (`status=11` = SIGSEGV). Logcat no mostraba nada. |
| Registro dentro del juego | `PerfProbe` (core/PerfProbe.cs) | Una línea `PERF` cada 2 s (fps, peor fotograma, GPU, CPU de dibujo, proceso, triángulos, VRAM) y aviso de fotogramas > 0,5 s. `PerfProbe.Measure("paso", ...)` cronometra pasos de carga. |
| Probar sin tocar el móvil | `adb shell run-as <paquete> touch files/autostart` | Una build de depuración empieza partida sola. MIUI bloquea `input tap` (pide el permiso INJECT_EVENTS). |
| Geometría por escena | `tools/RenderStats.cs` con `--rendering-method mobile` | `ViewportGetRenderInfo` separa la pasada visible de la de sombras; también apaga capas (robots, piezas del kit) para atribuir triángulos. |
| Tiempos de carga en escritorio | `tools/LoadTiming.cs` | |

No funcionaron: `debuggerd -b` (pide root); `am start --esa command_line_params res://escena.tscn` (Godot no usó la escena); el emulador con GPU del host (`VK_ERROR_DEVICE_LOST` al dibujar la ciudad) y con SwiftShader (demasiado lento): no sirven para medir.

## Hallazgos

### 1. El título no aplicaba la calidad de móvil
- Evidencia: título a ~7-10 FPS, GPU como límite (hilo principal ~10 % de CPU). Solo el nivel llamaba a `Settings.ApplyQuality`, así que el título usaba el MSAA 4x del proyecto a 2400x1080, además de resplandor y sombras en 4 cortes.
- Arreglo: `ApplyQuality` también en el título.

### 2. FSR no existe en el renderer Mobile
- Evidencia: aviso `FSR1 3D scaling is only available when using the Forward+ renderer`.
- Arreglo: escalado bilineal; 3D al 60 % en modo rendimiento (al 80 % sin él). La interfaz sigue a resolución completa.

### 3. Demasiados triángulos, sobre todo en sombras
- Medido (renderer Mobile, 1600x720): título 198k visibles + 266k en sombras; nivel 304k + 580k (sombra en 4 cortes).
- Los robots de vóxeles (una cara por vóxel) sumaban ~470k triángulos en la escena. Con **greedy meshing** (unir caras contiguas del mismo color) bajan a ~127k, 3,7 veces menos, y se ven igual porque el color es plano por cara.
- Sombra en 2 cortes en lugar de 4 y umbral de LOD 8. Resultado: título 160k en total (antes 464k), nivel 332k (antes 884k). En escritorio la GPU tarda la mitad (4,5 → 2,2 ms).
- Dato curioso: con cámara ortogonal, subir `mesh_lod_threshold` **no** reduce los triángulos visibles, solo los de sombras. Cambiar `DirectionalShadowMaxDistance` (140 → 80) tampoco cambió nada.

### 4. Texturas sin comprimir y sin mipmaps (la trampa de `detect_3d`)
- Evidencia: las 26 texturas del kit (casi todas de 2048²) estaban en `compress/mode=0` (Lossless) con `mipmaps/generate=false`. Godot solo las pasa a VRAM comprimida cuando detecta su uso en 3D **dentro del editor**, y la ciudad se genera con un script, así que esa detección nunca ocurrió. En la GPU eran RGBA8 sin mipmaps: ~16 MB por textura, y se leía la textura entera para pintar edificios de pocos píxeles.
- Arreglo: `compress/mode=2`, `mipmaps/generate=true`, `process/size_limit=1024`, `compress/normal_map=1` en los `_Normal`, `detect_3d/compress_to=0`. Con el editor abierto: editar los `.import` y reimportar por MCP. Las versiones ETC2 ocupan **22 MB en total** (antes, un solo mapa de normales ocupaba 7,9 MB).

### 5. Tamaño del APK: 150 MB → 72 MB
- `architectures/x86_64` estaba activado para el emulador: eran 80 MB de `libgodot_android.so` más el runtime de .NET por duplicado.
- Texturas (hallazgo 4) y piezas del kit que no se usan, quitadas con `exclude_filter`.
- Pendiente: exportar en release (la librería de depuración ocupa 70 MB sin comprimir).

### 6. Luces puntuales de las farolas
- 36 farolas con `OmniLight3D` de 14 m: cada píxel iluminado evalúa varias luces. En modo rendimiento se apagan (el foco emisivo se sigue viendo) y solo vuelven si un final ilumina la ciudad.

### 7. Los bloqueos de ~20 s son el compilador de shaders del driver
- Evidencia: `PerfProbe` midió un fotograma de 22-27 s en el título (`proceso=27579ms`), y otros ~20 s al entrar en la ciudad. Durante el bloqueo, `simpleperf` mostró los `WorkerThread` de Godot en **`/vendor/lib64/mt6855/libusc.so`** y **`libufwriter.so`**: el compilador de shaders de PowerVR, ~90 s de CPU repartidos en 7 hilos.
- Descartado con medidas: cargar la ciudad tarda 232 ms en el móvil, las mallas de robots 30-190 ms cada una, la síntesis de sonido ~600 ms y precalentar efectos 3 ms. El código C# corre solo 2-3 veces más lento que en escritorio.
- Descartado: la búsqueda de letras en fuentes del sistema (el "▼" del diálogo no está en la fuente). Se quitó igualmente, por prudencia: `AllowSystemFallback=false` en la fuente por defecto y la marca dibujada a mano.

### 8. La caché de pipelines no se guardaba porque el juego moría
- Evidencia: `files/vulkan/pipelines.mobile.powervr_b-series_bxm-8-256.cache` se escribió una sola vez y nunca más. Godot la guarda al salir limpiamente o cada `rendering/rendering_device/pipeline_cache/save_chunk_size_mb` (3 MB de serie). Como el proceso moría antes, cada arranque recompilaba todo.
- Arreglo: `save_chunk_size_mb = 0.25`. **En el segundo arranque el título ya no se bloquea** (16,5 FPS, GPU 31,8 ms).

### 9. El cierre era el bucle nativo de la música sintetizada (resuelto)
- Evidencia: `dumpsys activity exit-info` devolvía `reason=2 (SIGNALED) status=11` (SIGSEGV) o `status=6` (SIGABRT), y a veces `EXIT_SELF status=255`. Logcat no tenía tombstone, y `dropbox` y el buffer `crash` estaban vacíos (es probable que el runtime de .NET, Mono, se quede con la señal y escriba en stderr, que Android descarta).
- La pista decisiva fue el **tiempo**: con la caché de pipelines llena, el nivel corría a 30 FPS y aun así moría siempre **~19-20 s después de empezar**, con o sin bloqueo de compilación. La música se sintetiza en código: 8 compases × 4 tiempos × 0,6 s = **19,2 s**, en un `AudioStreamWav` con `LoopMode=Forward` y `LoopEnd=samples.Length`. El proceso caía justo al dar la vuelta el bucle. En escritorio no falla. Hipótesis sin confirmar: lectura fuera del búfer al remuestrear 22050 Hz, que el gestor de memoria de Android (Scudo) detecta y aborta.
- Arreglo: WAV sin bucle nativo; `AudioDirector` relanza las dos pistas en `Finished`. Resultado: 100 s seguidos en la ciudad a 29 FPS de media.
- Cómo se aisló: interruptores de depuración por fichero (`DebugFlags`, `files/debug_<nombre>`) para quitar retrato 3D, partículas, niebla y sombras sin recompilar. Ninguno lo evitó, pero ayudaron a ver que el juego llegaba a funcionar y moría siempre al mismo tiempo.
- Descartados con prueba en el móvil: la silueta de rayos X (stencil), el retrato 3D del diálogo, las partículas de BinbunVFX, la niebla y las sombras.
- Lección para el skill: un fallo que ocurre **a intervalos fijos** apunta a algo con duración (audio en bucle, temporizadores, oleadas), no a la carga.

### 10. Renderer Compatibility (probado en escritorio, no adoptado de momento)
- Los robots salen oscuros y desaturados: el color de vértice y los uniforms por instancia se comportan distinto. Además pierde las estelas y las sub-partículas de las explosiones de BinbunVFX.

### 11. Avisar mientras el driver compila
- En el primer arranque el driver compila durante ~20 s en el título y otros tantos al entrar en la ciudad, y la pantalla se queda quieta. Como un fotograma bloqueado no puede dibujar nada nuevo, se muestra un aviso **antes** del trabajo pesado y se retira unos fotogramas después: "Preparando gráficos…" en el título (solo en móvil) y "Cargando la ciudad…" al empezar partida. Ese aviso también se traga los toques repetidos.

## Estado tras los arreglos (mismo teléfono)

| | Antes | Después |
|---|---|---|
| Título | ~7-10 FPS; 1 FPS en los primeros segundos | ~14-16 FPS (GPU ~31 ms) |
| Nueva partida | Pantalla congelada ~20 s y luego cierre | Entra; la primera vez compila detrás de "Cargando…" |
| Ciudad | Nunca se llegó a ver | ~29-30 FPS estables (GPU ~49 ms), 376k triángulos |
| APK | 150 MB | 72 MB |
| VRAM en la ciudad | (texturas sin comprimir) | ~190 MB |

Pendiente: exportar en release; bajar el coste de GPU del título y de la ciudad (por ejemplo, resolución dinámica, menos luces o geometría del kit); medir la caché de pipelines en una instalación limpia (sin caché previa) y valorar si precompilar materiales en el título; confirmar qué parte del bucle de audio falla en Android.

## Patrones para el skill

- Medir en el dispositivo antes de optimizar. Escritorio y emulador ocultaron los dos problemas principales (driver de shaders y texturas sin mipmaps).
- Separar CPU, GPU y driver: `PerfProbe` (proceso frente a GPU), `hwcomposer` (FPS reales) y `simpleperf --sort dso` (qué librería quema CPU).
- Cuando el proceso muere sin logs, preguntar a `exit-info`.
- Revisar la importación de texturas de kits generados por script: `detect_3d` solo actúa en el editor.
- Atribuir triángulos por capa: visible frente a sombras, y apagando grupos.
- En GPUs con compiladores lentos: guardar la caché de pipelines a menudo, poner una pantalla de carga y reducir el número de shaders distintos.
- Un cierre a intervalos fijos tras arrancar (aquí 19,2 s) apunta a algo con duración (audio en bucle, temporizadores), no a la carga.
- Interruptores de depuración por fichero (`user://debug_*`) permiten aislar causas en el dispositivo sin recompilar. Un autoinicio por fichero permite probar cuando el sistema no deja inyectar toques.
- Comprobar el renderer de destino antes de usar funciones solo de Forward+ (FSR, SSAO, estelas de partículas en Compatibility).
