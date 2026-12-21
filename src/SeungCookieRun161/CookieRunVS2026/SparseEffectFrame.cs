using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace CookieRunVS2026;

internal sealed class SparseEffectFrame
{
	private readonly int[] rowSpans;

	private readonly uint[] pixels;

	internal long StoredBytes => (long)(rowSpans.Length + pixels.Length) * 4L;

	internal unsafe SparseEffectFrame(Bitmap bitmap)
	{
		Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
		BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			(rowSpans, pixels) = Compress((byte*)bitmapData.Scan0, bitmapData.Stride, rect.Width, rect.Height);
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
	}

	internal unsafe SparseEffectFrame(ReadOnlySpan<uint> source, int width, int height)
	{
		fixed (uint* source2 = source)
		{
			(rowSpans, pixels) = Compress((byte*)source2, width * 4, width, height);
		}
	}

	private unsafe static (int[] Spans, uint[] Pixels) Compress(byte* source, int stride, int width, int height)
	{
		int[] array = new int[height * 2];
		int num = 0;
		for (int i = 0; i < height; i++)
		{
			ReadOnlySpan<uint> readOnlySpan = new ReadOnlySpan<uint>(source + i * stride, width);
			int j = 0;
			int num2;
			for (num2 = width; j < num2 && readOnlySpan[j] == 0; j++)
			{
			}
			while (num2 > j && readOnlySpan[num2 - 1] == 0)
			{
				num2--;
			}
			array[i * 2] = j;
			array[i * 2 + 1] = num2 - j;
			num += num2 - j;
		}
		uint[] array2 = new uint[num];
		int num3 = 0;
		for (int k = 0; k < height; k++)
		{
			int num4 = array[k * 2 + 1];
			if (num4 != 0)
			{
				new ReadOnlySpan<uint>(source + k * stride, width).Slice(array[k * 2], num4).CopyTo(array2.AsSpan(num3, num4));
				num3 += num4;
			}
		}
		return (Spans: array, Pixels: array2);
	}

	private SparseEffectFrame(int[] spans, uint[] packed)
	{
		rowSpans = spans;
		pixels = packed;
	}

	internal void Write(Stream output)
	{
		Span<byte> span = stackalloc byte[8];
		BitConverter.TryWriteBytes(span, rowSpans.Length);
		BitConverter.TryWriteBytes(span.Slice(4), pixels.Length);
		output.Write(span);
		output.Write(MemoryMarshal.AsBytes(rowSpans.AsSpan()));
		output.Write(MemoryMarshal.AsBytes(pixels.AsSpan()));
	}

	internal static SparseEffectFrame Read(Stream input)
	{
		Span<byte> span = stackalloc byte[8];
		input.ReadExactly(span);
		int[] array = new int[BitConverter.ToInt32(span)];
		uint[] array2 = new uint[BitConverter.ToInt32(span.Slice(4))];
		input.ReadExactly(MemoryMarshal.AsBytes(array.AsSpan()));
		input.ReadExactly(MemoryMarshal.AsBytes(array2.AsSpan()));
		return new SparseEffectFrame(array, array2);
	}

	internal unsafe static void ReadInto(Stream input, Bitmap bitmap)
	{
		Span<byte> span = stackalloc byte[8];
		input.ReadExactly(span);
		int num = BitConverter.ToInt32(span);
		int num2 = BitConverter.ToInt32(span.Slice(4));
		int[] array = new int[num];
		input.ReadExactly(MemoryMarshal.AsBytes(array.AsSpan()));
		if (num != bitmap.Height * 2)
		{
			throw new InvalidDataException("frame size");
		}
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
		try
		{
			long num3 = 0L;
			for (int i = 0; i < bitmap.Height; i++)
			{
				int num4 = array[i * 2];
				int num5 = array[i * 2 + 1];
				num3 += num5;
				if (num4 < 0 || num5 < 0 || num4 + num5 > bitmap.Width || num3 > num2)
				{
					throw new InvalidDataException("frame span");
				}
				Span<uint> span2 = new Span<uint>((void*)(bitmapData.Scan0 + i * bitmapData.Stride), bitmap.Width);
				span2.Clear();
				input.ReadExactly(MemoryMarshal.AsBytes(span2.Slice(num4, num5)));
			}
			if (num3 != num2)
			{
				throw new InvalidDataException("frame length");
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
	}

	internal bool SameAs(SparseEffectFrame other)
	{
		if (((ReadOnlySpan<int>)rowSpans.AsSpan()).SequenceEqual((ReadOnlySpan<int>)other.rowSpans))
		{
			return ((ReadOnlySpan<uint>)pixels.AsSpan()).SequenceEqual((ReadOnlySpan<uint>)other.pixels);
		}
		return false;
	}

	internal unsafe void CopyTo(Bitmap bitmap, byte opacity = byte.MaxValue)
	{
		Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
		BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
		try
		{
			int num = 0;
			for (int i = 0; i < rect.Height; i++)
			{
				int num2 = rowSpans[i * 2];
				int num3 = rowSpans[i * 2 + 1];
				Span<uint> span = new Span<uint>((void*)(bitmapData.Scan0 + i * bitmapData.Stride), rect.Width);
				span.Slice(0, num2).Clear();
				if (opacity == byte.MaxValue)
				{
					pixels.AsSpan(num, num3).CopyTo(span.Slice(num2, num3));
				}
				else if (num3 > 0)
				{
					fixed (uint* ptr = pixels)
					{
						fixed (uint* ptr2 = span)
						{
							GamePanel.ScaleHeroPremultipliedRow(ptr + num, ptr2 + num2, num3, opacity);
						}
					}
				}
				span.Slice(num2 + num3).Clear();
				num += num3;
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
	}
}
