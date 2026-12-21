using System;
using System.Drawing;

namespace CookieRunVS2026;

public sealed class Projectile
{
	public float X;

	public float Y;

	public float PreviousX;

	public float PreviousY;

	public readonly AttackType Type;

	public readonly int W;

	public readonly int H;

	public readonly float Damage;

	public readonly bool BurnOnHit;

	public bool IsFocusedMeteor;

	public bool IsTrainingTrace;

	public bool IsBone;

	public bool BoneBlue;

	public bool NecroBullet;

	public bool NecroBackfire;

	public int BoneRebounds;

	public int NecroOwnerId;

	public float FocusX;

	public float FocusY;

	public float MeteorAge;

	private float vx;

	private float vy;

	public bool IsParried { get; private set; }

	public bool IsMeteorUpward { get; private set; }

	public float VelocityX => vx;

	public float VelocityY => vy;

	public RectangleF Rect => new RectangleF(X, Y, W, H);

	public void ReboundBone(float tx, float ty)
	{
		IsParried = false;
		BoneRebounds++;
		float num = tx - X;
		float num2 = ty - Y;
		float num3 = Math.Max(1f, MathF.Sqrt(num * num + num2 * num2));
		vx = num / num3 * 14f;
		vy = num2 / num3 * 14f;
		PreviousX = X;
		PreviousY = Y;
	}

	public Projectile(float x, float y, AttackType type, int size = 34, float velocityX = -9f, float velocityY = 0f, float damage = 250f, bool burnOnHit = false)
	{
		PreviousX = (X = x);
		PreviousY = (Y = y);
		Type = type;
		W = size;
		H = size;
		vx = velocityX;
		vy = velocityY;
		Damage = damage;
		BurnOnHit = burnOnHit;
	}

	public void ReflectMeteorUp()
	{
		IsParried = true;
		IsMeteorUpward = true;
		vx = 0f;
		vy = -28f;
	}

	public void ReflectToBoss()
	{
		IsParried = true;
		vx = 0f;
		vy = 0f;
	}

	public void Update(float worldSpeed, int round, float bossX, float bossY, float projectileSpeedMultiplier = 1f, float step = 1f)
	{
		PreviousX = X;
		PreviousY = Y;
		if (IsMeteorUpward)
		{
			X += vx * step;
			Y += vy * step;
		}
		else if (IsParried)
		{
			float num = bossX + 77.5f;
			float num2 = bossY + 77.5f;
			float num3 = X + (float)W / 2f;
			float num4 = Y + (float)H / 2f;
			float num5 = num - num3;
			float num6 = num2 - num4;
			float num7 = MathF.Max(1f, MathF.Sqrt(num5 * num5 + num6 * num6));
			float num8 = 17f * step;
			X += num5 / num7 * num8;
			Y += num6 / num7 * num8;
		}
		else if (Type == AttackType.StoneChunk || Type == AttackType.Fireball || Type == AttackType.BlackBall || Type == AttackType.PurgaeSkill2Ball || Type == AttackType.MelodyNote || Type == AttackType.MelodyCluster)
		{
			X += vx * projectileSpeedMultiplier * step;
			Y += vy * projectileSpeedMultiplier * step;
			X -= MathF.Max(0f, worldSpeed - 9f * step) * 0.12f * projectileSpeedMultiplier;
			if (Type == AttackType.MelodyNote && !IsParried)
			{
				Y += MathF.Sin((X + Y) * 0.035f) * 0.8f * step;
			}
		}
		else if (Type == AttackType.Meteor)
		{
			MeteorAge += step;
			if (IsFocusedMeteor)
			{
				float num9 = FocusX - (X + (float)W * 0.5f);
				float num10 = FocusY - (Y + (float)H * 0.5f);
				float num11 = Math.Max(1f, MathF.Sqrt(num9 * num9 + num10 * num10));
				float num12 = Math.Min(35f, MathF.Sqrt(vx * vx + vy * vy) + 0.65f * step);
				vx = num9 / num11 * num12;
				vy = num10 / num11 * num12;
				X += vx * step;
				Y += vy * step;
			}
			else
			{
				X += vx * step;
				Y += vy * step;
				vy = MathF.Min(15f, vy + 0.06f * step);
				X -= worldSpeed * 0.35f;
			}
		}
		else
		{
			X -= worldSpeed * projectileSpeedMultiplier;
			Y += 5.5f * step * projectileSpeedMultiplier;
		}
	}

