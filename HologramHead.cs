using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace HoloHead;

// Draws a dense wireframe humanoid bust (head, neck, shoulders) with glowing android panel lines.
//
// How the head is built:
//  * a surface of rings (height) x segments (angle around the head)
//  * the outline of each ring comes from the profile table below (widths, front/back depth, squareness)
//  * the face (brow, nose, lips, chin, cheeks, neck muscles, collarbones) is added as soft bumps
//  * every line segment is brightness-shaded by the surface direction, which is what makes the
//    nose, brow, lips and neck read as a face instead of a plain grid
// The jaw/mouth follows AudioLevelMeter.Level. No assets needed.
public sealed class HologramHead : FrameworkElement
{
	public AudioLevelMeter? Meter { get; set; }
	public bool ForceVisible { get; set; }

	// ------------------------------------------------------------------
	// Profile table, crown (y=1) down to the shoulders. Edit these numbers to reshape the head.
	//  WB = half width at the back/sides     WF = half width at the front (jaw, chin, throat)
	//  ZF = how far the front reaches        ZB = how far the back reaches (negative)
	//  P  = squareness of the cross-section (2 = ellipse, higher = squarer, e.g. jaw and shoulders)
	// ------------------------------------------------------------------
	private static readonly double[] CY = { 1.000, 0.985, 0.950, 0.880, 0.780, 0.600, 0.400, 0.150, -0.100, -0.350, -0.600, -0.800, -0.930, -1.010, -1.100, -1.250, -1.450, -1.580, -1.700, -1.820, -1.920, -1.970 };
	private static readonly double[] CWB = { 0.00, 0.14, 0.31, 0.48, 0.58, 0.65, 0.69, 0.69, 0.66, 0.58, 0.48, 0.41, 0.37, 0.36, 0.36, 0.37, 0.39, 0.62, 0.95, 1.25, 1.38, 1.38 };
	private static readonly double[] CWF = { 0.00, 0.12, 0.27, 0.43, 0.53, 0.60, 0.64, 0.64, 0.60, 0.50, 0.40, 0.30, 0.20, 0.16, 0.24, 0.32, 0.36, 0.58, 0.92, 1.22, 1.34, 1.34 };
	private static readonly double[] CZF = { 0.00, 0.06, 0.18, 0.28, 0.44, 0.56, 0.60, 0.61, 0.60, 0.58, 0.55, 0.52, 0.50, 0.38, 0.30, 0.30, 0.32, 0.34, 0.36, 0.38, 0.38, 0.38 };
	private static readonly double[] CZB = { -0.10, -0.14, -0.30, -0.50, -0.68, -0.82, -0.89, -0.91, -0.87, -0.78, -0.60, -0.45, -0.38, -0.36, -0.35, -0.35, -0.38, -0.42, -0.46, -0.50, -0.50, -0.50 };
	private static readonly double[] CP = { 2.0, 2.0, 2.0, 2.0, 2.0, 2.0, 2.0, 2.0, 2.0, 2.0, 2.1, 2.1, 2.0, 2.0, 2.0, 2.0, 2.0, 2.2, 2.4, 2.6, 2.8, 2.8 };

	// Face bumps (soft gaussians on the front): x, y, width, height, amplitude, mirrored(1/0)
	private static readonly double[][] Feat =
	{
		new[] { 0.00,  0.14,  0.40,  0.06,   0.025, 0 }, // soft brow
		new[] { 0.32,  0.00,  0.14,  0.08,  -0.055, 1 }, // eye sockets
		new[] { 0.32,  0.00,  0.11,  0.045,  0.040, 1 }, // closed eyelids
		new[] { 0.00, -0.08,  0.07,  0.17,   0.08,  0 }, // nose bridge
		new[] { 0.00, -0.38,  0.11,  0.09,   0.17,  0 }, // nose tip
		new[] { 0.12, -0.40,  0.05,  0.05,   0.08,  1 }, // nostril wings
		new[] { 0.00, -0.47,  0.05,  0.03,  -0.04,  0 }, // under the nose
		new[] { 0.40, -0.18,  0.15,  0.11,   0.04,  1 }, // cheekbones
		new[] { 0.38, -0.52,  0.12,  0.12,  -0.035, 1 }, // cheek hollows
		new[] { 0.00, -0.640, 0.20,  0.05,   0.08,  0 }, // upper lip
		new[] { 0.00, -0.730, 0.20,  0.055,  0.09,  0 }, // lower lip (fuller)
		new[] { 0.00, -0.685, 0.22,  0.013, -0.07,  0 }, // mouth slit
		new[] { 0.00, -0.83,  0.13,  0.03,  -0.04,  0 }, // under the lip
		new[] { 0.00, -0.93,  0.15,  0.10,   0.06,  0 }, // chin
	};

	// Ridges (bumps along a line, mirrored): x0, y0, x1, y1, width, amplitude
	private static readonly double[][] Ridge =
	{
		new[] { 0.15, -0.43, 0.25, -0.66, 0.030, -0.025 }, // nose-to-mouth folds (soft)
		new[] { 0.27, -1.12, 0.06, -1.55, 0.060,  0.020 }, // neck muscles (soft)
		new[] { 0.08, -1.70, 0.80, -1.82, 0.030,  0.020 }, // collarbones (soft)
	};

	// Glowing android panel lines (right side, mirrored to the left): x,y pairs
	private static readonly double[][] FaceLines =
	{
		new[] { 0.17, -0.42, 0.27, -0.50, 0.30, -0.62, 0.27, -0.76, 0.17, -0.86 }, // bracket around the mouth
		new[] { 0.31, -0.60, 0.42, -0.58, 0.52, -0.52, 0.58, -0.42 },               // cheek
		new[] { 0.14, -0.14, 0.30, -0.17, 0.45, -0.12, 0.55, -0.02 },               // under the eye
		new[] { 0.56,  0.45, 0.64,  0.28, 0.67,  0.10 },                             // temple
		new[] { 0.00,  0.55, 0.25,  0.55, 0.50,  0.52, 0.60,  0.46 },               // forehead seam
		new[] { 0.50, -0.52, 0.40, -0.74, 0.24, -0.92 },                             // jaw
		new[] { 0.30, -1.14, 0.17, -1.45, 0.07, -1.78 },                             // neck
	};
	private static readonly double[][] ChestLines =
	{
		new[] { 0.08, -1.74, 0.45, -1.79, 0.85, -1.86, 1.10, -1.94 },               // collarbone
	};
	private static readonly double[] Signs = { 1.0, -1.0 };

