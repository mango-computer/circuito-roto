using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>Diálogos: validación de todos los guiones, recorridos completos y efectos en la partida.</summary>
public class DialogueTests
{
	private const string DataDir = "res://dialogue/data";

	private static IEnumerable<string> GraphFiles() =>
		DirAccess.GetFilesAt(DataDir).Where(f => f.EndsWith(".json")).Select(f => $"{DataDir}/{f}");

	private static HashSet<string> Declared()
	{
		GameState.Instance.NewGame();
		var declared = new HashSet<string>(GameState.Instance.Story.Keys);
		declared.UnionWith(DialogueManager.GameVars);
		return declared;
	}

	[GodotTest]
	public static void GraphsAreValid(TestContext t)
	{
		var declared = Declared();
		var speakers = DialogueManager.Instance.Speakers;
		var files = GraphFiles().ToList();
		t.Check(files.Count >= 9, $"hay conversaciones ({files.Count})");
		foreach (string path in files)
		{
			List<string> problems = Validate(JsonData.Load<DialogueGraph>(path), declared, speakers);
			foreach (string p in problems)
				GD.PrintErr($"{path}: {p}");
			t.Check(problems.Count == 0, $"{path.GetFile()} es válido ({problems.Count} problemas)");
		}
	}

	[GodotTest]
	public static void StoryDirectorDialoguesExist(TestContext t)
	{
		foreach (string id in new[] { "intro", "tutorial_done", "relay1_done", "relay2_done", "relays_all", "boss_intro", "boss_end", "cargo", "vigia" })
			t.Check(FileAccess.FileExists(DialogueManager.PathOf(id)), $"existe {id}.json");
	}

	/// <summary>Recorre un diálogo con el runner eligiendo la primera opción que contenga alguna clave.</summary>
	private static List<string> Walk(string id, Dictionary<string, object> vars, params string[] prefer)
	{
		var commands = new List<string>();
		var runner = new DialogueRunner(DialogueManager.Instance.LoadGraph(id), vars, DialogueManager.LookupGameVar);
		runner.CommandIssued += (c, a) =>
		{
			commands.Add(a == "" ? c : $"{c}:{a}");
			if (c != "win" && c != "boss_fight")
				DialogueManager.Instance.RunCommand(c, a);
		};
		runner.Start();
		for (int guard = 0; guard < 100 && !runner.IsFinished; guard++)
		{
			if (runner.WaitingContinue)
			{
				runner.Advance();
				continue;
			}
			var texts = runner.Choices.Select(c => c.Text).ToList();
			int pick = 0;
			foreach (string key in prefer)
			{
				int i = texts.FindIndex(x => x.Contains(key));
				if (i >= 0)
				{
					pick = i;
					break;
				}
			}
			runner.Choose(pick);
		}
		return commands;
	}

	[GodotTest]
	public static void KindRouteUnlocksSymbiosis(TestContext t)
	{
		GameState gs = GameState.Instance;
		gs.NewGame();
		var vars = gs.Story;
		Walk("intro", vars, "quién eres", "Vienes conmigo");
		t.Equal(2.0, vars["chispa_trust"], "intro amable: +2 de confianza");
		Walk("cargo", vars, "Chispa responde", "Qué sabes de NODO", "Nada por ahora");
		t.Equal(true, vars["knows_core"], "Cargo cuenta lo del núcleo si Chispa responde");
		Walk("relay1_done", vars, "Intentaré");
		Walk("vigia", vars, "Liberarlo");
		t.Equal("liberado", vars["vigia_choice"], "Vigía liberado");
		t.Check((double)vars["mercy"] >= 2, "compasión >= 2");
		t.Check((double)vars["chispa_trust"] >= 4, "confianza >= 4");
		var end = new DialogueRunner(DialogueManager.Instance.LoadGraph("boss_end"), vars, DialogueManager.LookupGameVar);
		end.Start();
		end.Advance();
		var options = end.Choices.Select(c => c.Text).ToList();
		t.Check(options.Any(o => o.Contains("Fusionar")), "el final de simbiosis está disponible");
		t.Check(options.Any(o => o.Contains("Reiniciar")), "el final de reinicio está disponible");
		List<string> cmds = Walk("boss_end", vars, "Fusionar");
		t.Check(cmds.Contains("win:simbiosis"), "elegir fusionar gana con 'simbiosis'");
	}

	[GodotTest]
	public static void HarshRouteOnlyAllowsDemolition(TestContext t)
	{
		GameState gs = GameState.Instance;
		gs.NewGame();
		var vars = gs.Story;
		Walk("intro", vars, "Al grano", "Entendido");
		Walk("relay1_done", vars, "Son máquinas");
		Walk("vigia", vars, "Desguazarlo");
		var end = new DialogueRunner(DialogueManager.Instance.LoadGraph("boss_end"), vars, DialogueManager.LookupGameVar);
		end.Start();
		end.Advance();
		var options = end.Choices.Select(c => c.Text).ToList();
		t.Equal(1, options.Count, "sin saber del núcleo ni compasión solo queda una opción");
		t.Check(options[0].Contains("Destruir"), "la opción es destruir");
		t.Equal(30, gs.Scrap, "desguazar al Vigía da 30 de chatarra");
	}

