using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
/// Evaluador de condiciones y asignaciones de los diálogos, sin eval():
/// solo números, textos entre comillas, true/false, variables, not/and/or,
/// comparaciones (== != &lt; &lt;= &gt; &gt;=), + - * / y paréntesis.
/// Un nombre de variable desconocido es un error, para que una errata no pase inadvertida.
/// Los valores son bool, double o string.
/// </summary>
public sealed class DialogueExpr
{
	public delegate bool Lookup(string name, out object value);

	private static readonly HashSet<string> Keywords = new() { "true", "false", "and", "or", "not" };

	private enum TokenType { Num, Str, Ident, Keyword, Op }

	private readonly record struct Token(TokenType Type, object Value)
	{
		public bool Is(string text) => Type is TokenType.Op or TokenType.Keyword && (string)Value == text;
	}

	public string Error { get; private set; } = "";
	private readonly List<Token> _tokens = new();
	private int _pos;
	private Lookup _lookup;

	/// <summary>Evalúa la expresión; en caso de error lo registra y devuelve null.</summary>
	public static object Evaluate(string expr, Lookup lookup)
	{
		var e = new DialogueExpr();
		object value = e.Run(expr, lookup);
		if (e.Error != "")
		{
			GD.PushError($"Diálogo: error en «{expr}»: {e.Error}");
			return null;
		}
		return value;
	}

	/// <summary>Devuelve "" si la sintaxis es correcta, o el motivo del error.</summary>
	public static string CheckSyntax(string expr)
	{
		var e = new DialogueExpr();
		e.Run(expr, (string _, out object v) => { v = 0.0; return true; });
		return e.Error;
	}

	/// <summary>Nombres de variable que usa la expresión.</summary>
	public static List<string> NamesIn(string expr)
	{
		var e = new DialogueExpr();
		var names = new List<string>();
		if (!e.Tokenize(expr))
			return names;
		foreach (Token t in e._tokens)
		{
			if (t.Type == TokenType.Ident && !names.Contains((string)t.Value))
				names.Add((string)t.Value);
		}
		return names;
	}

	private object Run(string expr, Lookup lookup)
	{
		_lookup = lookup;
		if (!Tokenize(expr))
			return null;
		if (_tokens.Count == 0)
		{
			Error = "expresión vacía";
			return null;
		}
		object value = Or();
		if (Error == "" && _pos < _tokens.Count)
			Error = $"sobra «{_tokens[_pos].Value}»";
		return value;
	}

	// --- Análisis léxico ---

	private bool Tokenize(string text)
	{
		int i = 0;
		while (i < text.Length)
		{
			char c = text[i];
			if (c is ' ' or '\t')
			{
				i++;
			}
			else if (char.IsDigit(c))
			{
				int start = i;
				while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
					i++;
				_tokens.Add(new Token(TokenType.Num, double.Parse(text[start..i], CultureInfo.InvariantCulture)));
			}
			else if (c is '\'' or '"')
			{
				int end = text.IndexOf(c, i + 1);
				if (end == -1)
				{
					Error = "texto sin cerrar";
					return false;
				}
				_tokens.Add(new Token(TokenType.Str, text[(i + 1)..end]));
				i = end + 1;
			}
			else if (c == '_' || char.IsLetter(c))
			{
				int start = i;
				while (i < text.Length && (text[i] == '_' || char.IsLetterOrDigit(text[i])))
					i++;
				string word = text[start..i];
				_tokens.Add(new Token(Keywords.Contains(word) ? TokenType.Keyword : TokenType.Ident, word));
			}
			else
			{
				string two = i + 1 < text.Length ? text.Substring(i, 2) : "";
				if (two is "==" or "!=" or "<=" or ">=")
				{
					_tokens.Add(new Token(TokenType.Op, two));
					i += 2;
				}
				else if ("<>+-*/()".Contains(c))
				{
					_tokens.Add(new Token(TokenType.Op, c.ToString()));
					i++;
				}
				else
				{
					Error = $"carácter no permitido «{c}»";
					return false;
				}
			}
		}
		return true;
	}

	// --- Análisis sintáctico y evaluación (descenso recursivo) ---

