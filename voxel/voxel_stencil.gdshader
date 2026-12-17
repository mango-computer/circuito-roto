// Igual que voxel.gdshader, pero marca con un 2 en el búfer de plantilla los píxeles donde el robot
// se ve. La silueta (xray.gdshader) se dibuja solo donde no hay esa marca: así no tiñe las partes
// del robot que se tapan a sí mismas, solo las que tapa otra cosa.
shader_type spatial;
render_mode cull_back;
stencil_mode write, compare_always, 2;

#include "res://voxel/voxel_common.gdshaderinc"
