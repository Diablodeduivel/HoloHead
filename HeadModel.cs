using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace HoloHead;

// Loads a head/bust OBJ and cuts it into horizontal contour lines (the "topographic" hologram look).
// The OBJ is expected to be y-up with the face looking towards +z (what Blender exports by default).
public sealed class HeadModel
{
	// How Head.obj is placed in the hologram's coordinate system (crown of the head = y 1)
	public const double Scale = 1.5;      // OBJ units -> hologram units
	public const double CrownY = 0.88;    // y of the top of the head inside the OBJ

	// Jaw, in OBJ units: everything below the mouth line follows the jaw, fading out under the chin
	private const double MouthY = -0.175;
	private const double JawSpan = 0.012;   // sharp split in the middle (the lips part cleanly)
	private const double SideSpan = 0.12;   // towards the cheeks the split is spread over this much height, so the stretch is gradual

	// where the mouth line sits in hologram space, and how wide the mouth panel is
	public static double MouthHeadY => 1.0 + (MouthY - CrownY) * Scale;
	public const double MouthHalfWidth = 0.24;

	// How strongly a point at (x, y, z) belongs to the lip area (1 at the mouth, 0 away from it), hologram space
	public static double MouthMask(double x, double y, double z)
	{
		double dx = x / 0.40, dy = (y - MouthHeadY) / 0.17;
		return Math.Exp(-(dx * dx + dy * dy)) * Smooth((z - 0.3) / 0.5);
	}

	// Lip shapes, as displacements at full strength.
	//  round : "oo" / "o"  - corners pulled in, lips pushed forward
	//  spread: "ee" / "s"  - corners pulled out and slightly up, lips flattened
	public static void LipShapes(double x, double y, double z,
		out double rdx, out double rdy, out double rdz, out double sdx, out double sdy, out double sdz)
	{
		double m = MouthMask(x, y, z);
		rdx = -0.30 * x * m;
		rdy = -(y - MouthHeadY) * 0.20 * m;
		rdz = 0.10 * m;
		sdx = 0.16 * x * m;
		sdy = 0.035 * m * Smooth(Math.Abs(x) / 0.30) - (y - MouthHeadY) * 0.12 * m;
		sdz = -0.02 * m;
	}

	private readonly double[] vx, vy, vz, vnx, vny, vnz, vw;
	private readonly int[] tri;

	// result of Slice(): all contour points in one flat list, chains of consecutive points are lines
	public double[] X = Array.Empty<double>(), Y = Array.Empty<double>(), Z = Array.Empty<double>();
	public double[] NX = Array.Empty<double>(), NY = Array.Empty<double>(), NZ = Array.Empty<double>();
	public double[] LRx = Array.Empty<double>(), LRy = Array.Empty<double>(), LRz = Array.Empty<double>();   // round-lips displacement per point
	public double[] LSx = Array.Empty<double>(), LSy = Array.Empty<double>(), LSz = Array.Empty<double>();   // spread-lips displacement per point
	public double[] FillW = Array.Empty<double>();             // -1 = normal contour point; 0..1 = extra line inside the stretched jaw zone (how much it shows)
	public double[] W = Array.Empty<double>();                 // jaw weight per point (0 = fixed, 1 = follows the jaw)
	public int[] Start = Array.Empty<int>(), Count = Array.Empty<int>();
	public double Bottom;                                      // lowest contour height
	private double[] levelHalf = Array.Empty<double>();
	private double levelTop, levelBottom;

	private struct Pt
	{
		public double X, Y, Z, NX, NY, NZ, W;
	}

	private static double Smooth(double t)
	{
		t = Math.Clamp(t, 0.0, 1.0);
		return t * t * (3 - 2 * t);
	}

