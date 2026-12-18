using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace CookieRunVS2026;

/// <summary>
/// Fast replacement for GDI+ "DrawImage with a ColorMatrix" when the matrix only scales or offsets
/// channels (opacity fades, tints, silhouettes).
///
/// GDI+ implements ImageAttributes recolouring by converting the whole source rectangle to
/// non-premultiplied ARGB, running a 5x5 float matrix on every pixel and then drawing that
/// temporary (slow, non-premultiplied) image - on every call. Here the same per-pixel result is
/// produced with integer premultiplied arithmetic into a reusable PArgb scratch bitmap, which
/// GDI+ then draws through its fast premultiplied path with the same destination, source
/// rectangle, interpolation and wrap behaviour (an empty ImageAttributes keeps the edge handling).
/// </summary>
public sealed partial class GamePanel
{
	private readonly Dictionary<long, Bitmap> fastBlitScratch = new Dictionary<long, Bitmap>();

	private readonly ImageAttributes fastBlitPlain = new ImageAttributes();

	
	/// <summary>Draws like g.DrawImage(image, dest, sx, sy, sw, sh, Pixel, attributes-with-matrix).</summary>
	private void DrawImageMatrix(Graphics g, Image image, Rectangle dest, int sx, int sy, int sw, int sh, ColorMatrix matrix, ImageAttributes attributes)
	{
		if (!TryDrawImageMatrix(g, image, dest, sx, sy, sw, sh, matrix))
		{
			attributes.SetColorMatrix(matrix);
			g.DrawImage(image, dest, sx, sy, sw, sh, GraphicsUnit.Pixel, attributes);
		}
	}

	/// <summary>Opacity-only variant (identity colour, alpha scaled by <paramref name="alpha"/>).</summary>
	private void DrawImageOpacity(Graphics g, Image image, Rectangle dest, int sx, int sy, int sw, int sh, float alpha, ImageAttributes attributes, ColorMatrix matrix)
	{
		matrix.Matrix33 = alpha;
		DrawImageMatrix(g, image, dest, sx, sy, sw, sh, matrix, attributes);
	}

