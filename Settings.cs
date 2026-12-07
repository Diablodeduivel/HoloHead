using System.Text.Json;

namespace HoloHead;

// Saved to %AppData%\HoloHead\settings.json (also editable by hand while the app is closed)
public sealed class Settings
{
	// window
	public double Left { get; set; } = double.NaN;
	public double Top { get; set; } = double.NaN;
	public double Size { get; set; } = 360;

	// look
	public string Color { get; set; } = "#33B5FF";        // wireframe colour
	public string AccentColor { get; set; } = "#E6FAFF";  // glowing lines: eyes, mouth, cheeks, chest
	public double Opacity { get; set; } = 0.9;            // 0.2 .. 1
	public double Glow { get; set; } = 1.0;               // 0 .. 2
	public int MeshDetail { get; set; } = 1;              // 0 low, 1 medium, 2 high
	public bool LipShapes { get; set; } = true;           // lips round / spread with the sound (OBJ head)
	public double LipAmount { get; set; } = 1.0;          // strength of the lip shapes, 0 .. 1.5
	public double JawAmount { get; set; } = 0.3;          // 0 = jaw does not move, 1 = full drop (OBJ head)
	public double BarHeight { get; set; } = 0.05;         // how tall the voice bars of the mouth panel get
	public bool ShowMouthPanel { get; set; } = true;      // glowing android mouth panel (OBJ head only)
	public bool UseRig { get; set; } = true;              // use the rigged head Head.rig (blendshape mouth); falls back to Head.obj if it is missing
	public string RigFile { get; set; } = "Head.rig";     // Head.rig (FaceNinja) or HeadFbx.rig, next to the exe, or a full path
	public bool EyeGlow { get; set; } = true;             // glowing closed eyes on the rigged head
	public double EyeAlpha { get; set; } = 0.6;           // 0.1 .. 1, see-through amount of the glowing eyes
	public bool TalkNod { get; set; } = true;             // head nods a little with the loudness while talking (off = only mouth and jaw move)
	public double TiltDegrees { get; set; } = 0;          // sideways head tilt, -30 .. 30
	public double NodDegrees { get; set; } = 0;           // fixed up/down nod, -25 .. 25
	public string EyeColor { get; set; } = "#7CFFEA";     // colour of the glowing eyes
	public bool UseModel { get; set; } = true;            // use Head.obj (falls back to the built-in head if it is missing)
	public string ModelFile { get; set; } = "Head.obj";   // next to the exe, or a full path
	public int LineStyle { get; set; } = 0;               // 0 contour lines (rings only), 1 grid
	public bool ShowPanelLines { get; set; } = false;     // android panel seams on the face
	public bool ShowBust { get; set; } = true;            // neck + shoulders
	public bool ShowBase { get; set; } = true;            // projector rings under the bust
	public bool ScanLine { get; set; } = true;
	public bool Flicker { get; set; } = true;
	public bool Blink { get; set; } = true;

	// behaviour
	public bool Enabled { get; set; } = true;
	public bool AlwaysVisible { get; set; } = false;      // false = only while audio plays
	public bool Swivel { get; set; } = true;
	public double FacingDegrees { get; set; } = 0;        // fixed head turn, -60 (left) .. 60 (right); swivel moves around it
	public double SwivelDegrees { get; set; } = 18;       // max turn to each side
	public double SwivelSpeed { get; set; } = 0.6;        // higher = faster

	// audio
	public double Sensitivity { get; set; } = 1.0;        // mouth movement gain
	// Part of the playback device name to capture, e.g. "CABLE Input".
	// Empty = default playback device (captures ALL system audio, game included).
	public string? Device { get; set; }

	private static string FilePath =>
		System.IO.Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
			"HoloHead", "settings.json");

	public static Settings Load()
	{
		try
		{
			if (System.IO.File.Exists(FilePath))
			{
				return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(FilePath)) ?? new Settings();
			}
		}
		catch
		{
			// broken file -> fall back to defaults
		}
		return new Settings();
	}

	public void Save()
	{
		try
		{
			System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
			System.IO.File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
		}
		catch
		{
			// not worth crashing over
		}
	}

	// Resets everything except window position/size and the chosen audio device
	public void ResetLook()
	{
		var d = new Settings();
		Color = d.Color;
		AccentColor = d.AccentColor;
		Opacity = d.Opacity;
		Glow = d.Glow;
		MeshDetail = d.MeshDetail;
		LipShapes = d.LipShapes;
		LipAmount = d.LipAmount;
		JawAmount = d.JawAmount;
		BarHeight = d.BarHeight;
		ShowMouthPanel = d.ShowMouthPanel;
		UseRig = d.UseRig;
		RigFile = d.RigFile;
		EyeGlow = d.EyeGlow;
		EyeColor = d.EyeColor;
		EyeAlpha = d.EyeAlpha;
		TalkNod = d.TalkNod;
		TiltDegrees = d.TiltDegrees;
		NodDegrees = d.NodDegrees;
		UseModel = d.UseModel;
		ModelFile = d.ModelFile;
		LineStyle = d.LineStyle;
		ShowPanelLines = d.ShowPanelLines;
		ShowBust = d.ShowBust;
		ShowBase = d.ShowBase;
		ScanLine = d.ScanLine;
		Flicker = d.Flicker;
		Blink = d.Blink;
		Enabled = d.Enabled;
		AlwaysVisible = d.AlwaysVisible;
		Swivel = d.Swivel;
		FacingDegrees = d.FacingDegrees;
		SwivelDegrees = d.SwivelDegrees;
		SwivelSpeed = d.SwivelSpeed;
		Sensitivity = d.Sensitivity;
	}
}
