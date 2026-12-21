using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace CookieRunVS2026;

internal static class AssetImages
{
	internal const string ManifestName = "webp-manifest.txt";

	private static readonly Dictionary<string, Dictionary<string, (PixelFormat Format, float X, float Y)>> manifests = new Dictionary<string, Dictionary<string, (PixelFormat, float, float)>>(StringComparer.OrdinalIgnoreCase);

	private static string? WebpFor(string path)
	{
		if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string text = Path.ChangeExtension(path, ".webp");
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	internal static bool Exists(string path)
	{
		if (!File.Exists(path))
		{
			return WebpFor(path) != null;
		}
		return true;
	}

	internal static Bitmap Open(string path)
	{
		if (!File.Exists(path))
		{
			string text = WebpFor(path);
			if (text != null)
			{
				return Decode(text);
			}
		}
		return new Bitmap(path);
	}

	private static (PixelFormat Format, float X, float Y) Describe(string webp)
	{
		string fullPath = Path.GetFullPath(webp);
		for (string directoryName = Path.GetDirectoryName(fullPath); directoryName != null; directoryName = Path.GetDirectoryName(directoryName))
		{
			string path = Path.Combine(directoryName, "webp-manifest.txt");
			Dictionary<string, (PixelFormat, float, float)> value;
			lock (manifests)
			{
				if (!manifests.TryGetValue(directoryName, out value))
				{
					value = (File.Exists(path) ? ReadManifest(path) : null);
					if (value != null)
					{
						manifests[directoryName] = value;
					}
				}
			}
			if (value != null)
			{
				string key = Path.GetRelativePath(directoryName, fullPath).Replace('\\', '/');
				if (!value.TryGetValue(key, out var value2))
				{
					return (Format: PixelFormat.Format32bppArgb, X: 96f, Y: 96f);
				}
				return value2;
			}
		}
		return (Format: PixelFormat.Format32bppArgb, X: 96f, Y: 96f);
	}

	private static Dictionary<string, (PixelFormat, float, float)> ReadManifest(string path)
	{
		Dictionary<string, (PixelFormat, float, float)> dictionary = new Dictionary<string, (PixelFormat, float, float)>(StringComparer.OrdinalIgnoreCase);
		string[] array = File.ReadAllLines(path);
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].Split('|');
			if (array2.Length == 4)
			{
				dictionary[array2[0]] = ((PixelFormat)int.Parse(array2[1]), BitConverter.Int32BitsToSingle(int.Parse(array2[2])), BitConverter.Int32BitsToSingle(int.Parse(array2[3])));
			}
		}
		return dictionary;
	}

	internal unsafe static Bitmap Decode(string webp)
	{
		var (pixelFormat, xDpi, yDpi) = Describe(webp);
		using SKCodec sKCodec = SKCodec.Create(webp) ?? throw new InvalidDataException(webp);
		int width = sKCodec.Info.Width;
		int height = sKCodec.Info.Height;
		SKImageInfo info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
		Bitmap bitmap;
		switch (pixelFormat)
		{
		case PixelFormat.Format32bppArgb:
		{
			bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
			BitmapData bitmapData2 = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			SKCodecResult pixels;
			try
			{
				pixels = sKCodec.GetPixels(info, bitmapData2.Scan0, bitmapData2.Stride, default);
			}
			finally
			{
				bitmap.UnlockBits(bitmapData2);
			}
			if (pixels != SKCodecResult.Success)
			{
				bitmap.Dispose();
				throw new InvalidDataException(webp);
			}
			break;
		}
		case PixelFormat.Format24bppRgb:
		{
			byte* ptr = (byte*)NativeMemory.Alloc((nuint)((nint)width * (nint)height * 4));
			try
			{
				if (sKCodec.GetPixels(info, (nint)ptr, width * 4, default) != SKCodecResult.Success)
				{
					throw new InvalidDataException(webp);
				}
				bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
				BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
				try
				{
					for (int i = 0; i < height; i++)
					{
						byte* ptr2 = (byte*)(bitmapData.Scan0 + i * bitmapData.Stride);
						byte* ptr3 = ptr + (long)i * (long)width * 4;
						for (int j = 0; j < width; j++)
						{
							ptr2[j * 3] = ptr3[j * 4];
							ptr2[j * 3 + 1] = ptr3[j * 4 + 1];
							ptr2[j * 3 + 2] = ptr3[j * 4 + 2];
						}
					}
				}
				finally
				{
					bitmap.UnlockBits(bitmapData);
				}
			}
			finally
			{
				NativeMemory.Free(ptr);
			}
			break;
		}
		default:
			throw new InvalidDataException(webp + ": " + pixelFormat);
		}
		bitmap.SetResolution(xDpi, yDpi);
		return bitmap;
	}
}
