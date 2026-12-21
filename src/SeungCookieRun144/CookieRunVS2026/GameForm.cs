using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;

namespace CookieRunVS2026;

public sealed class GameForm : Form
{
	private const int BaseWidth = 1000;

	private const int BaseHeight = 600;

	private const int Fps = 60;

	private readonly Timer timer = new Timer
	{
		Interval = 10
	};

	private readonly Stopwatch stopwatch = Stopwatch.StartNew();

	private double lastTickSeconds;

	private int preciseTimerTicks;

	private readonly GamePanel game = new GamePanel();

	private readonly Button cookieButton1 = new Button();

	public GameForm()
	{
		Text = "승쿠런 1.44 버전 · 김스프를 구해라";
		ClientSize = new Size(1000, 600);
		MinimumSize = new Size(900, 540);
		FormBorderStyle = FormBorderStyle.None;
		KeyPreview = true;
		StartPosition = FormStartPosition.CenterScreen;
		game.Dock = DockStyle.Fill;
		Controls.Add(game);
		SetupCookieButton(cookieButton1, "\ud83c\udf6a 1번 쿠키 선택", 0);
		Controls.Add(cookieButton1);
		cookieButton1.Visible = false;
		cookieButton1.BringToFront();
		// Korean IME: in 한글 mode Windows reports letter keys as ProcessKey(229) on key down but as
		// the real key on key up, which left phantom keys "held" and ignored Q/W/E/S/A/D presses.
		// The game screen never needs text input, so the IME is switched off there; the run-name
		// box re-enables it so names can still be typed in Hangul.
		ImeMode = ImeMode.Disable;
		game.ImeMode = ImeMode.Disable;
		KeyDown += (object? _, KeyEventArgs e) =>
		{
			if (!game.EnteringRunName)
			{
				if (e.KeyCode == Keys.ProcessKey)
				{
					Keys real = RealKey(game.IsHandleCreated ? game.Handle : Handle);
					if (real != Keys.None)
					{
						KeyEventArgs translated = new KeyEventArgs(real | e.Modifiers);
						game.HandleKeyDown(translated);
						e.Handled = true;
						e.SuppressKeyPress = true;
						return;
					}
				}
				game.HandleKeyDown(e);
				e.Handled = true;
				e.SuppressKeyPress = true;
			}
		};
		KeyUp += (object? _, KeyEventArgs e) =>
		{
			if (!game.EnteringRunName)
			{
				if (e.KeyCode == Keys.ProcessKey)
				{
					Keys real = RealKey(game.IsHandleCreated ? game.Handle : Handle);
					if (real != Keys.None)
					{
						game.HandleKeyUp(new KeyEventArgs(real | e.Modifiers));
						e.Handled = true;
						return;
					}
				}
				game.HandleKeyUp(e);
				e.Handled = true;
			}
		};
		Shown += (object? _, EventArgs _) =>
		{
			game.Focus();
			game.LoadLeaderboard();
			if (Environment.GetCommandLineArgs().Contains("--hyeonseo-preview"))
			{
				Text = "QTE 강로디언 독백 무반주 테스트 · 현서 연습";
				game.StartHyeonseoPreview();
			}
			if (Environment.GetCommandLineArgs().Contains("--bones-preview"))
			{
				Text = "QTE 강로디언 독백 무반주 테스트 · 뼈다구 연습";
				game.StartBonesRemakePreview();
			}
		};
		Deactivate += (object? _, EventArgs _) =>
		{
			game.PauseForFocusLoss();
		};
		FormClosed += (object? _, FormClosedEventArgs _) =>
		{
			timer.Dispose();
		};
		Resize += (object? _, EventArgs _) =>
		{
			LayoutCookieButtons();
		};
		WindowState = FormWindowState.Maximized;
		lastTickSeconds = stopwatch.Elapsed.TotalSeconds;
		timer.Tick += (object? _, EventArgs _) =>
		{
			AdvanceFrame();
		};
		timer.Start();
	}

	[DllImport("imm32.dll")]
	private static extern uint ImmGetVirtualKey(nint window);

	private static Keys RealKey(nint window)
	{
		try
		{
			uint key = ImmGetVirtualKey(window);
			return (key == 0 || key == 229) ? Keys.None : (Keys)key;
		}
		catch
		{
			return Keys.None;
		}
	}

	/// <summary>One game frame: update the game and invalidate it (the original timer tick body).</summary>
	internal void AdvanceFrame()
	{
		double totalSeconds = stopwatch.Elapsed.TotalSeconds;
		float num = (float)Math.Max(0.0, totalSeconds - lastTickSeconds);
		float deltaSeconds = Math.Clamp(num, 0.004166667f, 0.05f);
		lastTickSeconds = totalSeconds;
		preciseTimerTicks = ((num < 0.012f) ? (preciseTimerTicks + 1) : 0);
		if (timer.Interval == 10 && preciseTimerTicks >= 3)
		{
			timer.Interval = 16;
		}
		else if (timer.Interval == 16 && num > 0.026f)
		{
			timer.Interval = 10;
		}
		game.AudioHeartbeat();
		game.AdvanceClearTimerFromHost(num);
		game.UpdateGame(deltaSeconds);
		if (WindowState != FormWindowState.Minimized)
		{
			game.Invalidate();
		}
	}

	internal Timer FrameTimer => timer;

	private void SetupCookieButton(Button button, string text, int cookieIndex)
	{
		button.Text = text;
		button.Font = new Font("Malgun Gothic", 15f, FontStyle.Bold);
		button.BackColor = Color.HotPink;
		button.ForeColor = Color.White;
		button.FlatStyle = FlatStyle.Flat;
		button.FlatAppearance.BorderSize = 2;
		button.Cursor = Cursors.Hand;
		button.TabStop = false;
		button.Click += (object? _, EventArgs _) =>
		{
			ChooseCookieFromForm(cookieIndex);
		};
		button.MouseDown += (object? _, MouseEventArgs e) =>
		{
			if (e.Button == MouseButtons.Left)
			{
				ChooseCookieFromForm(cookieIndex);
			}
		};
	}

	private void ChooseCookieFromForm(int cookieIndex)
	{
		game.SelectCookie(cookieIndex);
		cookieButton1.Visible = false;
		game.Focus();
		game.Invalidate();
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		if (game.HandleLeaderboardResetShortcut(keyData))
		{
			return true;
		}
		if (game.HandleRunNameCommand(keyData))
		{
			return true;
		}
		Keys keys = keyData & Keys.KeyCode;
		if (game.State == GameState.CookieSelect && (keys == Keys.D1 || keys == Keys.NumPad1))
		{
			ChooseCookieFromForm(0);
			return true;
		}
		return base.ProcessCmdKey(ref msg, keyData);
	}

	private void LayoutCookieButtons()
	{
		bool flag = false;
		cookieButton1.Visible = flag;
		if (flag)
		{
			float num = (float)ClientSize.Width / 1000f;
			float num2 = (float)ClientSize.Height / 600f;
			int width = Math.Max(180, (int)(260f * num));
			int num3 = Math.Max(46, (int)(54f * num2));
			int y = Math.Min(ClientSize.Height - num3 - 18, (int)(515f * num2));
			cookieButton1.Bounds = new Rectangle((int)(140f * num), y, width, num3);
			cookieButton1.BringToFront();
		}
	}
}
