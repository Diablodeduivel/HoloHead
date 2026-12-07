using System.IO;

namespace HoloHead;

// A rigged head (Head.rig, made from a FaceNinja GLB): skin + teeth with ARKit blendshape deltas.
// The mesh is cut into contour lines ONCE at rest. Every frame the points of those lines are moved by the
// blendshapes, so the lines follow the jaw, lips and cheeks like a real face does.
public sealed class RigModel
{
	// ARKit shape names stored in Head.rig (same order as in the file)
	private string[] names = Array.Empty<string>();

	private sealed class Part
	{
		public int NV, NT;
		public float[] P = Array.Empty<float>();      // positions xyz
		public float[] N = Array.Empty<float>();      // normals xyz
		public int[] Tri = Array.Empty<int>();
		public float[] Scale = Array.Empty<float>();  // per shape: int16 -> float factor
		public short[][] D = Array.Empty<short[]>();  // per shape: deltas xyz
	}

	private Part skin = new();
	private Part teeth = new();

	// ---- result of Slice() (same idea as HeadModel) ----
	public double[] X = Array.Empty<double>();   // current (animated) positions, filled by Animate()
	public double[] Y = Array.Empty<double>();
	public double[] Z = Array.Empty<double>();
	public double[] NX = Array.Empty<double>();
	public double[] NY = Array.Empty<double>();
	public double[] NZ = Array.Empty<double>();
	public double[] FillW = Array.Empty<double>();   // -1 = skin, 1 = teeth (teeth are only shown while the mouth is open)
	public int[] Start = Array.Empty<int>();
	public int[] Count = Array.Empty<int>();
	public double Bottom;

	private double[] x0 = Array.Empty<double>(), y0 = Array.Empty<double>(), z0 = Array.Empty<double>();
	private float[][] dx = Array.Empty<float[]>(), dy = Array.Empty<float[]>(), dz = Array.Empty<float[]>();
	private double[] halfW = Array.Empty<double>();
	private double hwTop, hwBottom;

	// closed-eyelid line of each eye: outer, centre, inner corner (xyz) for the left eye, then the same for the right eye; empty if missing
	public double[] EyePts = Array.Empty<double>();

	public int ShapeCount => names.Length;

	public int IndexOf(string name) => Array.IndexOf(names, name);

	public static RigModel? Load(string path)
	{
		try
		{
			if (!System.IO.File.Exists(path))
			{
				return null;
			}
			byte[] data = System.IO.File.ReadAllBytes(path);
			var m = new RigModel();
			int pos = 0;
			if (data.Length < 8 || data[0] != (byte)'R' || data[1] != (byte)'I' || data[2] != (byte)'G' || data[3] != (byte)'1')
			{
				return null;
			}
			pos = 4;
			int ns = BitConverter.ToInt32(data, pos); pos += 4;
			m.names = new string[ns];
			for (int i = 0; i < ns; i++)
			{
				int len = BitConverter.ToInt32(data, pos); pos += 4;
				m.names[i] = System.Text.Encoding.UTF8.GetString(data, pos, len);
				pos += len;
			}
			m.skin = ReadPart(data, ref pos, ns);
			m.teeth = ReadPart(data, ref pos, ns);
			if (pos + 4 + 72 <= data.Length && data[pos] == (byte)'E' && data[pos + 1] == (byte)'Y' && data[pos + 2] == (byte)'E' && data[pos + 3] == (byte)'1')
			{
				pos += 4;
				m.EyePts = new double[18];
				for (int i = 0; i < 18; i++)
				{
					m.EyePts[i] = BitConverter.ToSingle(data, pos);
					pos += 4;
				}
			}
			m.BuildHalfWidth();
			return m;
		}
		catch
		{
			return null;
		}
	}

	private static Part ReadPart(byte[] data, ref int pos, int ns)
	{
		var p = new Part();
		p.NV = BitConverter.ToInt32(data, pos); pos += 4;
		p.NT = BitConverter.ToInt32(data, pos); pos += 4;
		p.P = new float[p.NV * 3];
		Buffer.BlockCopy(data, pos, p.P, 0, p.NV * 12); pos += p.NV * 12;
		p.N = new float[p.NV * 3];
		Buffer.BlockCopy(data, pos, p.N, 0, p.NV * 12); pos += p.NV * 12;
		p.Tri = new int[p.NT * 3];
		Buffer.BlockCopy(data, pos, p.Tri, 0, p.NT * 12); pos += p.NT * 12;
		p.Scale = new float[ns];
		p.D = new short[ns][];
		for (int s = 0; s < ns; s++)
		{
			p.Scale[s] = BitConverter.ToSingle(data, pos); pos += 4;
			p.D[s] = new short[p.NV * 3];
			Buffer.BlockCopy(data, pos, p.D[s], 0, p.NV * 6); pos += p.NV * 6;
		}
		return p;
	}

