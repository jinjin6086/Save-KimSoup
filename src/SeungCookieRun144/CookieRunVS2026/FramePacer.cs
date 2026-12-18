using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace CookieRunVS2026;

/// <summary>
/// Replaces the game's 10/16 ms WinForms timer with a render loop that is paced by the
/// desktop compositor (one frame per monitor refresh). The original timer tick body (GameForm.AdvanceFrame) is still
/// what advances and invalidates the game, so the game logic itself is unchanged.
///
/// Why: WM_TIMER fires on a 15.6 ms grid by default (64 Hz). On a 60 Hz display that means
/// four frames per second are shown twice or skipped - the periodic hitch players feel even
/// when the frame rate counter looks fine. Painting synchronously and then waiting for the
/// next composition (DwmFlush) puts exactly one game frame on every refresh.
/// </summary>
internal sealed class FramePacer : IDisposable
{
	// Highest rate the loop runs at; on fast monitors several refreshes are combined per frame
	// (120 Hz -> 60, 144 Hz -> 72, 165 Hz -> 82, 240 Hz -> 80). The original timer already
	// ran the game anywhere between ~62 and 100 ticks per second.
	private const double MinimumFrameSeconds = 0.0095;

	private const double FallbackFrameSeconds = 1.0 / 60.0;

	private static readonly double TicksPerSecond = Stopwatch.Frequency;

	private readonly GameForm form;

	private readonly WinFormsTimer gameTimer;

	private readonly WinFormsTimer modalFallback;

	private readonly Thread vblankProbe;

	private readonly AutoResetEvent probeWake = new AutoResetEvent(initialState: false);

	private long refreshPeriodTicks;

	private long frameMark;

	private long lastFrameStart;

	private int consecutiveBrokenFlushes;

	private int fallbackFrames;

	private volatile bool disposed;

	private FramePacer(GameForm form, WinFormsTimer gameTimer)
	{
		this.form = form;
		this.gameTimer = gameTimer;
		modalFallback = new WinFormsTimer { Interval = 16 };
		modalFallback.Tick += OnModalFallback;
		vblankProbe = new Thread(ProbeRefreshPeriod)
		{
			IsBackground = true,
			Name = "VBlank probe",
			Priority = ThreadPriority.BelowNormal
		};
	}

	private System.IO.StreamWriter? log;

	private readonly double[] intervals = new double[600];

	private int intervalCount;

	private long logWindowStart;

	internal static FramePacer? TryAttach(GameForm form, string? logPath = null)
	{
		WinFormsTimer timer = form.FrameTimer;
		FramePacer pacer = new FramePacer(form, timer);
		if (logPath != null)
		{
			try
			{
				pacer.log = new System.IO.StreamWriter(logPath, append: false) { AutoFlush = true };
				pacer.log.WriteLine("frame pacer attached " + DateTime.Now.ToString("O"));
			}
			catch
			{
				pacer.log = null;
			}
		}
		timer.Stop();
		pacer.frameMark = pacer.lastFrameStart = Stopwatch.GetTimestamp();
		pacer.vblankProbe.Start();
		pacer.modalFallback.Start();
		Application.Idle += pacer.OnIdle;
		form.FormClosed += (_, _) => pacer.Dispose();
		return pacer;
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		Application.Idle -= OnIdle;
		modalFallback.Stop();
		modalFallback.Dispose();
		probeWake.Set();
		log?.Dispose();
		log = null;
	}

	private bool Alive => !disposed && !form.IsDisposed && !form.Disposing;

