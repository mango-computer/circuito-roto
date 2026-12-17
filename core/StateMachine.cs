using System;
using System.Collections.Generic;

/// <summary>
/// Estado de una <see cref="StateMachine{T}"/>. Clase C# pura (no es un nodo), así se puede
/// probar sin escena. Un estado nunca asigna el estado actual: pide el cambio con <see cref="Go{TState}"/>
/// y la máquina lo aplica cuando termina la llamada en curso.
/// </summary>
public abstract class State<T> where T : class
{
	public T Owner { get; private set; }
	public StateMachine<T> Machine { get; private set; }

	public virtual string Name => GetType().Name;

	internal void Bind(T owner, StateMachine<T> machine)
	{
		Owner = owner;
		Machine = machine;
	}

	public virtual void Enter() { }

	public virtual void Exit() { }

	public virtual void Update(double delta) { }

	/// <summary>Un evento enviado a la máquina. Devuelve true si este estado lo atiende.</summary>
	public virtual bool OnEvent(string name, object data) => false;

	protected double TimeInState => Machine.TimeInState;

	protected void Go<TState>() where TState : State<T> => Machine.Request<TState>();
}

/// <summary>
/// Máquina de estados finita genérica para cualquier dueño (jugador, enemigo, arma, flujo del juego...).
/// - Los cambios se encolan y se aplican al final de Update/Send: nunca se re-entra en Enter/Exit.
/// - Las salidas compartidas (muerte, aturdimiento) se declaran una vez con <see cref="AddGlobal{TState}"/>.
/// - Los eventos (<see cref="Send"/>) llegan al estado actual, que decide si provocan una transición.
/// - Un estado puede tener su propia máquina dentro (máquina jerárquica), como las fases del jefe.
/// </summary>
public sealed class StateMachine<T> where T : class
{
	private const int MaxChainedChanges = 8;

	private readonly T _owner;
	private readonly Dictionary<Type, State<T>> _states = new();
	private readonly List<(Func<bool> When, Type To)> _globals = new();
	private Type _queued;
	private int _running; // > 0 mientras se ejecuta Update/Send: entonces solo se encola.

	public string Name { get; }
	public State<T> Current { get; private set; }
	public State<T> Previous { get; private set; }
	public double TimeInState { get; private set; }
	public string CurrentName => Current?.Name ?? "-";

	/// <summary>Se lanza después de cada cambio con (anterior, nuevo). El anterior es null al arrancar.</summary>
	public event Action<State<T>, State<T>> Changed;

	public StateMachine(T owner, string name = "fsm")
	{
		_owner = owner;
		Name = name;
	}

	public StateMachine<T> Add(State<T> state)
	{
		state.Bind(_owner, this);
		_states[state.GetType()] = state;
		return this;
	}

	/// <summary>Transición desde cualquier estado cuando se cumple la condición (salvo si ya está en él).</summary>
	public StateMachine<T> AddGlobal<TState>(Func<bool> when) where TState : State<T>
	{
		_globals.Add((when, typeof(TState)));
		return this;
	}

	public void Start<TState>() where TState : State<T>
	{
		Request<TState>();
		Apply();
	}

	public void Request<TState>() where TState : State<T> => Request(typeof(TState));

	public void Request(Type type)
	{
		if (!_states.ContainsKey(type))
			throw new ArgumentException($"{Name}: el estado {type.Name} no está registrado");
		_queued = type; // Si se piden varios en la misma llamada gana el último.
	}

	/// <summary>Cambia ya (si la máquina no está a mitad de un Update/Send; si lo está, se encola).
	/// Para eventos que llegan desde fuera, como la muerte.</summary>
	public void Force<TState>() where TState : State<T>
	{
		Request<TState>();
		if (_running == 0)
			Apply();
	}

	public bool Is<TState>() where TState : State<T> => Current is TState;

	public TState Get<TState>() where TState : State<T> => (TState)_states[typeof(TState)];

	public void Update(double delta)
	{
		_running++;
		try
		{
			TimeInState += delta;
			CheckGlobals();
			if (_queued == null)
				Current?.Update(delta);
		}
		finally
		{
			_running--;
		}
		Apply();
	}

	/// <summary>Entrega un evento al estado actual. Devuelve true si lo atendió.</summary>
	public bool Send(string name, object data = null)
	{
		bool handled;
		_running++;
		try
		{
			handled = Current != null && Current.OnEvent(name, data);
		}
		finally
		{
			_running--;
		}
		Apply();
		return handled;
	}

	private void CheckGlobals()
	{
		foreach ((Func<bool> when, Type to) in _globals)
		{
			if (Current?.GetType() != to && when())
			{
				Request(to);
				return;
			}
		}
	}

	private void Apply()
	{
		for (int i = 0; _queued != null; i++)
		{
			if (i >= MaxChainedChanges)
				throw new InvalidOperationException($"{Name}: demasiados cambios encadenados (¿bucle entre estados?)");
			State<T> next = _states[_queued];
			_queued = null;
			State<T> prev = Current;
			prev?.Exit();
			Previous = prev;
			Current = next;
			TimeInState = 0.0;
			next.Enter();
			Changed?.Invoke(prev, next);
		}
	}
}
