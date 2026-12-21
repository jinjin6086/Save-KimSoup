using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace CookieRunVS2026;

/// <summary>
/// Keeps the PCM output alive. The original code opened the wave device once: if that open failed,
/// or the device later stopped taking buffers (default output switched, driver reset, Bluetooth
/// reconnect), DeviceUnavailable stayed true and the game ran silent until restarted.
/// This reopens the device in that case and writes a short status file, audio-log.txt.
/// </summary>
internal sealed partial class GameAudio
{
	private const long HealthIntervalMs = 1500;

	private long nextHealthCheck;

	private long outputOpenedAt;

	private int lastSubmittedBlocks = -1;

	private int reopenCount;

	private bool startupLogged;

	private string? audioLogPath;

	internal bool PausedState => paused;

	private void BeginAudioHealth()
	{
		long now = Environment.TickCount64;
		outputOpenedAt = now;
		nextHealthCheck = now + 3000;
		try
		{
			audioLogPath = Path.Combine(AppContext.BaseDirectory, "audio-log.txt");
			File.WriteAllText(audioLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] audio start{Environment.NewLine}", Encoding.UTF8);
		}
		catch
		{
			audioLogPath = null;
		}
	}

	internal void CheckAudioHealth()
	{
		long now = Environment.TickCount64;
		if (now < nextHealthCheck)
		{
			return;
		}
		nextHealthCheck = now + HealthIntervalMs;
		SteadyWaveOutput? output = audioOutput;
		if (output == null)
		{
			return;
		}
		if (!startupLogged)
		{
			startupLogged = true;
			LogAudioState("startup");
		}
		int submitted = output.SubmittedBlocks;
		string? problem = null;
		if (output.Failed)
		{
			problem = "device open/write failed";
		}
		else if (!output.WorkerAlive)
		{
			problem = "output thread stopped";
		}
		else if (!output.Ready && now - outputOpenedAt > 3000)
		{
			problem = "device never opened";
		}
		else if (output.Ready && submitted == lastSubmittedBlocks)
		{
			problem = "device stopped taking audio";
		}
		lastSubmittedBlocks = submitted;
		if (problem == null)
		{
			return;
		}
		if (reopenCount >= 20)
		{
			return;
		}
		reopenCount++;
		LogAudioState("reopen #" + reopenCount + ": " + problem);
		// The old output is shut down off the UI thread: a wedged driver must not freeze the game.
		Task.Run(output.Dispose);
		audioOutput = new SteadyWaveOutput(softwareMixer);
		outputOpenedAt = now;
		lastSubmittedBlocks = -1;
		nextHealthCheck = now + 3000;
	}

	private void LogAudioState(string tag)
	{
		if (audioLogPath == null)
		{
			return;
		}
		try
		{
			SteadyWaveOutput? output = audioOutput;
			string line = $"[{DateTime.Now:HH:mm:ss}] {tag}: ready={output?.Ready} failed={output?.Failed} worker={output?.WorkerAlive} blocks={output?.SubmittedBlocks} underruns={output?.Underruns} volume=0x{(output?.InitialNativeVolume ?? 0):X8} muted={Muted} paused={paused} music={musicKey}/{requestedMusic} failedScores={string.Join(",", failedScores)}";
			File.AppendAllText(audioLogPath, line + Environment.NewLine, Encoding.UTF8);
		}
		catch
		{
		}
	}
}