	private void OnIdle(object? sender, EventArgs e)
	{
		// Run frames back to back for as long as no window message is waiting; as soon as one
		// arrives (input, paint, close...) return so the normal message loop handles it first.
		while (Alive && !PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE))
		{
			RunFrame();
		}
	}

	private void OnModalFallback(object? sender, EventArgs e)
	{
		// Only matters while a modal loop (a message box) keeps Application.Idle from firing:
		// keep the game ticking at the original cadence instead of freezing.
		if (!Alive)
		{
			return;
		}
		long now = Stopwatch.GetTimestamp();
		if (now - lastFrameStart > (long)(0.06 * TicksPerSecond))
		{
			lastFrameStart = now;
			frameMark = now;
			form.AdvanceFrame();
		}
	}

	private void RunFrame()
	{
		long start = Stopwatch.GetTimestamp();
		if (log != null)
		{
			RecordInterval(start);
		}
		lastFrameStart = start;
		// Original tick: measures its own delta, advances the game and invalidates the panel.
		form.AdvanceFrame();
		if (!Alive)
		{
			return;
		}
		// Paint now instead of waiting for a low-priority WM_PAINT.
		RedrawWindow(form.Handle, IntPtr.Zero, IntPtr.Zero, RDW_UPDATENOW | RDW_ALLCHILDREN);
		WaitForNextFrame();
	}

	private void WaitForNextFrame()
	{
		long period = Volatile.Read(ref refreshPeriodTicks);
		long now = Stopwatch.GetTimestamp();
		if (period > 0 && consecutiveBrokenFlushes < 8)
		{
			int refreshes = Math.Max(1, (int)Math.Ceiling(MinimumFrameSeconds * TicksPerSecond / period));
			long target = refreshes * period;
			if (now - frameMark < target - period / 20)
			{
				long enough = target - period * 2 / 5;
				for (int i = 0; i <= refreshes; i++)
				{
					long before = now;
					if (DwmFlush() != 0)
					{
						consecutiveBrokenFlushes++;
						break;
					}
					now = Stopwatch.GetTimestamp();
					// A flush that did not block at all means the compositor is not pacing us
					// (minimised, locked screen, remote session...).
					consecutiveBrokenFlushes = (now - before < (long)(0.0005 * TicksPerSecond)) ? consecutiveBrokenFlushes + 1 : 0;
					if (now - frameMark >= enough)
					{
						break;
					}
				}
				if (now - frameMark < enough)
				{
					now = SleepUntil(frameMark + target);
				}
			}
			// else: the frame took longer than a refresh. Do not wait for yet another one
			// (that would halve the frame rate); start the next frame immediately.
			frameMark = now;
			return;
		}
		// No usable compositor clock: steady 60 Hz from the high resolution timer.
		long next = frameMark + (long)(FallbackFrameSeconds * TicksPerSecond);
		if (now < next)
		{
			now = SleepUntil(next);
			frameMark = next;
		}
		else
		{
			frameMark = now;
		}
		if (consecutiveBrokenFlushes >= 8 && ++fallbackFrames >= 120)
		{
			// Retry the compositor now and then (e.g. after the window is restored).
			fallbackFrames = 0;
			consecutiveBrokenFlushes = 0;
		}
	}

	private void RecordInterval(long start)
	{
		if (logWindowStart == 0)
		{
			logWindowStart = start;
		}
		else if (intervalCount < intervals.Length)
		{
			intervals[intervalCount++] = (start - lastFrameStart) * 1000.0 / TicksPerSecond;
		}
		if (intervalCount == intervals.Length || start - logWindowStart > 5 * Stopwatch.Frequency)
		{
			if (intervalCount > 0)
			{
				Span<double> sorted = intervals.AsSpan(0, intervalCount);
				double sum = 0;
				foreach (double v in sorted)
				{
					sum += v;
				}
				sorted.Sort();
				double refresh = Volatile.Read(ref refreshPeriodTicks) * 1000.0 / TicksPerSecond;
				log!.WriteLine($"{DateTime.Now:HH:mm:ss} frames={intervalCount} avg={sum / intervalCount:F2}ms p50={sorted[intervalCount / 2]:F2} p95={sorted[intervalCount * 95 / 100]:F2} p99={sorted[intervalCount * 99 / 100]:F2} max={sorted[intervalCount - 1]:F2} refresh={refresh:F2}ms fallback={(consecutiveBrokenFlushes >= 8 ? 1 : 0)}");
			}
			intervalCount = 0;
			logWindowStart = start;
		}
	}

	private static long SleepUntil(long deadline)
	{
		long now = Stopwatch.GetTimestamp();
		long spinWindow = (long)(0.0015 * TicksPerSecond);
		while (deadline - now > spinWindow)
		{
			Thread.Sleep(1);
			now = Stopwatch.GetTimestamp();
		}
		while (now < deadline)
		{
			Thread.SpinWait(32);
			now = Stopwatch.GetTimestamp();
		}
		return now;
	}

	private void ProbeRefreshPeriod()
	{
		// Measures the compositor refresh period off the UI thread (and again every few seconds,
		// so moving the window to another monitor or changing the refresh rate is picked up).
		Span<long> deltas = stackalloc long[15];
		while (!disposed)
		{
			try
			{
				int count = 0;
				long previous = 0;
				for (int i = 0; i <= deltas.Length && !disposed; i++)
				{
					if (DwmFlush() != 0)
					{
						count = 0;
						break;
					}
					long now = Stopwatch.GetTimestamp();
					if (i > 0)
					{
						deltas[count++] = now - previous;
					}
					previous = now;
				}
				long period = 0;
				if (count == deltas.Length)
				{
					deltas.Sort();
					long median = deltas[count / 2];
					// Accept 25 Hz .. 500 Hz.
					if (median > TicksPerSecond / 500 && median < TicksPerSecond / 25)
					{
						period = median;
					}
				}
				Volatile.Write(ref refreshPeriodTicks, period);
			}
			catch
			{
				Volatile.Write(ref refreshPeriodTicks, 0L);
			}
			probeWake.WaitOne(4000);
		}
		probeWake.Dispose();
	}

	private const uint PM_NOREMOVE = 0x0000;

	private const uint RDW_ALLCHILDREN = 0x0080;

	private const uint RDW_UPDATENOW = 0x0100;

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeMessage
	{
		public nint Handle;

		public uint Message;

		public nint WParam;

		public nint LParam;

		public uint Time;

		public int X;

		public int Y;
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PeekMessage(out NativeMessage message, nint window, uint filterMin, uint filterMax, uint remove);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool RedrawWindow(nint window, nint updateRect, nint updateRegion, uint flags);

	[DllImport("dwmapi.dll")]
	private static extern int DwmFlush();
}