	private unsafe bool TryDrawImageMatrix(Graphics g, Image image, Rectangle dest, int sx, int sy, int sw, int sh, ColorMatrix m)
	{
		if (!(image is Bitmap bitmap))
		{
			return false;
		}
		PixelFormat format = bitmap.PixelFormat;
		if (format != PixelFormat.Format32bppPArgb && format != PixelFormat.Format32bppArgb)
		{
			return false;
		}
		if (sw <= 0 || sh <= 0 || sx < 0 || sy < 0 || sx + sw > bitmap.Width || sy + sh > bitmap.Height)
		{
			return false;
		}
		// Only diagonal channel scales plus colour offsets; nothing mixes channels.
		if (m.Matrix01 != 0f || m.Matrix02 != 0f || m.Matrix03 != 0f || m.Matrix10 != 0f || m.Matrix12 != 0f || m.Matrix13 != 0f
			|| m.Matrix20 != 0f || m.Matrix21 != 0f || m.Matrix23 != 0f || m.Matrix30 != 0f || m.Matrix31 != 0f || m.Matrix32 != 0f
			|| m.Matrix43 != 0f || m.Matrix04 != 0f || m.Matrix14 != 0f || m.Matrix24 != 0f || m.Matrix34 != 0f || m.Matrix44 != 1f)
		{
			return false;
		}
		float a = m.Matrix33;
		if (float.IsNaN(a))
		{
			return false;
		}
		if (a <= 0f)
		{
			return true;
		}
		if (a > 1f)
		{
			// Alpha amplification needs per-pixel clamping in unpremultiplied space; let GDI+ do it.
			return false;
		}
		float r = m.Matrix00;
		float gg = m.Matrix11;
		float b = m.Matrix22;
		if (r < 0f || gg < 0f || b < 0f || r > 1f || gg > 1f || b > 1f)
		{
			return false;
		}
		float tr = m.Matrix40;
		float tg = m.Matrix41;
		float tb = m.Matrix42;
		if (tr < 0f || tg < 0f || tb < 0f || tr + r > 1f || tg + gg > 1f || tb + b > 1f)
		{
			// Results could exceed 1 and need clamping per pixel; let GDI+ do it.
			return false;
		}
		if (a >= 1f && r == 1f && gg == 1f && b == 1f && tr == 0f && tg == 0f && tb == 0f && format == PixelFormat.Format32bppPArgb)
		{
			g.DrawImage(bitmap, dest, sx, sy, sw, sh, GraphicsUnit.Pixel, fastBlitPlain);
			return true;
		}
		// Premultiplied: out_c = C * (m_cc * a) + A * (t_c * a), out_a = A * a   (16.16 fixed point)
		int wa = (int)MathF.Round(a * 65536f);
		int wr = (int)MathF.Round(r * a * 65536f);
		int wg = (int)MathF.Round(gg * a * 65536f);
		int wb = (int)MathF.Round(b * a * 65536f);
		int or = (int)MathF.Round(tr * a * 65536f);
		int og = (int)MathF.Round(tg * a * 65536f);
		int ob = (int)MathF.Round(tb * a * 65536f);
		Bitmap scratch = FastBlitScratch(sw, sh);
		BitmapData src = bitmap.LockBits(new Rectangle(sx, sy, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			BitmapData dst = scratch.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
			try
			{
				byte* sp = (byte*)src.Scan0;
				byte* dp = (byte*)dst.Scan0;
				int ss = src.Stride;
				int ds = dst.Stride;
				if ((long)sw * sh >= 160000)
				{
					Parallel.For(0, sh, (int y) => BlitRow((uint*)(sp + (long)y * ss), (uint*)(dp + (long)y * ds), sw, wa, wr, wg, wb, or, og, ob));
				}
				else
				{
					for (int y = 0; y < sh; y++)
					{
						BlitRow((uint*)(sp + (long)y * ss), (uint*)(dp + (long)y * ds), sw, wa, wr, wg, wb, or, og, ob);
					}
				}
			}
			finally
			{
				scratch.UnlockBits(dst);
			}
		}
		finally
		{
			bitmap.UnlockBits(src);
		}
		g.DrawImage(scratch, dest, 0, 0, sw, sh, GraphicsUnit.Pixel, fastBlitPlain);
		return true;
	}

	private static unsafe void BlitRow(uint* s, uint* d, int width, int wa, int wr, int wg, int wb, int or, int og, int ob)
	{
		for (int x = 0; x < width; x++)
		{
			uint p = s[x];
			if (p == 0)
			{
				d[x] = 0;
				continue;
			}
			int alpha = (int)(p >> 24);
			int outA = (alpha * wa + 32768) >> 16;
			int outR = Math.Min(outA, ((int)((p >> 16) & 0xFF) * wr + alpha * or + 32768) >> 16);
			int outG = Math.Min(outA, ((int)((p >> 8) & 0xFF) * wg + alpha * og + 32768) >> 16);
			int outB = Math.Min(outA, ((int)(p & 0xFF) * wb + alpha * ob + 32768) >> 16);
			d[x] = (uint)((outA << 24) | (outR << 16) | (outG << 8) | outB);
		}
	}

	private Bitmap FastBlitScratch(int width, int height)
	{
		long key = ((long)width << 32) | (uint)height;
		if (fastBlitScratch.TryGetValue(key, out Bitmap? scratch))
		{
			return scratch;
		}
		if (fastBlitScratch.Count >= 48)
		{
			foreach (Bitmap item in fastBlitScratch.Values)
			{
				item.Dispose();
			}
			fastBlitScratch.Clear();
		}
		scratch = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
		fastBlitScratch[key] = scratch;
		return scratch;
	}

	private readonly Dictionary<(Image Source, int Key), Bitmap> recolorCache = new Dictionary<(Image, int), Bitmap>();

	/// <summary>
	/// For a constant colour matrix applied to an image that does not change, GDI+ would redo the
	/// whole-image recolour on every frame. Do it once (with GDI+ itself, 1:1, so the pixels are the
	/// ones GDI+ would have produced) and afterwards draw the stored result.
	/// </summary>
	private Bitmap? RecoloredOnce(Image source, int key, Func<ColorMatrix> matrix)
	{
		if (recolorCache.TryGetValue((source, key), out Bitmap? cached))
		{
			return cached;
		}
		if (source.Width <= 0 || source.Height <= 0)
		{
			return null;
		}
		if (recolorCache.Count >= 96)
		{
			foreach (Bitmap item in recolorCache.Values)
			{
				item.Dispose();
			}
			recolorCache.Clear();
		}
		Bitmap bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			using ImageAttributes attributes = new ImageAttributes();
			attributes.SetColorMatrix(matrix());
			graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
			graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
			graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
			graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
		}
		recolorCache[(source, key)] = bitmap;
		return bitmap;
	}

