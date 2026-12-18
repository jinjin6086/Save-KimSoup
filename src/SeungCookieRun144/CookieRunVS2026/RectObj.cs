using System.Drawing;

namespace CookieRunVS2026;

public sealed class RectObj
{
	public float X;

	public readonly float Y;

	public readonly int W;

	public readonly int H;

	public readonly ObstacleKind Kind;

	public RectangleF Rect => new RectangleF(X, Y, W, H);

	public RectObj(float x, float y, int w, int h, ObstacleKind kind = ObstacleKind.Ground)
	{
		X = x;
		Y = y;
		W = w;
		H = h;
		Kind = kind;
	}
}