	[GodotTest]
	public static void ShopBuysUpgradesAndChargesScrap(TestContext t)
	{
		GameState gs = GameState.Instance;
		gs.NewGame();
		gs.Story["cargo_met"] = true;
		gs.Story["knows_core"] = true;
		gs.AddScrap(100);
		var cmds = Walk("cargo", gs.Story, "Mejorar bláster", "Nada por ahora");
		// Compra mientras pueda: 35 + 50 = 85 de 100.
		t.Equal(2, gs.UpgradeLevel("blaster"), "dos niveles de bláster");
		t.Equal(15, gs.Scrap, "chatarra descontada");
		t.Check(cmds.Count(c => c == "buy_upgrade:blaster") == 2, "dos órdenes de compra");
	}

	[GodotTest]
	public static async Task ManagerFreezesPlayAndResumes(TestContext t)
	{
		GameState.Instance.NewGame();
		t.Check(DialogueManager.Instance.Start("vigia"), "se abre el diálogo");
		await t.ProcessFrames(2);
		t.Equal("DialogueState", GameFlow.Instance.CurrentState, "GameFlow pasa a Diálogo");
		t.Check(!GameFlow.Instance.CanPlayerAct, "el jugador no puede actuar");
		DialogueManager.Instance.Finish();
		await t.ProcessFrames(2);
		t.Equal("PlayingState", GameFlow.Instance.CurrentState, "vuelve a Jugando al cerrar");
	}

	private static List<string> Validate(DialogueGraph graph, HashSet<string> declared, Dictionary<string, SpeakerData> speakers)
	{
		var problems = new List<string>();
		if (graph == null)
			return new List<string> { "no se pudo leer" };
		var nodes = graph.Nodes;
		if (!nodes.ContainsKey(graph.Start))
			problems.Add($"start «{graph.Start}» no existe");

		void CheckExpr(string where, string expr)
		{
			if (string.IsNullOrEmpty(expr))
				return;
			string err = DialogueExpr.CheckSyntax(expr);
			if (err != "")
				problems.Add($"{where}: «{expr}»: {err}");
			foreach (string n in DialogueExpr.NamesIn(expr).Where(n => !declared.Contains(n)))
				problems.Add($"{where}: variable no declarada «{n}»");
		}
		void CheckSets(string where, Dictionary<string, JsonElement> sets)
		{
			if (sets == null)
				return;
			foreach (var (key, value) in sets)
			{
				if (!declared.Contains(key) || DialogueManager.GameVars.Contains(key))
					problems.Add($"{where}: asigna «{key}», que no está en vars.json");
				if (value.ValueKind == JsonValueKind.String)
					CheckExpr($"{where} set {key}", value.GetString());
			}
		}
		void CheckDo(string where, List<string> commands)
		{
			if (commands == null)
				return;
			foreach (string entry in commands)
			{
				string[] parts = entry.Split(':', 2);
				if (!DialogueManager.Commands.Contains(parts[0]))
					problems.Add($"{where}: orden desconocida «{parts[0]}»");
				else if (parts[0] == "buy_upgrade" && !(parts.Length > 1 && GameState.UpgradeIds.Contains(parts[1])))
					problems.Add($"{where}: mejora desconocida «{entry}»");
			}
		}

		foreach (var (id, node) in nodes)
		{
			int exits = (node.Choices != null ? 1 : 0) + (node.Next != null ? 1 : 0) + (node.End ? 1 : 0) + (node.Branch != null ? 1 : 0);
			if (exits != 1)
				problems.Add($"{id}: necesita una sola salida (choices/next/end/branch), tiene {exits}");
			if (!string.IsNullOrEmpty(node.Speaker) && !speakers.ContainsKey(node.Speaker))
				problems.Add($"{id}: personaje «{node.Speaker}» no está en speakers.json");
			CheckSets(id, node.Set);
			CheckDo(id, node.Do);
			if (node.Next != null && !nodes.ContainsKey(node.Next))
				problems.Add($"{id}: next «{node.Next}» no existe");
			if (node.Choices != null && node.Line == null)
				problems.Add($"{id}: tiene opciones pero ninguna línea");
			for (int i = 0; i < (node.Choices?.Count ?? 0); i++)
			{
				DialogueChoice c = node.Choices[i];
				string where = $"{id} opción {i}";
				if (!nodes.ContainsKey(c.To ?? ""))
					problems.Add($"{where}: destino «{c.To}» no existe");
				if (string.IsNullOrEmpty(c.Text))
					problems.Add($"{where}: sin texto");
				CheckExpr(where + " if", c.If);
				CheckSets(where, c.Set);
				CheckDo(where, c.Do);
			}
			for (int i = 0; i < (node.Branch?.Count ?? 0); i++)
			{
				if (!nodes.ContainsKey(node.Branch[i].To ?? ""))
					problems.Add($"{id} branch {i}: destino no existe");
				CheckExpr($"{id} branch {i}", node.Branch[i].If);
			}
			if (node.Branch is { Count: > 0 } && node.Branch[^1].If != null)
				problems.Add($"{id}: el último caso de branch no tiene «if» (es el de por defecto)");
		}

		var seen = new HashSet<string>();
		var stack = new Stack<string>();
		stack.Push(graph.Start);
		while (stack.Count > 0)
		{
			string id = stack.Pop();
			if (id == null || !nodes.TryGetValue(id, out DialogueNode node) || !seen.Add(id))
				continue;
			foreach (DialogueChoice c in node.Choices ?? new())
				stack.Push(c.To);
			foreach (DialogueCase b in node.Branch ?? new())
				stack.Push(b.To);
			if (node.Next != null)
				stack.Push(node.Next);
		}
		problems.AddRange(nodes.Keys.Where(id => !seen.Contains(id)).Select(id => $"{id}: inalcanzable desde start"));
		return problems;
	}
}
