@tool
extends EditorScenePostImport
## Script de importación de los glTF del Downtown City MegaKit.
## Los edificios guardan máscaras de desgaste en COLOR_0 (rojo puro en algunos vértices) y el
## importador glTF las usa como albedo, así que las bases salen teñidas de rojo. Aquí se desactiva.
## (Es GDScript porque es una herramienta del editor; el código del juego está en C#.)


func _post_import(scene: Node) -> Object:
	for node in scene.find_children("*", "MeshInstance3D", true, false):
		var mesh := (node as MeshInstance3D).mesh
		if mesh == null:
			continue
		for i in mesh.get_surface_count():
			var mat := mesh.surface_get_material(i) as BaseMaterial3D
			if mat:
				mat.vertex_color_use_as_albedo = false
	return scene
