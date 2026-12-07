using System.Runtime.InteropServices;
using Draw = System.Drawing;
using Forms = System.Windows.Forms;

namespace HoloHead;

public enum TrayState
{
	Off,     // hologram disabled
	Idle,    // running, nothing is talking
	Active,  // audio detected, hologram is talking
}

// System tray icon: shows whether HoloHead is running / talking and has the menu.
public sealed class TrayIcon : IDisposable
{
	[DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

	private readonly Forms.NotifyIcon notify;
	private readonly Draw.Icon iconOff;
	private readonly Draw.Icon iconIdle;
	private readonly Draw.Icon iconActive;
	private TrayState state = (TrayState)(-1);
	private string lastTip = "";
	private bool disposed;

	public TrayIcon(MainWindow owner)
	{
		iconOff = MakeIcon(Draw.Color.FromArgb(125, 125, 125));
		iconIdle = MakeIcon(Draw.Color.FromArgb(60, 150, 205));
		iconActive = MakeIcon(Draw.Color.FromArgb(0, 229, 255));

		var showItem = new Forms.ToolStripMenuItem("Show hologram");
		showItem.Click += (_, _) => owner.ToggleEnabled();

		var editItem = new Forms.ToolStripMenuItem("Move / resize   (Ctrl+Alt+H)");
		editItem.Click += (_, _) => owner.ToggleEdit();

		var testItem = new Forms.ToolStripMenuItem("Test speech   (Ctrl+Alt+T)");
		testItem.Click += (_, _) => owner.ToggleTest();

		var settingsItem = new Forms.ToolStripMenuItem("Settings...");
		settingsItem.Click += (_, _) => owner.OpenSettings();

		var exitItem = new Forms.ToolStripMenuItem("Exit");
		exitItem.Click += (_, _) => owner.ExitApp();

		var menu = new Forms.ContextMenuStrip();
		menu.Items.Add(showItem);
		menu.Items.Add(editItem);
		menu.Items.Add(testItem);
		menu.Items.Add(new Forms.ToolStripSeparator());
		menu.Items.Add(settingsItem);
		menu.Items.Add(new Forms.ToolStripSeparator());
		menu.Items.Add(exitItem);

		// tick marks reflect the current state each time the menu opens
		menu.Opening += (_, _) =>
		{
			showItem.Checked = owner.Config.Enabled;
			editItem.Checked = owner.IsEditMode;
			testItem.Checked = owner.IsTestMode;
		};

		notify = new Forms.NotifyIcon
		{
			Icon = iconIdle,
			Visible = true,
			ContextMenuStrip = menu,
			Text = "HoloHead",
		};
		notify.DoubleClick += (_, _) => owner.OpenSettings();
	}

	public void SetState(TrayState newState, string tooltip)
	{
		if (disposed)
		{
			return;
		}

		if (newState != state)
		{
			state = newState;
			notify.Icon = newState switch
			{
				TrayState.Off => iconOff,
				TrayState.Active => iconActive,
				_ => iconIdle,
			};
		}

		// NotifyIcon.Text is limited to 63 characters
		string tip = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
		if (tip != lastTip)
		{
			lastTip = tip;
			notify.Text = tip;
		}
	}

	// Little head-and-shoulders pictogram, drawn at runtime so no .ico file is needed
	private static Draw.Icon MakeIcon(Draw.Color color)
	{
		using var bmp = new Draw.Bitmap(32, 32);
		using (var g = Draw.Graphics.FromImage(bmp))
		{
			g.SmoothingMode = Draw.Drawing2D.SmoothingMode.AntiAlias;
			g.Clear(Draw.Color.Transparent);
			using var pen = new Draw.Pen(color, 2f);

			g.DrawEllipse(pen, 10, 2, 12, 15);   // head
			g.DrawLine(pen, 16, 2, 16, 17);       // centre line
			g.DrawLine(pen, 10, 9, 22, 9);        // brow line
			g.DrawArc(pen, 3, 19, 26, 20, 195, 150); // shoulders
		}

		IntPtr handle = bmp.GetHicon();
		var icon = (Draw.Icon)Draw.Icon.FromHandle(handle).Clone();
		DestroyIcon(handle);
		return icon;
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;

		notify.Visible = false;
		notify.Dispose();
		iconOff.Dispose();
		iconIdle.Dispose();
		iconActive.Dispose();
	}
}
