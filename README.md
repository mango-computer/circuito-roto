# Circuito Roto

![Circuito Roto: pelea contra el Gólem en la Plaza Central, la pantalla de título y el Polígono Industrial](docs/portada.jpg)

Demo creada por Jose Andres Morales.

Demo 3D de acción con **vista ortogonal** hecha en **Godot 4.8 con C#**. Eres T-7, un robot de
mantenimiento que despierta en una ciudad tomada por NODO, la inteligencia que la gestionaba.
Reinicia los tres repetidores de señal, decide qué hacer con las máquinas que encuentras y
enfréntate al Gólem en la Plaza Central. Tres finales según lo que digas y hagas.

## Cómo jugar

Antes de abrirlo por primera vez, descarga los robots (ver [Robots de vóxeles](#robots-de-vóxeles)).

```bash
PATH=$HOME/dotnet10:$PATH dotnet build "Circuito Roto.csproj"
~/godot/godot.sh --path .
```

| Acción | Teclado y ratón | Mando |
|---|---|---|
| Mover | WASD / flechas | Stick izquierdo |
| Apuntar | Ratón | Stick derecho |
| Disparar (cuidado con el calor) | Clic izquierdo / J | Gatillo derecho |
| Esquivar (invulnerable un instante) | Espacio / Mayús | A / RB |
| Pulso EMP (aturde, destruye proyectiles) | Clic derecho / Q | LB / gatillo izquierdo |
| Interactuar | E | Y |
| Pausa | Esc / P | Start |
| Ver el estado de la IA | F3 | — |

Consejos: los círculos rojos del suelo avisan de un impacto; los obuses y misiles se pueden
derribar a tiros; el luchador tiene escudo frontal (flanquéalo o usa el pulso); los barriles
rojos explotan en cadena.

### En Android

Controles táctiles de doble stick (aparecen solos al tocar la pantalla; en el PC se pueden forzar en
Opciones → Controles táctiles → Siempre):

- **Stick izquierdo** (aparece donde apoyas el pulgar): moverse.
- **Stick derecho**: apuntar y disparar, con asistencia hacia el enemigo más cercano en esa dirección.
- **ESQUIVAR**, **PULSO** y **USAR** (solo cuando hay algo con lo que interactuar) a la derecha; **II** pausa.
- Un toque en el cuadro de diálogo pasa a la siguiente línea; las opciones se eligen tocándolas.

En móvil se usa el renderizador Mobile, el modo rendimiento viene activado y el teléfono vibra al
recibir daño. Para generar el APK hacen falta las plantillas de exportación de Godot 4.8 .NET
(Editor → Gestionar plantillas de exportación → Descargar e instalar). Después:

```bash
mkdir -p build/android && ~/godot/godot.sh --headless --path . --export-debug "Android" build/android/CircuitoRoto.apk
```

El preset `Android` exporta arm64-v8a (teléfonos) y x86_64 (emulador), con el keystore de
depuración configurado en el editor. Para la tienda hace falta un keystore de publicación.

## Qué hay en la demo

- **Ciudad** generada con el Downtown City MegaKit: Taller (tutorial), Mercado, Oficinas,
  Polígono Industrial, Puerto (con agua y contenedores) y Plaza Central. Barreras de energía
  que se abren al reiniciar cada repetidor. Los edificios que tapan al jugador se vuelven
  translúcidos y, si aun así queda oculto, se ve su silueta.
- **Robots de vóxeles** cargados de los `.vox` originales por un cargador propio en C#: piernas y
  torso separados (el torso apunta mientras las piernas caminan), luces emisivas de MagicaVoxel,
  destello al recibir daño y rotura en cubos al morir.
- **Enemigos**: explorador (embiste), aracnodroide (ráfagas manteniendo distancia), tanque
  (artillería con aviso y pisotón), luchador (escudo frontal y golpe), guardián (torreta) y el
  **Gólem** (jefe con tres fases: golpe, embestida, lluvia de misiles, láser y refuerzos).
- **Repetidores**: hay que quedarse cerca mientras sube la señal y aguantar oleadas.
- **Diálogos con elecciones** y retrato 3D del robot que habla: Chispa, Cargo (tienda de
  mejoras), el Vigía y NODO. La confianza de Chispa, la compasión y lo que sabes del núcleo
  deciden qué finales puedes elegir (reinicio, simbiosis o demolición).
- **Mejoras** con chatarra: bláster, refrigeración, blindaje y pulso.
- **Audio sintetizado** en C# (efectos y dos bucles de música que se cruzan con el combate).
- **Radio de Chispa**: pistas al pasar por las calles sin detener la partida.
- **Autoguardado** en estaciones de carga y repetidores (escritura atómica con copia `.bak`) y
  botón **Continuar** en el título.
- **El final se ve en la ciudad**: cae la noche y las farolas se encienden en cadena, o la ciudad
  se queda a oscuras.
- Título, pausa, opciones (volumen, pantalla completa, modo rendimiento), derrota con reaparición
  en la última estación de carga y pantalla de final con estadísticas.

## Arquitectura

El proyecto se apoya en dos patrones:

1. **Máquinas de estados** (`core/StateMachine.cs`): genérica, en C# puro, con transiciones
   encoladas (nunca reentra en Enter/Exit), salidas globales (muerte, aturdimiento, diálogo) y
   eventos que el estado actual decide si atiende. La usan:
   - el flujo del juego (`core/GameFlow.cs`: título, jugando, pausa, diálogo, derrota, victoria);
   - el jugador (`player/PlayerStates.cs`), su arma (lista, disparando, purgando) y su pulso;
   - cada enemigo (`enemies/EnemyStates.cs` + su ataque);
   - el jefe, como máquina jerárquica (el estado Pelea contiene la máquina de ataques);
   - repetidores, barreras y el resto de objetos con comportamiento.
2. **Bus de eventos** (`core/Events.cs`, autoload `Events`): quien provoca algo lo anuncia y no
   sabe quién escucha. La cámara tiembla, suena el audio, el HUD cambia, la IA oye el ruido y
   el guion (`level/StoryDirector.cs`) avanza sin que esos sistemas se conozcan.

```
core/       StateMachine, Events, GameState, GameFlow, InputBindings, Settings
voxel/      lector .vox, mallado, RobotRig (animación procedural), restos, silueta
player/     jugador, estados, arma y pulso
enemies/    base Enemy (percepción, navegación), estados comunes, 5 enemigos y el Gólem
world/      repetidor, barreras, estaciones, barriles, barricadas, NPC, contenedores...
fx/         cámara, explosiones (pool de BinbunVFX), hit-stop, audio sintetizado
dialogue/   runner y evaluador de expresiones, caja con retrato 3D, guiones en data/*.json
level/      city.tscn (generada), StoryDirector, arena de pruebas
ui/         HUD, menús, título
tools/      CityBuilder, Playtest (bot), RobotGallery, script de importación del MegaKit
tests/      pruebas automáticas en C#
```

## Herramientas y pruebas

```bash
# Pruebas automáticas (máquina de estados, diálogos, mundo, combate, ruta y ritmo del mapa)
~/godot/godot.sh --headless --path . --script res://tests/GodotTestRunner.cs
# Regenerar la ciudad (sobrescribe level/city.tscn)
~/godot/godot.sh --headless --path . --script res://tools/CityBuilder.cs
# Bot que juega la partida entera y guarda capturas en shots/
~/godot/godot.sh --path . --script res://tools/Playtest.cs -- story
```

Otros escenarios del bot (`-- <nombre>`): `arena`, `combat`, `tour` (capturas de cada distrito),
`route` (recorre la ciudad por la malla de navegación y avisa de atascos), `tutorial`, `continue`
(guarda, sale al título y continúa), `endings`, `perf` (FPS en la escena más cargada) y `boss`.
La galería de robots: `~/godot/godot.sh --path . --script res://tools/RobotGallery.cs`.

## Recursos y licencias

- Downtown City MegaKit (Quaternius), CC0: `assets/city`.
- Explosion FX Free (BinbunVFX), CC0: `assets/vfx`.
- Robots de vóxeles (`assets/robots/*.vox`): de **Max Parata**,
  [Voxel Robot assets for free](https://maxparata.itch.io/voxel-mechas). Se pueden usar en
  cualquier proyecto, pero el autor no permite redistribuirlos, así que **no están en este
  repositorio**: descárgalos tú (ver abajo).
- Addon `godot_ai` (MIT): `addons/godot_ai`.

### Robots de vóxeles

1. Descarga gratis los nueve robots de <https://maxparata.itch.io/voxel-mechas> («Name your own
   price», sirve 0 €): Mecha 01, Mech Golem, Quadruped Tank, Field Fighter, Mecha Trooper,
   MobileStorageBot, Companion-bot, Recon bot y Arachnodroid.
2. De cada archivo, copia solo el `.vox` de la carpeta `Package/` a `assets/robots/`. Los nombres
   deben quedar así: `Arachnoid.vox`, `Companion-bot.vox`, `FieldFighter.vox`, `Mecha01.vox`,
   `MechaGolem.vox`, `MechaTrooper.vox`, `MobileStorageBot.vox`, `QuadrupedTank.vox` y
   `ReconBot.vox`.

Gracias a Max Parata por los robots.

## Galería

Una partida de principio a fin (capturas del juego a 1280x720):

<table>
  <tr>
    <td width="33%" align="center"><a href="docs/galeria/01-titulo.jpg"><img src="docs/galeria/01-titulo.jpg" alt="Pantalla de título"></a><br><sub>1. Pantalla de título</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/02-taller.jpg"><img src="docs/galeria/02-taller.jpg" alt="Chispa despierta a T-7 en el taller"></a><br><sub>2. Chispa despierta a T-7 en el taller</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/03-repetidor-mercado.jpg"><img src="docs/galeria/03-repetidor-mercado.jpg" alt="Defender el repetidor del Mercado"></a><br><sub>3. Defender el repetidor del Mercado</sub></td>
  </tr>
  <tr>
    <td width="33%" align="center"><a href="docs/galeria/04-decisiones.jpg"><img src="docs/galeria/04-decisiones.jpg" alt="Decidir qué hacer con las máquinas"></a><br><sub>4. Decidir qué hacer con las máquinas</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/05-puerto.jpg"><img src="docs/galeria/05-puerto.jpg" alt="El repetidor del Puerto, bajo ataque"></a><br><sub>5. El repetidor del Puerto, bajo ataque</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/06-nodo.jpg"><img src="docs/galeria/06-nodo.jpg" alt="NODO espera en la Plaza Central"></a><br><sub>6. NODO espera en la Plaza Central</sub></td>
  </tr>
  <tr>
    <td width="33%" align="center"><a href="docs/galeria/07-golem-fase-2.jpg"><img src="docs/galeria/07-golem-fase-2.jpg" alt="Fase 2 del Gólem: NODO llama a refuerzos"></a><br><sub>7. Fase 2 del Gólem: NODO llama a refuerzos</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/08-final.jpg"><img src="docs/galeria/08-final.jpg" alt="Uno de los tres finales"></a><br><sub>8. Uno de los tres finales</sub></td>
    <td width="33%" align="center"><a href="docs/galeria/09-android-tactil.jpg"><img src="docs/galeria/09-android-tactil.jpg" alt="Controles táctiles de doble stick (Android)"></a><br><sub>9. Controles táctiles de doble stick (Android)</sub></td>
  </tr>
</table>
