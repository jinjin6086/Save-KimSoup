using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace CookieRunVS2026;

internal static class CompressedScore
{
	internal const int FramesPerBlock = 16384;

	internal const int BytesPerFrame = 4;

	internal const uint Signature = 827147091u;

	internal static byte[] Read(Stream source)
	{
		Span<byte> span = stackalloc byte[8];
		source.ReadExactly(span);
		int num = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(4));
		if (BinaryPrimitives.ReadUInt32LittleEndian(span) != 827147091 || num < 176400 || num > 67108864 || num % 4 != 0)
		{
			throw new InvalidDataException("Invalid compressed stereo score.");
		}
		byte[] array = GC.AllocateUninitializedArray<byte>(num);
		using BrotliStream brotliStream = new BrotliStream(source, CompressionMode.Decompress, leaveOpen: true);
		byte[] array2 = ArrayPool<byte>.Shared.Rent(65536);
		try
		{
			int num2;
			for (int i = 0; i < num; i += num2)
			{
				num2 = Math.Min(65536, num - i);
				Span<byte> span2 = array2.AsSpan(0, num2);
				brotliStream.ReadExactly(span2);
				DecodeBlock(span2, MemoryMarshal.Cast<byte, ushort>(array.AsSpan(i, num2)));
			}
			if (brotliStream.ReadByte() != -1)
			{
				throw new InvalidDataException("Compressed stereo score contains extra data.");
			}
			return array;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array2);
		}
	}

	private static void DecodeBlock(ReadOnlySpan<byte> encoded, Span<ushort> pcm)
	{
		int num = encoded.Length / 4;
		int num2 = 0;
		int num3 = 0;
		for (int i = 0; i < num; i++)
		{
			num2 += encoded[i] | (encoded[num + i] << 8);
			num3 += encoded[2 * num + i] | (encoded[3 * num + i] << 8);
			pcm[2 * i] = (ushort)num2;
			pcm[2 * i + 1] = (ushort)(num2 + num3);
		}
	}
}
