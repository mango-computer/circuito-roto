using Godot;

/// <summary>
/// Barril explosivo: unos disparos y revienta, dañando a todo lo que haya cerca (también al jugador
/// y a otros barriles: reacción en cadena). Útil contra grupos y para volar barricadas.
/// </summary>
public partial class ExplosiveBarrel : StaticBody3D, IDamageable
{
	[Export] public int MaxHealth { get; set; } = 18;
	[Export] public float BlastRadius { get; set; } = 6.0f;
	[Export] public int BlastDamage { get; set; } = 45;
	/// <summary>Texto flotante sobre el barril (el del tutorial dice "¡Dispárame!").</summary>
	[Export] public string Hint { get; set; } = "";

	public bool IsAlive => _health > 0;

	private int _health;
	private MeshInstance3D _body;
	private static StandardMaterial3D _mat;
	private static StandardMaterial3D _stripe;

	public override void _Ready()
	{
		_health = MaxHealth;
		CollisionLayer = Layers.Destructibles;
		CollisionMask = 0;
		// La colisión es más alta que el barril: los disparos van a la altura del cañón (unos 2,5 m)
		// y si no pasarían por encima.
		AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.8f, Height = 3.4f }, Position = Vector3.Up * 1.7f });
		_mat ??= new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.12f, 0.08f), Metallic = 0.5f, Roughness = 0.45f };
		_stripe ??= new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.8f, 0.1f), EmissionEnabled = true, Emission = new Color(1.0f, 0.7f, 0.1f), EmissionEnergyMultiplier = 1.2f };
		_body = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.7f, Height = 1.6f }, MaterialOverride = _mat, Position = Vector3.Up * 0.8f };
		AddChild(_body);
		_body.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.72f, BottomRadius = 0.72f, Height = 0.25f }, MaterialOverride = _stripe });
		if (Hint != "")
		{
			var label = new Label3D
			{
				Text = Hint,
				FontSize = 72,
				OutlineSize = 16,
				PixelSize = 0.012f,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				Modulate = new Color(1.0f, 0.85f, 0.3f),
				Position = Vector3.Up * 3.2f,
			};
			AddChild(label);
			Tween bob = label.CreateTween().SetLoops();
			bob.TweenProperty(label, "position:y", 3.6f, 0.5).SetTrans(Tween.TransitionType.Sine);
			bob.TweenProperty(label, "position:y", 3.2f, 0.5).SetTrans(Tween.TransitionType.Sine);
		}
	}

	public void TakeHit(HitInfo hit)
	{
		if (!IsAlive)
			return;
		_health -= Mathf.Max(hit.Damage, 1);
		Events.Sparks(hit.Point, -hit.Direction, new Color(1.0f, 0.6f, 0.2f));
		if (_health > 0)
		{
			Tween t = CreateTween();
			t.TweenProperty(_body, "scale", new Vector3(1.15f, 0.9f, 1.15f), 0.05);
			t.TweenProperty(_body, "scale", Vector3.One, 0.08);
			return;
		}
		// Un instante de retraso: las cadenas de barriles estallan en cascada, no a la vez.
		GetTree().CreateTimer(hit.Explosive ? 0.12 : 0.0).Timeout += Explode;
	}

	private void Explode()
	{
		Vector3 at = GlobalPosition + Vector3.Up;
		CollisionLayer = 0;
		Visible = false;
		Combat.Blast(this, at, BlastRadius, BlastDamage, Layers.Player | Layers.Enemies | Layers.Destructibles, true, 20.0f);
		Events.Explosion(at, 1.0f, "ground");
		Events.Shake(0.55f);
		Events.HitStop(0.05f);
		Events.Noise(at, 25.0f);
		QueueFree();
	}
}
