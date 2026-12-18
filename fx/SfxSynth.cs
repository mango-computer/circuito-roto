using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Sintetizador mínimo para los efectos de sonido: ondas, ruido, barridos de frecuencia, filtro
/// paso bajo y envolventes. Genera AudioStreamWav al arrancar, así el juego no depende de archivos
/// de audio externos.
/// </summary>
public static class SfxSynth
{
	public const int Rate = 22050;

	public enum Wave { Sine, Square, Saw, Triangle, Noise }

	/// <summary>Una capa de sonido: onda con barrido de frecuencia, volumen y envolvente.</summary>
	public sealed record Layer(Wave Shape, float FreqStart, float FreqEnd, float Duration, float Volume = 0.6f,
		float Attack = 0.005f, float Delay = 0.0f, float LowPass = 0.0f, float Tremolo = 0.0f);

	public static AudioStreamWav Make(params Layer[] layers)
	{
		float length = 0.0f;
		foreach (Layer l in layers)
			length = Mathf.Max(length, l.Delay + l.Duration);
		int n = (int)(length * Rate) + 1;
		var mix = new float[n];
		var rng = new Random(layers.Length * 7919 + n);
		foreach (Layer l in layers)
			Render(l, mix, rng);
		return ToWav(mix);
	}

	private static void Render(Layer l, float[] mix, Random rng)
	{
		int start = (int)(l.Delay * Rate);
		int count = (int)(l.Duration * Rate);
		double phase = 0.0;
		float low = 0.0f;
		// Filtro de un polo: alfa a partir de la frecuencia de corte.
		float alpha = l.LowPass > 0 ? 1.0f - Mathf.Exp(-Mathf.Tau * l.LowPass / Rate) : 1.0f;
		for (int i = 0; i < count && start + i < mix.Length; i++)
		{
			float t = (float)i / count;
			// Barrido exponencial de frecuencia (suena más natural que el lineal).
			float freq = l.FreqStart * Mathf.Pow(l.FreqEnd / Mathf.Max(l.FreqStart, 1.0f), t);
			phase += freq / Rate;
			float p = (float)(phase - Math.Floor(phase));
			float s = l.Shape switch
			{
				Wave.Sine => Mathf.Sin(p * Mathf.Tau),
				Wave.Square => p < 0.5f ? 1.0f : -1.0f,
				Wave.Saw => 2.0f * p - 1.0f,
				Wave.Triangle => 1.0f - 4.0f * Mathf.Abs(p - 0.5f),
				_ => (float)(rng.NextDouble() * 2.0 - 1.0),
			};
			low += alpha * (s - low);
			s = l.LowPass > 0 ? low : s;
			float attack = l.Attack > 0 ? Mathf.Min((float)i / Rate / l.Attack, 1.0f) : 1.0f;
			float env = attack * Mathf.Pow(1.0f - t, 2.0f);
			if (l.Tremolo > 0)
				env *= 0.6f + 0.4f * Mathf.Sin((float)i / Rate * l.Tremolo * Mathf.Tau);
			mix[start + i] += s * env * l.Volume;
		}
	}

