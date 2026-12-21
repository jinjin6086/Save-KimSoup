namespace CookieRunVS2026;

public sealed partial class GamePanel
{
	/// <summary>Called once per frame by the host so the audio watchdog runs on every screen.</summary>
	internal void AudioHeartbeat()
	{
		// The game and its audio are always paused together; if the audio was left paused while the
		// game runs, the player hears nothing. Resume it.
		if (!gamePaused && audio.PausedState)
		{
			audio.SetPaused(false);
		}
		audio.CheckAudioHealth();
	}
}