	// Mouth / jaw
	private const double MouthY = -0.685;
	private const double JawLine = -0.69;   // everything below this moves with the jaw
	private const double JawSpan = 0.03;    // how quickly it blends in
	private const double JawDrop = 0.24;    // how far the chin drops at full open

	private const double ModelJawDrop = 0.15;   // how far the chin drops at full open when the OBJ head is used

	private const double PivotY = -1.3;     // head nods around the neck

	// light direction (view space) used for shading, already normalised
	private const double LightX = -0.346, LightY = 0.538, LightZ = 0.769;

	// ------------------------------------------------------------------
	private sealed class AccentLine
	{
		public double[] X = Array.Empty<double>();
		public double[] Y = Array.Empty<double>();
		public double[] Z = Array.Empty<double>();
		public double[] W = Array.Empty<double>();  // jaw weight per point
		public bool Closed;
	}

	private Settings cfg = new();
	private Color wire = Color.FromRgb(0x33, 0xB5, 0xFF);
	private Color accent = Color.FromRgb(0xE6, 0xFA, 0xFF);
	private bool pensDirty = true;
	private bool meshDirty = true;
	private int meshDetail = -1;
	private bool meshBust = true;
	private int meshLines = -1;
	private bool meshPanels;
	private bool meshUse;
	private bool meshRig;
	private string meshRigFile = "";
	private Color eye = Color.FromRgb(0x7C, 0xFF, 0xEA);
	private Pen penEye = null!, penEyeGlow = null!;
	private Brush brEye = Brushes.Transparent, brIris = Brushes.Transparent;
	private RigModel? rig;
	private string? rigPath;
	private bool rigMode;
	private double[] rigW = Array.Empty<double>();
	private int sJaw = -1, sFwd = -1, sFunnel = -1, sPucker = -1, sSmileL = -1, sSmileR = -1, sStrL = -1, sStrR = -1, sLowL = -1, sLowR = -1, sUpL = -1, sUpR = -1, sRollLow = -1;
	private double rigTeeth;   // how visible the teeth lines are (0 = mouth closed)
	private HeadModel? model;
	private string? modelPath;
	private bool modelMode;
	private const int MouthBars = 11;
	private readonly double[] mouthZ = new double[MouthBars];
	private double jawZNow;
	private double[] fw = Array.Empty<double>();   // extra jaw-zone lines (see HeadModel.FillW)
	private double lipR, lipS;      // current lip shape weights (round, spread)
	private double[] lrx = Array.Empty<double>(), lry = Array.Empty<double>(), lrz = Array.Empty<double>();
	private double[] lsx = Array.Empty<double>(), lsy = Array.Empty<double>(), lsz = Array.Empty<double>();
	private int[] chainStart = Array.Empty<int>(), chainCount = Array.Empty<int>();

	private int rings, segs;
	private double yMin;
	private double[] bx = Array.Empty<double>(), by = Array.Empty<double>(), bz = Array.Empty<double>(), jw = Array.Empty<double>();
	private double[] nx = Array.Empty<double>(), ny = Array.Empty<double>(), nzz = Array.Empty<double>();
	private double[] sx = Array.Empty<double>(), sy = Array.Empty<double>(), bright = Array.Empty<double>(), facing = Array.Empty<double>();
	private readonly List<AccentLine> lines = new();

	private const int Buckets = 5;
	private static readonly double[] BucketAlpha = { 235, 185, 130, 85, 45 };
	private readonly Pen[] penCore = new Pen[Buckets];
	private Pen penRim = null!, penGlow = null!, penAccent = null!, penAccentGlow = null!, penScan = null!;

	private readonly Stopwatch clock = Stopwatch.StartNew();
	private readonly Random rng = new();
	private readonly List<(double x, double y)> buf = new();

	private double lastT, lastFrame;
	private double mouth;      // smoothed loudness
	private double presence;   // 0 = invisible, 1 = fully shown
	private double hang;       // keeps the head visible a moment after speech ends
	private double open;       // current jaw opening 0..1
	private double jawNow;     // open * JawDrop

	private double yaw, pitch, roll, cx, cy, size;

	public HologramHead()
	{
		IsHitTestVisible = false;
		CompositionTarget.Rendering += OnFrame;
		Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
	}

	private void OnFrame(object? sender, EventArgs e)
	{
		// ~45 fps is plenty for a hologram and keeps the CPU cost down
		double now = clock.Elapsed.TotalSeconds;
		if (now - lastFrame < 1.0 / 45.0)
		{
			return;
		}
		lastFrame = now;
		InvalidateVisual();
	}

	public void ApplySettings(Settings s)
	{
		cfg = s;
		wire = ParseColor(s.Color, wire);
		accent = ParseColor(s.AccentColor, accent);
		eye = ParseColor(s.EyeColor, eye);
		pensDirty = true;
		if (s.MeshDetail != meshDetail || s.ShowBust != meshBust || s.LineStyle != meshLines || s.ShowPanelLines != meshPanels || s.UseModel != meshUse || s.UseRig != meshRig || s.RigFile != meshRigFile)
		{
			meshDirty = true;
		}
	}

	private static Color ParseColor(string text, Color fallback)
	{
		try
		{
			return (Color)ColorConverter.ConvertFromString(text);
		}
		catch
		{
			return fallback;
		}
	}

	// ------------------------------------------------------------------
	// geometry helpers
	// ------------------------------------------------------------------
	private static double Smooth(double t) => t * t * (3 - 2 * t);

	// Catmull-Rom interpolation of a profile column at height y
	private static double Interp(double[] a, double y)
	{
		int n = CY.Length;
		if (y >= CY[0]) return a[0];
		if (y <= CY[n - 1]) return a[n - 1];

		int k = 0;
		while (k < n - 2 && y < CY[k + 1])
		{
			k++;
		}

		double t = (CY[k] - y) / (CY[k] - CY[k + 1]);
		double p0 = a[Math.Max(k - 1, 0)];
		double p1 = a[k];
		double p2 = a[k + 1];
		double p3 = a[Math.Min(k + 2, n - 1)];
		return 0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
	}

	private static double Gauss(double x, double y, double fx, double fy, double wx, double wy, double a)
	{
		double dx = (x - fx) / wx;
		double dy = (y - fy) / wy;
		return a * Math.Exp(-(dx * dx + dy * dy));
	}

