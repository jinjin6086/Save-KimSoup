using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CookieRunVS2026;

internal sealed partial class GameAudio : IDisposable
{
	private sealed class Voice : IDisposable
	{
		public readonly string Key;

		public readonly SoftwareSoundVoice Playback;

		public Voice(string key, SoftwareSoundVoice playback)
		{
			Key = key;
			Playback = playback;
		}

		public void Dispose()
		{
			Playback.Stop();
		}
	}

	private sealed class SfxTexture
	{
		private readonly Random random;

		public double Low;

		public double Body;

		public double Air;

		public double White;

		public double Drift;

		public double Phase;

		public double Phase2;

		public double Crackle;

		public double Texture => Body - Low;

		public double Fine => Air - Body;

		public SfxTexture(int seed)
		{
			random = new Random(seed);
		}

		public void Next()
		{
			White = random.NextDouble() * 2.0 - 1.0;
			Low += 0.018 * (White - Low);
			Body += 0.135 * (White - Body);
			Air += 0.29 * (White - Air);
			Drift += 0.00085 * (White - Drift);
			if (random.NextDouble() < 0.0018)
			{
				Crackle = 0.35 + random.NextDouble() * 0.65;
			}
			Crackle *= 0.91;
		}

		public double Osc(double frequency)
		{
			Phase += Math.PI * 2.0 * frequency / 22050.0;
			return Math.Sin(Phase);
		}

		public double Osc2(double frequency)
		{
			Phase2 += Math.PI * 2.0 * frequency / 22050.0;
			return Math.Sin(Phase2);
		}
	}

	private static readonly Lazy<byte[]> FinalePressurePcm = new Lazy<byte[]>(MakeFinalePressurePcm);

	private const int SoundVoiceLimit = 12;

	private const int MusicSampleRate = 44100;

	private const int MusicChannels = 2;

	private readonly HashSet<int> failedScores = new HashSet<int>();

	private readonly Dictionary<int, byte[]> musicClips = new Dictionary<int, byte[]>();

	private readonly Dictionary<int, Task<byte[]>> loadingScores = new Dictionary<int, Task<byte[]>>();

	private int requestedMusic;

	private int musicKey;

	private double finaleScoreSeconds;

	private const double MusicCrossfadeSeconds = 0.48;

	private const float MusicMasterGain = 0.09f;

	private const float RodianBattleMusicGain = 0.162f;

	private const float ClashMusicGain = 0.2704f;

	private readonly Dictionary<string, byte[]> clips = new Dictionary<string, byte[]>();

	private readonly List<Voice> voices = new List<Voice>();

	private readonly Dictionary<string, long> lastSounds = new Dictionary<string, long>();

	private bool paused;

	private const int SampleRate = 22050;

	private readonly SoftwareAudioMixer softwareMixer = new SoftwareAudioMixer();

	private readonly Dictionary<string, PreparedSound> soundResources = new Dictionary<string, PreparedSound>();

	private SteadyWaveOutput? audioOutput;

	public bool Muted { get; private set; }

	public bool DeviceUnavailable => audioOutput?.Failed ?? false;

	public int ActiveVoices => Enumerable.Count(voices, (Voice v) => !v.Playback.Completed);

	internal SoftwareAudioMixer MixerForTest => softwareMixer;

	internal SteadyWaveOutput? OutputForTest => audioOutput;

