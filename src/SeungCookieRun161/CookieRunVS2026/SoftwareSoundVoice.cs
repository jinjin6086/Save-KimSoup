using System.Threading;

namespace CookieRunVS2026;

internal sealed class SoftwareSoundVoice
{
	internal readonly PreparedSound Sound;

	internal readonly float Gain;

	internal int Cursor;

	internal int StopFrames;

	private int stopRequested;

	private int completed;

	internal bool Completed => Volatile.Read(in completed) != 0;

	internal bool StopRequested => Volatile.Read(in stopRequested) != 0;

	internal SoftwareSoundVoice(PreparedSound sound, float gain)
	{
		Sound = sound;
		Gain = gain;
	}

	internal void Stop()
	{
		Volatile.Write(ref stopRequested, 1);
	}

	internal void Complete()
	{
		Volatile.Write(ref completed, 1);
	}
}
