using System.Collections.Generic;
using Godot;

/// <summary>Núcleo: máquina de estados genérica y bus de eventos.</summary>
public class CoreTests
{
	private sealed class Owner
	{
		public readonly List<string> Log = new();
		public bool Dead;
	}

	private sealed class A : State<Owner>
	{
		public override void Enter() => Owner.Log.Add("enter A");
		public override void Exit() => Owner.Log.Add("exit A");
		public override void Update(double delta)
		{
			if (TimeInState >= 1.0)
				Go<B>();
		}
		public override bool OnEvent(string name, object data)
		{
			if (name != "jump")
				return false;
			Go<C>();
			return true;
		}
	}

	private sealed class B : State<Owner>
	{
		// Pide otro cambio en su Enter: la máquina debe encadenarlo sin reentrar.
		public override void Enter()
		{
			Owner.Log.Add("enter B");
			Go<C>();
		}
		public override void Exit() => Owner.Log.Add("exit B");
	}

	private sealed class C : State<Owner>
	{
		public override void Enter() => Owner.Log.Add("enter C");
		public override void Exit() => Owner.Log.Add("exit C");
	}

	private sealed class Dead : State<Owner>
	{
		public override void Enter() => Owner.Log.Add("enter Dead");
	}

	[GodotTest]
	public static void StateMachineChainsAndQueues(TestContext t)
	{
		var owner = new Owner();
		var m = new StateMachine<Owner>(owner, "prueba").Add(new A()).Add(new B()).Add(new C()).Add(new Dead());
		int changes = 0;
		m.Changed += (_, _) => changes++;
		m.Start<A>();
		t.Check(m.Is<A>(), "arranca en A y ejecuta su Enter");
		m.Update(0.5);
		t.Check(m.Is<A>(), "sigue en A antes del segundo");
		m.Update(0.6);
		t.Check(m.Is<C>(), "A → B → C encadenado en un mismo Update");
		t.Equal("enter A,exit A,enter B,exit B,enter C", string.Join(",", owner.Log), "orden de Enter/Exit");
		t.Equal(3, changes, "tres cambios anunciados");
	}

	[GodotTest]
	public static void StateMachineEventsAndGlobals(TestContext t)
	{
		var owner = new Owner();
		var m = new StateMachine<Owner>(owner).Add(new A()).Add(new C()).Add(new B()).Add(new Dead())
			.AddGlobal<Dead>(() => owner.Dead);
		m.Start<A>();
		t.Check(!m.Send("nada"), "un evento desconocido no se atiende");
		t.Check(m.Send("jump"), "A atiende 'jump'");
		t.Check(m.Is<C>(), "el evento provoca la transición");
		owner.Dead = true;
		m.Update(0.1);
		t.Check(m.Is<Dead>(), "la salida global gana desde cualquier estado");
		m.Update(0.1);
		t.Check(m.Is<Dead>(), "no reentra si ya está en el estado global");
		m.Force<A>();
		t.Check(m.Is<A>(), "Force cambia al momento fuera de un Update");
	}

	[GodotTest]
	public static void EventBusReachesListeners(TestContext t)
	{
		string got = "";
		void Handler(string channel) => got = channel;
		Events.Bus.TriggerFired += Handler;
		Events.Trigger("prueba");
		Events.Bus.TriggerFired -= Handler;
		t.Equal("prueba", got, "TriggerFired llega al oyente");
	}
}