	private void DisposeFastBlit()
	{
		foreach (Bitmap item in recolorCache.Values)
		{
			item.Dispose();
		}
		recolorCache.Clear();
		foreach (Bitmap item in fastBlitScratch.Values)
		{
			item.Dispose();
		}
		fastBlitScratch.Clear();
		fastBlitPlain.Dispose();
	}

	private const int SparseBandHeight = 16;

	/// <summary>Per 16-row band: first and last+1 column holding any non-transparent pixel.</summary>
	private static unsafe (int Left, int Right)[] MeasureOpaqueBands(Bitmap bitmap)
	{
		int width = bitmap.Width;
		int height = bitmap.Height;
		int bands = (height + SparseBandHeight - 1) / SparseBandHeight;
		(int, int)[] result = new (int, int)[bands];
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			byte* scan = (byte*)data.Scan0;
			int stride = data.Stride;
			Parallel.For(0, bands, (int band) =>
			{
				int left = width;
				int right = 0;
				int end = Math.Min(height, (band + 1) * SparseBandHeight);
				for (int y = band * SparseBandHeight; y < end; y++)
				{
					uint* row = (uint*)(scan + (long)y * stride);
					int x = 0;
					while (x < left && row[x] == 0)
					{
						x++;
					}
					if (x == width)
					{
						continue;
					}
					left = Math.Min(left, x);
					int r = width;
					while (r > right && row[r - 1] == 0)
					{
						r--;
					}
					right = Math.Max(right, r);
				}
				result[band] = (left < right) ? (left, right) : (0, 0);
			});
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
		return result;
	}

	/// <summary>
	/// Same result as DrawCachedLayer for a mostly transparent full-screen layer, but only the
	/// bands that actually contain pixels are blended.
	/// </summary>
	private static void DrawSparseLayer(Graphics g, Bitmap bitmap, RectangleF target, (int Left, int Right)[]? bands)
	{
		using System.Drawing.Drawing2D.Matrix matrix = g.Transform;
		float[] e = matrix.Elements;
		if (bands == null || Math.Abs(e[1]) >= 0.001f || Math.Abs(e[2]) >= 0.001f || Math.Abs(target.Width * e[0] - (float)bitmap.Width) >= 1.1f || Math.Abs(target.Height * e[3] - (float)bitmap.Height) >= 1.1f)
		{
			DrawCachedLayer(g, bitmap, target);
			return;
		}
		int ox = (int)MathF.Round(target.X * e[0] + e[4]);
		int oy = (int)MathF.Round(target.Y * e[3] + e[5]);
		System.Drawing.Drawing2D.GraphicsState state = g.Save();
		g.ResetTransform();
		int height = bitmap.Height;
		int band = 0;
		while (band < bands.Length)
		{
			(int left, int right) = bands[band];
			if (left >= right)
			{
				band++;
				continue;
			}
			// Merge following bands with a similar horizontal extent into one draw call.
			int last = band;
			while (last + 1 < bands.Length && bands[last + 1].Left < bands[last + 1].Right
				&& Math.Abs(bands[last + 1].Left - left) < 64 && Math.Abs(bands[last + 1].Right - right) < 64)
			{
				last++;
				left = Math.Min(left, bands[last].Left);
				right = Math.Max(right, bands[last].Right);
			}
			int top = band * SparseBandHeight;
			int bottom = Math.Min(height, (last + 1) * SparseBandHeight);
			Rectangle source = new Rectangle(left, top, right - left, bottom - top);
			g.DrawImage(bitmap, new Rectangle(ox + left, oy + top, source.Width, source.Height), source, GraphicsUnit.Pixel);
			band = last + 1;
		}
		g.Restore(state);
	}
}
