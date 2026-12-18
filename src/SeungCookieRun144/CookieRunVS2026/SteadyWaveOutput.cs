using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace CookieRunVS2026;

internal sealed class SteadyWaveOutput : IDisposable
{
	private sealed class NativeBlock : IDisposable
	{
		internal readonly nint Data;

		internal readonly nint Header;

		internal bool Prepared;

		internal NativeBlock(int bytes, uint headerSize)
		{
			Data = Marshal.AllocHGlobal(bytes);
			Header = Marshal.AllocHGlobal((int)headerSize);
			Marshal.StructureToPtr(new WaveHeader
			{
				Data = Data,
				BufferLength = (uint)bytes
			}, Header, fDeleteOld: false);
		}

		public void Dispose()
		{
			Marshal.FreeHGlobal(Header);
			Marshal.FreeHGlobal(Data);
		}
	}

	[StructLayout(LayoutKind.Sequential, Pack = 2)]
	private struct WaveFormat
	{
		public ushort FormatTag;

		public ushort Channels;

		public uint SamplesPerSec;

		public uint AvgBytesPerSec;

		public ushort BlockAlign;

		public ushort BitsPerSample;

		public ushort ExtraSize;
	}

	private struct WaveHeader
	{
		public nint Data;

		public uint BufferLength;

		public uint BytesRecorded;

		public nint User;

		public uint Flags;

		public uint Loops;

		public nint Next;

		public nint Reserved;
	}

	private const int BufferCount = 4;

	private const int HeaderDone = 1;

	private const int CallbackEvent = 327680;

	private readonly SoftwareAudioMixer mixer;

	private readonly AutoResetEvent changed = new AutoResetEvent(initialState: false);

	private readonly Thread worker;

	private readonly NativeBlock[] blocks = new NativeBlock[4];

	private readonly short[] rendered = new short[882];

	private nint handle;

	private int stopping;

	private int disposed;

	private int failed;

	private int queued;

	private int underruns;

	private int submittedBlocks;

	private long maximumRenderMicroseconds;

	private uint initialNativeVolume;

	private static readonly int WaveHeaderFlagsOffset = (int)Marshal.OffsetOf<WaveHeader>("Flags");

	internal bool Failed => Volatile.Read(in failed) != 0;

	internal bool Ready => Volatile.Read(in handle) != IntPtr.Zero;

	internal nint NativeHandle => Volatile.Read(in handle);

	internal int QueuedBlocks => Volatile.Read(in queued);

	internal int Underruns => Volatile.Read(in underruns);

	internal int SubmittedBlocks => Volatile.Read(in submittedBlocks);

	internal long MaximumRenderMicroseconds => Interlocked.Read(in maximumRenderMicroseconds);

	internal uint InitialNativeVolume => initialNativeVolume;

	internal bool WorkerAlive => worker.IsAlive;

	internal int NativeVolumeWrites => 0;

	internal SteadyWaveOutput(SoftwareAudioMixer mixer)
	{
		this.mixer = mixer;
		worker = new Thread(Run)
		{
			IsBackground = true,
			Name = "Game PCM output",
			Priority = ThreadPriority.AboveNormal
		};
		worker.Start();
	}

