using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;

namespace CookieRunVS2026;

internal sealed class BrotliPackWriter : Stream
{
	private readonly Stream output;

	private readonly bool leaveOpen;

	private BrotliEncoder encoder = new BrotliEncoder(11, 24);

	private readonly byte[] buffer = ArrayPool<byte>.Shared.Rent(1048576);

	private bool done;

	public override bool CanRead => false;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length
	{
		get
		{
			throw new NotSupportedException();
		}
	}

	public override long Position
	{
		get
		{
			throw new NotSupportedException();
		}
		set
		{
			throw new NotSupportedException();
		}
	}

	public BrotliPackWriter(Stream output, bool leaveOpen = false)
	{
		this.output = output;
		this.leaveOpen = leaveOpen;
	}

	public override void Write(ReadOnlySpan<byte> source)
	{
		OperationStatus operationStatus;
		do
		{
			operationStatus = encoder.Compress(source, buffer, out var bytesConsumed, out var bytesWritten, isFinalBlock: false);
			output.Write(buffer, 0, bytesWritten);
			source = source.Slice(bytesConsumed);
			if (operationStatus == OperationStatus.InvalidData)
			{
				throw new InvalidDataException();
			}
		}
		while (!source.IsEmpty || operationStatus == OperationStatus.DestinationTooSmall);
	}

	public override void Write(byte[] data, int offset, int count)
	{
		Write(data.AsSpan(offset, count));
	}

	public override void WriteByte(byte value)
	{
		Write(new ReadOnlySpan<byte>((byte)value));
	}

	protected override void Dispose(bool disposing)
	{
		if (!done & disposing)
		{
			done = true;
			OperationStatus operationStatus;
			do
			{
				operationStatus = encoder.Compress(ReadOnlySpan<byte>.Empty, buffer, out var _, out var bytesWritten, isFinalBlock: true);
				output.Write(buffer, 0, bytesWritten);
			}
			while (operationStatus == OperationStatus.DestinationTooSmall);
			encoder.Dispose();
			ArrayPool<byte>.Shared.Return(buffer);
			output.Flush();
			if (!leaveOpen)
			{
				output.Dispose();
			}
		}
		base.Dispose(disposing);
	}

	public override void Flush()
	{
	}

	public override int Read(byte[] b, int o, int c)
	{
		throw new NotSupportedException();
	}

	public override long Seek(long o, SeekOrigin s)
	{
		throw new NotSupportedException();
	}

	public override void SetLength(long v)
	{
		throw new NotSupportedException();
	}
}
