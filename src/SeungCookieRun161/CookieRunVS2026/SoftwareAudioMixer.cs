using System;
using System.Collections.Generic;
using System.Linq;

namespace CookieRunVS2026;

internal sealed class SoftwareAudioMixer
{
	private sealed class MusicTrack
	{
		internal readonly int Key;

		internal readonly byte[] Pcm;

		internal readonly float Gain;

		internal int Cursor;

		private int seekRamp;

		private float lastLeft;

		private float lastRight;

		private float seekLeft;

		private float seekRight;

		internal MusicTrack(int key, byte[] pcm, float gain)
		{
			Key = key;
			Pcm = pcm;
			Gain = gain;
		}

		internal void Seek(int frame)
		{
			Cursor = frame;
			seekLeft = lastLeft;
			seekRight = lastRight;
			seekRamp = 221;
		}

		internal void Read(out float left, out float right)
		{
			if (Cursor >= Pcm.Length / 4)
			{
				left = (right = 0f);
				return;
			}
			int num = Cursor * 4;
			left = (float)(short)(Pcm[num] | (Pcm[num + 1] << 8)) / 32768f;
			right = (float)(short)(Pcm[num + 2] | (Pcm[num + 3] << 8)) / 32768f;
			if (seekRamp > 0)
			{
				float num2 = 1f - (float)seekRamp / 221f;
				left = seekLeft + (left - seekLeft) * num2;
				right = seekRight + (right - seekRight) * num2;
				seekRamp--;
			}
			lastLeft = left;
			lastRight = right;
			bool flag = ++Cursor >= Pcm.Length / 4;
			if (flag)
			{
				int key = Key;
				bool flag2 = (uint)(key - 9) <= 1u;
				flag = !flag2;
			}
			if (flag)
			{
				Cursor = 0;
			}
		}
	}

	internal const int SampleRate = 44100;

	internal const int Channels = 2;

	internal const int BlockFrames = 441;

	internal const float EffectCeiling = 0.6f;

	private const int StopRampFrames = 221;

	private const int MaximumVoices = 24;

	private readonly object gate = new object();

	private readonly List<SoftwareSoundVoice> sounds = new List<SoftwareSoundVoice>(24);

	private readonly float[] effects = new float[441];

	private readonly float[] delayedEffects = new float[441];

	private MusicTrack? music;

	private MusicTrack? outgoing;

	private int fadeFrame;

	private int fadeLength = 1;

	private bool paused;

	private float delayedPeak;

	private float effectGain = 1f;

	private long renderedFrames;

	private int acceptedSounds;

	private int droppedSounds;

	internal int MusicKey
	{
		get
		{
			lock (gate)
			{
				return music?.Key ?? 0;
			}
		}
	}

	internal int MusicFrame
	{
		get
		{
			lock (gate)
			{
				return music?.Cursor ?? 0;
			}
		}
	}

	internal float MusicGain
	{
		get
		{
			lock (gate)
			{
				return music?.Gain ?? 0f;
			}
		}
	}

	internal long RenderedFrames
	{
		get
		{
			lock (gate)
			{
				return renderedFrames;
			}
		}
	}

	internal int ActiveSounds
	{
		get
		{
			lock (gate)
			{
				return Enumerable.Count(sounds, (SoftwareSoundVoice v) => !v.Completed && !v.StopRequested);
			}
		}
	}

	internal int AcceptedSounds
	{
		get
		{
			lock (gate)
			{
				return acceptedSounds;
			}
		}
	}

	internal int DroppedSounds
	{
		get
		{
			lock (gate)
			{
				return droppedSounds;
			}
		}
	}

	internal float EffectLimiterGain
	{
		get
		{
			lock (gate)
			{
				return effectGain;
			}
		}
	}

	internal SoftwareSoundVoice? Play(PreparedSound sound, float gain)
	{
		lock (gate)
		{
			if (paused)
			{
				return null;
			}
			if (sounds.Count >= 24)
			{
				int num = sounds.FindIndex((SoftwareSoundVoice v) => v.StopRequested || v.Completed);
				if (num < 0)
				{
					droppedSounds++;
					return null;
				}
				sounds[num].Complete();
				sounds.RemoveAt(num);
			}
			SoftwareSoundVoice softwareSoundVoice = new SoftwareSoundVoice(sound, Math.Clamp(gain, 0f, 1f));
			sounds.Add(softwareSoundVoice);
			acceptedSounds++;
			return softwareSoundVoice;
		}
	}

	internal void SetMusic(int key, byte[] pcm, float gain, double crossfadeSeconds, double initialSeconds = 0.0)
	{
		if (pcm.Length == 0 || pcm.Length % 4 != 0)
		{
			throw new ArgumentException("Music must be 44100 Hz stereo 16-bit PCM.", "pcm");
		}
		lock (gate)
		{
			MusicTrack? musicTrack = music;
			if (musicTrack == null || musicTrack.Key != key)
			{
				outgoing = music;
				music = new MusicTrack(key, pcm, Math.Clamp(gain, 0f, 0.3f));
				bool flag = (uint)(key - 9) <= 1u;
				if (flag && double.IsFinite(initialSeconds))
				{
					music.Cursor = (int)Math.Clamp(initialSeconds * 44100.0, 0.0, pcm.Length / 4);
				}
				fadeLength = Math.Max(1, (int)(44100.0 * crossfadeSeconds));
				fadeFrame = ((crossfadeSeconds <= 0.0) ? fadeLength : 0);
				if (crossfadeSeconds <= 0.0)
				{
					outgoing = null;
				}
			}
		}
	}

