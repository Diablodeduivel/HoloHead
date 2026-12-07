using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace HoloHead;

public partial class MainWindow : Window
{
	// ---- Win32 ----
	private const int GWL_EXSTYLE = -20;
	private const int WS_EX_TRANSPARENT = 0x00000020; // clicks fall through
	private const int WS_EX_TOOLWINDOW = 0x00000080;  // no alt-tab entry
	private const int WS_EX_NOACTIVATE = 0x08000000;  // never steals focus from the game
	private const int WM_HOTKEY = 0x0312;
	private const uint MOD_ALT = 0x1;
	private const uint MOD_CONTROL = 0x2;
	private const uint MOD_NOREPEAT = 0x4000;

	[DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
	[DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
	[DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
	[DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

	private const int HotkeyEdit = 1; // Ctrl+Alt+H
	private const int HotkeyQuit = 2; // Ctrl+Alt+Q
	private const int HotkeyTest = 3; // Ctrl+Alt+T

	private readonly Settings settings;
	private readonly AudioLevelMeter meter;
	private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
	private TrayIcon? tray;
	private SettingsWindow? settingsWindow;
	private string? appliedDevice;
	private IntPtr hwnd;
	private bool editMode;

	// used by the tray menu
	public Settings Config => settings;
	public bool IsEditMode => editMode;
	public bool IsTestMode => meter.TestMode;

	public MainWindow()
	{
		InitializeComponent();

		settings = Settings.Load();

		// optional: HoloHead.exe --device "CABLE Input"
		var args = Environment.GetCommandLineArgs();
		int di = Array.IndexOf(args, "--device");
		if (di >= 0 && di + 1 < args.Length)
		{
			settings.Device = args[di + 1];
		}

		Width = Height = settings.Size;
		WindowStartupLocation = WindowStartupLocation.Manual;
		if (!double.IsNaN(settings.Left) && !double.IsNaN(settings.Top))
		{
			Left = settings.Left;
			Top = settings.Top;
		}
		else
		{
			// bottom-centre of the primary screen as a first guess
			Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
			Top = SystemParameters.PrimaryScreenHeight - Height - 80;
		}

		appliedDevice = settings.Device;
		meter = new AudioLevelMeter(settings.Device);
		Head.Meter = meter;
		Head.ApplySettings(settings);
		meter.Sensitivity = settings.Sensitivity;

		Loaded += OnLoaded;
		Closed += OnClosed;
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		hwnd = new WindowInteropHelper(this).Handle;
		ApplyClickThrough(true);

		HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
		RegisterHotKey(hwnd, HotkeyEdit, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x48); // H
		RegisterHotKey(hwnd, HotkeyQuit, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x51); // Q
		RegisterHotKey(hwnd, HotkeyTest, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x54); // T

		meter.Start();

		tray = new TrayIcon(this);
		statusTimer.Tick += (_, _) => UpdateTray();
		statusTimer.Start();
		UpdateTray();
	}

	private void OnClosed(object? sender, EventArgs e)
	{
		statusTimer.Stop();
		UnregisterHotKey(hwnd, HotkeyEdit);
		UnregisterHotKey(hwnd, HotkeyQuit);
		UnregisterHotKey(hwnd, HotkeyTest);
		tray?.Dispose();
		meter.Dispose();
	}

	private void UpdateTray()
	{
		if (tray == null)
		{
			return;
		}

		bool active = meter.TestMode || meter.Level > 0.06f;
		var state = !settings.Enabled ? TrayState.Off : (active ? TrayState.Active : TrayState.Idle);
		tray.SetState(state, "HoloHead - " + meter.Status);
	}

	private IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
	{
		if (msg == WM_HOTKEY)
		{
			handled = true;
			switch (wParam.ToInt32())
			{
				case HotkeyEdit:
					ToggleEdit();
					break;
				case HotkeyQuit:
					ExitApp();
					break;
				case HotkeyTest:
					ToggleTest();
					break;
			}
		}
		return IntPtr.Zero;
	}

	private void ApplyClickThrough(bool on)
	{
		int style = GetWindowLong(hwnd, GWL_EXSTYLE);
		style |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
		if (on)
		{
			style |= WS_EX_TRANSPARENT;
		}
		else
		{
			style &= ~WS_EX_TRANSPARENT;
		}
		SetWindowLong(hwnd, GWL_EXSTYLE, style);
	}

	// ---- actions (hotkeys + tray menu) ----

	// Edit mode: window becomes clickable. Drag = move, mouse wheel = resize.
	public void ToggleEdit()
	{
		editMode = !editMode;
		ApplyClickThrough(!editMode);
		EditBorder.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
		Head.ForceVisible = editMode;
		if (!editMode)
		{
			SaveSettings();
		}
	}

	public void ToggleTest()
	{
		meter.TestMode = !meter.TestMode;
	}

	public void ToggleEnabled()
	{
		settings.Enabled = !settings.Enabled;
		SettingsChanged();
	}

	public void OpenSettings()
	{
		if (settingsWindow != null)
		{
			settingsWindow.Activate();
			return;
		}

		settingsWindow = new SettingsWindow(settings, SettingsChanged);
		settingsWindow.Closed += (_, _) => settingsWindow = null;
		settingsWindow.Show();
		settingsWindow.Activate();
	}

	public void ExitApp()
	{
		SaveSettings();
		tray?.Dispose();
		Application.Current.Shutdown();
	}

	// called by the settings window after every change
	private void SettingsChanged()
	{
		Head.ApplySettings(settings);
		meter.Sensitivity = settings.Sensitivity;

		if (settings.Device != appliedDevice)
		{
			appliedDevice = settings.Device;
			meter.Restart(settings.Device);
		}

		SaveSettings();
		UpdateTray();
	}

	private void SaveSettings()
	{
		settings.Left = Left;
		settings.Top = Top;
		settings.Size = Width;
		settings.Save();
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonDown(e);
		if (editMode)
		{
			DragMove();
		}
	}

	protected override void OnMouseWheel(MouseWheelEventArgs e)
	{
		base.OnMouseWheel(e);
		if (editMode)
		{
			double s = Math.Clamp(Width + e.Delta / 120.0 * 16.0, 120.0, 1400.0);
			Width = Height = s;
		}
	}
}
