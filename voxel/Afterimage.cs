using Godot;

/// <summary>Silueta fantasma de un robot (estela de la esquiva): copia sus mallas y se desvanece.</summary>
public partial class Afterimage : Node3D
{
	private StandardMaterial3D _mat;

	public static void Spawn(RobotRig rig, Color color, double fade = 0.28)
	{
		var ghost = new Afterimage();
		Combat.SceneRoot(rig.GetParent()).AddChild(ghost);
		ghost._mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = color,
		};
		foreach (Node node in rig.FindChildren("*", "MeshInstance3D", true, false))
		{
			var source = (MeshInstance3D)node;
			var copy = new MeshInstance3D
			{
				Mesh = source.Mesh,
				MaterialOverride = ghost._mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			ghost.AddChild(copy);
			copy.GlobalTransform = source.GlobalTransform;
		}
		Tween tween = ghost.CreateTween();
		tween.TweenProperty(ghost._mat, "albedo_color:a", 0.0f, fade);
		tween.TweenCallback(Callable.From(ghost.QueueFree));
	}
}