	internal void StopMusic()
	{
		lock (gate)
		{
			music = (outgoing = null);
			fadeFrame = 0;
		}
	}

	internal void SynchronizeFinaleMusic(int key, double seconds)
	{
		bool flag = (uint)(key - 9) <= 1u;
		if (!flag || !double.IsFinite(seconds))
		{
			return;
		}
		lock (gate)
		{
			if (paused)
			{
				return;
			}
			MusicTrack? musicTrack = music;
			if (musicTrack != null && musicTrack.Key == key)
			{
				int num = (int)Math.Clamp(seconds * 44100.0, 0.0, music.Pcm.Length / 4);
				if ((double)Math.Abs(music.Cursor - num) > 5292.0)
				{
					music.Seek(num);
				}
			}
		}
	}

	internal void StopSounds()
	{
		lock (gate)
		{
			foreach (SoftwareSoundVoice sound in sounds)
			{
				sound.Complete();
			}
			sounds.Clear();
			Array.Clear(effects);
			Array.Clear(delayedEffects);
			delayedPeak = 0f;
			effectGain = 1f;
		}
	}

	internal void SetPaused(bool value)
	{
		lock (gate)
		{
			paused = value;
		}
	}

	internal void Render(Span<short> destination, Span<float> musicStem = default(Span<float>), Span<float> effectStem = default(Span<float>))
	{
		if (destination.Length != 882)
		{
			throw new ArgumentException("Render one 10 ms stereo block.", "destination");
		}
		if (!musicStem.IsEmpty && musicStem.Length != destination.Length)
		{
			throw new ArgumentException("Stem length must match output.", "musicStem");
		}
		if (!effectStem.IsEmpty && effectStem.Length != destination.Length)
		{
			throw new ArgumentException("Stem length must match output.", "effectStem");
		}
		lock (gate)
		{
			if (paused)
			{
				destination.Clear();
				musicStem.Clear();
				effectStem.Clear();
				return;
			}
			Array.Clear(effects);
			for (int num = sounds.Count - 1; num >= 0; num--)
			{
				SoftwareSoundVoice softwareSoundVoice = sounds[num];
				float[] samples = softwareSoundVoice.Sound.Samples;
				for (int i = 0; i < 441; i++)
				{
					if (softwareSoundVoice.Cursor >= samples.Length)
					{
						break;
					}
					if (softwareSoundVoice.StopRequested && softwareSoundVoice.StopFrames == 0)
					{
						softwareSoundVoice.StopFrames = 221;
					}
					float num2 = ((softwareSoundVoice.StopFrames > 0) ? ((float)softwareSoundVoice.StopFrames / 221f) : 1f);
					effects[i] += samples[softwareSoundVoice.Cursor++] * softwareSoundVoice.Gain * num2;
					if (softwareSoundVoice.StopFrames > 0 && --softwareSoundVoice.StopFrames == 0)
					{
						softwareSoundVoice.Complete();
						break;
					}
				}
				if (softwareSoundVoice.Cursor >= samples.Length)
				{
					softwareSoundVoice.Complete();
				}
				if (softwareSoundVoice.Completed)
				{
					sounds.RemoveAt(num);
				}
			}
			float num3 = 0f;
			for (int j = 0; j < 441; j++)
			{
				num3 = Math.Max(num3, Math.Abs(effects[j]));
			}
			float num4 = Math.Max(delayedPeak, num3);
			float num5 = ((num4 > 0.6f) ? (0.6f / num4) : 1f);
			float num6 = ((num5 < effectGain) ? num5 : Math.Min(num5, effectGain + (1f - effectGain) * 0.079955585f));
			for (int k = 0; k < 441; k++)
			{
				float num7 = effectGain + (num6 - effectGain) * (float)(k + 1) / 441f;
				float num8 = delayedEffects[k] * num7;
				float num9 = 0f;
				float num10 = 0f;
				if (music != null)
				{
					float num11 = ((fadeFrame >= fadeLength) ? 1f : ((float)fadeFrame / (float)fadeLength));
					music.Read(out var left, out var right);
					num9 = left * music.Gain * num11;
					num10 = right * music.Gain * num11;
					if (outgoing != null)
					{
						outgoing.Read(out left, out right);
						num9 += left * outgoing.Gain * (1f - num11);
						num10 += right * outgoing.Gain * (1f - num11);
					}
					if (fadeFrame < fadeLength)
					{
						fadeFrame++;
					}
					else
					{
						outgoing = null;
					}
				}
				int num12 = k * 2;
				if (!musicStem.IsEmpty)
				{
					musicStem[num12] = num9;
					musicStem[num12 + 1] = num10;
				}
				if (!effectStem.IsEmpty)
				{
					effectStem[num12] = num8;
					effectStem[num12 + 1] = num8;
				}
				destination[num12] = (short)Math.Round(Math.Clamp(num9 + num8, -1f, 1f) * 32767f);
				destination[num12 + 1] = (short)Math.Round(Math.Clamp(num10 + num8, -1f, 1f) * 32767f);
			}
			effectGain = num6;
			delayedPeak = num3;
			Array.Copy(effects, delayedEffects, 441);
			renderedFrames += 441L;
		}
	}
}