	public void StopDepartureSounds()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key == "exitpant")
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakeExitPant()
	{
		int num = 35280;
		double[] array = new double[num];
		Random random = new Random(66571);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.042 * (num5 - num2);
			num3 += 0.26 * (num5 - num3);
			double num6 = 0.0;
			for (int j = 0; j < 2; j++)
			{
				double num7 = num4 - ((j == 0) ? 0.02 : 0.81);
				if (!(num7 < 0.0) && !(num7 > 0.68))
				{
					double num8 = Math.Sin(Math.Min(1.0, num7 / 0.17) * Math.PI) * Math.Exp((0.0 - num7) * 5.3);
					double num9 = Math.Max(0.0, num7 - 0.14);
					double num10 = ((num7 > 0.14) ? Math.Pow(Math.Sin(Math.Min(1.0, num9 / 0.49) * Math.PI), 0.8) : 0.0);
					double num11 = 0.79 + 0.13 * Math.Sin(num7 * 63.0) + 0.08 * Math.Sin(num7 * 101.0);
					double num12 = Math.Sin(Math.PI * 232.0 * num7 + 0.13 * Math.Sin(num7 * 73.0)) * 0.025;
					num6 += ((num3 - num2) * 1.18 + num2 * 0.84) * num8 * 0.69 + ((num3 - num2) * 0.91 + num2 * 0.93 + num12) * num10 * num11;
				}
			}
			array[i] = num6 * SmoothAudio(num4 / 0.009) * (1.0 - SmoothAudio((num4 - 1.5250000000000001) / 0.075));
		}
		return RenderCinematicStem(array, 0.36, 2200.0, room: false, 0.0);
	}

	private static byte[] MakeFinalePressureSurge()
	{
		int num = 41160;
		return FinalePressurePcm.Value.AsSpan(0, num * 2).ToArray();
	}

	private static byte[] MakeFinaleMetal()
	{
		int num = 13230;
		int num2 = 41160;
		byte[] array = new byte[17640 * 2];
		byte[] value = FinalePressurePcm.Value;
		for (int i = 0; i < num; i++)
		{
			int num3 = (num2 + i) * 2;
			short num4 = (short)Math.Round((double)(short)(value[num3] | (value[num3 + 1] << 8)) * 0.8210526315789475);
			array[i * 2] = (byte)num4;
			array[i * 2 + 1] = (byte)(num4 >> 8);
		}
		return array;
	}

	private static byte[] MakeFinalePressurePcm()
	{
		double num = 2.466666666666667;
		int num2 = (int)(num * 22050.0);
		double[] array = new double[num2];
		Random random = new Random(66319);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double x = 0.0;
		double x2 = 0.0;
		double y = 0.0;
		double y2 = 0.0;
		double x3 = 0.0;
		double x4 = 0.0;
		double y3 = 0.0;
		double y4 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num9 = (double)i / 22050.0;
			double num10 = num9 / num;
			double num11 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.012 * (num11 - num3);
			num4 += 0.095 * (num11 - num4);
			num5 += 0.28 * (num11 - num5);
			double num12 = SmoothAudio((num10 - 0.57) / 0.43);
			double num13 = Math.Pow(num10, 2.25);
			num6 += Math.PI * 2.0 * (43.0 + 139.0 * num13 + 69.0 * num12 * num12) / 22050.0;
			num7 += Math.PI * 2.0 * (36.0 + 11.0 * num10) / 22050.0;
			num8 += Math.PI * 2.0 * (91.0 + 79.0 * num13 + 41.0 * num12) / 22050.0;
			double num14 = Math.Tanh((Math.Sin(num6 + 0.035 * num4) + 0.13 * Math.Sin(num8)) * 2.3);
			double input = num14 * 0.26 + (num4 - num3) * 2.4 + num11 * 0.055;
			double num15 = FinalePressureResonance(input, 285.0 + 650.0 * num12 + 290.0 * num12 * num12, 2.1, ref x, ref x2, ref y, ref y2);
			double num16 = FinalePressureResonance(input, 690.0 + 1080.0 * num12, 2.8, ref x3, ref x4, ref y3, ref y4);
			double num17 = 0.24 + 0.76 * SmoothAudio(num10);
			double num18 = 0.91 + 0.055 * Math.Sin(num9 * 23.7) + 0.035 * Math.Sin(num9 * 47.1);
			double num19 = num3 * 4.8 + (num4 - num3) * (1.35 + 0.65 * num12) + Math.Sin(num7) * (0.24 - 0.065 * num12) + num14 * (0.105 + 0.055 * num12);
			double num20 = num15 * (0.6 + 0.85 * num12) + num16 * (0.13 + 0.65 * num12) + (num5 - num4) * 0.11 * num12;
			double num21 = 1.0 + 0.06 * Math.Sin(num9 * 8.31 + 1.1 * Math.Sin(num9 * 2.7));
			double num22 = 1.0 - SmoothAudio((num9 - (num - 0.055)) / 0.055);
			array[i] = (num19 + num20) * num17 * num18 * num21 * SmoothAudio(num9 / 0.026) * num22;
		}
		return RenderCinematicStem(array, 0.55, 3500.0, room: true, 0.075);
	}

	private static double FinalePressureResonance(double input, double frequency, double q, ref double x1, ref double x2, ref double y1, ref double y2)
	{
		double num = Math.PI * 2.0 * frequency / 22050.0;
		double num2 = Math.Sin(num) / (2.0 * q);
		double num3 = 1.0 + num2;
		double num4 = (num2 * input - num2 * x2 + 2.0 * Math.Cos(num) * y1 - (1.0 - num2) * y2) / num3;
		x2 = x1;
		x1 = input;
		y2 = y1;
		y1 = num4;
		return num4;
	}

	private static byte[] MakeFinaleAftershock()
	{
		double num = 4.8;
		int num2 = (int)(num * 22050.0);
		double[] array = new double[num2];
		Random random = new Random(66347);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		double num7 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num8 = (double)i / 22050.0;
			double num9 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.009 * (num9 - num3);
			num4 += 0.093 * (num9 - num4);
			num5 += 0.35 * (num9 - num5);
			num7 += 0.027 * (num9 - num7);
			num6 += Math.PI * 2.0 * (34.0 + 123.0 * Math.Exp((0.0 - num8) * 14.0)) / 22050.0;
			double num10 = num4 - num3;
			double num11 = num5 - num4;
			double num12 = (Math.Sin(num6) * 0.77 + num3 * 5.1) * Math.Exp((0.0 - num8) * 2.7) + num11 * 1.45 * Math.Exp((0.0 - num8) * 32.0) + num10 * 1.55 * Math.Exp((0.0 - num8) * 7.8);
			double num13 = 0.0;
			if (num8 > 0.075)
			{
				double num14 = num8 - 0.075;
				num13 = (num7 * 4.3 + num10 * 2.05 + Math.Sin(Math.PI * 188.0 * num14) * 0.18) * SmoothAudio(num14 / 0.009) * Math.Exp((0.0 - num14) * 7.4);
			}
			double num15 = SmoothAudio(num8 / 0.13) * (num7 * 3.7 + num3 * 2.1 + num10 * 0.63 + Math.Sin(230.6557326265626 * num8) * 0.12 + Math.Sin(461.3114652531252 * num8) * 0.032) * Math.Exp((0.0 - num8) * 0.8);
			double num16 = num10 * 0.6 * (0.36 + 0.64 * Math.Pow(0.5 + 0.5 * Math.Sin(num8 * 63.0) * Math.Sin(num8 * 37.0), 2.0)) * SmoothAudio(num8 / 0.18) * Math.Exp((0.0 - Math.Max(0.0, num8 - 0.32)) * 1.55);
			double num17 = 0.0;
			if (num8 > 0.44)
			{
				double num18 = num8 - 0.44;
				num17 = (num3 * 2.2 + num10 * 0.68) * SmoothAudio(num18 / 0.07) * Math.Exp((0.0 - num18) * 2.1);
			}
			array[i] = (num12 + num13 + num15 + num16 + num17) * SmoothAudio(num8 / 0.0018) * (1.0 - SmoothAudio((num8 - (num - 0.55)) / 0.55));
		}
		int[] array2 = new int[6] { 1345, 3814, 7430, 13648, 21983, 31597 };
		double[] array3 = new double[6] { 0.2, 0.15, 0.12, 0.095, 0.063, 0.032 };
		byte[] array4 = new byte[num2 * 2];
		double num19 = 0.0;
		for (int j = 0; j < num2; j++)
		{
			double num20 = 0.0;
			for (int k = 0; k < array2.Length; k++)
			{
				if (j >= array2[k])
				{
					num20 += array[j - array2[k]] * array3[k];
				}
			}
			num19 += 0.11 * (num20 - num19);
			double num21 = (double)j / 22050.0;
			double num22 = SmoothAudio(num21 / 0.0018) * (1.0 - SmoothAudio((num21 - (num - 0.43)) / 0.43));
			short num23 = (short)(Math.Tanh((array[j] + num19) * 1.57) * 0.72 * num22 * 32767.0);
			array4[j * 2] = (byte)num23;
			array4[j * 2 + 1] = (byte)(num23 >> 8);
		}
		return RoundPlayerClip(array4, 4300.0);
	}

	private static int SoundPriority(string key)
	{
		if (key.StartsWith("necroexit", StringComparison.Ordinal))
		{
			return 8;
		}
		if (key == "necrogunsong")
		{
			return 2;
		}
		if (key.StartsWith("talk", StringComparison.Ordinal))
		{
			return 2;
		}
		if (key.StartsWith("realm", StringComparison.Ordinal) || key.StartsWith("necro", StringComparison.Ordinal))
		{
			return 6;
		}
		if (key.StartsWith("clash", StringComparison.Ordinal))
		{
			if (!(key == "clashtap"))
			{
				return 7;
			}
			return 5;
		}
		if (key.StartsWith("lasercharge", StringComparison.Ordinal))
		{
			return 6;
		}
		bool flag;
		switch (key)
		{
		case "hyeonpunch":
		case "hyeonkick":
		case "hyeonwallcharge":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return 6;
		}
		switch (key)
		{
		case "beam":
		case "counterbeam":
		case "micbeam":
		case "dashwarn":
		case "timestopstart":
		case "timestoprelease":
			return 6;
		case "down":
		case "hurt":
		case "perfect":
		case "echohit":
		case "bossdefeat":
		case "parry":
			return 5;
		case "dash":
		case "cinderstart":
		case "reverse":
		case "focusenter":
		case "furiosostart":
			return 4;
		case "step00":
		case "step01":
		case "step10":
		case "step11":
		case "step20":
		case "step21":
		case "slidebody":
			return 1;
		default:
			return 3;
		}
	}

	private static float SoundGain(string key)
	{
		if (key.StartsWith("talk", StringComparison.Ordinal))
		{
			return 0.43f;
		}
		if (key.StartsWith("step", StringComparison.Ordinal))
		{
			return 0.26f;
		}
		if (key == "necrogunsong")
		{
			return 0.42f;
		}
		if (key.StartsWith("necroexit", StringComparison.Ordinal))
		{
			return 0.74f;
		}
		switch (key)
		{
		case "slidebody":
			return 0.28f;
		case "slidein":
		case "slideout":
			return 0.65f;
		case "clashtap":
			return 0.7f;
		case "clashsustain":
			return 0.44f;
		case "clashheart":
			return 0.54f;
		case "clashbreak":
		case "clashexplosion":
			return 0.95f;
		case "beam":
		case "counterbeam":
			return 0.76f;
		case "micbeam":
			return 0.64f;
		case "perfect":
		case "dashwarn":
		case "parry":
			return 0.88f;
		case "echoflight":
			return 0.52f;
		default:
			return 0.78f;
		}
	}

	private static int SoundRepeatInterval(string key)
	{
		if (key.StartsWith("talk", StringComparison.Ordinal))
		{
			return 65;
		}
		if (key.StartsWith("lasercharge", StringComparison.Ordinal))
		{
			return 35;
		}
		if (key.StartsWith("step", StringComparison.Ordinal))
		{
			return 55;
		}
		if (key.StartsWith("hyeon", StringComparison.Ordinal))
		{
			if (!(key == "hyeonlaser"))
			{
				return 45;
			}
			return 80;
		}
		switch (key)
		{
		case "absorb":
		case "impact":
		case "volley":
		case "crash":
		case "meteorhit":
		case "eat":
			return 40;
		case "parry":
		case "perfect":
		case "clashtap":
			return 24;
		case "micbeam":
		case "dashwarn":
		case "beam":
		case "dash":
		case "counterbeam":
			return 30;
		case "slidebody":
			return 70;
		default:
			return 0;
		}
	}

	private bool ReserveSoundVoice(string key)
	{
		if (key == "necrogunsong")
		{
			return !voices.Any((Voice v) => v.Key == key && !v.Playback.StopRequested);
		}
		int num = 0;
		foreach (Voice voice in voices)
		{
			if (voice.Key != "necrogunsong")
			{
				num++;
			}
		}
		if (num < 12)
		{
			return true;
		}
		int num2 = -1;
		int num3 = SoundPriority(key);
		for (int num4 = 0; num4 < voices.Count; num4++)
		{
			if (voices[num4].Key != "necrogunsong" && (SoundPriority(voices[num4].Key) < num3 || (key == "necroguns" && SoundPriority(voices[num4].Key) == num3)) && (num2 < 0 || SoundPriority(voices[num4].Key) < SoundPriority(voices[num2].Key)))
			{
				num2 = num4;
			}
		}
		if (num2 < 0)
		{
			return false;
		}
		voices[num2].Dispose();
		voices.RemoveAt(num2);
		return true;
	}

	private void PrepareBonesNecromancerSounds()
	{
		clips["necrosoul"] = SfxRender(0.36, 5101, 0.25, 3800.0, (double t, SfxTexture s) => (s.Osc(185.0 + 360.0 * Math.Exp((0.0 - t) * 12.0)) * 0.36 + s.Osc2(280.0 + 540.0 * Math.Exp((0.0 - t) * 12.0)) * 0.12 + s.Texture * 0.25) * SfxHit(t, 11.0), 0.15);
		clips["necrograve"] = SfxRender(0.65, 5107, 0.28, 2600.0, (double t, SfxTexture s) => (s.Osc(65.0 + 70.0 * t) * 0.5 + s.Osc2(97.0 + 105.0 * t) * 0.2 + s.Low) * Math.Pow(Math.Sin(Math.PI * t / 0.65), 1.2), 0.2);
		clips["necrosummon"] = SfxRender(0.95, 5113, 0.31, 3300.0, (double t, SfxTexture s) => (s.Osc(73.0) * 0.35 + s.Osc2(110.0) * 0.18 + s.Texture * 0.24 + s.Low) * Math.Pow(Math.Sin(Math.PI * t / 0.95), 1.1), 0.28);
		clips["necroimpact"] = SfxRender(0.72, 5119, 0.38, 2900.0, (double t, SfxTexture s) => (s.Osc(45.0 + 110.0 * Math.Exp((0.0 - t) * 30.0)) * 0.6 + s.Low * 1.8 + s.Texture * 0.4) * SfxHit(t, 8.0), 0.19);
		clips["necrorush"] = SfxRender(0.5, 5123, 0.31, 3600.0, (double t, SfxTexture s) => (s.Texture * 0.6 + s.Low * 1.5 + s.Osc(170.0 * Math.Exp((0.0 - t) * 6.0) + 50.0) * 0.25) * Math.Pow(Math.Sin(Math.PI * t / 0.5), 1.5), 0.15);
		clips["necroritual"] = SfxRender(2.1, 5147, 0.36, 2800.0, (double t, SfxTexture s) => (s.Osc(49.0) * 0.38 + s.Osc2(73.4) * 0.2 + s.Low * 1.6 + s.Texture * 0.12) * Math.Pow(Math.Sin(Math.PI * t / 2.1), 1.1), 0.45);
		clips["necrogunready"] = SfxRender(0.32, 5171, 0.18, 2400.0, (double t, SfxTexture s) => (s.Osc(270.0) * 0.35 + s.Osc2(405.0) * 0.15 + s.Low * 0.15) * SfxHit(t, 10.0), 0.1);
		clips["necroguns"] = SfxRender(0.65, 5179, 0.25, 4300.0, (double t, SfxTexture s) =>
		{
			double num2 = t % (1.0 / 15.0);
			return (!(t < 0.39)) ? (s.Low * 0.12 * Math.Exp((0.0 - (t - 0.39)) * 16.0)) : ((s.Osc(190.0 + 870.0 * Math.Exp((0.0 - num2) * 180.0)) * 0.34 + s.Texture * 0.9 + s.Low * 0.75) * Math.Exp((0.0 - num2) * 115.0));
		}, 0.12);
		clips["necroshieldbell"] = SfxRender(0.22, 5189, 0.22, 4600.0, (double t, SfxTexture s) => (s.Osc(1900.0) * 0.3 + s.Osc2(2810.0) * 0.12) * Math.Exp((0.0 - t) * 22.0), 0.22);
		clips["necrotruckready"] = SfxRender(0.85, 5197, 0.25, 2200.0, (double t, SfxTexture s) => (s.Osc(47.0) * 0.4 + s.Low * 0.9 + s.Texture * 0.16) * Math.Pow(Math.Sin(Math.PI * t / 0.85), 1.1), 0.12);
		clips["necrotruckhorn"] = SfxRender(0.34, 5209, 0.29, 2300.0, (double t, SfxTexture s) => (s.Osc(174.0) * 0.36 + s.Osc2(231.0) * 0.3 + s.Osc(347.0) * 0.12) * Math.Pow(Math.Sin(Math.PI * t / 0.34), 0.5), 0.16);
		clips["necrotruckrush"] = SfxRender(0.95, 5227, 0.33, 3000.0, (double t, SfxTexture s) => (s.Low * 1.4 + s.Texture * 0.45 + s.Osc(62.0 - 24.0 * t) * 0.3) * Math.Pow(Math.Sin(Math.PI * t / 0.95), 0.7), 0.16);
		string path = Path.Combine(AppContext.BaseDirectory, "Assets", "BonesNecromancer", "Audio");
		string[] array = new string[14]
		{
			"necrosoul", "necroaurafarm", "necrosummontrumpet", "necroshieldbell", "necrotruckrush", "necrogiantfall", "necrogianttopple", "necrogunsong", "necroexit0", "necroexit1",
			"necroexit2", "necroexit3", "necroexit4", "necroexit5"
		};
		foreach (string text in array)
		{
			string path2 = Path.Combine(path, text + ".pcm");
			if (AssetImages.Exists(path2))
			{
				byte[] array2 = File.ReadAllBytes(path2);
				if (array2.Length != 0 && array2.Length % 2 == 0)
				{
					clips[text] = array2;
				}
			}
		}
	}

	internal void PlayNecroGunSong()
	{
		Collect();
		if (!voices.Any((Voice v) => v.Key == "necrogunsong" && !v.Playback.StopRequested))
		{
			Play("necrogunsong");
		}
	}

	internal void StopNecroGunSong()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key == "necrogunsong")
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	internal void StopNecroPerformance(bool keepFinalImpact = false)
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			bool flag = voices[num].Key.StartsWith("necro", StringComparison.Ordinal);
			if (flag)
			{
				bool flag2 = keepFinalImpact;
				if (flag2)
				{
					string key = voices[num].Key;
					bool flag3 = ((key == "necrogianttopple" || key == "necroimpact") ? true : false);
					flag2 = flag3;
				}
				flag = !flag2;
			}
			if (flag)
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	internal bool TryPlayNecroExit(int index)
	{
		if (Muted || DeviceUnavailable)
		{
			return true;
		}
		int acceptedSounds = softwareMixer.AcceptedSounds;
		Play("necroexit" + index);
		return softwareMixer.AcceptedSounds > acceptedSounds;
	}

	internal void StopNecroExitVoices()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("necroexit", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	public void StopCinderFire()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key == "cinderloop")
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakeCinderSound(int kind)
	{
		if (kind == 0)
		{
			return MakeImmolationIgnition();
		}
		double num = kind switch
		{
			0 => 0.72, 
			1 => 1.2, 
			2 => 0.23, 
			3 => 0.32, 
			_ => 0.65, 
		};
		int num2 = (int)(num * 22050.0);
		double[] array = new double[num2];
		Random random = new Random(53171 + kind * 41);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		double num7 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num8 = (double)i / 22050.0;
			double num9 = num8 / num;
			double num10 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.025 * (num10 - num3);
			num4 += 0.15 * (num10 - num4);
			num5 += 0.42 * (num10 - num5);
			num6 += Math.PI * 2.0 * kind switch
			{
				3 => 54.0 + 81.0 * Math.Exp((0.0 - num8) * 35.0), 
				2 => 170.0 - 100.0 * num9, 
				_ => 65.0 + 7.0 * Math.Sin(num8 * 13.0), 
			} / 22050.0;
			if (random.NextDouble() < ((kind == 1) ? 0.0012 : 0.0018))
			{
				num7 = random.NextDouble() * 0.7;
			}
			num7 *= 0.94;
			double num11 = num3 * 1.5 + (num4 - num3) * 0.65 + (num5 - num4) * 0.16 + num7 * num10;
			array[i] = kind switch
			{
				0 => (num11 + Math.Sin(num6) * 0.13) * Math.Sin(Math.PI * num9) * (0.7 + 0.3 * num9), 
				1 => num11 * (0.73 + 0.15 * Math.Sin(num8 * 17.0) + 0.12 * Math.Sin(num8 * 31.0)), 
				2 => ((num5 - num3) * 1.1 + Math.Sin(num6) * 0.16) * Math.Sin(num9 * Math.PI) * Math.Exp((0.0 - num9) * 1.6), 
				3 => (Math.Sin(num6) * 0.43 + num3 * 3.6 + (num5 - num4) * 0.7) * Math.Exp((0.0 - num8) * 16.0), 
				_ => (num11 * 1.3 + Math.Sin(num6) * 0.24) * Math.Sin(num9 * Math.PI) * Math.Exp((0.0 - num9) * 1.5), 
			};
		}
		byte[] array2 = new byte[num2 * 2];
		int num12 = 1036;
		for (int j = 0; j < num2; j++)
		{
			double num13 = array[j];
			if (j >= num12)
			{
				num13 += array[j - num12] * 0.13;
			}
			double num14 = Math.Min(1.0, (double)j / 88.2) * Math.Min(1.0, (double)(num2 - 1 - j) / (22050.0 * ((kind == 1) ? 0.025 : 0.04)));
			short num15 = (short)(Math.Tanh(num13 * 1.8) * ((kind == 1) ? 0.19 : 0.42) * num14 * 32767.0);
			array2[j * 2] = (byte)num15;
			array2[j * 2 + 1] = (byte)(num15 >> 8);
		}
		return RoundPlayerClip(array2, (kind == 1) ? 2700 : 3600);
	}

	public void SetFinaleMix(float gain)
	{
	}

	public void StopClashSounds()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("clash", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	public void PlayClashSustain()
	{
		Collect();
		if (!voices.Any((Voice v) => v.Key == "clashsustain"))
		{
			Play("clashsustain");
		}
	}

	public void PlayClashSurge()
	{
		StopClashSounds();
		SetFinaleMix(0.13f);
		Play("clashsurge");
	}

	public void PlayClashBreak()
	{
		StopClashSounds();
		SetFinaleMix(0f);
		Play("clashbreak");
	}

	public void PlayClashExplosion()
	{
		StopClashSounds();
		SetFinaleMix(0.12f);
		Play("clashexplosion");
	}

	private static byte[] MakeClashSound(int kind)
	{
		if (kind == 10)
		{
			return MakeFinalePressureSurge();
		}
		double num;
		switch (kind)
		{
		case 11:
			return MakeFinaleMetal();
		case 12:
			return MakeFinaleAftershock();
		case 0:
			num = 2.5;
			break;
		case 1:
			num = 0.52;
			break;
		case 2:
			num = 3.5;
			break;
		case 3:
			num = 2.5;
			break;
		case 4:
			num = 0.15;
			break;
		case 5:
			num = 2.2;
			break;
		case 6:
			num = 1.2;
			break;
		case 7:
			num = 5.0;
			break;
		case 8:
			num = 0.72;
			break;
		case 10:
			num = 1.8666666666666667;
			break;
		default:
			num = 0.9;
			break;
		}
		double num2 = num;
		int num3 = (int)(num2 * 22050.0);
		double[] array = new double[num3];
		Random random = new Random(24191 + kind * 67);
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double num9 = 0.0;
		bool flag;
		for (int i = 0; i < num3; i++)
		{
			double num10 = (double)i / 22050.0;
			double num11 = num10 / num2;
			double num12 = random.NextDouble() * 2.0 - 1.0;
			num4 += 0.011 * (num12 - num4);
			num5 += 0.085 * (num12 - num5);
			num6 += 0.34 * (num12 - num6);
			double num13 = num5 - num4;
			double num14 = num6 - num5;
			double num15 = kind switch
			{
				0 => 32.0 + 132.0 * num11 * num11, 
				1 => 34.0 + 151.0 * Math.Exp((0.0 - num10) * 20.0), 
				2 => 61.0 + 165.0 * num11 * num11, 
				3 => 49.0 + 3.4 * Math.Sin(num10 * 5.1), 
				4 => 72.0 + 146.0 * Math.Exp((0.0 - num10) * 61.0), 
				5 => 33.0 + 147.0 * Math.Exp((0.0 - num10) * 8.0), 
				6 => 37.0 + 83.0 * Math.Exp((0.0 - num10) * 5.0), 
				7 => 110.0, 
				8 => 44.0 + 20.0 * Math.Exp((0.0 - num10) * 28.0), 
				10 => 39.0 + 219.0 * num11 * num11, 
				_ => 36.0 + 172.0 * Math.Exp((0.0 - num10) * 19.0), 
			};
			num7 += Math.PI * 2.0 * num15 / 22050.0;
			num8 += Math.PI * 2.0 * (num15 * 1.503 + 2.7) / 22050.0;
			num9 += Math.PI * 2.0 * (num15 * 3.019 + 9.0) / 22050.0;
			double num16;
			switch (kind)
			{
			case 0:
			{
				double num25 = SmoothAudio(num11);
				double num26 = 0.75 + 0.25 * Math.Pow(Math.Sin(num10 * 17.0 + num11 * 18.0), 2.0);
				double num27 = Math.Pow(0.5 + 0.5 * Math.Sin(Math.PI * 2.0 * (1.1 * num10 + 1.45 * num10 * num10)), 5.0);
				num16 = (Math.Sin(num7) * 0.22 + Math.Sin(num8) * 0.095 + num4 * 5.1 + num13 * (0.5 + 1.1 * num11)) * num25 * num26;
				num16 += (num4 * 2.8 + Math.Sin(num7 * 0.5) * 0.22) * num27 * num25;
				num16 += Math.Sin(num9 + 0.8 * Math.Sin(num10 * 29.0)) * 0.032 * num25;
				num16 += CinematicPing(num10, 1568.0, 0.31, 5.3);
				num16 += Math.Sin(Math.PI * 2.0 * (102.0 * num10 + 48.0 * num10 * num10)) * 0.035 * SmoothAudio((num11 - 0.48) / 0.42);
				break;
			}
			case 1:
			{
				double num21 = Math.Pow(1.0 - num11, 0.6);
				double num22 = Math.Exp((0.0 - num10) * 34.0);
				num16 = (num4 * 7.7 + num13 * 2.7 + Math.Sin(num7) * 0.56) * Math.Exp((0.0 - num10) * 5.2) + num14 * 1.15 * num22 + Math.Sin(num8) * 0.1 * num21;
				break;
			}
			case 2:
			{
				double num32 = SmoothAudio((num11 - 0.27) / 0.47);
				double num33 = SmoothAudio(num11 / 0.6);
				double num34 = 0.86 + 0.1 * Math.Sin(num10 * 12.7) + 0.04 * Math.Sin(num10 * 29.0);
				num16 = (num4 * 3.9 + num13 * (0.95 + num11 * 0.8) + Math.Sin(num7 + 0.42 * Math.Sin(num8)) * 0.15) * num33 * num34;
				num16 += (Math.Sin(1845.1516132328934 * num10) * 0.043 + Math.Sin(Math.PI * 880.0 * num10) * 0.027 + Math.Sin(3690.303226465787 * num10) * 0.014) * num32;
				num16 += CinematicPing(num10, 1244.51, 0.29, 4.8);
				num16 += Math.Sin(num9) * 0.024 * num33;
				break;
			}
			case 3:
			{
				double num30 = 0.74 + 0.14 * Math.Sin(num10 * 11.1) + 0.07 * Math.Sin(num10 * 27.3);
				double num31 = 0.5 + 0.5 * Math.Sin(num10 * 41.0 + 0.8 * Math.Sin(num10 * 5.7));
				num16 = (num4 * 4.8 + num13 * 1.8 + Math.Sin(num7 + 0.26 * Math.Sin(num8)) * 0.16) * num30;
				num16 += num14 * 0.085 * num31 + Math.Sin(num9) * 0.022;
				break;
			}
			case 4:
			{
				double num28 = Math.Exp((0.0 - num10) * 45.0);
				double num29 = Math.Exp((0.0 - num10) * 27.0);
				num16 = Math.Sin(num7) * 0.48 * num29 + num13 * 1.55 * num28 + num14 * 0.36 * Math.Exp((0.0 - num10) * 74.0);
				num16 += Math.Sin(Math.PI * 944.0 * num10) * 0.065 * Math.Exp((0.0 - num10) * 31.0);
				break;
			}
			case 5:
				num16 = (Math.Sin(num7) * 0.58 + num4 * 6.7 + num13 * 2.0) * Math.Exp((0.0 - num10) * 1.9) + num14 * 1.1 * Math.Exp((0.0 - num10) * 17.0);
				if (num10 > 0.21)
				{
					num16 += (num13 * 1.5 + Math.Sin(Math.PI * 152.0 * (num10 - 0.21)) * 0.23) * Math.Exp((0.0 - (num10 - 0.21)) * 12.0);
				}
				break;
			case 6:
				num16 = (Math.Sin(num7) * 0.46 + num4 * 5.4 + num13 * 1.0) * Math.Exp((0.0 - num10) * 3.7);
				num16 += Math.Sin(Math.PI * 2.0 * (188.0 * num10 - 36.0 * num10 * num10)) * 0.095 * Math.Exp((0.0 - num10) * 4.1);
				break;
			case 7:
			{
				double num23 = SmoothAudio((num11 - 0.57) / 0.31);
				double num24 = Math.Sin(Math.PI * num11);
				num16 = (Math.Sin(922.5600986531787 * num10) * 0.048 + Math.Sin(Math.PI * 440.0 * num10) * 0.027 + Math.Sin(1097.1069864866276 * num10) * 0.017 * (1.0 - num23) + Math.Sin(1845.1516132328934 * num10) * 0.022 * num23) * num24;
				num16 += num4 * 0.34 * num24;
				break;
			}
			case 8:
			{
				double num20 = num10 - 0.185;
				num16 = (Math.Sin(Math.PI * 112.0 * num10) * 0.77 + num4 * 1.9) * Math.Exp((0.0 - num10) * 34.0);
				if (num20 > 0.0)
				{
					num16 += (Math.Sin(Math.PI * 86.0 * num20) * 0.54 + num4 * 1.35) * Math.Exp((0.0 - num20) * 30.0);
				}
				break;
			}
			case 10:
			{
				double num17 = 0.34 + 0.66 * SmoothAudio(num11);
				double num18 = 0.82 + 0.18 * Math.Sin(num10 * 22.0 + num11 * 24.0);
				num16 = (num4 * 5.4 + num13 * (1.5 + 1.1 * num11) + Math.Sin(num7) * 0.25 + Math.Sin(num8) * 0.11) * num17 * num18;
				num16 += num14 * 0.37 * num11 * num11 + Math.Sin(num9) * 0.035 * num11;
				num16 += (Math.Sin(Math.PI * 134.0 * num10) * 0.31 + num13 * 1.3) * Math.Exp((0.0 - num10) * 19.0);
				double num19 = Math.Pow(0.5 + 0.5 * Math.Sin(Math.PI * 2.0 * (2.0 * num10 + 2.7 * num10 * num10)), 7.0);
				num16 += (num13 * 1.6 + num4 * 2.0) * num19 * num11;
				break;
			}
			default:
				num16 = (Math.Sin(num7) * 0.64 + num4 * 6.1 + num13 * 2.5) * Math.Exp((0.0 - num10) * 4.0) + num14 * 1.25 * Math.Exp((0.0 - num10) * 21.0) + Math.Sin(num8) * 0.11 * Math.Exp((0.0 - num10) * 5.3);
				break;
			}
			flag = ((kind == 1 || (uint)(kind - 4) <= 1u || kind == 9) ? true : false);
			double num35;
			if (flag)
			{
				num35 = 0.0018;
			}
			else
			{
				num35 = ((kind == 8) ? 0.003 : 0.012);
			}
			double num36 = kind switch
			{
				7 => 0.15, 
				3 => 0.065, 
				_ => 0.035, 
			};
			array[i] = num16 * SmoothAudio(num10 / num35) * (1.0 - SmoothAudio((num10 - (num2 - num36)) / num36));
		}
		double num37 = kind switch
		{
			0 => 0.49, 
			1 => 0.6, 
			2 => 0.43, 
			3 => 0.24, 
			4 => 0.38, 
			5 => 0.59, 
			6 => 0.48, 
			7 => 0.33, 
			8 => 0.4, 
			10 => 0.53, 
			_ => 0.6, 
		};
		int num38;
		if (kind == 8)
		{
			num38 = 820;
		}
		else
		{
			int num39;
			if (kind == 7)
			{
				num39 = 1700;
			}
			else
			{
				flag = ((kind == 1 || kind == 5 || kind == 9) ? true : false);
				num39 = (flag ? 4100 : (kind switch
				{
					3 => 2550, 
					4 => 3200, 
					_ => 3650, 
				}));
			}
			num38 = num39;
		}
		double num40 = num38;
		double[] dry = array;
		num = num37;
		double cutoff = num40;
		flag = ((kind == 4 || kind == 8) ? true : false);
		return RenderCinematicStem(dry, num, cutoff, !flag, kind switch
		{
			3 => 0.12, 
			7 => 0.23, 
			_ => 0.19, 
		});
	}

	private static double CinematicPing(double time, double pitch, double gain, double decay)
	{
		return (Math.Sin(Math.PI * 2.0 * pitch * time) * Math.Exp((0.0 - time) * decay) + Math.Sin(Math.PI * 2.0 * (pitch * 1.502 + 1.7) * time) * 0.23 * Math.Exp((0.0 - time) * (decay + 5.0)) + Math.Sin(Math.PI * 2.0 * (pitch * 2.011) * time) * 0.045 * Math.Exp((0.0 - time) * (decay + 12.0))) * gain * SmoothAudio(time / 0.0016);
	}

	private static byte[] RenderCinematicStem(double[] dry, double gain, double cutoff, bool room, double roomGain)
	{
		int num = dry.Length;
		byte[] array = new byte[num * 2];
		int num2 = 904;
		int num3 = 2138;
		int num4 = 3991;
		int num5 = 6460;
		double num6 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num7 = 0.0;
			if (room)
			{
				if (i >= num2)
				{
					num7 += dry[i - num2] * roomGain;
				}
				if (i >= num3)
				{
					num7 += dry[i - num3] * roomGain * 0.67;
				}
				if (i >= num4)
				{
					num7 += dry[i - num4] * roomGain * 0.41;
				}
				if (i >= num5)
				{
					num7 += dry[i - num5] * roomGain * 0.23;
				}
			}
			num6 += 0.19 * (num7 - num6);
			double num8 = 1.0 - SmoothAudio(((double)i - ((double)num - 705.6)) / 705.6);
			short num9 = (short)(Math.Tanh((dry[i] + num6) * 1.55) * gain * num8 * 32767.0);
			array[i * 2] = (byte)num9;
			array[i * 2 + 1] = (byte)(num9 >> 8);
		}
		return RoundPlayerClip(array, cutoff);
	}

	private static double SmoothAudio(double value)
	{
		value = Math.Clamp(value, 0.0, 1.0);
		return value * value * (3.0 - 2.0 * value);
	}

	private void PrepareDialogueSounds()
	{
		for (int i = 0; i < 5; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				clips[$"talk{i}{j}"] = MakeDialogueSyllable(i, j);
			}
		}
	}

	internal void PlayDialogueVoice(int person, int variant)
	{
		StopDialogueVoice();
		Play($"talk{Math.Clamp(person, 0, 4)}{Math.Clamp(variant, 0, 2)}");
	}

	internal void StopDialogueVoice()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("talk", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakeDialogueSyllable(int person, int variant)
	{
		int num = 1345;
		byte[] array = new byte[num * 2];
		double num2 = (new double[5] { 122.0, 172.0, 83.0, 248.0, 208.0 })[person] * (1.0 + (double)(variant - 1) * 0.035);
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / 22050.0;
			double num4 = Math.PI * 2.0 * num2 * num3;
			double num5 = 0.0;
			for (int j = 1; j <= 8; j++)
			{
				double num6 = (double)j * num2;
				double num7 = 0.24 + 0.66 * Math.Exp(0.0 - Math.Pow((num6 - (double)(person switch
				{
					3 => 990, 
					2 => 510, 
					_ => 760, 
				})) / 370.0, 2.0));
				num5 += Math.Sin(num4 * (double)j + 0.08 * Math.Sin(num4 * 0.7)) * num7 / Math.Pow(j, 1.5);
			}
			double num8 = Math.Pow(Math.Sin(Math.PI * num3 / 0.061), 1.4);
			short num9 = (short)(Math.Tanh(num5 * 1.2) * num8 * 0.17 * 32767.0);
			array[i * 2] = (byte)num9;
			array[i * 2 + 1] = (byte)(num9 >> 8);
		}
		return array;
	}

	public void PlayEchoFlight()
	{
		Collect();
		if (!voices.Any((Voice v) => v.Key == "echoflight"))
		{
			Play("echoflight");
		}
	}

	public void StopEchoFlight()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key == "echoflight")
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakeEchoStart()
	{
		int num = 18081;
		double[] array = new double[num];
		Random random = new Random(27531);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = random.NextDouble() * 2.0 - 1.0;
			num2 += Math.PI * 2.0 * (1235.0 + 155.0 * Math.Exp((0.0 - num5) * 65.0)) / 22050.0;
			num3 += 0.04 * (num6 - num3);
			num4 += 0.21 * (num6 - num4);
			double num7 = (Math.Sin(num2) * 0.62 + Math.Sin(num2 * 2.414) * 0.17 * Math.Exp((0.0 - num5) * 12.0) + Math.Sin(num2 * 3.73) * 0.055 * Math.Exp((0.0 - num5) * 26.0)) * Math.Exp((0.0 - num5) * 7.5);
			double num8 = ((num5 > 0.045) ? (Math.Sin(Math.Min(1.0, (num5 - 0.045) / 0.42) * Math.PI) * Math.Exp((0.0 - Math.Max(0.0, num5 - 0.18)) * 5.0)) : 0.0);
			double num9 = (num4 - num3) * 1.1 * num8 + Math.Sin(num5 * (Math.PI * 2.0) * 176.0) * 0.035 * num8;
			array[i] = (num7 + num9) * Math.Min(1.0, num5 / 0.004) * Math.Min(1.0, (0.82 - num5) / 0.08);
		}
		byte[] array2 = new byte[num * 2];
		int num10 = 2359;
		int num11 = 4828;
		for (int j = 0; j < num; j++)
		{
			double num12 = array[j] + ((j >= num10) ? (array[j - num10] * 0.25) : 0.0) + ((j >= num11) ? (array[j - num11] * 0.11) : 0.0);
			double num13 = Math.Min(1.0, (double)(num - 1 - j) / 992.25);
			short num14 = (short)(Math.Tanh(num12 * 1.35) * num13 * 0.43 * 32767.0);
			array2[j * 2] = (byte)num14;
			array2[j * 2 + 1] = (byte)(num14 >> 8);
		}
		return RoundPlayerClip(array2, 3900.0);
	}

	private static byte[] MakeEchoFlight()
	{
		int num = 10290;
		double[] array = new double[num];
		Random random = new Random(8137);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = num5 / (7.0 / 15.0);
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.047 * (num7 - num2);
			num3 += 0.2 * (num7 - num3);
			num4 += Math.PI * 2.0 * (710.0 - 370.0 * num6) / 22050.0;
			double num8 = (num3 - num2) * 1.8 + Math.Sin(num4 + Math.Sin(num4 * 0.501) * 0.4) * 0.18;
			double num9 = Math.Min(1.0, num5 / 0.009) * Math.Pow(Math.Max(0.0, 1.0 - num6), 1.35) * (0.85 + 0.15 * Math.Sin(num5 * 48.0));
			array[i] = num8 * num9;
		}
		byte[] array2 = new byte[num * 2];
		int num10 = 1345;
		int num11 = 2822;
		int num12 = 4696;
		for (int j = 0; j < num; j++)
		{
			double num13 = array[j] + ((j >= num10) ? (array[j - num10] * 0.44) : 0.0) + ((j >= num11) ? (array[j - num11] * 0.24) : 0.0) + ((j >= num12) ? (array[j - num12] * 0.12) : 0.0);
			double num14 = Math.Min(1.0, (double)(num - 1 - j) / 617.4);
			short num15 = (short)(Math.Tanh(num13 * 1.7) * num14 * 0.36 * 32767.0);
			array2[j * 2] = (byte)num15;
			array2[j * 2 + 1] = (byte)(num15 >> 8);
		}
		return RoundPlayerClip(array2, 2800.0);
	}

	private static byte[] MakeEchoImpact()
	{
		byte[] array = new byte[10584];
		Random random = new Random(1889);
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < array.Length / 2; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = random.NextDouble() * 2.0 - 1.0;
			num += 0.045 * (num6 - num);
			num2 += 0.26 * (num6 - num2);
			num3 += 0.55 * (num6 - num3);
			num4 += Math.PI * 2.0 * (112.0 + 140.0 * Math.Exp((0.0 - num5) * 38.0)) / 22050.0;
			double num7 = Math.Sin(num4) * Math.Exp((0.0 - num5) * 29.0) * 0.54;
			double num8 = (num3 - num2) * Math.Exp((0.0 - num5) * 57.0) * 1.75;
			double num9 = (num2 - num) * Math.Exp((0.0 - num5) * 30.0) * 0.92;
			double num10 = Math.Sin(num4 * 4.07) * Math.Exp((0.0 - num5) * 43.0) * 0.14;
			double num11 = Math.Min(1.0, num5 / 0.0018) * Math.Min(1.0, (0.24 - num5) / 0.024);
			short num12 = (short)(Math.Tanh((num7 + num8 + num9 + num10) * 1.55) * num11 * 0.39 * 32767.0);
			array[i * 2] = (byte)num12;
			array[i * 2 + 1] = (byte)(num12 >> 8);
		}
		return RoundPlayerClip(array, 3600.0);
	}

	private static byte[] MakeFocusEntry()
	{
		int num = 7056;
		byte[] array = new byte[num * 2];
		Random random = new Random(817);
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / 22050.0;
			double num4 = num3 / 0.32;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.21 * (num5 - num2);
			double num6 = (((int)(num3 * 59.0) % 3 == 0) ? 0.35 : 1.0);
			double num7 = Math.Sin(Math.PI * num4) * num6;
			short num8 = (short)(Math.Tanh((num2 * 0.42 + Math.Sin(Math.PI * 2.0 * (330.0 * num3 + 200.0 * num3 * num3)) * 0.2 + Math.Sin(num3 * (Math.PI * 2.0) * 74.0) * 0.22) * num7 * 1.8) * 0.22 * 32767.0);
			array[i * 2] = (byte)num8;
			array[i * 2 + 1] = (byte)(num8 >> 8);
		}
		return RoundPlayerClip(array, 2400.0);
	}

	public void SetMusic(int round, bool intense, bool duck, bool clash = false)
	{
		int num;
		if (clash)
		{
			num = 9;
		}
		else
		{
			bool flag = ((round == 10 || (uint)(round - 12) <= 4u) ? true : false);
			num = (flag ? round : ((round >= 1 && round <= 4) ? round : 0));
		}
		requestedMusic = num;
		if (requestedMusic == 0)
		{
			StopMusic();
		}
		else if (!Muted && !DeviceUnavailable && !paused && musicKey != requestedMusic)
		{
			StartMusic(requestedMusic);
		}
	}

	internal void SetFinaleScore(bool fromGather, double sceneSeconds)
	{
		requestedMusic = (fromGather ? 10 : 9);
		finaleScoreSeconds = Math.Max(0.0, sceneSeconds - (fromGather ? 12.0 : 0.0));
		if (!Muted && !DeviceUnavailable && !paused && musicKey != requestedMusic)
		{
			StartMusic(requestedMusic);
		}
		softwareMixer.SynchronizeFinaleMusic(requestedMusic, finaleScoreSeconds);
	}

	internal void PreloadMusic(int key)
	{
		if (!musicClips.ContainsKey(key) && !loadingScores.ContainsKey(key) && !failedScores.Contains(key))
		{
			loadingScores[key] = Task.Run(() => LoadScore(key));
		}
	}

	private void StartMusic(int key)
	{
		if (Muted || paused || DeviceUnavailable || key == 0 || failedScores.Contains(key) || musicKey == key)
		{
			return;
		}
		if (!musicClips.TryGetValue(key, out byte[] value))
		{
			if (!loadingScores.TryGetValue(key, out Task<byte[]> value2))
			{
				value2 = (loadingScores[key] = Task.Run(() => LoadScore(key)));
			}
			if (!value2.IsCompleted)
			{
				return;
			}
			if (value2.IsFaulted || value2.IsCanceled)
			{
				failedScores.Add(key);
				loadingScores.Remove(key);
				return;
			}
			value = (musicClips[key] = value2.Result);
			loadingScores.Remove(key);
		}
		SoftwareAudioMixer softwareAudioMixer = softwareMixer;
		int key2 = key;
		byte[] pcm = value;
		int num = key;
		bool flag = (uint)(num - 9) <= 1u;
		float gain;
		if (flag)
		{
			gain = 0.2704f;
		}
		else
		{
			gain = ((key == 12) ? 0.162f : 0.09f);
		}
		double crossfadeSeconds;
		if (key == 9)
		{
			crossfadeSeconds = 1.2;
		}
		else
		{
			crossfadeSeconds = ((key == 10) ? 0.0 : 0.48);
		}
		num = key;
		bool flag2 = (uint)(num - 9) <= 1u;
		softwareAudioMixer.SetMusic(key2, pcm, gain, crossfadeSeconds, flag2 ? finaleScoreSeconds : 0.0);
		if (musicClips.Count > 2)
		{
			int num2 = musicKey;
			int[] array = musicClips.Keys.ToArray();
			foreach (int num3 in array)
			{
				if (num3 != key && num3 != num2)
				{
					musicClips.Remove(num3);
				}
			}
		}
		musicKey = key;
	}

	private static byte[] LoadScore(int key)
	{
		return MakeRoundScore(key);
	}

	private void UpdateMusic()
	{
		if (!paused && !Muted && requestedMusic > 0 && !DeviceUnavailable && musicKey != requestedMusic)
		{
			StartMusic(requestedMusic);
		}
	}

	private void StopMusic()
	{
		softwareMixer.StopMusic();
		musicKey = 0;
	}

	public GameAudio()
	{
		clips["cinderstart"] = MakeCinderSound(0);
		clips["cinderthrow"] = MakeCinderSound(2);
		clips["cinderhit"] = MakeCinderSound(3);
		clips["cinderbrand"] = MakeCinderSound(4);
		clips["phase"] = MakeBeam(0.7, charge: true);
		clips["phasebreak"] = MakeBeam(0.7, charge: false);
		clips["bossintro"] = MakeSoftAbility(0.52, 96.0, 49.0, 0.32, 0.27, 429);
		clips["bossdefeat"] = MakeBossDefeat();
		clips["bossburst2"] = MakeIndependentBossBurst(infernal: false);
		clips["bossburst3"] = MakeIndependentBossBurst(infernal: true);
		clips["gravity"] = Make(0.55, 160.0, 760.0, 0.25, 0.22);
		clips["counterbeam"] = MakeGrandBeam(0.55, charge: false, counter: true);
		clips["meteorhit"] = Make(0.16, 130.0, 43.0, 0.85, 0.22);
		clips["menhera"] = MakeBeam(0.8, charge: false);
		clips["dashwarn"] = Make(0.07, 1550.0, 1700.0, 0.01, 0.17);
		clips["dash"] = Make(0.24, 900.0, 85.0, 0.75, 0.24);
		clips["absorb"] = MakeSoftAbility(0.32, 95.0, 228.0, 0.45, 0.17, 411);
		clips["eat"] = MakeSoftAbility(0.22, 260.0, 96.0, 0.62, 0.18, 412);
		clips["dodge"] = MakeWhoosh();
		clips["clone"] = MakePlayerRelease(0.56, 0.24);
		clips["parry"] = MakeKick(perfect: false);
		clips["kickswing"] = MakeWhoosh();
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				clips[$"step{i}{j}"] = MakeFootstep(i, j);
			}
		}
		clips["impact"] = MakeSoftAbility(0.24, 136.0, 54.0, 0.43, 0.26, 418);
		clips["crash"] = MakeSoilLanding(0.36, 0.67);
		clips["hurt"] = MakeSoftAbility(0.26, 148.0, 66.0, 0.3, 0.24, 419);
		clips["jump"] = MakeWhoosh();
		clips["select"] = MakeSoftAbility(0.16, 225.0, 280.0, 0.06, 0.13, 420);
		clips["round"] = MakeRoundedReward();
		clips["beat"] = Make(0.08, 780.0, 780.0, 0.02, 0.12);
		clips["final"] = Make(0.15, 1150.0, 1150.0, 0.1, 0.17);
		clips["down"] = MakeSoftAbility(0.45, 160.0, 45.0, 0.18, 0.22, 421);
		clips["charge"] = MakeSoftAbility(0.3, 135.0, 350.0, 0.15, 0.14, 422);
		clips["beat0"] = Make(0.07, 520.0, 440.0, 0.06, 0.16);
		clips["beat1"] = Make(0.07, 660.0, 540.0, 0.06, 0.16);
		clips["beat2"] = Make(0.09, 880.0, 680.0, 0.08, 0.19);
		clips["beam"] = MakeGrandBeam(0.88, charge: false);
		clips["echoflight"] = MakeEchoFlight();
		clips["furiosostart"] = MakeEchoStart();
		clips["echohit"] = MakeEchoImpact();
		clips["focusenter"] = MakeFocusEntry();
		clips["timestopstart"] = MakeTimeStopStart();
		clips["timestophold"] = MakeTimeStopHold();
		clips["timestoprelease"] = MakeTimeStopRelease();
		clips["timestopstone"] = MakeTimeStopStone();
		clips["clashdespair"] = MakeRodianLastVowSound(rage: false);
		clips["clashrage"] = MakeRodianLastVowSound(rage: true);
		clips["clashcharge"] = MakeClashSound(0);
		clips["clashapproach"] = MakeClashSound(1);
		clips["clashhero"] = MakeClashSound(2);
		clips["clashsustain"] = MakeClashSound(3);
		clips["clashtap"] = MakeClashSound(4);
		clips["clashfinish"] = MakeClashSound(5);
		clips["clashfail"] = MakeClashSound(6);
		clips["clashmemory"] = MakeClashSound(7);
		clips["clashheart"] = MakeClashSound(8);
		clips["clashignite"] = MakeClashSound(9);
		clips["clashsurge"] = MakeClashSound(10);
		clips["clashbreak"] = MakeClashSound(11);
		clips["clashexplosion"] = MakeClashSound(12);
		clips["exitpant"] = MakeExitPant();
		clips["slidein"] = MakeSlide(entry: true);
		clips["slidebody"] = MakeSlide(entry: false);
		clips["slideout"] = MakeSlideRelease();
		clips["inhale"] = MakeInhale();
		clips["landsoft"] = MakeSoilLanding(0.39, 0.45);
		clips["landmid"] = MakeSoilLanding(0.5, 0.72);
		clips["landheavy"] = MakeSoilLanding(0.65, 1.0);
		clips["perfect"] = MakeKick(perfect: true);
		clips["reverse"] = MakePlayerRelease(0.43, 0.28);
		clips["reward"] = MakeRoundedReward();
		clips["ruleblue"] = MakeCue(2);
		clips["ruleorange"] = MakeCue(3);
		clips["rulesafe"] = Make(0.12, 620.0, 940.0, 0.0, 0.11);
		clips["volley"] = Make(0.12, 180.0, 80.0, 0.32, 0.15);
		for (int k = 26; k <= 62; k++)
		{
			clips["lasercharge" + k] = MakeGrandBeam((double)k / 60.0, charge: true);
		}
		ApplySoundRemaster();
		ApplyOriginalSkillSounds();
		PrepareHyeonseoSounds();
		PrepareRealmCinemaSounds();
		PrepareBonesNecromancerSounds();
		PrepareCraftSkillSounds();
		ApplySfxClarity();
		PrepareDialogueSounds();
		PrepareSoundResources();
		audioOutput = new SteadyWaveOutput(softwareMixer);
		BeginAudioHealth();
	}

	public void PlayLaserCharge(int frames)
	{
		Play("lasercharge" + Math.Clamp(frames, 26, 62));
	}

	public void CancelLaserCharge()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("lasercharge", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakePrism(bool perfect)
	{
		double num = (perfect ? 0.4 : 0.25);
		int num2 = (int)(num * 22050.0);
		byte[] array = new byte[num2 * 2];
		Random random = new Random(941);
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.2 * (num6 - num3);
			num4 += Math.PI * 2.0 * (950.0 + 4200.0 * Math.Exp((0.0 - num5) * 46.0)) / 22050.0;
			double num7 = (num6 - num3) * Math.Exp((0.0 - num5) * 60.0) * 0.9;
			double num8 = Math.Sin(num4) * Math.Exp((0.0 - num5) * 19.0) * 0.38;
			double num9 = (Math.Sin(num5 * (Math.PI * 2.0) * 2310.0) + 0.6 * Math.Sin(num5 * (Math.PI * 2.0) * 3447.0)) * Math.Exp((0.0 - num5) * (double)(perfect ? 12 : 23)) * 0.27;
			double num10 = Math.Sin(num5 * (Math.PI * 2.0) * 110.0) * Math.Exp((0.0 - num5) * 55.0) * 0.4;
			double num11 = (perfect ? (Math.Sin(num5 * (Math.PI * 2.0) * 4620.0) * Math.Exp((0.0 - num5) * 15.0) * 0.13) : 0.0);
			double num12 = Math.Min(1.0, (num - num5) * 55.0);
			double num13 = Math.Min(1.0, num5 / 0.001);
			short num14 = (short)(Math.Tanh((num7 + num8 + num9 + num10 + num11) * 1.8) * 0.34 * num12 * num13 * 32767.0);
			array[i * 2] = (byte)num14;
			array[i * 2 + 1] = (byte)(num14 >> 8);
		}
		return array;
	}

	private static byte[] MakeCue(int kind)
	{
		int num = 7938;
		byte[] array = new byte[num * 2];
		double num2 = 0.0;
		double[] array2 = kind switch
		{
			2 => new double[3] { 660.0, 520.0, 420.0 }, 
			1 => new double[3] { 440.0, 660.0, 880.0 }, 
			_ => new double[3] { 420.0, 560.0, 740.0 }, 
		};
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / 22050.0;
			int num4 = Math.Min(2, (int)(num3 / 0.105));
			double num5 = num3 - (double)num4 * 0.105;
			num2 += Math.PI * 2.0 * array2[num4] / 22050.0;
			double num6 = Math.Min(1.0, num5 / 0.003) * Math.Exp((0.0 - num5) * 24.0) * Math.Min(1.0, (0.36 - num3) * 30.0);
			short num7 = (short)((Math.Sin(num2) + Math.Sin(num2 * 2.0) * 0.2) * num6 * 0.13 * 32767.0);
			array[i * 2] = (byte)num7;
			array[i * 2 + 1] = (byte)(num7 >> 8);
		}
		return array;
	}

	private static byte[] MakeBeam(double duration, bool charge)
	{
		int num = (int)(22050.0 * duration);
		byte[] array = new byte[num * 2];
		double[] array2 = new double[1587];
		Random random = new Random(731);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = num5 / duration;
			double num7 = (charge ? (180.0 + 1350.0 * num6 * num6) : (95.0 + 1800.0 * Math.Exp((0.0 - num5) * 16.0)));
			num2 += num7 / 22050.0;
			num3 += num7 * 1.027 / 22050.0;
			double num8 = num2 % 1.0 * 2.0 - 1.0;
			double num9 = Math.Sin(num3 * (Math.PI * 2.0)) + 0.3 * Math.Sin(num2 * (Math.PI * 2.0) * 3.0);
			double num10 = random.NextDouble() * 2.0 - 1.0;
			num4 += 0.15 * (num10 - num4);
			double num11 = (charge ? (Math.Min(1.0, num6 * 20.0) * (0.2 + 0.8 * num6) * Math.Min(1.0, (1.0 - num6) * 28.0)) : (Math.Min(1.0, num5 / 0.008) * Math.Pow(1.0 - num6, 1.45)));
			double num12;
			if (charge)
			{
				num12 = (num8 * 0.55 + num9 * 0.18 + num4 * 0.2) * (0.75 + 0.25 * Math.Sin(num5 * 47.0 * (Math.PI * 2.0)));
			}
			else
			{
				double num13 = Math.Exp((0.0 - num5) * 24.0);
				double num14 = Math.Sin(Math.PI * 2.0 * (62.0 * num5 + 5.0 * Math.Sin(num5 * 8.0)));
				num12 = (num8 * 0.34 + num9 * 0.24 + num10 * num13 * 0.65 + num4 * 0.22 + num14 * 0.36) * (0.83 + 0.17 * Math.Sin(num5 * 31.0 * (Math.PI * 2.0)));
			}
			double num15 = Math.Tanh(num12 * 2.8) * num11;
			int num16 = i % array2.Length;
			double num17 = (array2[num16] = num15 + array2[num16] * 0.28);
			double num18 = Math.Min(1.0, (1.0 - num6) * 20.0);
			short num19 = (short)(Math.Clamp(num17 * (charge ? 0.24 : 0.39) * num18, -0.7, 0.7) * 32767.0);
			array[i * 2] = (byte)num19;
			array[i * 2 + 1] = (byte)(num19 >> 8);
		}
		return array;
	}

	private static byte[] MakeWhoosh()
	{
		int num = 5512;
		byte[] array = new byte[num * 2];
		Random random = new Random(628);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.026 * (num5 - num2);
			num3 += (0.11 + 0.08 * (1.0 - num4 / 0.25)) * (num5 - num3);
			double num6 = Math.Pow(Math.Sin(Math.PI * num4 / 0.25), 1.6) * Math.Exp((0.0 - num4) * 3.2);
			short num7 = (short)(Math.Tanh((num3 - num2) * 2.8 + num2 * 0.55) * num6 * 0.24 * 32767.0);
			array[i * 2] = (byte)num7;
			array[i * 2 + 1] = (byte)(num7 >> 8);
		}
		return RoundPlayerClip(array, 1500.0);
	}

	private static byte[] MakeSoilLanding(double duration, double weight)
	{
		int num = (int)(duration * 22050.0);
		byte[] array = new byte[num * 2];
		Random random = new Random(1621);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double[] array2 = new double[7] { 0.014, 0.037, 0.071, 0.121, 0.187, 0.275, 0.382 };
		for (int i = 0; i < num; i++)
		{
			double num6 = (double)i / 22050.0;
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.022 * (num7 - num2);
			num3 += 0.18 * (num7 - num3);
			num4 += 0.065 * (num7 - num4);
			num5 += Math.PI * 2.0 * (42.0 + 64.0 * Math.Exp((0.0 - num6) * 29.0)) / 22050.0;
			double num8 = Math.Sin(num5) * Math.Exp((0.0 - num6) * 12.0) * 0.85;
			double num9 = num2 * Math.Exp((0.0 - num6) * 7.5) * 4.0;
			double num10 = 0.0;
			for (int j = 0; j < array2.Length; j++)
			{
				double num11 = num6 - array2[j];
				if (!(num11 < 0.0))
				{
					double num12 = Math.Min(1.0, num11 / 0.0025) * Math.Exp((0.0 - num11) * (double)((j < 3) ? 56 : 35));
					double num13 = (num3 - num2) * 1.55 + Math.Sin(num11 * (Math.PI * 2.0) * (double)(740 - j * 67)) * 0.12;
					num10 += num13 * num12 * (1.0 - (double)j * 0.105) * (0.65 + weight * 0.45);
				}
			}
			double num14 = num4 * Math.Exp((0.0 - Math.Max(0.0, num6 - 0.1)) * 8.0) * Math.Min(1.0, num6 / 0.06) * 0.95;
			double num15 = Math.Min(1.0, num6 / 0.003) * Math.Min(1.0, (duration - num6) * 24.0);
			short num16 = (short)(Math.Tanh((num8 + num9 + num10 + num14) * 1.6) * num15 * (0.22 + 0.16 * weight) * 32767.0);
			array[i * 2] = (byte)num16;
			array[i * 2 + 1] = (byte)(num16 >> 8);
		}
		return RoundPlayerClip(array, 1750.0);
	}

	private static byte[] RoundPlayerClip(byte[] pcm, double cutoff)
	{
		double num = 1.0 - Math.Exp(Math.PI * -2.0 * cutoff / 22050.0);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		int num5 = pcm.Length / 2;
		for (int i = 0; i < num5; i++)
		{
			double num6 = (double)(short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8)) / 32768.0;
			num2 += num * (num6 - num2);
			num3 += num * (num2 - num3);
			num4 += 0.0007 * (num3 - num4);
			double num7 = Math.Min(1.0, (double)i / 33.075) * Math.Min(1.0, (double)(num5 - 1 - i) / 264.6);
			short num8 = (short)(Math.Clamp((num3 - num4) * num7, -0.9, 0.9) * 32767.0);
			pcm[i * 2] = (byte)num8;
			pcm[i * 2 + 1] = (byte)(num8 >> 8);
		}
		return pcm;
	}

	private static byte[] MakeSoftAbility(double duration, double start, double end, double texture, double gain, int seed)
	{
		int num = (int)(duration * 22050.0);
		byte[] array = new byte[num * 2];
		Random random = new Random(seed);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = num5 / duration;
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.03 * (num7 - num3);
			num4 += 0.16 * (num7 - num4);
			num2 += Math.PI * 2.0 * (start + (end - start) * (1.0 - Math.Pow(1.0 - num6, 1.5))) / 22050.0;
			double num8 = Math.Sin(num2) + Math.Sin(num2 * 1.997) * 0.13;
			double num9 = (num4 - num3) * 2.2 + num3 * 0.75;
			double num10 = Math.Min(1.0, num5 / 0.007) * Math.Pow(1.0 - num6, 2.1);
			short num11 = (short)(Math.Tanh((num8 * (1.0 - texture) + num9 * texture) * 1.45) * num10 * gain * 32767.0);
			array[i * 2] = (byte)num11;
			array[i * 2 + 1] = (byte)(num11 >> 8);
		}
		return RoundPlayerClip(array, 1550.0);
	}

	private static byte[] MakePlayerRelease(double duration, double gain)
	{
		int num = (int)(duration * 22050.0);
		byte[] array = new byte[num * 2];
		Random random = new Random(817);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num6 = (double)i / 22050.0;
			double num7 = num6 / duration;
			double num8 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.026 * (num8 - num3);
			num4 += 0.19 * (num8 - num4);
			num2 += Math.PI * 2.0 * (48.0 + 125.0 * Math.Exp((0.0 - num6) * 18.0)) / 22050.0;
			double num9 = Math.Sin(num2) * Math.Exp((0.0 - num6) * 7.5) + (num4 - num3) * Math.Exp((0.0 - num6) * 10.0) * 2.8;
			double num10 = num3 * Math.Exp((0.0 - num6) * 5.0) * 2.1;
			num5 += 0.0018 * (num9 - num5);
			double num11 = Math.Min(1.0, num6 / 0.008) * Math.Min(1.0, (1.0 - num7) * 14.0);
			short num12 = (short)(Math.Tanh((num9 + num10 + num5 * 0.55) * 1.6) * num11 * gain * 32767.0);
			array[i * 2] = (byte)num12;
			array[i * 2 + 1] = (byte)(num12 >> 8);
		}
		return RoundPlayerClip(array, 1900.0);
	}

	private static byte[] MakeRoundedReward()
	{
		int num = 12789;
		byte[] array = new byte[num * 2];
		double[] array2 = new double[3] { 220.0, 277.1826, 329.6276 };
		for (int i = 0; i < num; i++)
		{
			double num2 = (double)i / 22050.0;
			double num3 = 0.0;
			for (int j = 0; j < array2.Length; j++)
			{
				double num4 = num2 - (double)j * 0.105;
				if (!(num4 < 0.0))
				{
					double num5 = num4 * (Math.PI * 2.0) * array2[j];
					double num6 = Math.Min(1.0, num4 / 0.006) * Math.Exp((0.0 - num4) * 10.0);
					num3 += (Math.Sin(num5) + 0.16 * Math.Sin(num5 * 2.0) + 0.055 * Math.Sin(num5 * 3.0)) * num6;
				}
			}
			short num7 = (short)(Math.Tanh(num3 * 0.8) * Math.Min(1.0, (0.58 - num2) * 30.0) * 0.16 * 32767.0);
			array[i * 2] = (byte)num7;
			array[i * 2 + 1] = (byte)(num7 >> 8);
		}
		return RoundPlayerClip(array, 2100.0);
	}

	private static byte[] MakeBossDefeat()
	{
		byte[] array = MakeSoilLanding(0.96, 1.0);
		double num = 0.0;
		for (int i = 0; i < array.Length / 2; i++)
		{
			double num2 = (double)i / 22050.0;
			double num3 = (double)(short)(array[i * 2] | (array[i * 2 + 1] << 8)) / 32768.0;
			num += Math.PI * 2.0 * (38.0 + 61.0 * Math.Exp((0.0 - num2) * 10.0)) / 22050.0;
			double num4 = (Math.Sin(num) * 0.22 + Math.Sin(num * 1.5) * 0.055) * Math.Exp((0.0 - num2) * 4.3);
			double num5 = Math.Min(1.0, num2 / 0.006) * Math.Min(1.0, (0.96 - num2) * 20.0);
			short num6 = (short)(Math.Tanh((num3 * 0.72 + num4) * 1.25) * num5 * 0.7 * 32767.0);
			array[i * 2] = (byte)num6;
			array[i * 2 + 1] = (byte)(num6 >> 8);
		}
		return RoundPlayerClip(array, 1800.0);
	}

	private static byte[] MakeLanding(double duration, double weight)
	{
		int num = (int)(22050.0 * duration);
		byte[] array = new byte[num * 2];
		Random random = new Random(930);
		double num2 = 0.0;
		double num3 = 0.0;
		double[] array2 = new double[8] { 0.003, 0.016, 0.034, 0.062, 0.098, 0.148, 0.215, 0.31 };
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.1 * (num5 - num2);
			double num6 = num5 - num2;
			double num7 = 0.0;
			for (int j = 0; j < array2.Length; j++)
			{
				double num8 = num4 - array2[j];
				if (num8 >= 0.0)
				{
					double num9 = Math.Min(1.0, num8 / 0.0005) * Math.Exp((0.0 - num8) * (double)((j < 3) ? 105 : 52));
					double num10 = Math.Sin(num8 * (Math.PI * 2.0) * (double)(1850 - j * 150)) * 0.23 + Math.Sin(num8 * (Math.PI * 2.0) * (double)(3100 - j * 170)) * 0.12;
					num7 += (num6 * 0.95 + num10) * num9 * (1.0 - (double)j * 0.075);
				}
			}
			num3 += Math.PI * 2.0 * (44.0 + 77.0 * Math.Exp((0.0 - num4) * 25.0)) / 22050.0;
			double num11 = Math.Sin(num3) * Math.Exp((0.0 - num4) * 15.0) * 0.3;
			double num12 = num2 * Math.Exp((0.0 - num4) * 7.0) * 0.95;
			double num13 = num6 * Math.Exp((0.0 - Math.Max(0.0, num4 - 0.15)) * 9.0) * (0.12 + 0.12 * Math.Sin(num4 * 141.0) * Math.Sin(num4 * 67.0));
			double num14 = Math.Min(1.0, num4 / 0.0007) * Math.Min(1.0, (duration - num4) * 18.0);
			short num15 = (short)(Math.Tanh((num7 + num11 + num12 + num13) * 1.65) * (0.21 + 0.23 * weight) * num14 * 32767.0);
			array[i * 2] = (byte)num15;
			array[i * 2 + 1] = (byte)(num15 >> 8);
		}
		return array;
	}

	private static byte[] Make(double duration, double f0, double f1, double noise, double gain)
	{
		int num = (int)(22050.0 * duration);
		byte[] array = new byte[num * 2];
		Random random = new Random(42);
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / (double)num;
			num2 += Math.PI * 2.0 * (f0 + (f1 - f0) * num3) / 22050.0;
			double num4 = Math.Min(1.0, num3 / 0.035) * Math.Pow(1.0 - num3, 2.5);
			short num5 = (short)(Math.Clamp(((Math.Sin(num2) * 0.75 + Math.Sin(num2 * 2.01) * 0.25) * (1.0 - noise) + (random.NextDouble() * 2.0 - 1.0) * noise) * num4 * gain, -1.0, 1.0) * 32767.0);
			array[i * 2] = (byte)num5;
			array[i * 2 + 1] = (byte)(num5 >> 8);
		}
		return array;
	}

	public void Toggle()
	{
		Muted = !Muted;
		if (Muted)
		{
			StopAll();
		}
		else if (requestedMusic > 0)
		{
			StartMusic(requestedMusic);
		}
	}

	public void Play(string name)
	{
		Collect();
		if (paused || Muted || DeviceUnavailable)
		{
			return;
		}
		long tickCount = Environment.TickCount64;
		int num = SoundRepeatInterval(name);
		if (num > 0 && lastSounds.TryGetValue(name, out var value) && tickCount - value < num)
		{
			return;
		}
		if (name == "beam")
		{
			CancelLaserCharge();
		}
		if (soundResources.TryGetValue(name, out PreparedSound value2) && ReserveSoundVoice(name))
		{
			lastSounds[name] = tickCount;
			SoftwareSoundVoice softwareSoundVoice = softwareMixer.Play(value2, SoundGain(name));
			if (softwareSoundVoice != null)
			{
				voices.Add(new Voice(name, softwareSoundVoice));
			}
		}
	}

	public void Collect()
	{
		CheckAudioHealth();
		UpdateMusic();
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Playback.Completed)
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	public void SetPaused(bool value)
	{
		paused = value;
		softwareMixer.SetPaused(value);
	}

	private void StopAll()
	{
		StopMusic();
		foreach (Voice voice in voices)
		{
			voice.Dispose();
		}
		voices.Clear();
		softwareMixer.StopSounds();
		lastSounds.Clear();
	}

	public void Dispose()
	{
		LogAudioState("exit");
		StopAll();
		audioOutput?.Dispose();
		audioOutput = null;
	}

	private void PrepareHyeonseoSounds()
	{
		clips["hyeonlaser"] = SfxRender(0.23, 4021, 0.22, 4400.0, (double t, SfxTexture s) => (s.Osc(420.0 * Math.Exp((0.0 - t) * 12.0) + 140.0) * 0.53 + s.Osc2(850.0 * Math.Exp((0.0 - t) * 16.0) + 225.0) * 0.17 + s.Texture * 0.19) * SfxHit(t, 19.0), 0.12);
		clips["hyeonpunch"] = SfxRender(0.32, 4027, 0.31, 3400.0, (double t, SfxTexture s) => (s.Texture * 0.68 + s.Low * 1.5 + s.Osc(160.0 - 220.0 * t) * 0.17) * Math.Pow(Math.Sin(Math.PI * t / 0.32), 1.2) * Math.Exp((0.0 - t) * 4.0));
		clips["hyeonpunchhit"] = SfxRender(0.36, 4031, 0.4, 2900.0, (double t, SfxTexture s) => (s.Osc(58.0 + 142.0 * Math.Exp((0.0 - t) * 49.0)) * 0.68 + s.Texture * 0.48 + s.Low * 1.35) * SfxHit(t, 17.0), 0.13);
		clips["hyeonabsorb"] = SfxRender(0.48, 4037, 0.29, 3100.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.48;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), 1.2);
			return (s.Osc(95.0 + 230.0 * num * num) * 0.5 + s.Osc2(142.0 + 355.0 * num * num) * 0.16 + s.Texture * 0.22) * num2 * (1.0 - 0.45 * num);
		}, 0.14);
		clips["hyeonwallcharge"] = SfxRender(0.78, 4049, 0.31, 2600.0, (double t, SfxTexture s) => (s.Osc(53.0 + 55.0 * t) * 0.57 + s.Osc2(81.0 + 80.0 * t) * 0.2 + s.Low * 1.3) * Math.Pow(Math.Sin(Math.PI * t / 0.78), 0.9), 0.22);
		clips["hyeongather"] = SfxRender(0.86, 4051, 0.3, 3200.0, (double t, SfxTexture s) => (s.Osc(72.0 + 155.0 * t * t) * 0.48 + s.Osc2(109.0 + 234.0 * t * t) * 0.2 + s.Texture * 0.15) * Math.Pow(Math.Sin(Math.PI * t / 0.86), 1.1), 0.24);
		clips["hyeonghost"] = SfxRender(0.7, 4057, 0.28, 3500.0, (double t, SfxTexture s) => (s.Osc(270.0 - 225.0 * t) * 0.22 + s.Osc2(407.0 - 332.0 * t) * 0.12 + s.Texture * 0.4 + s.Low) * Math.Pow(Math.Sin(Math.PI * t / 0.7), 1.3), 0.26);
		clips["hyeonghostreturn"] = SfxRender(0.52, 4111, 0.35, 3600.0, (double t, SfxTexture s) => (s.Texture * 0.72 + s.Low * 1.7 + s.Osc(78.0) * 0.18 + s.Osc2(117.0) * 0.1) * Math.Pow(Math.Sin(Math.PI * t / 0.52), 1.35), 0.18);
		clips["hyeonburst"] = SfxRender(0.85, 4073, 0.46, 3300.0, (double t, SfxTexture s) => (s.Osc(37.0 + 92.0 * Math.Exp((0.0 - t) * 24.0)) * 0.68 + s.Texture * 0.5 + s.Low * 2.0 + s.Crackle * 0.11) * SfxHit(t, 7.0), 0.22);
		clips["hyeonwallslam"] = SfxRender(0.88, 4079, 0.47, 2800.0, (double t, SfxTexture s) => (s.Osc(35.0 + 120.0 * Math.Exp((0.0 - t) * 44.0)) * 0.7 + s.Low * 2.4 + s.Texture * 0.6) * SfxHit(t, 8.0), 0.26);
		clips["hyeonground"] = SfxRender(0.55, 4091, 0.3, 2500.0, (double t, SfxTexture s) => (s.Osc(58.0 + 65.0 * t) * 0.5 + s.Osc2(89.0 + 100.0 * t) * 0.18 + s.Low * 1.6) * Math.Pow(Math.Sin(Math.PI * t / 0.55), 1.1), 0.2);
		clips["hyeonpillar"] = SfxRender(0.5, 4093, 0.35, 3100.0, (double t, SfxTexture s) => (s.Osc(58.0 + 120.0 * Math.Exp((0.0 - t) * 18.0)) * 0.37 + s.Texture * 0.66 + s.Low * 1.3) * SfxHit(t, 8.0), 0.16);
		clips["hyeonkick"] = SfxRender(0.43, 4099, 0.38, 3800.0, (double t, SfxTexture s) => (s.Osc(220.0 * Math.Exp((0.0 - t) * 9.0) + 55.0) * 0.36 + s.Osc2(331.0 * Math.Exp((0.0 - t) * 9.0) + 83.0) * 0.12 + s.Texture * 0.52 + s.Low * 0.8) * SfxHit(t, 9.0, 0.012), 0.16);
	}

	private void PrepareRealmCinemaSounds()
	{
		clips["realmfocus"] = SfxRender(1.1, 7001, 0.3, 3100.0, (double t, SfxTexture s) => (s.Osc(71.0) * 0.5 + s.Osc2(107.0) * 0.22 + s.Low * 0.8) * Math.Pow(Math.Sin(Math.PI * t / 1.1), 1.4), 0.25);
		clips["realmcharge"] = SfxRender(1.65, 7003, 0.38, 3700.0, (double t, SfxTexture s) => (s.Osc(74.0 + 180.0 * t * t) * 0.45 + s.Osc2(110.0 + 270.0 * t * t) * 0.2 + s.Texture * 0.16) * Math.Pow(Math.Sin(Math.PI * t / 1.65), 0.8), 0.25);
		clips["realmhold"] = SfxRender(0.09, 7007, 0.08, 900.0, (double t, SfxTexture s) => s.Low * Math.Sin(Math.PI * t / 0.09));
		clips["realmslam"] = SfxRender(0.85, 7013, 0.43, 2800.0, (double t, SfxTexture s) => (s.Osc(39.0 + 150.0 * Math.Exp((0.0 - t) * 35.0)) * 0.6 + s.Low * 2.0 + s.Texture * 0.35) * SfxHit(t, 8.0), 0.28);
		clips["realmopen"] = SfxRender(1.6, 7019, 0.47, 3300.0, (double t, SfxTexture s) => (s.Osc(34.0 + 175.0 * Math.Exp((0.0 - t) * 22.0)) * 0.5 + s.Low * 2.1 + s.Texture * 0.6) * SfxHit(t, 4.2), 0.32);
		clips["realmcollapse"] = SfxRender(1.15, 7027, 0.31, 3500.0, (double t, SfxTexture s) => (s.Osc(360.0 - 270.0 * t) * 0.23 + s.Osc2(542.0 - 405.0 * t) * 0.15 + s.Texture * 0.2) * Math.Pow(Math.Sin(Math.PI * t / 1.15), 1.2), 0.27);
		clips["realmfinish"] = SfxRender(1.6, 7039, 0.46, 2800.0, (double t, SfxTexture s) => (s.Osc(31.0 + 190.0 * Math.Exp((0.0 - t) * 28.0)) * 0.65 + s.Low * 2.0 + s.Texture * 0.52 + s.Crackle * 0.15) * SfxHit(t, 4.0), 0.32);
	}

	private static byte[] MakeImmolationIgnition()
	{
		int num = 26019;
		double[] array = new double[num];
		Random random = new Random(810631);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num7 = (double)i / 22050.0;
			double num8 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.026 * (num8 - num2);
			num3 += 0.16 * (num8 - num3);
			num4 += 0.43 * (num8 - num4);
			num5 += Math.PI * 2.0 * (36.0 + 95.0 * Math.Exp((0.0 - num7) * 11.0)) / 22050.0;
			if (random.NextDouble() < 0.002)
			{
				num6 = 0.45 + random.NextDouble() * 0.65;
			}
			num6 *= 0.9;
			double num9 = (Math.Sin(num5) * 0.42 + num2 * 4.9) * Math.Exp((0.0 - num7) * 6.2);
			double num10 = Math.Pow(Math.Sin(Math.Min(1.0, num7 / 0.28) * Math.PI * 0.5), 1.4) * Math.Exp((0.0 - num7) * 2.8);
			double num11 = ((num3 - num2) * 1.35 + (num4 - num3) * 0.34 + num6 * num8 * 0.55) * num10;
			double num12 = (num4 - num2) * Math.Exp((0.0 - num7) * 15.0) * 0.65;
			array[i] = (num9 + num11 + num12) * Math.Min(1.0, num7 / 0.004);
		}
		byte[] array2 = new byte[num * 2];
		int num13 = 1168;
		for (int j = 0; j < num; j++)
		{
			double num14 = array[j];
			if (j >= num13)
			{
				num14 += array[j - num13] * 0.17;
			}
			if (j >= num13 * 3)
			{
				num14 += array[j - num13 * 3] * 0.07;
			}
			double num15 = (double)j / 22050.0;
			double num16 = 1.0 - SmoothAudio((num15 - 0.91) / 0.27);
			short num17 = (short)(Math.Tanh(num14 * 2.0) * 0.61 * num16 * 32767.0);
			array2[j * 2] = (byte)num17;
			array2[j * 2 + 1] = (byte)(num17 >> 8);
		}
		return RoundPlayerClip(array2, 3300.0);
	}

	private static byte[] MakeIndependentBossBurst(bool infernal)
	{
		byte[] array = MakeFinaleAftershock();
		int num = 58432;
		byte[] array2 = new byte[num * 2];
		for (int i = 0; i < num; i++)
		{
			double num2 = (double)i / 22050.0;
			double num3 = (double)(short)(array[i * 2] | (array[i * 2 + 1] << 8)) * (infernal ? 1.0 : 0.82);
			double num4 = 1.0 - SmoothAudio((num2 - 2.22) / 0.43);
			short num5 = (short)(num3 * num4);
			array2[i * 2] = (byte)num5;
			array2[i * 2 + 1] = (byte)(num5 >> 8);
		}
		return RoundPlayerClip(array2, infernal ? 3800 : 2500);
	}

	private static byte[] MakeKick(bool perfect)
	{
		double num = (perfect ? 0.29 : 0.23);
		int num2 = (int)(num * 22050.0);
		byte[] array = new byte[num2 * 2];
		Random random = new Random(perfect ? 231 : 229);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num6 = (double)i / 22050.0;
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.026 * (num7 - num3);
			num4 += 0.18 * (num7 - num4);
			num5 += Math.PI * 2.0 * (58.0 + 99.0 * Math.Exp((0.0 - num6) * 42.0)) / 22050.0;
			double num8 = Math.Sin(num5) * Math.Exp((0.0 - num6) * 24.0) * 0.83;
			double num9 = (num4 - num3) * Math.Exp((0.0 - num6) * 35.0) * 1.55;
			double num10 = num6 - 0.017;
			double num11 = ((num10 < 0.0) ? 0.0 : ((num4 - num3) * Math.Min(1.0, num10 / 0.003) * Math.Exp((0.0 - num10) * 56.0) * 0.7));
			double num12 = num3 * Math.Exp((0.0 - num6) * 16.0) * 1.6;
			double num13 = (perfect ? (Math.Sin(num6 * (Math.PI * 2.0) * 78.0) * Math.Exp((0.0 - num6) * 19.0) * 0.24) : 0.0);
			double num14 = Math.Min(1.0, num6 / 0.003) * Math.Min(1.0, (num - num6) * 36.0);
			short num15 = (short)(Math.Tanh((num8 + num9 + num11 + num12 + num13) * 1.6) * num14 * (perfect ? 0.43 : 0.37) * 32767.0);
			array[i * 2] = (byte)num15;
			array[i * 2 + 1] = (byte)(num15 >> 8);
		}
		return RoundPlayerClip(array, perfect ? 1850 : 1600);
	}

	private static byte[] MakeFootstep(int terrain, int foot)
	{
		int num = 3528;
		byte[] array = new byte[num * 2];
		Random random = new Random(122 + terrain * 7 + foot);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.035 * (num5 - num2);
			num3 += 0.17 * (num5 - num3);
			double num6 = Math.Sin(Math.PI * 2.0 * (double)((terrain == 1) ? 91 : 70) * (1.0 + (double)foot * 0.055) * num4) * Math.Exp((0.0 - num4) * 43.0) * 0.66;
			double num7 = (num3 - num2) * Math.Exp((0.0 - num4) * (double)((terrain == 0) ? 31 : 44)) * 0.82;
			double num8 = num2 * Math.Exp((0.0 - num4) * 24.0) * ((terrain == 0) ? 1.7 : 1.1);
			double num9 = Math.Min(1.0, num4 / 0.0035) * Math.Min(1.0, (0.16 - num4) * 45.0);
			short num10 = (short)(Math.Tanh((num6 + num7 + num8) * 1.4) * num9 * ((terrain == 1) ? 0.115 : 0.105) * 32767.0);
			array[i * 2] = (byte)num10;
			array[i * 2 + 1] = (byte)(num10 >> 8);
		}
		return RoundPlayerClip(array, (terrain == 1) ? 1450 : 1200);
	}

	public void StopSliding()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("slide", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	private static byte[] MakeGrandBeam(double duration, bool charge, bool counter = false)
	{
		int num = (int)(duration * 22050.0);
		byte[] array = new byte[num * 2];
		int seed;
		if (charge)
		{
			seed = 734;
		}
		else
		{
			seed = (counter ? 738 : 736);
		}
		Random random = new Random(seed);
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = num5 / duration;
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.035 * (num7 - num2);
			num3 += 0.23 * (num7 - num3);
			double num8;
			if (charge)
			{
				num8 = 65.0 + 180.0 * num6 * num6;
			}
			else
			{
				num8 = (counter ? (112.0 + 170.0 * Math.Exp((0.0 - num5) * 16.0)) : (57.0 + 91.0 * Math.Exp((0.0 - num5) * 20.0)));
			}
			num4 += Math.PI * 2.0 * num8 / 22050.0;
			double num9 = Math.Sin(num4) * 0.46 + Math.Sin(num4 * 1.013) * 0.24 + Math.Sin(num4 * 2.01) * 0.13 + Math.Sin(num4 * 3.0) * 0.08;
			double num10 = (num3 - num2) * 0.52 * (charge ? (0.12 + num6 * 0.35) : (Math.Exp((0.0 - num5) * 10.0) + 0.28));
			double num11 = (charge ? (Math.Min(1.0, num5 / 0.035) * (0.15 + num6 * 0.75)) : (Math.Min(1.0, num5 / 0.006) * Math.Exp((0.0 - num5) * 1.7)));
			num11 *= Math.Min(1.0, (duration - num5) / 0.07);
			short num12 = (short)(Math.Tanh((num9 + num10 + num2 * 0.8) * 1.6) * num11 * (charge ? 0.25 : (counter ? 0.43 : 0.4)) * 32767.0);
			array[i * 2] = (byte)num12;
			array[i * 2 + 1] = (byte)(num12 >> 8);
		}
		return RoundPlayerClip(array, charge ? 2200 : 3000);
	}

	private static byte[] MakeSlide(bool entry)
	{
		double num = (entry ? 0.48 : 1.4);
		int num2 = (int)(num * 22050.0);
		byte[] array = new byte[num2 * 2];
		Random random = new Random(entry ? 1951 : 1957);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num6 = (double)i / 22050.0;
			double num7 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.033 * (num7 - num3);
			num4 += 0.14 * (num7 - num4);
			num5 += 0.31 * (num7 - num5);
			double num8 = (num4 - num3) * 1.25 + num3 * 0.66 + (num5 - num4) * 0.17;
			double num9 = 0.84 + 0.08 * Math.Sin(num6 * 43.0) + 0.05 * Math.Sin(num6 * 71.0 + 1.7) + 0.03 * Math.Sin(num6 * 117.0);
			double num10 = (entry ? (Math.Min(1.0, num6 / 0.018) * Math.Pow(Math.Max(0.0, 1.0 - num6 / num), 0.7)) : (Math.Min(1.0, num6 / 0.14) * Math.Min(1.0, (num - num6) / 0.19)));
			double num11 = (entry ? (Math.Sin(Math.PI * 162.0 * num6) * Math.Exp((0.0 - num6) * 31.0) * 0.27) : 0.0);
			short num12 = (short)(Math.Tanh((num8 * num9 + num11) * 1.65) * num10 * (entry ? 0.23 : 0.105) * 32767.0);
			array[i * 2] = (byte)num12;
			array[i * 2 + 1] = (byte)(num12 >> 8);
		}
		return RoundPlayerClip(array, 1550.0);
	}

	private static byte[] MakeSlideRelease()
	{
		byte[] array = new byte[8378];
		Random random = new Random(1961);
		double num = 0.0;
		double num2 = 0.0;
		for (int i = 0; i < array.Length / 2; i++)
		{
			double num3 = (double)i / 22050.0;
			double num4 = random.NextDouble() * 2.0 - 1.0;
			num += 0.04 * (num4 - num);
			num2 += 0.16 * (num4 - num2);
			double num5 = Math.Min(1.0, num3 / 0.007) * Math.Pow(1.0 - num3 / 0.19, 2.0);
			short num6 = (short)(Math.Tanh(((num2 - num) * 1.1 + num * 0.7) * 1.5) * num5 * 0.095 * 32767.0);
			array[i * 2] = (byte)num6;
			array[i * 2 + 1] = (byte)(num6 >> 8);
		}
		return RoundPlayerClip(array, 1500.0);
	}

	private static byte[] MakeInhale()
	{
		int num = 9922;
		byte[] array = new byte[num * 2];
		Random random = new Random(759);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = (double)i / 22050.0 / 0.45;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num2 += 0.045 * (num5 - num2);
			num3 += 0.14 * (num5 - num3);
			short num6 = (short)(Math.Tanh((num3 - num2) * 2.1 + num2 * 0.4) * Math.Pow(Math.Sin(Math.PI * num4), 1.6) * 0.18 * 32767.0);
			array[i * 2] = (byte)num6;
			array[i * 2 + 1] = (byte)(num6 >> 8);
		}
		return array;
	}

	private static byte[] MakeRodianLastVowSound(bool rage)
	{
		double num = (rage ? 1.2 : 2.5);
		int num2 = (int)(num * 22050.0);
		double[] array = new double[num2];
		Random random = new Random(rage ? 77413 : 77417);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		for (int i = 0; i < num2; i++)
		{
			double num7 = (double)i / 22050.0;
			double num8 = num7 / num;
			double num9 = random.NextDouble() * 2.0 - 1.0;
			num3 += 0.012 * (num9 - num3);
			num4 += 0.095 * (num9 - num4);
			num5 += 0.28 * (num9 - num5);
			num6 += Math.PI * 2.0 * (rage ? (38.0 + 138.0 * Math.Exp((0.0 - num7) * 15.0)) : (45.0 - 14.0 * num8)) / 22050.0;
			double num12;
			if (rage)
			{
				double num10 = Math.Exp((0.0 - num7) * 4.0);
				double num11 = 0.8 + 0.14 * Math.Sin(num7 * 57.0) + 0.06 * Math.Sin(num7 * 89.0);
				num12 = (Math.Sin(num6) * 0.55 + num3 * 6.0 + (num4 - num3) * 1.65) * num10 * num11;
				num12 += (num5 - num4) * 0.69 * Math.Exp((0.0 - num7) * 26.0);
				num12 += Math.Sin(Math.PI * 2.0 * (379.0 * num7 + 29.0 * num7 * num7) + 0.45 * Math.Sin(num7 * 67.0)) * 0.058 * Math.Exp((0.0 - num7) * 4.8);
				double num13 = SmoothAudio((num8 - 0.3) / 0.6);
				num12 += (num3 * 2.1 + (num4 - num3) * 0.75 + Math.Sin(Math.PI * 2.0 * (51.0 * num7 + 43.0 * num7 * num7)) * 0.092) * num13;
			}
			else
			{
				double num14 = Math.Exp((0.0 - num7) * 3.4);
				double num15 = SmoothAudio((num8 - 0.08) / 0.18) * (1.0 - SmoothAudio((num8 - 0.58) / 0.4));
				num12 = (Math.Sin(num6) * 0.19 + num3 * 2.1) * num14 + (num4 - num3) * 0.29 * num15;
				num12 += (Math.Sin(Math.PI * 185.0 * num7) * 0.031 + Math.Sin(870.8494835750906 * num7) * 0.018) * Math.Sin(num8 * Math.PI);
				num12 += num3 * 0.49 * num15;
			}
			array[i] = num12 * SmoothAudio(num7 / (rage ? 0.0035 : 0.018)) * (1.0 - SmoothAudio((num7 - (num - 0.13)) / 0.13));
		}
		return RenderCinematicStem(array, rage ? 0.57 : 0.36, rage ? 3600 : 1900, room: true, rage ? 0.18 : 0.24);
	}

	private static byte[] MakeRoundScore(int key)
	{
		string text = Path.Combine(AppContext.BaseDirectory, "Assets", "Audio", $"score-{key}");
		byte[] array;
		if (AssetImages.Exists(text + ".scm"))
		{
			using FileStream source = File.OpenRead(text + ".scm");
			array = CompressedScore.Read(source);
		}
		else
		{
			array = File.ReadAllBytes(text + ".pcm");
		}
		int num = 4;
		if (array.Length < 44100 * num || array.Length % num != 0)
		{
			throw new InvalidDataException($"Invalid orchestral score {key}: expected 44100 Hz stereo 16-bit PCM.");
		}
		return array;
	}

	private void ApplySfxClarity()
	{
		string[] array = clips.Keys.ToArray();
		foreach (string key in array)
		{
			clips[key] = ClarifySound(clips[key], key);
		}
	}

	private static byte[] ClarifySound(byte[] pcm, string key)
	{
		int num = pcm.Length / 2;
		if (num == 0)
		{
			return pcm;
		}
		bool flag = key.StartsWith("lasercharge", StringComparison.Ordinal);
		if (!flag)
		{
			bool flag2;
			switch (key)
			{
			case "dashwarn":
			case "beat":
			case "beat0":
			case "beat1":
			case "beat2":
			case "final":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		flag = flag;
		if (!flag)
		{
			bool flag2;
			switch (key)
			{
			case "furiosostart":
			case "clashbreak":
			case "clashcharge":
			case "clashhero":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		bool flag3 = flag;
		switch (key)
		{
		case "dash":
		case "jump":
		case "kickswing":
		case "slidebody":
		case "exitpant":
		case "slideout":
		case "dodge":
		case "slidein":
		case "inhale":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool flag4 = flag;
		flag = ((key == "clashsustain" || key == "timestophold") ? true : false);
		bool flag5 = flag;
		double num2;
		if (flag3)
		{
			num2 = 0.98;
		}
		else if (flag4)
		{
			num2 = 0.77;
		}
		else
		{
			num2 = (flag5 ? 0.6 : 0.83);
		}
		double num3;
		if (flag3)
		{
			num3 = 0.72;
		}
		else if (flag4)
		{
			num3 = 0.4;
		}
		else
		{
			num3 = (flag5 ? 0.24 : 0.43);
		}
		double num4;
		if (flag3)
		{
			num4 = 0.0025;
		}
		else
		{
			num4 = (flag4 ? 0.0035 : 0.0045);
		}
		bool[] array = new bool[num];
		int i = 0;
		while (i < num)
		{
			if (pcm[i * 2] != 0 || pcm[i * 2 + 1] != 0)
			{
				i++;
				continue;
			}
			int num5 = i;
			for (; i < num && pcm[i * 2] == 0 && pcm[i * 2 + 1] == 0; i++)
			{
			}
			if (i - num5 >= 48)
			{
				Array.Fill(array, value: true, num5, i - num5);
			}
		}
		byte[] array2 = new byte[pcm.Length];
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double num9 = 0.0;
		double num10 = 0.0;
		double num11 = 0.0;
		double num12 = 1.0;
		double num13 = 1.0 - Math.Exp(-0.005414082577615062);
		double num14 = 1.0 - Math.Exp(-0.04131799861864127);
		double num15 = 1.0 - Math.Exp(Math.PI * -62.0 / 441.0);
		double num16 = 1.0 - Math.Exp(Math.PI * -8.0 / 21.0);
		double num17 = 1.0 - Math.Exp(-0.025195263290501386);
		double num18 = 1.0 - Math.Exp(-0.0010078105316200555);
		for (int j = 0; j < num; j++)
		{
			if (array[j])
			{
				num6 = (num7 = (num8 = (num9 = (num10 = (num11 = 0.0)))));
				num12 = 1.0;
				continue;
			}
			double num19 = (double)(short)(pcm[j * 2] | (pcm[j * 2 + 1] << 8)) / 32768.0;
			num6 += num13 * (num19 - num6);
			num19 -= num6;
			num7 += num14 * (num19 - num7);
			num8 += num15 * (num19 - num8);
			num9 += num16 * (num19 - num9);
			num10 += num17 * (Math.Abs(num19) - num10);
			num11 += num18 * (Math.Abs(num19) - num11);
			double num20 = Math.Clamp((num10 - num11) / (num11 + 0.013), 0.0, 1.0);
			double num21 = num2 + (0.98 - num2) * num20;
			double num22 = num3 + (0.87 - num3) * num20;
			double num23 = num7 * 0.96 + (num8 - num7) + (num9 - num8) * num21 + (num19 - num9) * num22;
			double num24 = ((num11 >= num4) ? 1.0 : (0.38 + 0.62 * Math.Pow(Math.Clamp(num11 / num4, 0.0, 1.0), 0.65)));
			num12 += ((num24 > num12) ? 0.04 : 0.0035) * (num24 - num12);
			num23 *= num12;
			if (Math.Abs(num23) > 0.82)
			{
				num23 = (double)Math.Sign(num23) * (0.82 + 0.13 * Math.Tanh((Math.Abs(num23) - 0.82) / 0.13));
			}
			double num25 = Math.Min(1.0, (double)j / 22.05) * Math.Min(1.0, (double)(num - 1 - j) / 110.25);
			short num26 = (short)Math.Round(Math.Clamp(num23 * num25, -0.95, 0.95) * 32767.0);
			array2[j * 2] = (byte)num26;
			array2[j * 2 + 1] = (byte)(num26 >> 8);
		}
		return array2;
	}

	private void ApplySoundRemaster()
	{
		clips["parry"] = SfxBoot(perfect: false);
		clips["perfect"] = SfxBoot(perfect: true);
		clips["jump"] = SfxAir(0.25, 1709, 0.27, kick: false);
		clips["kickswing"] = SfxAir(0.25, 1717, 0.21, kick: true);
		clips["dodge"] = SfxAir(0.25, 1721, 0.29, kick: false);
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				clips[$"step{i}{j}"] = SfxStep(i, j);
			}
		}
		clips["landsoft"] = SfxEarth(0.39, 0.45);
		clips["landmid"] = SfxEarth(0.5, 0.72);
		clips["landheavy"] = SfxEarth(0.65, 1.0);
		clips["crash"] = SfxEarth(0.36, 0.67);
		clips["meteorhit"] = SfxContact(0.16, 0.4, 73.0, 1817);
		clips["impact"] = SfxContact(0.24, 0.36, 94.0, 1823);
		clips["hurt"] = SfxContact(0.26, 0.35, 63.0, 1831);
		clips["volley"] = SfxContact(0.12, 0.23, 121.0, 1837);
		clips["slidein"] = SfxSlide(0.48, 0);
		clips["slidebody"] = SfxSlide(1.4, 1);
		clips["slideout"] = SfxSlide(0.19, 2);
		clips["inhale"] = SfxBreath();
		clips["absorb"] = SfxAbsorb();
		clips["eat"] = SfxEat();
		clips["crunch"] = SfxRender(0.36, 3109, 0.35, 3600.0, (double t, SfxTexture s) =>
		{
			double num3 = Math.Exp((0.0 - t) * 28.0) + 0.75 * Math.Exp((0.0 - Math.Abs(t - 0.12)) * 60.0) + 0.5 * Math.Exp((0.0 - Math.Abs(t - 0.23)) * 70.0);
			return (s.Texture * 0.8 + s.Fine * 0.3 + s.Osc(92.0) * 0.2) * num3;
		});
		clips["dodgewind"] = SfxAir(0.34, 3119, 0.24, kick: false);
		clips["reverse"] = SfxRelease(0.43, 0.49, 1907);
		clips["clone"] = SfxRelease(0.56, 0.39, 1913);
		clips["down"] = SfxContact(0.45, 0.46, 43.0, 1931);
		clips["charge"] = SfxCharge(0.3, laser: false);
		clips["select"] = SfxUi(0.16, reward: false);
		clips["round"] = SfxUi(0.58, reward: true);
		clips["reward"] = SfxUi(0.58, reward: true);
		clips["bossintro"] = SfxBoss(0.52, 0);
		clips["bossdefeat"] = SfxBoss(0.96, 1);
		clips["phase"] = SfxBoss(0.7, 2);
		clips["phasebreak"] = SfxBoss(0.7, 3);
		clips["menhera"] = SfxBoss(0.8, 4);
		clips["gravity"] = SfxGravity();
		clips["dashwarn"] = SfxWarning(0.07, 0);
		clips["beat"] = SfxWarning(0.08, 1);
		clips["final"] = SfxWarning(0.15, 2);
		clips["beat0"] = SfxWarning(0.07, 3);
		clips["beat1"] = SfxWarning(0.07, 4);
		clips["beat2"] = SfxWarning(0.09, 5);
		clips["dash"] = SfxDash();
		clips["micbeam"] = SfxBeam(0.25, counter: false);
		clips["tutorialsuccess"] = Make(0.22, 1046.0, 1568.0, 0.0, 0.18);
		clips["beam"] = SfxBeam(0.88, counter: false);
		clips["counterbeam"] = SfxBeam(0.55, counter: true);
		for (int num = 26; num <= 62; num++)
		{
			clips["lasercharge" + num] = SfxCharge((double)num / 60.0, laser: true);
		}
		clips["furiosostart"] = SfxEcho(0);
		clips["echoflight"] = SfxEcho(1);
		clips["echohit"] = SfxEcho(2);
		clips["cinderstart"] = SfxFire(0);
		clips["cinderthrow"] = SfxFire(1);
		clips["cinderhit"] = SfxFire(2);
		clips["cinderbrand"] = SfxFire(3);
		string[] array = new string[10] { "focusenter", "timestopstart", "timestophold", "timestoprelease", "timestopstone", "bossburst2", "bossburst3", "ruleblue", "ruleorange", "rulesafe" };
		foreach (string text in array)
		{
			if (clips.TryGetValue(text, out byte[] value))
			{
				clips[text] = SfxMaster(value, text.StartsWith("bossburst", StringComparison.Ordinal) ? 0.61 : 0.43, 3700.0);
			}
		}
	}

	private static double SfxAttack(double t, double seconds = 0.003)
	{
		return Math.Clamp(t / seconds, 0.0, 1.0);
	}

	private static double SfxTail(double t, double duration, double seconds = 0.025)
	{
		return Math.Clamp((duration - t) / seconds, 0.0, 1.0);
	}

	private static double SfxHit(double t, double decay, double attack = 0.0018)
	{
		if (!(t < 0.0))
		{
			return SfxAttack(t, attack) * Math.Exp((0.0 - t) * decay);
		}
		return 0.0;
	}

	private static byte[] SfxRender(double duration, int seed, double peak, double cutoff, Func<double, SfxTexture, double> sample, double room = 0.0)
	{
		int num = (int)(duration * 22050.0);
		double[] array = new double[num];
		SfxTexture sfxTexture = new SfxTexture(seed);
		for (int i = 0; i < num; i++)
		{
			sfxTexture.Next();
			array[i] = sample((double)i / 22050.0, sfxTexture);
		}
		return SfxEncode(array, peak, cutoff, room);
	}

	private static byte[] SfxEncode(double[] dry, double peak, double cutoff, double room = 0.0)
	{
		double[] array = new double[dry.Length];
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 1.0 - Math.Exp(Math.PI * -2.0 * cutoff / 22050.0);
		double num5 = 1.0 - Math.Exp(-0.006838841150671658);
		int num6 = 859;
		int num7 = 1830;
		int num8 = 3020;
		for (int i = 0; i < dry.Length; i++)
		{
			double num9 = dry[i];
			if (room > 0.0)
			{
				if (i >= num6)
				{
					num9 += dry[i - num6] * room;
				}
				if (i >= num7)
				{
					num9 += dry[i - num7] * room * 0.53;
				}
				if (i >= num8)
				{
					num9 += dry[i - num8] * room * 0.24;
				}
			}
			num += num4 * (num9 - num);
			num2 += num5 * (num - num2);
			double num10 = Math.Min(1.0, (double)i / 26.459999999999997) * Math.Min(1.0, (double)(dry.Length - 1 - i) / 308.7);
			double num11 = num - num2;
			double num12 = ((Math.Abs(num11) < 0.72) ? num11 : ((double)Math.Sign(num11) * (0.72 + 0.28 * Math.Tanh((Math.Abs(num11) - 0.72) / 0.28))));
			array[i] = num12 * num10;
			num3 = Math.Max(num3, Math.Abs(array[i]));
		}
		double num13 = ((num3 > 0.0) ? Math.Min(2.1, peak / num3) : 1.0);
		byte[] array2 = new byte[dry.Length * 2];
		for (int j = 0; j < array.Length; j++)
		{
			short num14 = (short)Math.Round(Math.Clamp(array[j] * num13, 0.0 - peak, peak) * 32767.0);
			array2[j * 2] = (byte)num14;
			array2[j * 2 + 1] = (byte)(num14 >> 8);
		}
		return array2;
	}

	private static byte[] SfxMaster(byte[] pcm, double peak, double cutoff)
	{
		double[] array = new double[pcm.Length / 2];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (double)(short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8)) / 32768.0;
		}
		return SfxEncode(array, peak, cutoff);
	}

	private static byte[] SfxBoot(bool perfect)
	{
		double duration = (perfect ? 0.29 : 0.23);
		return SfxRender(duration, perfect ? 2179 : 2173, perfect ? 0.48 : 0.4, perfect ? 3350 : 2750, (double t, SfxTexture s) =>
		{
			double num = s.Osc(58.0 + 132.0 * Math.Exp((0.0 - t) * 52.0)) * 0.72 * SfxHit(t, 25.0);
			double num2 = s.Texture * 0.78 * SfxHit(t, 49.0) + s.Fine * 0.21 * SfxHit(t - 0.012, 70.0);
			double num3 = s.Low * 1.45 * SfxHit(t - 0.008, 23.0);
			double num4 = Math.Sin(t * (Math.PI * 2.0) * 126.0) * 0.16 * SfxHit(t - 0.021, 31.0);
			double num5 = (perfect ? ((Math.Sin(t * (Math.PI * 2.0) * 1047.0) * 0.11 + Math.Sin(t * (Math.PI * 2.0) * 1570.0) * 0.045) * SfxHit(t - 0.011, 38.0)) : 0.0);
			return (num + num2 + num3 + num4 + num5) * SfxTail(t, duration);
		}, perfect ? 0.035 : 0.015);
	}

	private static byte[] SfxAir(double duration, int seed, double peak, bool kick)
	{
		return SfxRender(duration, seed, peak, 2500.0, (double t, SfxTexture s) =>
		{
			double num = t / duration;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), kick ? 1.25 : 1.65) * Math.Exp((0.0 - num) * 0.5);
			double num3 = s.Texture * 1.25 + s.Fine * (0.06 + 0.12 * num) + s.Low * 0.6;
			double num4 = Math.Sin(t * (Math.PI * 2.0) * (double)(kick ? 124 : 92)) * 0.07 * Math.Exp((0.0 - num) * 4.0);
			return (num3 + num4) * num2;
		});
	}

	private static byte[] SfxStep(int terrain, int foot)
	{
		return SfxRender(0.16, 2201 + terrain * 13 + foot, (terrain == 1) ? 0.145 : 0.13, (terrain == 1) ? 2300 : 1950, (double t, SfxTexture s) =>
		{
			double num = s.Osc((double)((terrain == 1) ? 112 : 82) * (1.0 + (double)foot * 0.067)) * 0.4 * SfxHit(t, 48.0);
			double num2 = s.Texture * ((terrain == 0) ? 0.67 : 0.42) * SfxHit(t, (terrain == 0) ? 34 : 49);
			double num3 = (s.Low * 0.85 + s.Fine * 0.045) * SfxHit(t - 0.028, 54.0);
			double num4 = ((terrain == 2) ? (s.Crackle * s.Fine * 0.28 * SfxHit(t - 0.015, 23.0)) : 0.0);
			return (num + num2 + num3 + num4) * SfxTail(t, 0.16);
		}, (terrain == 1) ? 0.018 : 0.0);
	}

	private static byte[] SfxEarth(double duration, double weight)
	{
		double[] fractures = new double[8] { 0.009, 0.026, 0.058, 0.102, 0.168, 0.251, 0.355, 0.476 };
		return SfxRender(duration, 2251 + (int)(weight * 100.0), 0.3 + weight * 0.21, 2400.0, (double t, SfxTexture s) =>
		{
			double num = s.Osc(39.0 + 90.0 * Math.Exp((0.0 - t) * 37.0)) * 0.82 * SfxHit(t, 11.5);
			double num2 = s.Low * 2.2 * SfxHit(t, 7.7);
			double num3 = 0.0;
			for (int i = 0; i < fractures.Length; i++)
			{
				double num4 = t - fractures[i];
				if (!(num4 < 0.0))
				{
					double num5 = s.Texture * 0.68 + s.Fine * 0.13 + Math.Sin(num4 * (Math.PI * 2.0) * (double)(430 - i * 31)) * 0.16;
					num3 += num5 * SfxHit(num4, (i < 3) ? 76 : 36) * (1.0 - (double)i * 0.102) * (0.62 + 0.38 * weight);
				}
			}
			double num6 = (s.Body * 0.28 + s.Low * 0.68) * SfxAttack(t, 0.055) * Math.Exp((0.0 - Math.Max(0.0, t - 0.1)) * 10.0);
			return (num + num2 + num3 + num6) * SfxTail(t, duration, 0.055);
		}, 0.02);
	}

	private static byte[] SfxContact(double duration, double peak, double pitch, int seed)
	{
		return SfxRender(duration, seed, peak, 3000.0, (double t, SfxTexture s) => (s.Osc(pitch + 112.0 * Math.Exp((0.0 - t) * 49.0)) * 0.7 * SfxHit(t, 20.0) + s.Texture * 0.62 * SfxHit(t, 35.0) + s.Fine * 0.13 * SfxHit(t - 0.009, 65.0) + s.Low * 0.8 * SfxHit(t, 13.0)) * SfxTail(t, duration), 0.018);
	}

	private static byte[] SfxSlide(double duration, int part)
	{
		double duration2 = duration;
		int seed = 2293 + part;
		double peak;
		if (part != 0)
		{
			peak = ((part == 1) ? 0.12 : 0.11);
		}
		else
		{
			peak = 0.24;
		}
		return SfxRender(duration2, seed, peak, 2100.0, (double t, SfxTexture s) =>
		{
			double num = t / duration;
			double num2 = 0.75 + 0.15 * Math.Sin(t * 35.0) + 0.07 * Math.Sin(t * 81.0 + 1.2) + 0.03 * Math.Sin(t * 127.0);
			double num3 = s.Texture * 0.88 + s.Low * 0.58 + s.Fine * 0.065;
			double num4 = ((part == 0) ? (SfxAttack(t, 0.012) * Math.Pow(1.0 - num, 0.85)) : ((part == 1) ? (SfxAttack(t, 0.11) * SfxTail(t, duration, 0.17)) : (SfxAttack(t, 0.008) * Math.Pow(1.0 - num, 1.8))));
			double num5 = ((part == 0) ? (s.Osc(76.0) * 0.16 * SfxHit(t, 43.0)) : 0.0);
			return num3 * num2 * num4 + num5;
		});
	}

	private static byte[] SfxBreath()
	{
		return SfxRender(0.45, 2333, 0.21, 2300.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.45;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), 1.7);
			double num3 = s.Osc(118.0) * 0.035;
			return ((s.Texture * 1.15 + s.Low * 0.43) * (1.0 + 0.1 * Math.Sin(t * 63.0)) + num3) * num2;
		});
	}

	private static byte[] SfxAbsorb()
	{
		return SfxRender(0.32, 2341, 0.3, 3100.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.32;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), 1.3);
			double num3 = s.Texture * (0.45 + num * 0.3) + s.Low * 0.43;
			double num4 = s.Osc(116.0 + 210.0 * num * num) * 0.24 + s.Osc2(231.0 + 106.0 * num) * 0.07;
			return (num3 + num4) * num2;
		}, 0.022);
	}

	private static byte[] SfxEat()
	{
		return SfxRender(0.22, 2347, 0.28, 2100.0, (double t, SfxTexture s) =>
		{
			double num = s.Osc(116.0 + 155.0 * Math.Exp((0.0 - t) * 38.0)) * 0.44 * SfxHit(t, 29.0);
			double num2 = (s.Texture * 0.75 + s.Fine * 0.075) * SfxHit(t - 0.012, 39.0);
			double num3 = s.Low * 1.5 * SfxHit(t - 0.05, 26.0);
			return (num + num2 + num3) * SfxTail(t, 0.22);
		});
	}

	private static byte[] SfxRelease(double duration, double peak, int seed)
	{
		return SfxRender(duration, seed, peak, 3200.0, (double t, SfxTexture s) =>
		{
			double num = s.Osc(43.0 + 149.0 * Math.Exp((0.0 - t) * 19.0)) * 0.74;
			double num2 = s.Texture * 0.69 + s.Low * 1.4 + s.Fine * 0.1 * Math.Exp((0.0 - t) * 22.0);
			return (num + num2) * SfxHit(t, 7.8, 0.004) * SfxTail(t, duration, 0.045);
		}, 0.055);
	}

	private static byte[] SfxUi(double duration, bool reward)
	{
		return SfxRender(duration, reward ? 2371 : 2377, reward ? 0.23 : 0.16, 3300.0, (double t, SfxTexture s) =>
		{
			double num = 0.0;
			double[] array = ((!reward) ? new double[2] { 392.0, 523.251 } : new double[3] { 261.626, 329.628, 391.995 });
			for (int i = 0; i < array.Length; i++)
			{
				double num2 = t - (double)i * (reward ? 0.095 : 0.045);
				if (!(num2 < 0.0))
				{
					double num3 = num2 * (Math.PI * 2.0) * array[i];
					num += (Math.Sin(num3) + Math.Sin(num3 * 2.0) * 0.16 + Math.Sin(num3 * 3.0) * 0.055) * SfxHit(num2, reward ? 10 : 29, 0.004);
				}
			}
			return num * SfxTail(t, duration, 0.04);
		}, reward ? 0.14 : 0.025);
	}

	private static byte[] SfxBoss(double duration, int kind)
	{
		return SfxRender(duration, 2393 + kind, 0.48, 3400.0, (double t, SfxTexture s) =>
		{
			double num = t / duration;
			double num2 = ((kind == 2 || kind == 4) ? 1 : 0);
			double num3 = ((num2 > 0.0) ? (52.0 + 150.0 * num * num) : (43.0 + 139.0 * Math.Exp((0.0 - t) * 15.0)));
			double num4 = s.Osc(num3) * 0.47 + s.Osc2(num3 * 1.498) * 0.2;
			double num5 = s.Low * 1.2 + s.Texture * ((kind == 4) ? 0.48 : 0.31) + s.Fine * 0.05;
			double num6 = ((num2 > 0.0) ? (SfxAttack(t, 0.025) * (0.2 + 0.8 * num) * SfxTail(t, duration, 0.07)) : (SfxHit(t, (kind == 1) ? 4 : 6, 0.006) * SfxTail(t, duration, 0.06)));
			double num7 = ((kind == 4) ? (Math.Sin(t * (Math.PI * 2.0) * 418.0) * Math.Sin(t * 19.0) * 0.08) : 0.0);
			return (num4 + num5 + num7) * num6;
		}, 0.055);
	}

	private static byte[] SfxGravity()
	{
		return SfxRender(0.55, 2411, 0.38, 3200.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.55;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), 0.7);
			return (s.Osc(85.0 + 530.0 * Math.Pow(num, 1.7)) * 0.35 + s.Osc2(460.0 - 370.0 * num) * 0.21 + s.Texture * 0.35) * num2;
		}, 0.05);
	}

	private static byte[] SfxWarning(double duration, int kind)
	{
		return SfxRender(duration, 2431 + kind, (kind == 0) ? 0.28 : 0.24, 4100.0, (double t, SfxTexture s) =>
		{
			double num = kind switch
			{
				0 => 1480.0, 
				1 => 784.0, 
				2 => 1174.0, 
				3 => 523.25, 
				4 => 659.25, 
				_ => 880.0, 
			};
			double num2 = t / duration;
			double num3 = SfxAttack(t, 0.002) * Math.Pow(1.0 - num2, 0.72) * SfxTail(t, duration, 0.008);
			return (s.Osc(num + ((kind == 0) ? (260.0 * num2) : 0.0)) * 0.68 + s.Osc2(num * 1.5) * 0.13) * num3;
		});
	}

	private static byte[] SfxDash()
	{
		return SfxRender(0.24, 2459, 0.44, 3600.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.24;
			double num2 = (s.Texture * 1.3 + s.Fine * 0.15 + s.Low * 0.5) * Math.Pow(Math.Sin(Math.PI * num), 0.7);
			double num3 = s.Osc(54.0 + 180.0 * Math.Exp((0.0 - t) * 24.0)) * 0.35 * SfxHit(t, 12.0);
			return (num2 + num3) * SfxTail(t, 0.24);
		}, 0.028);
	}

	private static byte[] SfxCharge(double duration, bool laser)
	{
		return SfxRender(duration, 2473 + (int)(duration * 100.0), laser ? 0.38 : 0.25, 4000.0, (double t, SfxTexture s) =>
		{
			double num = t / duration;
			double num2 = (laser ? (105.0 + 695.0 * num * num) : (110.0 + 260.0 * num));
			double num3 = s.Osc(num2) * 0.37 + s.Osc2(num2 * 1.007) * 0.19 + Math.Sin(s.Phase * 2.0) * 0.06;
			double num4 = s.Texture * (0.075 + num * 0.2) + s.Fine * 0.025 * num;
			double num5 = (laser ? ((Math.Sin(t * (Math.PI * 2.0) * 1480.0) * 0.12 + Math.Sin(t * (Math.PI * 2.0) * 2217.0) * 0.025) * SfxHit(t, 27.0)) : 0.0);
			double num6 = SfxAttack(t, 0.008) * (0.13 + 0.87 * Math.Pow(num, 1.1)) * SfxTail(t, duration, 0.04);
			return (num3 + num4) * num6 + num5;
		}, 0.035);
	}

	private static byte[] SfxBeam(double duration, bool counter)
	{
		return SfxRender(duration, counter ? 2503 : 2521, counter ? 0.58 : 0.55, 4300.0, (double t, SfxTexture s) =>
		{
			_ = t / duration;
			double num = (double)(counter ? 91 : 54) + (double)(counter ? 150 : 115) * Math.Exp((0.0 - t) * 24.0);
			double num2 = s.Osc(num) * 0.57 + s.Osc2(num * 1.009) * 0.24 + Math.Sin(s.Phase * 2.01) * 0.15;
			double num3 = s.Texture * 0.42 + s.Fine * (0.055 + 0.12 * Math.Exp((0.0 - t) * 30.0));
			double num4 = s.Low * 0.88 + Math.Sin(t * (Math.PI * 2.0) * (double)(counter ? 176 : 91)) * 0.18;
			double num5 = SfxAttack(t, 0.0035) * Math.Exp((0.0 - t) * (counter ? 2.6 : 1.25)) * SfxTail(t, duration, 0.07);
			double num6 = 0.85 + 0.1 * Math.Sin(t * 54.0) + 0.05 * Math.Sin(t * 93.0);
			double num7 = (counter ? ((s.Fine * 0.17 + Math.Sin(t * (Math.PI * 2.0) * 137.0) * 0.32) * SfxHit(t, 48.0)) : (s.Fine * 0.12 * SfxHit(t, 32.0)));
			return (num2 + num3 + num4) * num5 * num6 + num7;
		}, 0.05);
	}

	private static byte[] SfxEcho(int kind)
	{
		double duration = default;
		ref double reference = ref duration;
		double num;
		if (kind != 0)
		{
			num = ((kind == 1) ? (7.0 / 15.0) : 0.24);
		}
		else
		{
			num = 0.82;
		}
		reference = num;
		double duration2 = duration;
		int seed = 2543 + kind;
		double num2;
		if (kind != 0)
		{
			num2 = ((kind == 1) ? 0.42 : 0.46);
		}
		else
		{
			num2 = 0.43;
		}
		double peak = num2;
		double cutoff = ((kind == 2) ? 4100 : 3900);
		Func<double, SfxTexture, double> sample = (double t, SfxTexture s) =>
		{
			double num3 = t / duration;
			if (kind == 0)
			{
				double num4 = s.Osc(1244.5 + 120.0 * Math.Exp((0.0 - t) * 90.0)) * 0.66 * SfxHit(t, 7.6, 0.002);
				double num5 = (Math.Sin(s.Phase * 2.414) * 0.12 * Math.Exp((0.0 - t) * 16.0) + Math.Sin(s.Phase * 3.73) * 0.035 * Math.Exp((0.0 - t) * 30.0)) * SfxAttack(t, 0.002);
				double num6 = (s.Texture * 0.38 + s.Low * 0.43) * SfxHit(t - 0.035, 4.0, 0.07);
				return (num4 + num5 + num6) * SfxTail(t, duration, 0.08);
			}
			if (kind == 1)
			{
				double num7 = s.Osc(730.0 - 440.0 * num3) * 0.22 + Math.Sin(s.Phase * 2.99 + Math.Sin(t * 121.0) * 0.4) * 0.07;
				double num8 = (s.Texture * 0.82 + s.Fine * 0.12) * (0.82 + 0.18 * Math.Sin(t * 119.0));
				return (num7 + num8 + s.Low * 0.7) * SfxHit(t, 4.0, 0.005) * SfxTail(t, duration, 0.04);
			}
			double num9 = s.Osc(112.0 + 166.0 * Math.Exp((0.0 - t) * 43.0)) * 0.55 * SfxHit(t, 28.0);
			double num10 = s.Fine * 0.27 * SfxHit(t - 0.006, 61.0) + s.Texture * 0.57 * SfxHit(t, 38.0);
			double num11 = Math.Sin(t * (Math.PI * 2.0) * 1397.0) * 0.085 * SfxHit(t - 0.014, 31.0);
			return (num9 + num10 + num11) * SfxTail(t, duration);
		};
		double room;
		if (kind != 0)
		{
			room = ((kind == 1) ? 0.055 : 0.025);
		}
		else
		{
			room = 0.09;
		}
		return SfxRender(duration2, seed, peak, cutoff, sample, room);
	}

	private static byte[] SfxFire(int kind)
	{
		double duration = default;
		ref double reference = ref duration;
		double num;
		if (kind != 0)
		{
			if (kind == 1)
			{
				num = 0.23;
			}
			else
			{
				num = ((kind == 2) ? 0.32 : 0.65);
			}
		}
		else
		{
			num = 1.18;
		}
		reference = num;
		double duration2 = duration;
		int seed = 2579 + kind;
		double num2;
		if (kind != 0)
		{
			if (kind == 1)
			{
				num2 = 0.33;
			}
			else
			{
				num2 = ((kind == 2) ? 0.4 : 0.43);
			}
		}
		else
		{
			num2 = 0.61;
		}
		double peak = num2;
		double cutoff = ((kind == 0) ? 3600 : 3300);
		Func<double, SfxTexture, double> sample = (double t, SfxTexture s) =>
		{
			double num3 = t / duration;
			double num4 = s.Texture * 0.75 + s.Fine * 0.1 + s.Low * 1.3 + s.Crackle * s.Texture * 0.17;
			if (kind == 0)
			{
				double num5 = s.Osc(37.0 + 115.0 * Math.Exp((0.0 - t) * 17.0)) * 0.58 * SfxHit(t, 5.7, 0.004);
				double num6 = num4 * SfxHit(t, 2.9, 0.04);
				return (num5 + num6) * SfxTail(t, duration, 0.21);
			}
			if (kind == 1)
			{
				return (num4 * 0.7 + s.Osc(192.0 - 112.0 * num3) * 0.16) * Math.Pow(Math.Sin(Math.PI * num3), 0.7) * Math.Exp((0.0 - num3) * 1.1);
			}
			return (kind == 2) ? ((num4 + s.Osc(57.0 + 94.0 * Math.Exp((0.0 - t) * 37.0)) * 0.45) * SfxHit(t, 13.0) * SfxTail(t, duration, 0.04)) : ((num4 * 0.8 + s.Osc(83.0 + 58.0 * Math.Exp((0.0 - t) * 15.0)) * 0.24 + Math.Sin(t * (Math.PI * 2.0) * 260.0) * 0.09) * SfxHit(t, 5.0, 0.008) * SfxTail(t, duration, 0.1));
		};
		double room;
		if (kind != 0)
		{
			room = ((kind == 3) ? 0.055 : 0.018);
		}
		else
		{
			room = 0.045;
		}
		return SfxRender(duration2, seed, peak, cutoff, sample, room);
	}

	private void PrepareCraftSkillSounds()
	{
		clips["absorb"] = SfxRender(0.29, 4851, 0.25, 2500.0, (double t, SfxTexture s) =>
		{
			double num = t / 0.29;
			double num2 = Math.Pow(Math.Sin(Math.PI * num), 1.25);
			double num3 = s.Texture * (0.4 + num * 0.3) + s.Low * 0.72;
			double num4 = s.Osc(88.0 + 18.0 * num) * 0.11 + s.Osc2(174.0 - 12.0 * num) * 0.035;
			return (num3 + num4) * num2;
		}, 0.018);
		clips["crunch"] = SfxRender(0.29, 4861, 0.31, 2900.0, (double t, SfxTexture s) =>
		{
			double num = SfxHit(t, 55.0) + 0.62 * SfxHit(t - 0.047, 66.0) + 0.42 * SfxHit(t - 0.119, 54.0) + 0.23 * SfxHit(t - 0.187, 65.0);
			double num2 = s.Osc(102.0 + 91.0 * Math.Exp((0.0 - t) * 50.0)) * 0.2 * SfxHit(t, 27.0);
			return (s.Texture * 0.86 + s.Fine * 0.18 + s.Low * 0.45) * num + num2;
		});
	}

	private void ApplyOriginalSkillSounds()
	{
		clips["round"] = MakeRoundedReward();
		clips["reward"] = MakeRoundedReward();
		clips["bossdefeat"] = MakeBossDefeat();
		clips["absorb"] = MakeSoftAbility(0.32, 95.0, 228.0, 0.45, 0.17, 411);
		clips["eat"] = MakeSoftAbility(0.22, 260.0, 96.0, 0.62, 0.18, 412);
		clips["dodge"] = MakeWhoosh();
		clips["clone"] = MakePlayerRelease(0.56, 0.24);
		clips["reverse"] = MakePlayerRelease(0.43, 0.28);
		clips["furiosostart"] = MakeEchoStart();
		clips["echoflight"] = MakeEchoFlight();
		clips["echohit"] = MakeEchoImpact();
		clips["focusenter"] = MakeFocusEntry();
		clips["cinderstart"] = MakeCinderSound(0);
		clips["cinderthrow"] = MakeCinderSound(2);
		clips["cinderhit"] = MakeCinderSound(3);
		clips["cinderbrand"] = MakeCinderSound(4);
		clips["inhale"] = MakeInhale();
		clips["phase"] = MakeBeam(0.7, charge: true);
		clips["phasebreak"] = MakeBeam(0.7, charge: false);
		clips["gravity"] = Make(0.55, 160.0, 760.0, 0.25, 0.22);
		clips["counterbeam"] = MakeGrandBeam(0.55, charge: false, counter: true);
		clips["meteorhit"] = Make(0.16, 130.0, 43.0, 0.85, 0.22);
		clips["menhera"] = MakeBeam(0.8, charge: false);
		clips["dashwarn"] = Make(0.07, 1550.0, 1700.0, 0.01, 0.17);
		clips["dash"] = Make(0.24, 900.0, 85.0, 0.75, 0.24);
		clips["charge"] = MakeSoftAbility(0.3, 135.0, 350.0, 0.15, 0.14, 422);
		clips["beat"] = Make(0.08, 780.0, 780.0, 0.02, 0.12);
		clips["final"] = Make(0.15, 1150.0, 1150.0, 0.1, 0.17);
		clips["beat0"] = Make(0.07, 520.0, 440.0, 0.06, 0.16);
		clips["beat1"] = Make(0.07, 660.0, 540.0, 0.06, 0.16);
		clips["beat2"] = Make(0.09, 880.0, 680.0, 0.08, 0.19);
		clips["beam"] = MakeGrandBeam(0.88, charge: false);
		clips["volley"] = Make(0.12, 180.0, 80.0, 0.32, 0.15);
		for (int i = 26; i <= 62; i++)
		{
			clips["lasercharge" + i] = MakeGrandBeam((double)i / 60.0, charge: true);
		}
	}

	private void PrepareSoundResources()
	{
		foreach (KeyValuePair<string, byte[]> clip in clips)
		{
			soundResources[clip.Key] = PreparedSound.FromMono22050(clip.Key, clip.Value);
		}
	}

	public void StopTimeStopSounds()
	{
		for (int num = voices.Count - 1; num >= 0; num--)
		{
			if (voices[num].Key.StartsWith("timestop", StringComparison.Ordinal))
			{
				voices[num].Dispose();
				voices.RemoveAt(num);
			}
		}
	}

	public void PlayTimeStopHold()
	{
		Collect();
		if (!voices.Any((Voice v) => v.Key == "timestophold"))
		{
			Play("timestophold");
		}
	}

	private static byte[] MakeTimeStopStart()
	{
		double[] array = new double[19845];
		Random random = new Random(26341);
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = random.NextDouble() * 2.0 - 1.0;
			num += 0.045 * (num6 - num);
			num2 += 0.29 * (num6 - num2);
			num3 += Math.PI * 2.0 * (37.0 + 122.0 * Math.Exp((0.0 - num5) * 30.0)) / 22050.0;
			num4 += Math.PI * 2.0 * (66.0 + 905.0 * Math.Exp((0.0 - num5) * 5.8)) / 22050.0;
			double num7 = Math.Sin(num3) * Math.Exp((0.0 - num5) * 7.8) * 0.82;
			double num8 = (num2 - num) * Math.Exp((0.0 - num5) * 29.0) * 1.12;
			double num9 = (Math.Sin(num4) + Math.Sin(num4 * 1.419) * 0.45 + Math.Sin(num4 * 2.173) * 0.21) * Math.Exp((0.0 - num5) * 5.5) * 0.29;
			double num10 = Math.Sin(Math.PI * Math.Clamp(num5 / 0.48, 0.0, 1.0));
			double num11 = (num * 0.7 + (num2 - num) * 0.38) * num10 * num10 * (0.75 + 0.25 * Math.Sin(num5 * (Math.PI * 2.0) * 11.0));
			double num12 = TimeStopTick(num5 - 0.685, 0.043) * 0.22 + TimeStopTick(num5 - 0.803, 0.048) * 0.29;
			double num13 = Math.Min(1.0, num5 / 0.004);
			double num14 = Math.Min(1.0, (0.9 - num5) / 0.055);
			array[i] = (num7 + num8 + num9 + num11 + num12) * num13 * num14;
		}
		TimeStopRoom(array, 0.073, 0.17, 0.119, 0.09);
		return EncodeTimeStop(array, 0.72, 3400.0);
	}

	private static byte[] MakeTimeStopHold()
	{
		double[] array = new double[22050];
		Random random = new Random(26343);
		double num = 0.0;
		double num2 = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			double num3 = (double)i / 22050.0;
			double num4 = random.NextDouble() * 2.0 - 1.0;
			num += 0.018 * (num4 - num);
			num2 += 0.13 * (num4 - num2);
			double num5 = (num2 - num) * 0.15 + num * 0.45;
			double num6 = (Math.Sin(num3 * (Math.PI * 2.0) * 68.0) + Math.Sin(num3 * (Math.PI * 2.0) * 73.7) * 0.64) * 0.1;
			double num7 = 0.79 + 0.21 * Math.Sin(num3 * (Math.PI * 2.0) * 1.7);
			double num8 = TimeStopTick(num3 - 0.235, 0.035) * 0.09 + TimeStopTick(num3 - 0.735, 0.032) * 0.07;
			double num9 = Math.Min(1.0, num3 / 0.045) * Math.Min(1.0, (1.0 - num3) / 0.085);
			array[i] = (num5 + num6 * num7 + num8) * num9;
		}
		return EncodeTimeStop(array, 0.33, 1900.0);
	}

	private static byte[] MakeTimeStopRelease()
	{
		double[] array = new double[13230];
		Random random = new Random(26347);
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			double num5 = (double)i / 22050.0;
			double num6 = random.NextDouble() * 2.0 - 1.0;
			num += 0.05 * (num6 - num);
			num2 += 0.34 * (num6 - num2);
			double num7 = Math.Clamp(num5 / 0.135, 0.0, 1.0);
			double num8 = (num * 0.65 + (num2 - num) * 0.8) * num7 * num7 * Math.Max(0.0, 1.0 - num5 / 0.155) * 2.3;
			double num9 = Math.Max(0.0, num5 - 0.135);
			double num10 = 0.0;
			double num11 = 0.0;
			double num12 = 0.0;
			if (num5 >= 0.135)
			{
				num4 += Math.PI * 2.0 * (330.0 + 1460.0 * Math.Exp((0.0 - num9) * 53.0)) / 22050.0;
				num10 = ((num2 - num) * 1.5 + Math.Sin(num4) * 0.29) * Math.Exp((0.0 - num9) * 31.0) * Math.Min(1.0, num9 / 0.0018);
				num12 = (Math.Sin(num4 * 1.733) * 0.13 + num * 0.25) * Math.Exp((0.0 - num9) * 13.0);
			}
			if (num5 >= 0.157)
			{
				double num13 = num5 - 0.157;
				num3 += Math.PI * 2.0 * (44.0 + 126.0 * Math.Exp((0.0 - num13) * 31.0)) / 22050.0;
				num11 = Math.Sin(num3) * Math.Exp((0.0 - num13) * 10.0) * Math.Min(1.0, num13 / 0.003) * 0.88;
			}
			double num14 = Math.Min(1.0, num5 / 0.009) * Math.Min(1.0, (0.6 - num5) / 0.06);
			array[i] = (num8 + num10 + num12 + num11) * num14;
		}
		TimeStopRoom(array, 0.067, 0.12, 0.103, 0.055);
		return EncodeTimeStop(array, 0.72, 3700.0);
	}

	private static byte[] MakeTimeStopStone()
	{
		double[] array = new double[2205];
		Random random = new Random(26351);
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			double num4 = (double)i / 22050.0;
			double num5 = random.NextDouble() * 2.0 - 1.0;
			num += 0.07 * (num5 - num);
			num2 += 0.42 * (num5 - num2);
			num3 += Math.PI * 2.0 * (96.0 + 280.0 * Math.Exp((0.0 - num4) * 74.0)) / 22050.0;
			double num6 = (Math.Sin(num3) * 0.52 + (num2 - num) * 1.28) * Math.Exp((0.0 - num4) * 48.0);
			double num7 = (num2 - num) * 0.23 * Math.Sin(Math.PI * num4 / 0.1) * Math.Exp((0.0 - num4) * 12.0);
			double num8 = num * Math.Exp((0.0 - num4) * 26.0) * 0.6;
			array[i] = (num6 + num7 + num8) * Math.Min(1.0, num4 / 0.0023) * Math.Min(1.0, (0.1 - num4) / 0.02);
		}
		return EncodeTimeStop(array, 0.48, 3100.0);
	}

	private static double TimeStopTick(double t, double duration)
	{
		if (t <= 0.0 || t >= duration)
		{
			return 0.0;
		}
		double num = Math.Sin(Math.PI * 2220.0 * t) + Math.Sin(Math.PI * 3486.0 * t) * 0.31;
		double num2 = Math.Sin(Math.PI * 820.0 * t) * 0.46;
		return (num * 0.56 + num2) * Math.Exp((0.0 - t) * 125.0) * Math.Min(1.0, t / 0.0015) * Math.Min(1.0, (duration - t) / 0.009);
	}

	private static void TimeStopRoom(double[] samples, double firstDelay, double firstGain, double secondDelay, double secondGain)
	{
		int num = (int)(firstDelay * 22050.0);
		int num2 = (int)(secondDelay * 22050.0);
		for (int num3 = samples.Length - 1; num3 >= num; num3--)
		{
			samples[num3] += samples[num3 - num] * firstGain + ((num3 >= num2) ? (samples[num3 - num2] * secondGain) : 0.0);
		}
	}

	private static byte[] EncodeTimeStop(double[] samples, double gain, double cutoff)
	{
		byte[] array = new byte[samples.Length * 2];
		for (int i = 0; i < samples.Length; i++)
		{
			short num = (short)(Math.Tanh(samples[i] * 1.5) * gain * 32767.0);
			array[i * 2] = (byte)num;
			array[i * 2 + 1] = (byte)(num >> 8);
		}
		return RoundPlayerClip(array, cutoff);
	}
}