	private bool Peek(string text) => _pos < _tokens.Count && _tokens[_pos].Is(text);

	private object Or()
	{
		object left = And();
		while (Error == "" && Peek("or"))
		{
			_pos++;
			object right = And();
			left = Truthy(left) || Truthy(right);
		}
		return left;
	}

	private object And()
	{
		object left = Not();
		while (Error == "" && Peek("and"))
		{
			_pos++;
			object right = Not();
			left = Truthy(left) && Truthy(right);
		}
		return left;
	}

	private object Not()
	{
		if (Peek("not"))
		{
			_pos++;
			return !Truthy(Not());
		}
		return Compare();
	}

	private object Compare()
	{
		object left = Add();
		foreach (string op in new[] { "==", "!=", "<=", ">=", "<", ">" })
		{
			if (Error != "" || !Peek(op))
				continue;
			_pos++;
			object right = Add();
			if (op is "==" or "!=")
			{
				bool same = Equal(left, right);
				return op == "==" ? same : !same;
			}
			if (left is not double a || right is not double b)
			{
				Error = $"«{op}» solo compara números";
				return false;
			}
			return op switch
			{
				"<" => a < b,
				"<=" => a <= b,
				">" => a > b,
				_ => a >= b,
			};
		}
		return left;
	}

	private object Add()
	{
		object left = Mul();
		while (Error == "" && (Peek("+") || Peek("-")))
		{
			string op = (string)_tokens[_pos].Value;
			_pos++;
			object right = Mul();
			if (op == "+" && left is string ls && right is string rs)
			{
				left = ls + rs;
				continue;
			}
			if (left is not double a || right is not double b)
			{
				Error = $"«{op}» necesita números";
				return 0.0;
			}
			left = op == "+" ? a + b : a - b;
		}
		return left;
	}

	private object Mul()
	{
		object left = Unary();
		while (Error == "" && (Peek("*") || Peek("/")))
		{
			string op = (string)_tokens[_pos].Value;
			_pos++;
			object right = Unary();
			if (left is not double a || right is not double b)
			{
				Error = $"«{op}» necesita números";
				return 0.0;
			}
			if (op == "/" && b == 0.0)
			{
				Error = "división entre cero";
				return 0.0;
			}
			left = op == "*" ? a * b : a / b;
		}
		return left;
	}

	private object Unary()
	{
		if (Peek("-"))
		{
			_pos++;
			object value = Unary();
			if (value is not double d)
			{
				Error = "«-» necesita un número";
				return 0.0;
			}
			return -d;
		}
		return Primary();
	}

	private object Primary()
	{
		if (_pos >= _tokens.Count)
		{
			Error = "la expresión termina antes de tiempo";
			return null;
		}
		Token t = _tokens[_pos++];
		switch (t.Type)
		{
			case TokenType.Num:
			case TokenType.Str:
				return t.Value;
			case TokenType.Keyword when (string)t.Value == "true":
				return true;
			case TokenType.Keyword when (string)t.Value == "false":
				return false;
			case TokenType.Ident:
				if (!_lookup((string)t.Value, out object found))
				{
					Error = $"variable desconocida «{t.Value}»";
					return null;
				}
				return Normalize(found);
			case TokenType.Op when (string)t.Value == "(":
				object value = Or();
				if (!Peek(")"))
				{
					Error = "falta «)»";
					return null;
				}
				_pos++;
				return value;
		}
		Error = $"no se esperaba «{t.Value}»";
		return null;
	}

	/// <summary>Los enteros del juego (monedas, vida) se comparan como double.</summary>
	public static object Normalize(object value) => value switch
	{
		int i => (double)i,
		long l => (double)l,
		float f => (double)f,
		_ => value,
	};

	/// <summary>Igualdad sin errores entre tipos distintos (5 == "5" es false).</summary>
	private static bool Equal(object a, object b) =>
		a is double da && b is double db ? Math.Abs(da - db) < 1e-9 : Equals(a, b);

	public static bool Truthy(object v) => v switch
	{
		bool b => b,
		double d => d != 0.0,
		string s => s != "",
		_ => v != null,
	};
}
