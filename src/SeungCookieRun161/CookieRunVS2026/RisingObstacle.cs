using System.Drawing;

namespace CookieRunVS2026;

public sealed class RisingObstacle
{
	private const float GroundYForObstacle = 500f;

	public float X;

	public readonly int W;

	public readonly int H;

	private readonly float y;

	public bool HasHitPlayer { get; set; }

	public bool IsActive
	{
		get
		{
			if (y + (float)H > 0f)
			{
				return y < 501f;
			}
			return false;
		}
	}

	public bool IsFinished => X + (float)W < -100f;

	public float Y => y;

	public RectangleF Rect => new RectangleF(X, y, W, H);

	public RisingObstacle(float x, int width, int height)
	{
		X = x;
		W = width;
		H = height;
		y = 500f - (float)H;
	}

	public void Update(float step, float worldSpeed)
	{
		X -= worldSpeed;
	}

	public void Draw(Graphics g, Image? enemy2)
	{
		if (enemy2 != null)
		{
			Rectangle rect = new Rectangle((int)X, (int)Y, W, H);
			g.DrawImage(enemy2, rect);
			return;
		}
		using SolidBrush brush = new SolidBrush(Color.FromArgb(185, 78, 205));
		g.FillRectangle(brush, Rect);
		using Pen pen = new Pen(Color.White, 2f);
		g.DrawRectangle(pen, X, Y, W, H);
	}
}
