using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace CookieRunVS2026;

/// <summary>
/// Process-level knobs that reduce scheduling and timer jitter without touching the game itself.
/// Every step is best effort: a failure leaves the default behaviour in place.
/// </summary>
internal static class SystemTuning
{
	private static bool timerPeriodRaised;

	internal static void Apply()
	{
		// 1 ms system timer resolution: Sleep, waits and WinForms timers stop snapping to 15.6 ms.
		try
		{
			timerPeriodRaised = timeBeginPeriod(1) == 0;
		}
		catch
		{
		}

		// Windows 11 throttles timer resolution and CPU speed (EcoQoS) for some windowed processes.
		try
		{
			PROCESS_POWER_THROTTLING_STATE state = new PROCESS_POWER_THROTTLING_STATE
			{
				Version = 1,
				ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED | PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION,
				StateMask = 0
			};
			SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>());
		}
		catch
		{
		}

		try
		{
			using Process process = Process.GetCurrentProcess();
			process.PriorityClass = ProcessPriorityClass.AboveNormal;
		}
		catch
		{
		}

		// Prefer background (concurrent) gen2 collections over blocking ones while playing.
		try
		{
			GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
		}
		catch
		{
		}
	}

	internal static void Restore()
	{
		if (timerPeriodRaised)
		{
			try
			{
				timeEndPeriod(1);
			}
			catch
			{
			}
			timerPeriodRaised = false;
		}
	}

	private const int ProcessPowerThrottling = 4;

	private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

	private const uint PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION = 0x4;

	[StructLayout(LayoutKind.Sequential)]
	private struct PROCESS_POWER_THROTTLING_STATE
	{
		public uint Version;

		public uint ControlMask;

		public uint StateMask;
	}

	[DllImport("winmm.dll")]
	private static extern uint timeBeginPeriod(uint period);

	[DllImport("winmm.dll")]
	private static extern uint timeEndPeriod(uint period);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetProcessInformation(nint process, int informationClass, ref PROCESS_POWER_THROTTLING_STATE information, uint size);
}