	private static double SegDist(double x, double y, double x0, double y0, double x1, double y1)
	{
		double dx = x1 - x0, dy = y1 - y0;
		double t = Math.Clamp(((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy), 0.0, 1.0);
		return Math.Sqrt((x - (x0 + t * dx)) * (x - (x0 + t * dx)) + (y - (y0 + t * dy)) * (y - (y0 + t * dy)));
	}

	private static double FaceDz(double x, double y)
	{
		double dz = 0;
		foreach (var f in Feat)
		{
			dz += Gauss(x, y, f[0], f[1], f[2], f[3], f[4]);
			if (f[5] > 0)
			{
				dz += Gauss(x, y, -f[0], f[1], f[2], f[3], f[4]);
			}
		}
		foreach (var r in Ridge)
		{
			double d = SegDist(Math.Abs(x), y, r[0], r[1], r[2], r[3]);
			dz += r[5] * Math.Exp(-(d / r[4]) * (d / r[4]));
		}
		return dz;
	}

	// Un-animated surface point for height y and angle th (0 = straight ahead, + = towards +x)
	private static void Base(double y, double th, out double x, out double z)
	{
		double wb = Math.Max(0.0, Interp(CWB, y));
		double wf = Math.Max(0.0, Interp(CWF, y));
		double zf = Interp(CZF, y);
		double zb = Interp(CZB, y);
		double p = Interp(CP, y);

		double zm = 0.5 * (zf + zb);
		double r = 0.5 * (zf - zb);
		double s = Math.Sin(th);
		double c = Math.Cos(th);
		double e = 2.0 / p;

		// superellipse cross-section (squarer jaw and shoulders)
		double ss = Math.Sign(s) * Math.Pow(Math.Abs(s), e);
		double cc = Math.Sign(c) * Math.Pow(Math.Abs(c), e);

		// width blends from the back/side width to the front width (egg shape, jaw, chin, throat)
		double blend = Smooth(Math.Clamp((c + 0.35) / 1.0, 0.0, 1.0));
		double w = wb + (wf - wb) * blend;

		x = w * ss;
		z = zm + r * cc;

		double front = Smooth(Math.Clamp((c + 0.1) / 0.5, 0.0, 1.0));
		if (front > 0.0)
		{
			z += front * FaceDz(x, y);
		}

		// ears
		double ear = 0.10 * Math.Exp(-Math.Pow((y + 0.24) / 0.25, 2)) * Math.Exp(-Math.Pow((c + 0.22) / 0.26, 2));
		x += Math.Sign(s) * ear;
	}

	// Surface point for a given (x, y) on the face/body (solves for the angle). Slightly lifted off the surface.
	private static void SurfaceAt(double x, double y, out double ox, out double oz, out double c)
	{
		double sign = x < 0 ? -1.0 : 1.0;
		double ax = Math.Abs(x);
		double lo = 0.0, hi = Math.PI / 2 * 0.98;
		for (int i = 0; i < 14; i++)
		{
			double mid = 0.5 * (lo + hi);
			Base(y, mid, out double bxm, out _);
			if (bxm < ax) lo = mid; else hi = mid;
		}
		double th = 0.5 * (lo + hi);
		Base(y, th, out double bxx, out double bzz);
		ox = sign * bxx;
		oz = bzz + 0.012;
		c = Math.Cos(th);
	}

	// How much a point follows the jaw (0 = fixed, 1 = moves with the chin)
	private static double JawWeight(double y, double c)
	{
		double blend = Smooth(Math.Clamp((JawLine - y) / JawSpan, 0.0, 1.0));
		double neck = 1.0 - Smooth(Math.Clamp((-1.0 - y) / 0.25, 0.0, 1.0));
		double front = 0.3 + 0.7 * Smooth(Math.Clamp((c + 0.1) / 0.5, 0.0, 1.0));
		return blend * neck * front;
	}

	// ring spacing: finer on the face so the small features show up
	private static double Spacing(double y)
	{
		double t = Smooth(Math.Clamp((y + 1.25) / 0.2, 0.0, 1.0)) * (1.0 - Smooth(Math.Clamp((y - 0.35) / 0.25, 0.0, 1.0)));
		return 1.6 - 1.05 * t;
	}

	// Cuts Head.obj into contour lines; the points go into the same arrays the procedural head uses
	private bool BuildModelMesh()
	{
		string path = System.IO.Path.IsPathRooted(cfg.ModelFile)
			? cfg.ModelFile
			: System.IO.Path.Combine(AppContext.BaseDirectory, cfg.ModelFile);
		if (model == null || modelPath != path)
		{
			model = HeadModel.Load(path);
			modelPath = path;
		}
		if (model == null)
		{
			return false;
		}

		int levels;
		double minDist;
		switch (meshDetail)
		{
			case 0: levels = 100; minDist = 0.020; break;
			case 2: levels = 190; minDist = 0.010; break;
			default: levels = 140; minDist = 0.015; break;
		}
		model.Slice(levels, minDist, meshBust ? double.NegativeInfinity : -1.50);

		bx = model.X; by = model.Y; bz = model.Z; jw = model.W;
		nx = model.NX; ny = model.NY; nzz = model.NZ;
		int n = bx.Length;
		sx = new double[n]; sy = new double[n]; bright = new double[n]; facing = new double[n];
		chainStart = model.Start;
		chainCount = model.Count;
		yMin = model.Bottom;
		fw = model.FillW;
		lrx = model.LRx; lry = model.LRy; lrz = model.LRz;
		lsx = model.LSx; lsy = model.LSy; lsz = model.LSz;
		BuildMouthProfile();
		modelMode = true;
		return true;
	}

	// Rigged head (Head.rig): cut into lines once, the blendshapes move the points every frame
	private bool BuildRigMesh()
	{
		string path = System.IO.Path.IsPathRooted(cfg.RigFile)
			? cfg.RigFile
			: System.IO.Path.Combine(AppContext.BaseDirectory, cfg.RigFile);
		if (rig == null || rigPath != path)
		{
			rig = RigModel.Load(path);
			rigPath = path;
			if (rig != null)
			{
				sJaw = rig.IndexOf("jawOpen"); sFwd = rig.IndexOf("jawForward");
				sFunnel = rig.IndexOf("mouthFunnel"); sPucker = rig.IndexOf("mouthPucker");
				sSmileL = rig.IndexOf("mouthSmileLeft"); sSmileR = rig.IndexOf("mouthSmileRight");
				sStrL = rig.IndexOf("mouthStretchLeft"); sStrR = rig.IndexOf("mouthStretchRight");
				sLowL = rig.IndexOf("mouthLowerDownLeft"); sLowR = rig.IndexOf("mouthLowerDownRight");
				sUpL = rig.IndexOf("mouthUpperUpLeft"); sUpR = rig.IndexOf("mouthUpperUpRight");
				sRollLow = rig.IndexOf("mouthRollLower");
				rigW = new double[rig.ShapeCount];
			}
		}
		if (rig == null)
		{
			return false;
		}

		int levels;
		double minDist;
		switch (meshDetail)
		{
			case 0: levels = 100; minDist = 0.020; break;
			case 2: levels = 190; minDist = 0.010; break;
			default: levels = 140; minDist = 0.015; break;
		}
		rig.Slice(levels, minDist, meshBust ? double.NegativeInfinity : -1.50);
		rig.Animate(rigW);

		bx = rig.X; by = rig.Y; bz = rig.Z;
		nx = rig.NX; ny = rig.NY; nzz = rig.NZ;
		int n = bx.Length;
		jw = new double[n];
		sx = new double[n]; sy = new double[n]; bright = new double[n]; facing = new double[n];
		chainStart = rig.Start;
		chainCount = rig.Count;
		yMin = rig.Bottom;
		fw = rig.FillW;
		lrx = lry = lrz = lsx = lsy = lsz = Array.Empty<double>();
		modelMode = true;
		rigMode = true;
		return true;
	}

	// how far the face sticks out along the mouth line (so the mouth panel sits on the lips)
	private void BuildMouthProfile()
	{
		double target = HeadModel.MouthHeadY;
		double best = double.MaxValue;
		for (int i = 0; i < by.Length; i++)
		{
			best = Math.Min(best, Math.Abs(by[i] - target));
		}

		double hw = HeadModel.MouthHalfWidth;
		var valid = new bool[MouthBars];
		for (int i = 0; i < MouthBars; i++)
		{
			double x = -hw + 2 * hw * i / (MouthBars - 1);
			double z = double.MinValue;
			for (int k = 0; k < by.Length; k++)
			{
				if (Math.Abs(by[k] - target) > best + 1e-6 || bz[k] < 0.3 || Math.Abs(bx[k] - x) > 0.05)
				{
					continue;
				}
				z = Math.Max(z, bz[k]);
			}
			valid[i] = z > double.MinValue;
			mouthZ[i] = valid[i] ? z : 1.1;
		}
		// fill gaps from the nearest point that was found
		for (int i = 0; i < MouthBars; i++)
		{
			if (valid[i])
			{
				continue;
			}
			for (int d = 1; d < MouthBars; d++)
			{
				if (i - d >= 0 && valid[i - d]) { mouthZ[i] = mouthZ[i - d]; break; }
				if (i + d < MouthBars && valid[i + d]) { mouthZ[i] = mouthZ[i + d]; break; }
			}
		}
	}

	private void BuildMesh()
	{
		meshDetail = cfg.MeshDetail;
		meshBust = cfg.ShowBust;
		meshLines = cfg.LineStyle;
		meshPanels = cfg.ShowPanelLines;
		meshUse = cfg.UseModel;
		meshRig = cfg.UseRig;
		meshRigFile = cfg.RigFile;

		// real head model (Head.obj) if it can be loaded, otherwise the built-in procedural head below
		modelMode = false;
		rigMode = false;
		if (cfg.UseRig && BuildRigMesh())
		{
			lines.Clear();
			meshDirty = false;
			return;
		}

		if (cfg.UseModel && BuildModelMesh())
		{
			lines.Clear();
			meshDirty = false;
			return;
		}

		if (cfg.LineStyle == 0)
		{
			// contour lines only: lots of rings, no vertical lines
			switch (meshDetail)
			{
				case 0: rings = 64; segs = 72; break;
				case 2: rings = 110; segs = 128; break;
				default: rings = 84; segs = 96; break;
			}
		}
		else
		{
			switch (meshDetail)
			{
				case 0: rings = 56; segs = 48; break;
				case 2: rings = 112; segs = 88; break;
				default: rings = 84; segs = 64; break;
			}
		}
		yMin = meshBust ? -1.97 : -1.50;

		// ring heights, denser on the face
		const int N = 600;
		var ysT = new double[N + 1];
		var cum = new double[N + 1];
		for (int k = 0; k <= N; k++)
		{
			ysT[k] = 1.0 + (yMin - 1.0) * k / N;
		}
		for (int k = 1; k <= N; k++)
		{
			double dy = ysT[k - 1] - ysT[k];
			cum[k] = cum[k - 1] + 0.5 * (1.0 / Spacing(ysT[k - 1]) + 1.0 / Spacing(ysT[k])) * dy;
		}
		var ys = new double[rings + 1];
		int ptr = 0;
		for (int i = 0; i <= rings; i++)
		{
			double target = cum[N] * i / rings;
			while (ptr < N - 1 && cum[ptr + 1] < target)
			{
				ptr++;
			}
			double span = cum[ptr + 1] - cum[ptr];
			double f = span > 1e-12 ? (target - cum[ptr]) / span : 0.0;
			ys[i] = ysT[ptr] + (ysT[ptr + 1] - ysT[ptr]) * Math.Clamp(f, 0.0, 1.0);
		}

		int stride = segs + 1;
		int n = (rings + 1) * stride;
		bx = new double[n]; by = new double[n]; bz = new double[n]; jw = new double[n];
		nx = new double[n]; ny = new double[n]; nzz = new double[n];
		sx = new double[n]; sy = new double[n]; bright = new double[n]; facing = new double[n];

		for (int i = 0; i <= rings; i++)
		{
			for (int j = 0; j <= segs; j++)
			{
				double th = 2 * Math.PI * j / segs;
				int idx = i * stride + j;
				Base(ys[i], th, out double x, out double z);
				bx[idx] = x;
				by[idx] = ys[i];
				bz[idx] = z;
				jw[idx] = JawWeight(ys[i], Math.Cos(th));
			}
		}

		// surface normals (fixed in model space; rotated each frame)
		for (int i = 0; i <= rings; i++)
		{
			int i0 = Math.Max(i - 1, 0), i1 = Math.Min(i + 1, rings);
			for (int j = 0; j <= segs; j++)
			{
				int j0 = j > 0 ? j - 1 : segs - 1;
				int j1 = j < segs ? j + 1 : 1;
				int a = i0 * stride + j, b = i1 * stride + j;
				int c = i * stride + j0, d = i * stride + j1;

				double dyx = bx[b] - bx[a], dyy = by[b] - by[a], dyz = bz[b] - bz[a]; // down the head
				double dtx = bx[d] - bx[c], dty = by[d] - by[c], dtz = bz[d] - bz[c]; // around the head
				// cross(down, around) points outwards
				double cxn = dyy * dtz - dyz * dty;
				double cyn = dyz * dtx - dyx * dtz;
				double czn = dyx * dty - dyy * dtx;
				double len = Math.Sqrt(cxn * cxn + cyn * cyn + czn * czn);
				int idx = i * stride + j;
				if (len < 1e-9)
				{
					// crown point
					nx[idx] = 0; ny[idx] = i == 0 ? 1 : 0; nzz[idx] = i == 0 ? 0 : 1;
				}
				else
				{
					nx[idx] = cxn / len; ny[idx] = cyn / len; nzz[idx] = czn / len;
				}
			}
		}

		BuildLines();
		meshDirty = false;
	}

	// Panel lines that follow the face; computed once, only the jaw/eyes move later
	private void BuildLines()
	{
		lines.Clear();

		if (cfg.ShowPanelLines)
		{
			foreach (var arr in FaceLines)
			{
				foreach (double sg in Signs)
				{
					Fill(arr, sg);
					lines.Add(MakeLine(false, 5));
				}
			}
		}

		if (cfg.ShowBust && cfg.ShowPanelLines)
		{
			foreach (var arr in ChestLines)
			{
				foreach (double sg in Signs)
				{
					Fill(arr, sg);
					lines.Add(MakeLine(false, 6));
				}
			}
		}

		// mouth outline (upper lip fixed, lower lip follows the jaw through the jaw weights)
		buf.Clear();
		for (int k = 0; k <= 8; k++)
		{
			double u = -1.0 + k * 0.25;
			buf.Add((0.19 * u, MouthY + 0.004 + 0.010 * (1 - u * u)));
		}
		for (int k = 8; k >= 0; k--)
		{
			double u = -1.0 + k * 0.25;
			buf.Add((0.19 * u, MouthY - 0.004 - 0.014 * (1 - u * u)));
		}
		lines.Add(MakeLine(true, 2));
	}

	private AccentLine MakeLine(bool closed, int sub)
	{
		var xs = new List<double>();
		var yv = new List<double>();
		var zs = new List<double>();
		var ws = new List<double>();

		void Add(double px, double py)
		{
			SurfaceAt(px, py, out double ox, out double oz, out double c);
			xs.Add(ox);
			yv.Add(py);
			zs.Add(oz);
			ws.Add(JawWeight(py, c));
		}

		int count = buf.Count;
		int segCount = closed ? count : count - 1;
		for (int i = 0; i < segCount; i++)
		{
			var a = buf[i];
			var b = buf[(i + 1) % count];
			for (int s = 0; s < sub; s++)
			{
				double f = (double)s / sub;
				Add(a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f);
			}
		}
		if (!closed)
		{
			var last = buf[count - 1];
			Add(last.x, last.y);
		}

		return new AccentLine { X = xs.ToArray(), Y = yv.ToArray(), Z = zs.ToArray(), W = ws.ToArray(), Closed = closed };
	}

	private static byte A(double v) => (byte)Math.Clamp(v, 0.0, 255.0);

	private Pen MakePen(Color c, double alpha, double thickness)
	{
		var b = new SolidColorBrush(Color.FromArgb(A(alpha), c.R, c.G, c.B));
		b.Freeze();
		var p = new Pen(b, thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
		p.Freeze();
		return p;
	}

	private void BuildPens()
	{
		double g = cfg.Glow;
		for (int k = 0; k < Buckets; k++)
		{
			penCore[k] = MakePen(wire, BucketAlpha[k], 1.0);
		}
		penGlow = MakePen(wire, 30 * g, 3.0);
		penAccent = MakePen(accent, 255, 1.8);
		penAccentGlow = MakePen(accent, 80 * g, 6.0);
		penScan = MakePen(accent, 150, 1.2);
		double ea = Math.Clamp(cfg.EyeAlpha, 0.0, 1.0);
		penEye = MakePen(eye, 255 * ea, 1.4);
		penEyeGlow = MakePen(eye, 110 * g * ea, 7.0);
		var fillB = new SolidColorBrush(Color.FromArgb((byte)(255 * ea), eye.R, eye.G, eye.B));
		var irisB = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Min(1.0, ea * 1.1)), eye.R, eye.G, eye.B));
		fillB.Freeze();
		irisB.Freeze();
		brEye = fillB;
		brIris = irisB;
		penRim = MakePen(accent, 230, 1.1);
		pensDirty = false;
	}

	// 3D -> screen (yaw, nod, perspective)
	private Point Project(double x, double y, double z, out double zOut)
	{
		double cyaw = Math.Cos(yaw), syaw = Math.Sin(yaw);
		double x1 = x * cyaw + z * syaw;
		double z1 = -x * syaw + z * cyaw;

		double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
		double yy = y - PivotY;
		double y2 = yy * cp - z1 * sp;
		double z2 = yy * sp + z1 * cp;

		// sideways tilt (roll) around the neck
		double xr = x1 * Math.Cos(roll) - y2 * Math.Sin(roll);
		double yr = x1 * Math.Sin(roll) + y2 * Math.Cos(roll);
		x1 = xr;
		y2 = yr + PivotY;

		double persp = 5.0 / (5.0 - z2);
		zOut = z2;
		return new Point(cx + x1 * size * persp, cy - y2 * size * persp);
	}

	// screen point of a spot on the face surface (used for the eyes, which blink)
	private Point SP(double x, double y)
	{
		SurfaceAt(x, y, out double px, out double pz, out double c);
		double yy = y - jawNow * JawWeight(y, c);
		return Project(px, yy, pz, out _);
	}

	private static int Bucket(double faceAvg, double brightAvg)
	{
		if (faceAvg < -0.05) return -1; // facing away: not drawn
		if (brightAvg >= 0.72) return 0;
		if (brightAvg >= 0.50) return 1;
		if (brightAvg >= 0.32) return 2;
		if (brightAvg >= 0.20) return 3;
		return 4;
	}

	// ------------------------------------------------------------------
	protected override void OnRender(DrawingContext dc)
	{
		double t = clock.Elapsed.TotalSeconds;
		double dt = Math.Min(0.05, t - lastT);
		lastT = t;

		if (meshDirty) BuildMesh();
		if (pensDirty) BuildPens();

		// ---- speech envelope ----
		float level = Meter?.Level ?? 0f;
		hang = level > 0.06f ? 0.7 : Math.Max(0.0, hang - dt);

		bool want = ForceVisible || (cfg.Enabled && (cfg.AlwaysVisible || hang > 0));
		presence += ((want ? 1.0 : 0.0) - presence) * (1 - Math.Exp(-dt * (want ? 12 : 4)));
		if (presence < 0.01)
		{
			return;
		}

		double target = Math.Pow(level, 1.3);
		mouth += (target - mouth) * (1 - Math.Exp(-dt * (target > mouth ? 40 : 14)));
		// small wobble so it does not look like a plain volume bar
		open = Math.Clamp(mouth * (0.8 + 0.2 * Math.Sin(t * 27)), 0.0, 1.0);
		jawNow = rigMode ? 0.0 : open * (modelMode ? ModelJawDrop * cfg.JawAmount : JawDrop);

		// lip shapes: dull sound = rounded lips ("oo"), bright sound = spread lips ("ee"); only while there is speech
		double bt = Meter?.Bright ?? 0.5;
		double lipOnAmount = (modelMode && cfg.LipShapes) ? cfg.LipAmount * Math.Clamp(mouth * 1.6, 0.0, 1.0) : 0.0;
		double tr = lipOnAmount * Math.Clamp((0.5 - bt) * 2.4, 0.0, 1.0);
		double ts = lipOnAmount * Math.Clamp((bt - 0.5) * 2.4, 0.0, 1.0);
		double lk = 1 - Math.Exp(-dt * 18);
		lipR += (tr - lipR) * lk;
		lipS += (ts - lipS) * lk;
		bool lipsMoving = !rigMode && lipR + lipS > 0.002;

		// rigged head: loudness drives the jaw, sound colour drives the lips (ARKit blendshapes)
		if (rigMode && rig != null)
		{
			double jawW = Math.Clamp(open * cfg.JawAmount * 2.6, 0.0, 1.0);
			Array.Clear(rigW, 0, rigW.Length);
			void Put(int shapeIdx, double shapeVal) { if (shapeIdx >= 0) rigW[shapeIdx] = shapeVal; }
			Put(sJaw, jawW);
			Put(sFwd, 0.15 * lipR);
			Put(sLowL, jawW * 0.35); Put(sLowR, jawW * 0.35);
			Put(sUpL, jawW * 0.2 + 0.15 * lipS); Put(sUpR, jawW * 0.2 + 0.15 * lipS);
			Put(sFunnel, 0.9 * lipR);
			Put(sPucker, 0.55 * lipR);
			Put(sStrL, 0.7 * lipS); Put(sStrR, 0.7 * lipS);
			Put(sSmileL, 0.3 * lipS); Put(sSmileR, 0.3 * lipS);
			rig.Animate(rigW);
			rigTeeth = Math.Clamp(jawW * 5.0, 0.0, 1.0);
		}

		// ---- hologram flicker ----
		double flicker = 1.0;
		if (cfg.Flicker)
		{
			flicker = 0.92 + 0.08 * Math.Sin(t * 60);
			if (rng.NextDouble() < 0.012)
			{
				flicker *= 0.5; // random glitch
			}
		}

		// ---- layout + head motion ----
		double w = ActualWidth, h = ActualHeight;
		double m = Math.Min(w, h);
		double top = (h - m) / 2;
		size = m * 0.28;
		cx = w / 2;
		cy = top + m * 0.06 + size * 1.02;

		// Facing angle is the fixed turn of the head; swivel (if on) moves around it
		double yawMax = cfg.Swivel ? cfg.SwivelDegrees * Math.PI / 180.0 : 0.0;
		yaw = cfg.FacingDegrees * Math.PI / 180.0 + yawMax * Math.Sin(t * cfg.SwivelSpeed);
		pitch = (cfg.Swivel ? 0.035 * Math.Sin(t * 0.7) : 0.0) - (cfg.TalkNod ? 0.04 * open : 0.0) + cfg.NodDegrees * Math.PI / 180.0; // tiny nod while talking, plus the fixed nod from settings
		roll = cfg.TiltDegrees * Math.PI / 180.0;

		// ---- animate mesh (only the jaw moves, rest is precomputed) ----
		int n = bx.Length;
		bool hasFill = modelMode && fw.Length == n;
		double fillAmt = rigMode ? rigTeeth : Math.Clamp(jawNow / 0.04, 0.0, 1.0);   // extra lines show while the jaw is open
		double jawZ = modelMode ? jawNow * 0.33 : 0.0;   // the chin also moves back a little as it drops
		jawZNow = jawZ;
		double cyaw = Math.Cos(yaw), syaw = Math.Sin(yaw);
		double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
		double cr = Math.Cos(roll), sr = Math.Sin(roll);
		for (int k = 0; k < n; k++)
		{
			double x = bx[k];
			double y = by[k] - jawNow * jw[k];
			double z = bz[k] - jawZ * jw[k];
			if (lipsMoving)
			{
				x += lipR * lrx[k] + lipS * lsx[k];
				y += lipR * lry[k] + lipS * lsy[k];
				z += lipR * lrz[k] + lipS * lsz[k];
			}

			double x1 = x * cyaw + z * syaw;
			double z1 = -x * syaw + z * cyaw;
			double yy = y - PivotY;
			double y2 = yy * cp - z1 * sp;
			double z2 = yy * sp + z1 * cp;
			double xr = x1 * cr - y2 * sr;
			double yr = x1 * sr + y2 * cr;
			x1 = xr;
			y2 = yr + PivotY;
			double persp = 5.0 / (5.0 - z2);

			sx[k] = cx + x1 * size * persp;
			sy[k] = cy - y2 * size * persp;

			// shading: rotate the normal the same way, then light it from the front-top-left
			double nx1 = nx[k] * cyaw + nzz[k] * syaw;
			double nz1 = -nx[k] * syaw + nzz[k] * cyaw;
			double ny2 = ny[k] * cp - nz1 * sp;
			double nz2 = ny[k] * sp + nz1 * cp;
			double nxr = nx1 * cr - ny2 * sr;
			ny2 = nx1 * sr + ny2 * cr;
			nx1 = nxr;

			facing[k] = nz2;
			double lambert = Math.Max(0.0, nx1 * LightX + ny2 * LightY + nz2 * LightZ);
			// soft shading plus a bright rim where the surface turns away (the glowing outline in the reference)
			double rim = Math.Pow(1.0 - Math.Clamp(nz2, 0.0, 1.0), 3.0);
			bright[k] = modelMode
				? Math.Clamp(0.42 + 0.45 * Math.Pow(lambert, 1.2) + 0.9 * rim, 0.0, 1.0)
				: Math.Clamp(0.26 + 0.42 * Math.Pow(lambert, 1.2) + 0.95 * rim, 0.0, 1.0);

			// extra lines in the stretched jaw zone: only where the surface is being stretched, only while the jaw is open
			if (hasFill && fw[k] >= 0.0)
			{
				double fa = fw[k] * fillAmt;
				if (fa < 0.05)
				{
					facing[k] = -1.0;   // hidden
				}
				else
				{
					bright[k] *= Math.Min(1.0, fa * 1.5);
				}
			}
		}

		// ---- fade the bottom of the bust out ----
		double yFadeTop = Project(0, yMin + 0.9, 0, out _).Y;
		double yFadeBot = Project(0, yMin, 0, out _).Y;
		var mask = new LinearGradientBrush
		{
			MappingMode = BrushMappingMode.Absolute,
			StartPoint = new Point(0, yFadeTop),
			EndPoint = new Point(0, yFadeBot),
		};
		mask.GradientStops.Add(new GradientStop(Colors.White, 0.0));
		mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

		dc.PushOpacity(Math.Clamp(presence * flicker * cfg.Opacity, 0.0, 1.0));
		dc.PushOpacityMask(mask);

		// ---- wireframe (brightness buckets, polylines merged to keep the figure count low) ----
		var geo = new StreamGeometry[Buckets];
		var gc = new StreamGeometryContext[Buckets];
		for (int k = 0; k < Buckets; k++)
		{
			geo[k] = new StreamGeometry();
			gc[k] = geo[k].Open();
		}

		// OBJ head: every contour line is a chain of consecutive points
		if (modelMode)
		{
			for (int c = 0; c < chainStart.Length; c++)
			{
				int s0 = chainStart[c], s1 = s0 + chainCount[c] - 1;
				int cur = -1;
				for (int a = s0; a < s1; a++)
				{
					int b = a + 1;
					int k = Bucket((facing[a] + facing[b]) * 0.5, (bright[a] + bright[b]) * 0.5);
					if (k != cur)
					{
						cur = k;
						if (k >= 0)
						{
							gc[k].BeginFigure(new Point(sx[a], sy[a]), false, false);
						}
					}
					if (k >= 0)
					{
						gc[k].LineTo(new Point(sx[b], sy[b]), true, false);
					}
				}
			}
		}

		bool grid = !modelMode;
		int stride = segs + 1;

		// rings (horizontal lines); ring 0 is just the crown point
		for (int i = 1; grid && i <= rings; i++)
		{
			int row = i * stride;
			int cur = -1;
			for (int j = 0; j < segs; j++)
			{
				int a = row + j, b = a + 1;
				int k = Bucket((facing[a] + facing[b]) * 0.5, (bright[a] + bright[b]) * 0.5);
				if (k != cur)
				{
					cur = k;
					if (k >= 0)
					{
						gc[k].BeginFigure(new Point(sx[a], sy[a]), false, false);
					}
				}
				if (k >= 0)
				{
					gc[k].LineTo(new Point(sx[b], sy[b]), true, false);
				}
			}
		}

		// meridians (vertical lines), only in grid mode
		for (int j = 0; grid && cfg.LineStyle != 0 && j < segs; j++)
		{
			int cur = -1;
			for (int i = 0; i < rings; i++)
			{
				int a = i * stride + j, b = a + stride;
				int k = Bucket((facing[a] + facing[b]) * 0.5, (bright[a] + bright[b]) * 0.5);
				if (k != cur)
				{
					cur = k;
					if (k >= 0)
					{
						gc[k].BeginFigure(new Point(sx[a], sy[a]), false, false);
					}
				}
				if (k >= 0)
				{
					gc[k].LineTo(new Point(sx[b], sy[b]), true, false);
				}
			}
		}

		for (int k = 0; k < Buckets; k++)
		{
			gc[k].Close();
		}
		for (int k = 0; k < Buckets; k++)
		{
			if (k < 2)
			{
				dc.DrawGeometry(null, penGlow, geo[k]);
			}
			// the brightest lines (the rim) take the accent colour when the OBJ head is used
			dc.DrawGeometry(null, modelMode && k == 0 ? penRim : penCore[k], geo[k]);
		}

		// ---- glowing eyes (rigged head): almond shape + iris, filled with a see-through colour ----
		if (rigMode && rig != null && cfg.EyeGlow && rig.EyePts.Length == 18)
		{
			for (int e = 0; e < 2; e++)
			{
				int o = e * 9;
				double ox = rig.EyePts[o], oy = rig.EyePts[o + 1], oz = rig.EyePts[o + 2];
				double cX = rig.EyePts[o + 3], cY = rig.EyePts[o + 4], cZ = rig.EyePts[o + 5];
				double ix = rig.EyePts[o + 6], iy = rig.EyePts[o + 7], iz = rig.EyePts[o + 8];
				double width = Math.Sqrt((ox - ix) * (ox - ix) + (oy - iy) * (oy - iy) + (oz - iz) * (oz - iz));
				double hh = 0.30 * width;     // half height of the eye
				var pO = Project(ox, oy, oz, out _);
				var pI = Project(ix, iy, iz, out _);
				var pC = Project(cX, cY, cZ, out double zc);
				var pU = Project(cX, cY + hh, cZ, out _);
				var pD = Project(cX, cY - hh * 0.8, cZ, out _);
				double vis = Math.Clamp((zc - 0.15) / 0.25, 0.0, 1.0);
				if (vis <= 0.0)
				{
					continue;
				}

				var cu = new Point(2 * pU.X - 0.5 * (pO.X + pI.X), 2 * pU.Y - 0.5 * (pO.Y + pI.Y));
				var cd = new Point(2 * pD.X - 0.5 * (pO.X + pI.X), 2 * pD.Y - 0.5 * (pO.Y + pI.Y));
				var eg = new StreamGeometry();
				using (var ctx = eg.Open())
				{
					ctx.BeginFigure(pO, true, true);
					ctx.QuadraticBezierTo(cu, pI, true, false);
					ctx.QuadraticBezierTo(cd, pO, true, false);
				}
				eg.Freeze();

				// iris: a disc in the middle of the eye, its size follows the screen size of the eye
				double ex = pI.X - pO.X, ey = pI.Y - pO.Y;
				double irisR = 0.5 * Math.Sqrt(ex * ex + ey * ey) * 0.34;
				double irisRy = Math.Sqrt((pU.X - pD.X) * (pU.X - pD.X) + (pU.Y - pD.Y) * (pU.Y - pD.Y)) * 0.42;

				dc.PushOpacity(vis);
				dc.DrawGeometry(null, penEyeGlow, eg);
				dc.DrawGeometry(brEye, penEye, eg);
				dc.Pop();
			}
		}

		// ---- glowing accent lines (procedural head only; the OBJ head has its own eyes and lips) ----
		if (!modelMode)
		{
			var ag = new StreamGeometry();
			using (var ctx = ag.Open())
			{
				DrawFeatures(ctx, t);
			}
			dc.DrawGeometry(null, penAccentGlow, ag);
			dc.DrawGeometry(null, penAccent, ag);
		}
		else if (!rigMode && cfg.ShowMouthPanel && Math.Cos(yaw) > 0.25)
		{
			// android mouth: glowing seams on the lips plus voice bars that fill the gap when the jaw drops
			var mg = new StreamGeometry();
			using (var ctx = mg.Open())
			{
				DrawMouthPanel(ctx, t);
			}
			dc.DrawGeometry(null, penAccentGlow, mg);
			dc.DrawGeometry(null, penAccent, mg);
		}

		// ---- scan line ----
		if (cfg.ScanLine)
		{
			double sw = (t * 0.3) % 1.0;
			double ym = 1.0 - sw * (1.0 - yMin);
			double half = (rigMode && rig != null ? rig.HalfWidthAt(ym) : modelMode && model != null ? model.HalfWidthAt(ym) : Math.Max(Interp(CWB, ym), 0.0)) * size * 1.02;
			var p = Project(0, ym, 0, out _);
			dc.DrawLine(penScan, new Point(cx - half, p.Y), new Point(cx + half, p.Y));
		}

		dc.Pop(); // mask

		// ---- projector base ----
		if (cfg.ShowBase)
		{
			double by0 = top + m - m * 0.035;
			dc.DrawEllipse(null, penCore[0], new Point(cx, by0), size * 1.55, size * 0.13);
			dc.DrawEllipse(null, penCore[2], new Point(cx, by0), size * 1.15, size * 0.095);
		}

		dc.Pop(); // opacity
	}

	private void Fill(double[] xy, double sign)
	{
		buf.Clear();
		for (int k = 0; k + 1 < xy.Length; k += 2)
		{
			buf.Add((sign * xy[k], xy[k + 1]));
		}
	}

	// Closed polygon over the surface (used for the blinking eyes)
	private void Poly(StreamGeometryContext ctx, int sub)
	{
		int count = buf.Count;
		bool first = true;

		for (int i = 0; i < count; i++)
		{
			var a = buf[i];
			var b = buf[(i + 1) % count];
			for (int s = 0; s < sub; s++)
			{
				double f = (double)s / sub;
				var pt = SP(a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f);
				if (first)
				{
					ctx.BeginFigure(pt, false, true);
					first = false;
				}
				else
				{
					ctx.LineTo(pt, true, false);
				}
			}
		}
	}

	// moves a point of the mouth panel the same way the lips move, so the panel stays on the lips
	private void LipPanelPoint(ref double x, double y, double z, out double zOut)
	{
		HeadModel.LipShapes(x, y, z, out double rdx, out _, out double rdz, out double sdx, out _, out double sdz);
		x += lipR * rdx + lipS * sdx;
		zOut = z + lipR * rdz + lipS * sdz;
	}

	private void DrawMouthPanel(StreamGeometryContext ctx, double t)
	{
		int n = MouthBars;
		double hw = HeadModel.MouthHalfWidth;
		double my = HeadModel.MouthHeadY - jawNow * 0.5;   // follows the (small) jaw movement

		// glowing mouth line
		for (int i = 0; i < n; i++)
		{
			double x = -hw + 2 * hw * i / (n - 1);
			LipPanelPoint(ref x, my, mouthZ[i], out double zl);
			var pt = Project(x, my, zl + 0.02, out _);
			if (i == 0)
			{
				ctx.BeginFigure(pt, false, false);
			}
			else
			{
				ctx.LineTo(pt, true, false);
			}
		}

		// voice bars, symmetric around the line: they grow with the speech level
		if (open < 0.04)
		{
			return;
		}
		for (int i = 1; i < n - 1; i++)
		{
			double x = -hw + 2 * hw * i / (n - 1);
			double env = 1.0 - 0.55 * (x / hw) * (x / hw);
			double a = 0.45 + 0.55 * Math.Abs(Math.Sin(t * (13.0 + 2.3 * i) + i * 1.9));
			double h = 0.004 + open * cfg.BarHeight * env * a;
			LipPanelPoint(ref x, my, mouthZ[i], out double zl);
			double z = zl + 0.02;
			ctx.BeginFigure(Project(x, my + h, z, out _), false, false);
			ctx.LineTo(Project(x, my - h, z, out _), true, false);
		}
	}

	private void DrawFeatures(StreamGeometryContext ctx, double t)
	{
		// precomputed panel lines + mouth; only the jaw offset changes per frame
		foreach (var ln in lines)
		{
			int count = ln.X.Length;
			for (int k = 0; k < count; k++)
			{
				double yy = ln.Y[k] - jawNow * ln.W[k];
				var pt = Project(ln.X[k], yy, ln.Z[k], out _);
				if (k == 0)
				{
					ctx.BeginFigure(pt, false, ln.Closed);
				}
				else
				{
					ctx.LineTo(pt, true, false);
				}
			}
		}

		// eyes (blink every ~4 s)
		double lid = (cfg.Blink && (t % 4.2) < 0.12) ? 0.12 : 1.0;
		foreach (double sg in Signs)
		{
			double xe = 0.32 * sg;
			buf.Clear();
			for (int k = 0; k <= 8; k++)
			{
				double u = -1.0 + k * 0.25;
				buf.Add((xe + 0.12 * u, 0.012 + lid * 0.014 * (1 - u * u)));
			}
			for (int k = 8; k >= 0; k--)
			{
				double u = -1.0 + k * 0.25;
				buf.Add((xe + 0.12 * u, 0.012 - lid * 0.006 * (1 - u * u)));
			}
			Poly(ctx, 2);
		}
	}
}