	public static HeadModel? Load(string path)
	{
		try
		{
			if (!System.IO.File.Exists(path))
			{
				return null;
			}

			var xs = new List<double>();
			var ys = new List<double>();
			var zs = new List<double>();
			var tris = new List<int>();
			var inv = CultureInfo.InvariantCulture;

			foreach (string line in System.IO.File.ReadLines(path))
			{
				if (line.Length < 2)
				{
					continue;
				}
				if (line[0] == 'v' && line[1] == ' ')
				{
					string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
					xs.Add(double.Parse(p[1], inv));
					ys.Add(double.Parse(p[2], inv));
					zs.Add(double.Parse(p[3], inv));
				}
				else if (line[0] == 'f' && line[1] == ' ')
				{
					string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
					int n = p.Length - 1;
					var idx = new int[n];
					for (int i = 0; i < n; i++)
					{
						string tok = p[i + 1];
						int slash = tok.IndexOf('/');
						if (slash >= 0)
						{
							tok = tok.Substring(0, slash);
						}
						int k = int.Parse(tok, inv);
						idx[i] = k > 0 ? k - 1 : xs.Count + k;
					}
					// fan triangulation (quads become two triangles)
					for (int i = 1; i + 1 < n; i++)
					{
						tris.Add(idx[0]);
						tris.Add(idx[i]);
						tris.Add(idx[i + 1]);
					}
				}
			}

			if (xs.Count < 3 || tris.Count < 3)
			{
				return null;
			}
			return new HeadModel(xs.ToArray(), ys.ToArray(), zs.ToArray(), tris.ToArray());
		}
		catch
		{
			return null;
		}
	}

	private HeadModel(double[] x, double[] y, double[] z, int[] t)
	{
		int n = x.Length;
		tri = t;
		vw = new double[n];
		vx = new double[n]; vy = new double[n]; vz = new double[n];
		vnx = new double[n]; vny = new double[n]; vnz = new double[n];

		for (int i = 0; i < n; i++)
		{
			// jaw weight, worked out in OBJ units
			// the mouth line dips towards the corners, so the mouth opens like a lens (centre opens, corners stay shut)
			double side = Smooth(Math.Abs(x[i]) / 0.20);   // 0 in the middle of the face, 1 at the sides

			// upper edge of the jaw: in the middle it is the mouth line; at the sides it runs from the corner of the mouth
			// back and UP towards the ear (the jaw line)
			double zc = Math.Clamp(z[i], -0.15, 0.667);
			double jawLine = -0.235 + 0.196 * (0.667 - zc);
			double bLine = MouthY + (jawLine - MouthY) * side;
			double b = Smooth((bLine - y[i]) / (JawSpan + SideSpan * side));

			// lower edge: below the underside of the jaw the skin belongs to the neck and stays put
			double under = -0.44 + 0.16 * Math.Clamp((0.55 - z[i]) / 0.55, 0.0, 1.0);
			double lower = 1.0 - Smooth((under - y[i]) / 0.10);

			// the jaw hinges near the ear: the further forward, the more it moves
			double front = Smooth((z[i] + 0.05) / 0.6);
			double lat = 1.0 - Smooth((Math.Abs(x[i]) - 0.40) / 0.30);
			vw[i] = b * lower * front * lat;

			// then move into hologram space
			vx[i] = x[i] * Scale;
			vy[i] = 1.0 + (y[i] - CrownY) * Scale;
			vz[i] = z[i] * Scale;
		}

		// area weighted vertex normals (cross product of the triangle edges points outwards)
		for (int k = 0; k + 2 < tri.Length; k += 3)
		{
			int a = tri[k], b = tri[k + 1], c = tri[k + 2];
			double e1x = vx[b] - vx[a], e1y = vy[b] - vy[a], e1z = vz[b] - vz[a];
			double e2x = vx[c] - vx[a], e2y = vy[c] - vy[a], e2z = vz[c] - vz[a];
			double cx = e1y * e2z - e1z * e2y;
			double cy = e1z * e2x - e1x * e2z;
			double cz = e1x * e2y - e1y * e2x;
			vnx[a] += cx; vny[a] += cy; vnz[a] += cz;
			vnx[b] += cx; vny[b] += cy; vnz[b] += cz;
			vnx[c] += cx; vny[c] += cy; vnz[c] += cz;
		}
		for (int i = 0; i < n; i++)
		{
			double len = Math.Sqrt(vnx[i] * vnx[i] + vny[i] * vny[i] + vnz[i] * vnz[i]);
			if (len > 1e-12)
			{
				vnx[i] /= len; vny[i] /= len; vnz[i] /= len;
			}
		}
	}