	private void Run()
	{
		uint num = (uint)Marshal.SizeOf<WaveHeader>();
		bool flag = false;
		try
		{
			WaveFormat format = new WaveFormat
			{
				FormatTag = 1,
				Channels = 2,
				SamplesPerSec = 44100u,
				AvgBytesPerSec = 176400u,
				BlockAlign = 4,
				BitsPerSample = 16
			};
			if (waveOutOpen(out var output, uint.MaxValue, ref format, changed.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 327680u) != 0)
			{
				Volatile.Write(ref failed, 1);
				return;
			}
			Volatile.Write(ref handle, output);
			waveOutGetVolume(output, out initialNativeVolume);
			waveOutPause(output);
			for (int i = 0; i < blocks.Length; i++)
			{
				NativeBlock nativeBlock = new NativeBlock(rendered.Length * 2, num);
				blocks[i] = nativeBlock;
				if (waveOutPrepareHeader(output, nativeBlock.Header, num) != 0)
				{
					Volatile.Write(ref failed, 1);
					return;
				}
				nativeBlock.Prepared = true;
				if (!Submit(nativeBlock, output, num))
				{
					return;
				}
			}
			waveOutRestart(output);
			flag = true;
			while (Volatile.Read(in stopping) == 0)
			{
				changed.WaitOne(8);
				int num2 = 0;
				NativeBlock[] array = blocks;
				foreach (NativeBlock nativeBlock2 in array)
				{
					if (nativeBlock2 != null && (Marshal.ReadInt32(nativeBlock2.Header, WaveHeaderFlagsOffset) & 1) != 0)
					{
						num2++;
					}
				}
				if ((num2 == 4) & flag)
				{
					Interlocked.Increment(ref underruns);
				}
				Volatile.Write(ref queued, 4 - num2);
				array = blocks;
				foreach (NativeBlock nativeBlock3 in array)
				{
					if (Volatile.Read(in stopping) != 0)
					{
						break;
					}
					if (nativeBlock3 != null && (Marshal.ReadInt32(nativeBlock3.Header, WaveHeaderFlagsOffset) & 1) != 0 && !Submit(nativeBlock3, output, num))
					{
						return;
					}
				}
			}
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is ExternalException) ? true : false)
		{
			Volatile.Write(ref failed, 1);
		}
		finally
		{
			nint num3 = Interlocked.Exchange(ref handle, IntPtr.Zero);
			if (num3 != IntPtr.Zero)
			{
				waveOutReset(num3);
				NativeBlock[] array = blocks;
				foreach (NativeBlock nativeBlock4 in array)
				{
					if (nativeBlock4 != null)
					{
						if (nativeBlock4.Prepared)
						{
							waveOutUnprepareHeader(num3, nativeBlock4.Header, num);
						}
						nativeBlock4.Dispose();
					}
				}
				waveOutClose(num3);
			}
			Volatile.Write(ref queued, 0);
			changed.Dispose();
		}
	}

	private bool Submit(NativeBlock block, nint output, uint headerSize)
	{
		long timestamp = Stopwatch.GetTimestamp();
		mixer.Render(rendered);
		long num = (Stopwatch.GetTimestamp() - timestamp) * 1000000 / Stopwatch.Frequency;
		if (num > maximumRenderMicroseconds)
		{
			Interlocked.Exchange(ref maximumRenderMicroseconds, num);
		}
		Marshal.Copy(rendered, 0, block.Data, rendered.Length);
		if (waveOutWrite(output, block.Header, headerSize) != 0)
		{
			Volatile.Write(ref failed, 1);
			return false;
		}
		Interlocked.Increment(ref submittedBlocks);
		Interlocked.Increment(ref queued);
		return true;
	}

	public void Dispose()
	{
		if (Interlocked.Exchange(ref disposed, 1) == 0)
		{
			Volatile.Write(ref stopping, 1);
			try
			{
				changed.Set();
			}
			catch (ObjectDisposedException)
			{
			}
			if (Thread.CurrentThread != worker)
			{
				worker.Join();
			}
		}
	}

	[DllImport("winmm.dll")]
	private static extern uint waveOutOpen(out nint output, uint device, ref WaveFormat format, nint callback, nint instance, uint flags);

	[DllImport("winmm.dll")]
	private static extern uint waveOutGetVolume(nint output, out uint volume);

	[DllImport("winmm.dll")]
	private static extern uint waveOutPrepareHeader(nint output, nint header, uint size);

	[DllImport("winmm.dll")]
	private static extern uint waveOutWrite(nint output, nint header, uint size);

	[DllImport("winmm.dll")]
	private static extern uint waveOutUnprepareHeader(nint output, nint header, uint size);

	[DllImport("winmm.dll")]
	private static extern uint waveOutReset(nint output);

	[DllImport("winmm.dll")]
	private static extern uint waveOutClose(nint output);

	[DllImport("winmm.dll")]
	private static extern uint waveOutPause(nint output);

	[DllImport("winmm.dll")]
	private static extern uint waveOutRestart(nint output);
}