	private void BuildHalfWidth()
	{
		hwTop = double.MinValue;
		hwBottom = double.MaxValue;
		for (int i = 0; i < skin.NV; i++)
		{
			double y = skin.P[i * 3 + 1];
			hwTop = Math.Max(hwTop, y);
			hwBottom = Math.Min(hwBottom, y);
		}
		halfW = new double[256];
		for (int i = 0; i < skin.NV; i++)
		{
			double y = skin.P[i * 3 + 1];
			int b = (int)Math.Clamp((hwTop - y) / (hwTop - hwBottom) * 255.0, 0, 255);
			halfW[b] = Math.Max(halfW[b], Math.Abs(skin.P[i * 3]));
		}
		for (int i = 1; i < 256; i++)
		{
			if (halfW[i] == 0) halfW[i] = halfW[i - 1];
		}
	}

	public double HalfWidthAt(double y)
	{
		if (halfW.Length == 0) return 0.5;
		int b = (int)Math.Clamp((hwTop - y) / (hwTop - hwBottom) * 255.0, 0, 255);
		return halfW[b];
	}

	// ------------------------------------------------------------------
	public void Slice(int levels, double minDist, double yCut)
	{
		int ns = names.Length;
		var ax = new List<double>(); var ay = new List<double>(); var az = new List<double>();
		var anx = new List<double>(); var any = new List<double>(); var anz = new List<double>();
		var afw = new List<double>();
		var starts = new List<int>(); var counts = new List<int>();
		var sdx = new List<float>[ns]; var sdy = new List<float>[ns]; var sdz = new List<float>[ns];
		for (int s = 0; s < ns; s++) { sdx[s] = new List<float>(); sdy[s] = new List<float>(); sdz[s] = new List<float>(); }

		double top = hwTop;
		double bottom = Math.Max(hwBottom, yCut);
		Bottom = bottom;

		for (int i = 0; i < levels; i++)
		{
			double y = top - (i + 0.5) * (top - bottom) / levels;
			SlicePart(skin, y, minDist, -1.0, ns, ax, ay, az, anx, any, anz, afw, starts, counts, sdx, sdy, sdz);
			SlicePart(teeth, y, minDist, 1.0, ns, ax, ay, az, anx, any, anz, afw, starts, counts, sdx, sdy, sdz);
		}

		X = ax.ToArray(); Y = ay.ToArray(); Z = az.ToArray();
		x0 = (double[])X.Clone(); y0 = (double[])Y.Clone(); z0 = (double[])Z.Clone();
		NX = anx.ToArray(); NY = any.ToArray(); NZ = anz.ToArray();
		FillW = afw.ToArray();
		Start = starts.ToArray(); Count = counts.ToArray();
		dx = new float[ns][]; dy = new float[ns][]; dz = new float[ns][];
		for (int s = 0; s < ns; s++)
		{
			dx[s] = sdx[s].ToArray(); dy[s] = sdy[s].ToArray(); dz[s] = sdz[s].ToArray();
		}
	}