	// Half width of the contour at height y (used for the scan line)
	public double HalfWidthAt(double y)
	{
		if (levelHalf.Length == 0 || levelTop <= levelBottom)
		{
			return 0.6;
		}
		int i = (int)Math.Round((levelTop - y) / (levelTop - levelBottom) * (levelHalf.Length - 1));
		return levelHalf[Math.Clamp(i, 0, levelHalf.Length - 1)];
	}

	// Cut the mesh with 'levels' horizontal planes (from the crown down to the bottom of the bust, or down to yCut).
	// Points closer together than minDist are dropped to keep the line count low.
	public void Slice(int levels, double minDist, double yCut)
	{
		double top = 1.0;
		double fullBottom = double.MaxValue;
		for (int i = 0; i < vy.Length; i++)
		{
			fullBottom = Math.Min(fullBottom, vy[i]);
		}
		fullBottom += 0.005;
		double bottom = Math.Max(fullBottom, yCut);
		int count = Math.Max(8, (int)(levels * (top - bottom) / (top - fullBottom)));

		var ox = new List<double>(); var oy = new List<double>(); var oz = new List<double>();
		var onx = new List<double>(); var ony = new List<double>(); var onz = new List<double>();
		var ow = new List<double>();
		var lrx = new List<double>(); var lry = new List<double>(); var lrz = new List<double>();
		var lsx = new List<double>(); var lsy = new List<double>(); var lsz = new List<double>();
		var starts = new List<int>();
		var counts = new List<int>();
		var half = new double[count];
		long nv = vy.Length;
		var ofill = new List<double>();

		// heights to cut at: the regular levels first, then 2 extra lines between each pair of them inside the jaw zone.
		// The extras fade in while the jaw opens, so the stretched area keeps the same line density.
		var ys = new List<(double y, bool fill)>();
		for (int lv = 0; lv < count; lv++)
		{
			ys.Add((top + (bottom - top) * lv / (count - 1), false));
		}
		double step = (top - bottom) / (count - 1);
		double zoneTop = 1.0 + (-0.04 - CrownY) * Scale, zoneBot = 1.0 + (-0.56 - CrownY) * Scale;
		for (int lv = 0; lv < count; lv++)
		{
			double y0 = top + (bottom - top) * lv / (count - 1);
			if (y0 > zoneTop + step || y0 < zoneBot)
			{
				continue;
			}
			ys.Add((y0 - step / 3.0, true));
			ys.Add((y0 - step * 2.0 / 3.0, true));
		}
		int regular = 0;

		for (int li = 0; li < ys.Count; li++)
		{
			double y = ys[li].y;
			bool isFill = ys[li].fill;
			var map = new Dictionary<long, int>();
			var pts = new List<Pt>();
			var segs = new List<(int a, int b)>();

			int EdgePoint(int a, int b)
			{
				long key = a < b ? a * nv + b : b * nv + a;
				if (map.TryGetValue(key, out int id))
				{
					return id;
				}
				double ya = vy[a] - y, yb = vy[b] - y;
				double u = ya / (ya - yb);
				pts.Add(new Pt
				{
					X = vx[a] + u * (vx[b] - vx[a]),
					Y = y,
					Z = vz[a] + u * (vz[b] - vz[a]),
					NX = vnx[a] + u * (vnx[b] - vnx[a]),
					NY = vny[a] + u * (vny[b] - vny[a]),
					NZ = vnz[a] + u * (vnz[b] - vnz[a]),
					W = vw[a] + u * (vw[b] - vw[a]),
				});
				map[key] = pts.Count - 1;
				return pts.Count - 1;
			}

			for (int t = 0; t + 2 < tri.Length; t += 3)
			{
				int a = tri[t], b = tri[t + 1], c = tri[t + 2];
				bool sa = vy[a] > y, sb = vy[b] > y, sc = vy[c] > y;
				if (sa == sb && sb == sc)
				{
					continue;
				}
				int p0 = -1, p1 = -1;
				if (sa != sb)
				{
					p0 = EdgePoint(a, b);
				}
				if (sb != sc)
				{
					int q = EdgePoint(b, c);
					if (p0 < 0) p0 = q; else p1 = q;
				}
				if (sc != sa)
				{
					int q = EdgePoint(c, a);
					if (p0 < 0) p0 = q; else p1 = q;
				}
				if (p0 >= 0 && p1 >= 0 && p0 != p1)
				{
					segs.Add((p0, p1));
				}
			}

			// link the segments into lines
			var adj = new List<int>?[pts.Count];
			for (int k = 0; k < segs.Count; k++)
			{
				(adj[segs[k].a] ??= new List<int>()).Add(k);
				(adj[segs[k].b] ??= new List<int>()).Add(k);
			}
			var used = new bool[segs.Count];
			var chains = new List<List<int>>();

			List<int> Walk(int start, int seg)
			{
				var ch = new List<int> { start };
				int cur = start;
				while (seg >= 0)
				{
					used[seg] = true;
					var s = segs[seg];
					int next = s.a == cur ? s.b : s.a;
					ch.Add(next);
					cur = next;
					seg = -1;
					var list = adj[cur];
					if (list != null)
					{
						foreach (int k in list)
						{
							if (!used[k])
							{
								seg = k;
								break;
							}
						}
					}
				}
				return ch;
			}

			for (int p = 0; p < pts.Count; p++)
			{
				var list = adj[p];
				if (list != null && list.Count == 1 && !used[list[0]])
				{
					chains.Add(Walk(p, list[0]));   // open lines first
				}
			}
			for (int p = 0; p < pts.Count; p++)
			{
				var list = adj[p];
				if (list == null)
				{
					continue;
				}
				foreach (int k in list)
				{
					if (!used[k])
					{
						chains.Add(Walk(p, k));      // then closed loops
					}
				}
			}

			double maxX = 0.0;
			foreach (var ch in chains)
			{
				if (ch.Count < 3)
				{
					continue;
				}
				int first = ox.Count;
				double lx = 0, lz = 0;
				for (int i = 0; i < ch.Count; i++)
				{
					var p = pts[ch[i]];
					bool keep = i == 0 || i == ch.Count - 1;
					if (!keep)
					{
						double dx = p.X - lx, dz = p.Z - lz;
						keep = dx * dx + dz * dz >= minDist * minDist;
					}
					if (!keep)
					{
						continue;
					}
					lx = p.X; lz = p.Z;
					ox.Add(p.X); oy.Add(p.Y); oz.Add(p.Z);
					onx.Add(p.NX); ony.Add(p.NY); onz.Add(p.NZ);
					ow.Add(p.W);
					ofill.Add(isFill ? Math.Clamp(4.0 * p.W * (1.0 - p.W), 0.0, 1.0) : -1.0);
					LipShapes(p.X, p.Y, p.Z, out double a1, out double a2, out double a3, out double b1, out double b2, out double b3);
					lrx.Add(a1); lry.Add(a2); lrz.Add(a3);
					lsx.Add(b1); lsy.Add(b2); lsz.Add(b3);
					maxX = Math.Max(maxX, Math.Abs(p.X));
				}
				starts.Add(first);
				counts.Add(ox.Count - first);
			}
			if (!isFill)
			{
				half[regular++] = maxX;
			}
		}

		X = ox.ToArray(); Y = oy.ToArray(); Z = oz.ToArray();
		NX = onx.ToArray(); NY = ony.ToArray(); NZ = onz.ToArray();
		W = ow.ToArray();
		FillW = ofill.ToArray();
		LRx = lrx.ToArray(); LRy = lry.ToArray(); LRz = lrz.ToArray();
		LSx = lsx.ToArray(); LSy = lsy.ToArray(); LSz = lsz.ToArray();
		Start = starts.ToArray();
		Count = counts.ToArray();
		Bottom = bottom;
		levelHalf = half;
		levelTop = top;
		levelBottom = bottom;
	}
}
