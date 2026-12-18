using System;
using System.Windows.Forms;

namespace CookieRunVS2026;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		ApplicationConfiguration.Initialize();
		SystemTuning.Apply();
		try
		{
			string[] args = Environment.GetCommandLineArgs();
			GameForm form = new GameForm();
			FramePacer? pacer = null;
			if (Array.IndexOf(args, "--legacy-timer") < 0)
			{
				string? logPath = (Array.IndexOf(args, "--pacer-log") >= 0) ? System.IO.Path.Combine(AppContext.BaseDirectory, "frame-pacing-log.txt") : null;
				pacer = FramePacer.TryAttach(form, logPath);
			}
			Application.Run(form);
			pacer?.Dispose();
		}
		finally
		{
			SystemTuning.Restore();
		}
	}
}
