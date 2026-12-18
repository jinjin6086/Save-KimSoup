using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace CookieRunVS2026;

public static class GraphicsExtensions
{
	public static void FillRoundRectangle(this Graphics g, Brush brush, Rectangle rect, int rx, int ry)
	{
		using GraphicsPath path = Rounded(rect, rx, ry);
		g.FillPath(brush, path);
	}

	public static void FillRoundRectangle(this Graphics g, Brush brush, RectangleF rect, float rx, float ry)
	{
		using GraphicsPath path = Rounded(rect, rx, ry);
		g.FillPath(brush, path);
	}

	public static void DrawRoundRectangle(this Graphics g, Pen pen, Rectangle rect, int rx, int ry)
	{
		using GraphicsPath path = Rounded(rect, rx, ry);
		g.DrawPath(pen, path);
	}

	public static void DrawRoundRectangle(this Graphics g, Pen pen, RectangleF rect, float rx, float ry)
	{
		using GraphicsPath path = Rounded(rect, rx, ry);
		g.DrawPath(pen, path);
	}

	private static GraphicsPath Rounded(Rectangle rect, int rx, int ry)
	{
		return Rounded(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), rx, ry);
	}

	private static GraphicsPath Rounded(RectangleF rect, float rx, float ry)
	{
		float val = Math.Max(1f, rect.Width);
		float val2 = Math.Max(1f, rect.Height);
		float num = Math.Min(rx * 2f, val);
		float num2 = Math.Min(ry * 2f, val2);
		GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddArc(rect.X, rect.Y, num, num2, 180f, 90f);
		graphicsPath.AddArc(rect.Right - num, rect.Y, num, num2, 270f, 90f);
		graphicsPath.AddArc(rect.Right - num, rect.Bottom - num2, num, num2, 0f, 90f);
		graphicsPath.AddArc(rect.X, rect.Bottom - num2, num, num2, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}
}