	private void SlicePart(Part p, double y, double minDist, double tag, int ns,
		List<double> ax, List<double> ay, List<double> az, List<double> anx, List<double> any, List<double> anz,
		List<double> afw, List<int> starts, List<int> counts,
		List<float>[] sdx, List<float>[] sdy, List<float>[] sdz)
	{
		var keyToPt = new Dictionary<long, int>();
		var pa = new List<int>(); var pb = new List<int>(); var pu = new List<double>();
		var sa = new List<int>(); var sb = new List<int>();

		for (int t = 0; t < p.NT; t++)
		{
			int i0 = p.Tri[t * 3], i1 = p.Tri[t * 3 + 1], i2 = p.Tri[t * 3 + 2];
			double y0v = p.P[i0 * 3 + 1], y1v = p.P[i1 * 3 + 1], y2v = p.P[i2 * 3 + 1];
			bool u0 = y0v > y, u1 = y1v > y, u2 = y2v > y;
			if (u0 == u1 && u1 == u2) continue;

			int first = -1, second = -1;
			for (int e = 0; e < 3; e++)
			{
				int a = e == 0 ? i0 : e == 1 ? i1 : i2;
				int b = e == 0 ? i1 : e == 1 ? i2 : i0;
				bool ua = e == 0 ? u0 : e == 1 ? u1 : u2;
				bool ub = e == 0 ? u1 : e == 1 ? u2 : u0;
				if (ua == ub) continue;
				int lo = Math.Min(a, b), hi = Math.Max(a, b);
				long key = (long)lo * p.NV + hi;
				if (!keyToPt.TryGetValue(key, out int id))
				{
					double ya = p.P[a * 3 + 1] - y, yb = p.P[b * 3 + 1] - y;
					id = pa.Count;
					pa.Add(a); pb.Add(b); pu.Add(ya / (ya - yb));
					keyToPt[key] = id;
				}
				if (first < 0) first = id; else second = id;
			}
			if (first >= 0 && second >= 0 && first != second)
			{
				sa.Add(first); sb.Add(second);
			}
		}
		if (sa.Count == 0) return;

		int np = pa.Count;
		var adj = new List<int>[np];
		for (int k = 0; k < sa.Count; k++)
		{
			(adj[sa[k]] ??= new List<int>()).Add(k);
			(adj[sb[k]] ??= new List<int>()).Add(k);
		}
		var used = new bool[sa.Count];
		var chains = new List<List<int>>();

		// open chains first, then loops
		for (int pt = 0; pt < np; pt++)
		{
			if (adj[pt] != null && adj[pt].Count == 1 && !used[adj[pt][0]])
			{
				chains.Add(Walk(pt, adj[pt][0], sa, sb, adj, used));
			}
		}
		for (int pt = 0; pt < np; pt++)
		{
			if (adj[pt] == null) continue;
			foreach (int k in adj[pt])
			{
				if (!used[k])
				{
					chains.Add(Walk(pt, k, sa, sb, adj, used));
				}
			}
		}

		foreach (var ch in chains)
		{
			if (ch.Count < 2) continue;
			int begin = ax.Count;
			double lastX = 0, lastY = 0, lastZ = 0;
			for (int ci = 0; ci < ch.Count; ci++)
			{
				int id = ch[ci];
				int a = pa[id], b = pb[id];
				float u = (float)pu[id];
				double px = p.P[a * 3] + u * (p.P[b * 3] - p.P[a * 3]);
				double py = p.P[a * 3 + 1] + u * (p.P[b * 3 + 1] - p.P[a * 3 + 1]);
				double pz = p.P[a * 3 + 2] + u * (p.P[b * 3 + 2] - p.P[a * 3 + 2]);
				if (ci > 0 && ci < ch.Count - 1)
				{
					double ddx = px - lastX, ddy = py - lastY, ddz = pz - lastZ;
					if (ddx * ddx + ddy * ddy + ddz * ddz < minDist * minDist) continue;
				}
				lastX = px; lastY = py; lastZ = pz;

				double nxv = p.N[a * 3] + u * (p.N[b * 3] - p.N[a * 3]);
				double nyv = p.N[a * 3 + 1] + u * (p.N[b * 3 + 1] - p.N[a * 3 + 1]);
				double nzv = p.N[a * 3 + 2] + u * (p.N[b * 3 + 2] - p.N[a * 3 + 2]);
				double nl = Math.Sqrt(nxv * nxv + nyv * nyv + nzv * nzv);
				if (nl < 1e-9) nl = 1;

				ax.Add(px); ay.Add(py); az.Add(pz);
				anx.Add(nxv / nl); any.Add(nyv / nl); anz.Add(nzv / nl);
				afw.Add(tag);
				for (int s = 0; s < ns; s++)
				{
					short[] d = p.D[s];
					float sc = p.Scale[s];
					sdx[s].Add(sc * (d[a * 3] + u * (d[b * 3] - d[a * 3])));
					sdy[s].Add(sc * (d[a * 3 + 1] + u * (d[b * 3 + 1] - d[a * 3 + 1])));
					sdz[s].Add(sc * (d[a * 3 + 2] + u * (d[b * 3 + 2] - d[a * 3 + 2])));
				}
			}
			int cnt = ax.Count - begin;
			if (cnt >= 2)
			{
				starts.Add(begin);
				counts.Add(cnt);
			}
			else
			{
				// not enough points kept: drop them again
				int rem = ax.Count - begin;
				ax.RemoveRange(begin, rem); ay.RemoveRange(begin, rem); az.RemoveRange(begin, rem);
				anx.RemoveRange(begin, rem); any.RemoveRange(begin, rem); anz.RemoveRange(begin, rem);
				afw.RemoveRange(begin, rem);
				for (int s = 0; s < ns; s++)
				{
					sdx[s].RemoveRange(begin, rem); sdy[s].RemoveRange(begin, rem); sdz[s].RemoveRange(begin, rem);
				}
			}
		}
	}

	private static List<int> Walk(int start, int firstSeg, List<int> sa, List<int> sb, List<int>[] adj, bool[] used)
	{
		var ch = new List<int> { start };
		int cur = start;
		int seg = firstSeg;
		while (seg >= 0)
		{
			used[seg] = true;
			int nxt = sa[seg] == cur ? sb[seg] : sa[seg];
			ch.Add(nxt);
			cur = nxt;
			seg = -1;
			foreach (int k in adj[cur])
			{
				if (!used[k]) { seg = k; break; }
			}
		}
		return ch;
	}

	// ------------------------------------------------------------------
	// w[i] = weight (0..1) of shape i (same order as names). Moves the slice points from their rest positions.
	public void Animate(double[] w)
	{
		int n = X.Length;
		Array.Copy(x0, X, n);
		Array.Copy(y0, Y, n);
		Array.Copy(z0, Z, n);
		for (int s = 0; s < w.Length && s < dx.Length; s++)
		{
			double ws = w[s];
			if (Math.Abs(ws) < 0.002) continue;
			float[] ddx = dx[s], ddy = dy[s], ddz = dz[s];
			for (int k = 0; k < n; k++)
			{
				X[k] += ws * ddx[k];
				Y[k] += ws * ddy[k];
				Z[k] += ws * ddz[k];
			}
		}
	}
}
