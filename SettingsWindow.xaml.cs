using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace HoloHead;

public partial class SettingsWindow : Window
{
	private const string DefaultDevice = "(default - all system audio)";

	private static readonly (string Name, string Wire, string Accent)[] Presets =
	{
		("Blue hologram", "#33B5FF", "#E6FAFF"),
		("Cyan",          "#00E5FF", "#FFFFFF"),
		("Amber",         "#FF9A1F", "#FFE2A8"),
		("Green",         "#2CFF7A", "#D8FFE6"),
		("Red",           "#FF3B3B", "#FFD0D0"),
		("Violet",        "#B57CFF", "#EBDDFF"),
	};

	private readonly Settings s;
	private readonly Action changed;
	private bool loading = true; // true while filling the controls, so events are ignored

	public SettingsWindow(Settings settings, Action onChanged)
	{
		InitializeComponent();
		s = settings;
		changed = onChanged;

		PresetBox.ItemsSource = Presets.Select(p => p.Name).ToList();
		MeshBox.ItemsSource = new[] { "Low (fastest)", "Medium", "High (densest)" };
		LineBox.ItemsSource = new[] { "Contour lines (soft)", "Grid (wireframe)" };
		RigBox.ItemsSource = new[] { "FaceNinja head (Head.rig)", "FBX head (HeadFbx.rig)" };

		DeviceBox.Items.Add(DefaultDevice);
		foreach (var name in AudioLevelMeter.ListDevices())
		{
			DeviceBox.Items.Add(name);
		}

		LoadFromSettings();
		loading = false;
	}