	/// <summary>
	/// Muestras en [-1, 1] a un WAV de 16 bits. Sin bucle nativo: en Android (Xiaomi con PowerVR) el
	/// bucle de un AudioStreamWav generado por código abortaba el proceso al llegar al final de la pista.
	/// La música se repite volviéndola a lanzar (AudioDirector).
	/// </summary>
	public static AudioStreamWav ToWav(float[] samples)
	{
		var bytes = new byte[samples.Length * 2];
		for (int i = 0; i < samples.Length; i++)
		{
			short v = (short)(Mathf.Clamp(samples[i], -1.0f, 1.0f) * 32000.0f);
			bytes[i * 2] = (byte)(v & 0xff);
			bytes[i * 2 + 1] = (byte)((v >> 8) & 0xff);
		}
		return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = bytes };
	}

	/// <summary>Todos los efectos del juego, por nombre (los que pide Events.Sound).</summary>
	public static Dictionary<string, AudioStreamWav> BuildLibrary()
	{
		Layer L(Wave w, float f0, float f1, float d, float v = 0.6f, float a = 0.005f, float delay = 0, float lp = 0, float trem = 0) =>
			new(w, f0, f1, d, v, a, delay, lp, trem);
		return new Dictionary<string, AudioStreamWav>
		{
			["shot"] = Make(L(Wave.Square, 1100, 260, 0.09f, 0.28f), L(Wave.Noise, 1, 1, 0.04f, 0.25f, lp: 6000)),
			["shot_enemy"] = Make(L(Wave.Saw, 600, 170, 0.14f, 0.3f), L(Wave.Noise, 1, 1, 0.05f, 0.2f, lp: 3000)),
			["enemy_hit"] = Make(L(Wave.Noise, 1, 1, 0.06f, 0.35f, lp: 5000), L(Wave.Square, 320, 140, 0.06f, 0.18f)),
			["deflect"] = Make(L(Wave.Sine, 2400, 2300, 0.18f, 0.25f), L(Wave.Sine, 3700, 3600, 0.12f, 0.15f)),
			["player_hit"] = Make(L(Wave.Noise, 1, 1, 0.16f, 0.5f, lp: 1800), L(Wave.Saw, 220, 70, 0.2f, 0.35f)),
			["explosion"] = Make(L(Wave.Noise, 1, 1, 0.9f, 0.8f, lp: 700), L(Wave.Sine, 70, 30, 0.7f, 0.6f)),
			["explosion_small"] = Make(L(Wave.Noise, 1, 1, 0.4f, 0.6f, lp: 1200), L(Wave.Sine, 110, 45, 0.3f, 0.4f)),
			["explosion_big"] = Make(L(Wave.Noise, 1, 1, 1.9f, 0.9f, lp: 400, a: 0.02f), L(Wave.Sine, 55, 22, 1.6f, 0.8f)),
			["player_death"] = Make(L(Wave.Noise, 1, 1, 1.2f, 0.8f, lp: 600), L(Wave.Saw, 400, 40, 1.0f, 0.4f)),
			["dash"] = Make(L(Wave.Noise, 1, 1, 0.22f, 0.4f, lp: 2500, a: 0.03f), L(Wave.Sine, 300, 700, 0.15f, 0.15f)),
			["pulse"] = Make(L(Wave.Sine, 180, 1400, 0.4f, 0.5f), L(Wave.Noise, 1, 1, 0.45f, 0.35f, lp: 3500), L(Wave.Sine, 60, 40, 0.5f, 0.5f)),
			["pulse_ready"] = Make(L(Wave.Sine, 880, 880, 0.08f, 0.25f), L(Wave.Sine, 1320, 1320, 0.12f, 0.25f, delay: 0.09f)),
			["overheat"] = Make(L(Wave.Noise, 1, 1, 0.7f, 0.35f, lp: 5000, a: 0.05f), L(Wave.Square, 600, 150, 0.3f, 0.2f)),
			["pickup"] = Make(L(Wave.Sine, 1200, 1250, 0.06f, 0.22f), L(Wave.Sine, 1800, 1850, 0.08f, 0.2f, delay: 0.05f)),
			["heal"] = Make(L(Wave.Sine, 523, 523, 0.12f, 0.3f), L(Wave.Sine, 659, 659, 0.12f, 0.3f, delay: 0.1f), L(Wave.Sine, 784, 784, 0.2f, 0.3f, delay: 0.2f)),
			["upgrade"] = Make(L(Wave.Triangle, 392, 392, 0.12f, 0.35f), L(Wave.Triangle, 523, 523, 0.12f, 0.35f, delay: 0.1f), L(Wave.Triangle, 784, 784, 0.35f, 0.35f, delay: 0.2f)),
			["alert"] = Make(L(Wave.Square, 990, 990, 0.07f, 0.2f), L(Wave.Square, 990, 990, 0.07f, 0.2f, delay: 0.11f)),
			["windup"] = Make(L(Wave.Saw, 150, 600, 0.42f, 0.25f, a: 0.1f)),
			["lunge"] = Make(L(Wave.Noise, 1, 1, 0.3f, 0.4f, lp: 1500, a: 0.02f)),
			["charge"] = Make(L(Wave.Sine, 300, 900, 0.32f, 0.2f, a: 0.1f, trem: 30)),
			["mortar"] = Make(L(Wave.Noise, 1, 1, 0.35f, 0.6f, lp: 500), L(Wave.Sine, 95, 40, 0.4f, 0.6f)),
			["lock"] = Make(L(Wave.Sine, 1500, 1500, 0.06f, 0.2f), L(Wave.Sine, 1500, 1500, 0.06f, 0.2f, delay: 0.12f)),
			["slam"] = Make(L(Wave.Noise, 1, 1, 0.5f, 0.8f, lp: 350), L(Wave.Sine, 60, 30, 0.5f, 0.7f)),
			["teleport"] = Make(L(Wave.Sine, 400, 2000, 0.5f, 0.25f, trem: 25), L(Wave.Noise, 1, 1, 0.4f, 0.15f, lp: 8000)),
			["relay_start"] = Make(L(Wave.Saw, 80, 400, 1.0f, 0.25f, a: 0.3f, lp: 1500), L(Wave.Sine, 160, 800, 1.0f, 0.25f, a: 0.3f)),
			["relay_online"] = Make(L(Wave.Triangle, 523, 523, 1.2f, 0.3f), L(Wave.Triangle, 659, 659, 1.2f, 0.25f, delay: 0.08f), L(Wave.Triangle, 784, 784, 1.2f, 0.25f, delay: 0.16f), L(Wave.Triangle, 1047, 1047, 1.2f, 0.2f, delay: 0.24f)),
			["barrier_open"] = Make(L(Wave.Saw, 900, 90, 0.6f, 0.3f), L(Wave.Noise, 1, 1, 0.5f, 0.2f, lp: 4000)),
			["checkpoint"] = Make(L(Wave.Sine, 659, 659, 0.3f, 0.25f), L(Wave.Sine, 988, 988, 0.5f, 0.25f, delay: 0.12f)),
			["shot_down"] = Make(L(Wave.Noise, 1, 1, 0.2f, 0.5f, lp: 2500), L(Wave.Square, 700, 200, 0.1f, 0.2f)),
			["crumble"] = Make(L(Wave.Noise, 1, 1, 1.1f, 0.6f, lp: 500, a: 0.05f)),
			["zone"] = Make(L(Wave.Sine, 220, 440, 0.8f, 0.18f, a: 0.3f), L(Wave.Sine, 330, 660, 0.8f, 0.12f, a: 0.3f)),
			["ui_accept"] = Make(L(Wave.Square, 700, 1100, 0.06f, 0.15f)),
			["ui_move"] = Make(L(Wave.Square, 900, 900, 0.03f, 0.1f)),
			["boss_roar"] = Make(L(Wave.Saw, 90, 50, 1.4f, 0.5f, a: 0.15f, lp: 900, trem: 12), L(Wave.Noise, 1, 1, 1.2f, 0.4f, lp: 600)),
			["step"] = Make(L(Wave.Noise, 1, 1, 0.08f, 0.18f, lp: 600), L(Wave.Sine, 90, 50, 0.08f, 0.2f)),
			["step_heavy"] = Make(L(Wave.Noise, 1, 1, 0.25f, 0.5f, lp: 300), L(Wave.Sine, 55, 28, 0.3f, 0.7f)),
			["radio"] = Make(L(Wave.Noise, 1, 1, 0.12f, 0.15f, lp: 4000), L(Wave.Sine, 1400, 1400, 0.05f, 0.12f, delay: 0.1f)),
			["alarm"] = Make(L(Wave.Square, 660, 660, 0.12f, 0.15f), L(Wave.Square, 520, 520, 0.12f, 0.15f, delay: 0.16f), L(Wave.Square, 660, 660, 0.12f, 0.15f, delay: 0.32f)),
			["laser"] = Make(L(Wave.Saw, 220, 230, 1.2f, 0.25f, a: 0.05f, trem: 40), L(Wave.Sine, 880, 900, 1.2f, 0.15f)),
		};
	}

	/// <summary>Bucle musical sencillo: acordes de fondo y, si hay combate, bajo y percusión.</summary>
	public static AudioStreamWav Music(bool combat)
	{
		const float bpm = 100.0f;
		float beat = 60.0f / bpm;
		int bars = 8;
		float length = bars * 4 * beat;
		var mix = new float[(int)(length * Rate)];
		var rng = new Random(combat ? 2 : 1);
		// Progresión menor: Am - F - C - G (raíces en Hz).
		float[][] chords = { new[] { 220f, 261.6f, 329.6f }, new[] { 174.6f, 220f, 261.6f }, new[] { 130.8f, 164.8f, 196f }, new[] { 196f, 246.9f, 293.7f } };
		for (int bar = 0; bar < bars; bar++)
		{
			float[] chord = chords[bar % 4];
			float t0 = bar * 4 * beat;
			foreach (float f in chord)
				AddTone(mix, t0, 4 * beat, f, combat ? 0.07f : 0.09f, Wave.Triangle, 0.4f);
			if (!combat)
			{
				// Arpegio suave.
				for (int i = 0; i < 8; i++)
					AddTone(mix, t0 + i * beat / 2, beat / 2, chord[i % 3] * 2, 0.04f, Wave.Sine, 0.01f);
				continue;
			}
			for (int b = 0; b < 8; b++)
			{
				float tb = t0 + b * beat / 2;
				AddTone(mix, tb, beat / 2 * 0.9f, chord[0] / 2, 0.16f, Wave.Saw, 0.005f, 600);
				// Bombo en cada tiempo, caja en el 2 y el 4, charles en las corcheas.
				if (b % 2 == 0)
					AddTone(mix, tb, 0.18f, 90, 0.45f, Wave.Sine, 0.002f, 0, 40);
				if (b % 4 == 2)
					AddNoise(mix, tb, 0.14f, 0.22f, 3000, rng);
				AddNoise(mix, tb, 0.03f, 0.06f, 9000, rng);
			}
		}
		return ToWav(mix);
	}

	private static void AddTone(float[] mix, float start, float dur, float freq, float vol, Wave wave, float attack, float lowPass = 0, float endFreq = 0)
	{
		var layer = new Layer(wave, freq, endFreq > 0 ? endFreq : freq, dur, vol, attack, start, lowPass);
		Render(layer, mix, new Random(1));
	}

	private static void AddNoise(float[] mix, float start, float dur, float vol, float lowPass, Random rng) =>
		Render(new Layer(Wave.Noise, 1, 1, dur, vol, 0.001f, start, lowPass), mix, rng);
}
