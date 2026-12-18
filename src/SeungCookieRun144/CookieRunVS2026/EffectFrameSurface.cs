using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace CookieRunVS2026;

internal sealed class EffectFrameSurface(int width, int height) : IDisposable
{
	private Bitmap? bitmap;

	private SparseEffectFrame? current;

	private byte opacity;

	internal Bitmap GetBitmap(SparseEffectFrame frame, byte nextOpacity = byte.MaxValue)
	{
		if (bitmap == null)
		{
			bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
		}
		if (current != frame || opacity != nextOpacity)
		{
			frame.CopyTo(bitmap, nextOpacity);
			current = frame;
			opacity = nextOpacity;
		}
		return bitmap;
	}

	public void Dispose()
	{
		bitmap?.Dispose();
		bitmap = null;
		current = null;
	}
}