	public void Draw(Graphics g, float frame)
	{
		if (Type == AttackType.Meteor)
		{
			using (SolidBrush brush = new SolidBrush(Color.FromArgb(75, 255, 120, 30)))
			{
				g.FillEllipse(brush, X - 12f, Y - 8f, W + 24, H + 20);
				using SolidBrush brush2 = new SolidBrush(IsParried ? Color.FromArgb(250, 255, 225, 95) : Color.FromArgb(205, 115, 62));
				g.FillEllipse(brush2, Rect);
				using Pen pen = new Pen(IsParried ? Color.White : Color.OrangeRed, 3f);
				g.DrawEllipse(pen, Rect);
				using Pen pen2 = new Pen(Color.FromArgb(180, 255, 190, 80), 5f);
				g.DrawLine(pen2, X + (float)W * 0.75f, Y + (float)H * 0.2f, X + (float)W * 0.95f, Y - 22f);
				return;
			}
		}
		if (Type == AttackType.MelodyNote)
		{
			using (SolidBrush brush3 = new SolidBrush(IsParried ? Color.FromArgb(90, 255, 245, 120) : Color.FromArgb(70, 255, 150, 230)))
			{
				g.FillEllipse(brush3, X - 12f, Y - 12f, W + 24, H + 24);
				using Font font = new Font("Segoe UI Symbol", IsParried ? 42 : 36, FontStyle.Bold);
				g.DrawString(IsParried ? "♫" : "♪", font, IsParried ? Brushes.Yellow : Brushes.White, X - 2f, Y - 8f);
				return;
			}
		}
		if (Type == AttackType.MelodyCluster)
		{
			using (SolidBrush brush4 = new SolidBrush(IsParried ? Color.FromArgb(85, 255, 255, 110) : Color.FromArgb(70, 255, 110, 205)))
			{
				g.FillEllipse(brush4, X - 16f, Y - 16f, W + 32, H + 32);
				using Font font2 = new Font("Segoe UI Symbol", IsParried ? 54 : 50, FontStyle.Bold);
				Brush brush5 = (IsParried ? Brushes.Yellow : Brushes.White);
				g.DrawString("♪", font2, brush5, X + 2f, Y + 8f);
				g.DrawString("♫", font2, brush5, X + 28f, Y - 2f);
				g.DrawString("♪", font2, brush5, X + 48f, Y + 17f);
				using Pen pen3 = new Pen(IsParried ? Color.Yellow : Color.HotPink, 3f);
				g.DrawEllipse(pen3, X - 6f, Y - 4f, W + 12, H + 8);
				return;
			}
		}
		if (Type == AttackType.PurgaeSkill2Ball)
		{
			Color color = (BurnOnHit ? Color.FromArgb(100, 255, 55, 55) : Color.FromArgb(85, 80, 255, 120));
			Color color2 = (BurnOnHit ? Color.FromArgb(235, 220, 35, 40) : Color.FromArgb(225, 45, 200, 85));
			Color color3;
			if (IsParried)
			{
				color3 = Color.White;
			}
			else
			{
				color3 = (BurnOnHit ? Color.OrangeRed : Color.LimeGreen);
			}
			using SolidBrush brush6 = new SolidBrush(color);
			g.FillEllipse(brush6, X - 10f, Y - 10f, W + 20, H + 20);
			using SolidBrush brush7 = new SolidBrush(color2);
			g.FillEllipse(brush7, Rect);
			using Pen pen4 = new Pen(color3, IsParried ? 3 : 2);
			g.DrawEllipse(pen4, Rect);
			return;
		}
		if (Type == AttackType.BlackBall)
		{
			using (SolidBrush brush8 = new SolidBrush(IsParried ? Color.FromArgb(80, 80, 255, 255) : Color.FromArgb(45, 120, 120, 255)))
			{
				g.FillEllipse(brush8, X - 8f, Y - 8f, W + 16, H + 16);
				using SolidBrush brush9 = new SolidBrush(IsParried ? Color.FromArgb(35, 215, 235) : Color.FromArgb(20, 20, 25));
				g.FillEllipse(brush9, Rect);
				using Pen pen5 = new Pen(IsParried ? Color.White : Color.DimGray, IsParried ? 3 : 2);
				g.DrawEllipse(pen5, Rect);
				return;
			}
		}
		using SolidBrush brush10 = new SolidBrush(IsParried ? Color.FromArgb(255, 235, 80) : Color.Gold);
		g.FillRectangle(brush10, Rect);
		using Pen pen6 = new Pen(IsParried ? Color.White : Color.Red, 2f);
		g.DrawRectangle(pen6, X, Y, W, H);
		float num = 1f + MathF.Sin(frame * 0.2f) * 0.08f;
		using Pen pen7 = new Pen(IsParried ? Color.White : Color.FromArgb(220, 255, 240, 90), 2f);
		float num2 = (float)W * (1f - num) * 0.25f;
		g.DrawRectangle(pen7, X + num2, Y + num2, (float)W - num2 * 2f, (float)H - num2 * 2f);
	}
}