	private void LoadFromSettings()
	{
		bool wasLoading = loading;
		loading = true;

		RefreshSwatches();
		OpacitySlider.Value = s.Opacity;
		GlowSlider.Value = s.Glow;
		MeshBox.SelectedIndex = Math.Clamp(s.MeshDetail, 0, 2);
		LineBox.SelectedIndex = Math.Clamp(s.LineStyle, 0, 1);
		RigBox.SelectedIndex = s.RigFile.Contains("Fbx", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
		EyeCheck.IsChecked = s.EyeGlow;
		EyeAlphaSlider.Value = s.EyeAlpha;
		TiltSlider.Value = s.TiltDegrees;
		NodSlider.Value = s.NodDegrees;

		EnabledCheck.IsChecked = s.Enabled;
		AlwaysCheck.IsChecked = s.AlwaysVisible;
		SwivelCheck.IsChecked = s.Swivel;
		BlinkCheck.IsChecked = s.Blink;
		FlickerCheck.IsChecked = s.Flicker;
		ScanCheck.IsChecked = s.ScanLine;
		BustCheck.IsChecked = s.ShowBust;
		BaseCheck.IsChecked = s.ShowBase;
		PanelCheck.IsChecked = s.ShowPanelLines;
		TalkNodCheck.IsChecked = s.TalkNod;
		RigCheck.IsChecked = s.UseRig;
		ModelCheck.IsChecked = s.UseModel;
		MouthCheck.IsChecked = s.ShowMouthPanel;
		LipCheck.IsChecked = s.LipShapes;

		SwivelDegSlider.Value = s.SwivelDegrees;
		FacingSlider.Value = s.FacingDegrees;
		JawSlider.Value = s.JawAmount;
		LipSlider.Value = s.LipAmount;
		SwivelSpeedSlider.Value = s.SwivelSpeed;
		SensSlider.Value = s.Sensitivity;

		if (string.IsNullOrWhiteSpace(s.Device))
		{
			DeviceBox.SelectedIndex = 0;
		}
		else
		{
			if (!DeviceBox.Items.Contains(s.Device))
			{
				DeviceBox.Items.Add(s.Device); // device from the command line / not currently active
			}
			DeviceBox.SelectedItem = s.Device;
		}

		PresetBox.SelectedIndex = -1;
		for (int i = 0; i < Presets.Length; i++)
		{
			if (string.Equals(Presets[i].Wire, s.Color, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(Presets[i].Accent, s.AccentColor, StringComparison.OrdinalIgnoreCase))
			{
				PresetBox.SelectedIndex = i;
			}
		}

		loading = wasLoading;
	}

	// read every control back into the settings and tell the main window
	private void Pull()
	{
		if (loading)
		{
			return;
		}

		s.Opacity = OpacitySlider.Value;
		s.Glow = GlowSlider.Value;
		s.MeshDetail = Math.Max(0, MeshBox.SelectedIndex);
		s.LineStyle = Math.Max(0, LineBox.SelectedIndex);
		if (RigBox.SelectedIndex >= 0)
		{
			s.RigFile = RigBox.SelectedIndex == 1 ? "HeadFbx.rig" : "Head.rig";
		}
		s.EyeGlow = EyeCheck.IsChecked == true;
		s.EyeAlpha = EyeAlphaSlider.Value;
		s.TiltDegrees = TiltSlider.Value;
		s.NodDegrees = NodSlider.Value;

		s.Enabled = EnabledCheck.IsChecked == true;
		s.AlwaysVisible = AlwaysCheck.IsChecked == true;
		s.Swivel = SwivelCheck.IsChecked == true;
		s.Blink = BlinkCheck.IsChecked == true;
		s.Flicker = FlickerCheck.IsChecked == true;
		s.ScanLine = ScanCheck.IsChecked == true;
		s.ShowBust = BustCheck.IsChecked == true;
		s.ShowBase = BaseCheck.IsChecked == true;
		s.ShowPanelLines = PanelCheck.IsChecked == true;
		s.TalkNod = TalkNodCheck.IsChecked == true;
		s.UseRig = RigCheck.IsChecked == true;
		s.UseModel = ModelCheck.IsChecked == true;
		s.ShowMouthPanel = MouthCheck.IsChecked == true;
		s.LipShapes = LipCheck.IsChecked == true;

		s.SwivelDegrees = SwivelDegSlider.Value;
		s.FacingDegrees = FacingSlider.Value;
		s.JawAmount = JawSlider.Value;
		s.LipAmount = LipSlider.Value;
		s.SwivelSpeed = SwivelSpeedSlider.Value;
		s.Sensitivity = SensSlider.Value;

		s.Device = DeviceBox.SelectedIndex <= 0 ? null : DeviceBox.SelectedItem as string;

		changed();
	}

	private void Check_Click(object sender, RoutedEventArgs e) => Pull();
	private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => Pull();
	private void Combo_Changed(object sender, SelectionChangedEventArgs e) => Pull();

	private void PresetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (loading || PresetBox.SelectedIndex < 0)
		{
			return;
		}

		var p = Presets[PresetBox.SelectedIndex];
		s.Color = p.Wire;
		s.AccentColor = p.Accent;
		RefreshSwatches();
		changed();
	}

	private void WireBtn_Click(object sender, RoutedEventArgs e)
	{
		if (PickColor(s.Color, out string hex))
		{
			s.Color = hex;
			RefreshSwatches();
			changed();
		}
	}

	private void AccentBtn_Click(object sender, RoutedEventArgs e)
	{
		if (PickColor(s.AccentColor, out string hex))
		{
			s.AccentColor = hex;
			RefreshSwatches();
			changed();
		}
	}

	private void EyeBtn_Click(object sender, RoutedEventArgs e)
	{
		if (PickColor(s.EyeColor, out string hex))
		{
			s.EyeColor = hex;
			RefreshSwatches();
			changed();
		}
	}

	private void ResetBtn_Click(object sender, RoutedEventArgs e)
	{
		s.ResetLook();
		LoadFromSettings();
		changed();
	}

	private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

	// ---- colour helpers ----

	private sealed class OwnerHandle : System.Windows.Forms.IWin32Window
	{
		public IntPtr Handle { get; }
		public OwnerHandle(IntPtr handle) => Handle = handle;
	}

	private bool PickColor(string current, out string hex)
	{
		hex = current;
		using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
		try
		{
			var c = (Color)ColorConverter.ConvertFromString(current);
			dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
		}
		catch
		{
			// keep the dialog's default colour
		}

		var owner = new OwnerHandle(new WindowInteropHelper(this).Handle);
		if (dlg.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK)
		{
			return false;
		}

		hex = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
		return true;
	}

	private void RefreshSwatches()
	{
		Paint(WireBtn, s.Color);
		Paint(AccentBtn, s.AccentColor);
		Paint(EyeBtn, s.EyeColor);
	}

	private static void Paint(Button button, string hex)
	{
		try
		{
			var c = (Color)ColorConverter.ConvertFromString(hex);
			button.Background = new SolidColorBrush(c);
			double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
			button.Foreground = lum > 140 ? Brushes.Black : Brushes.White;
		}
		catch
		{
			// ignore bad colour text
		}
	}
}
