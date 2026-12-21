namespace CookieRunVS2026;

public partial class GamePanel
{
	/// <summary>Called once per frame by the host so the audio watchdog runs on every screen.</summary>
	internal void AudioHeartbeat()
	{
		audio.CheckAudioHealth();
	}
}
