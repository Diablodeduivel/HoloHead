using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace HoloHead;

// Listens to what a playback device is playing (WASAPI loopback) and exposes
// a loudness value between 0 and 1.
public sealed class AudioLevelMeter : IDisposable
{
	private string? deviceFilter;
	private WasapiLoopbackCapture? capture;
	private volatile float latest;
	private long lastDataTimestamp;
	private volatile float latestBright = 0.5f;
	private float prevSample;

	// Spectral brightness estimate: 0 = dull, low sound ("oo"), 1 = sharp, high sound ("ee", "s").
	// Maps the estimated centre frequency (LowHz .. HighHz, logarithmic) onto 0..1. Edit if vowels look off.
	private const double LowHz = 400.0;
	private const double HighHz = 3000.0;

	// Loudness range mapped to 0..1. Use the Sensitivity slider instead of editing these.
	private const float FloorDb = -55f;
	private const float CeilDb = -10f;

	// Mouth gain, set from the settings window
	public double Sensitivity { get; set; } = 1.0;

	// Fake speech for positioning the hologram (Ctrl+Alt+T)
	public bool TestMode { get; set; }

	// Shown in the tray tooltip
	public string Status { get; private set; } = "not started";

	public AudioLevelMeter(string? deviceFilter)
	{
		this.deviceFilter = deviceFilter;
	}

	// 0..1, 0.5 = neutral. Goes with Level: only meaningful while something is playing.
	public float Bright
	{
		get
		{
			if (TestMode)
			{
				double t = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
				return (float)(0.5 + 0.5 * Math.Sin(t * 3.1));
			}
			double ageMs = (Stopwatch.GetTimestamp() - Interlocked.Read(ref lastDataTimestamp)) * 1000.0 / Stopwatch.Frequency;
			return ageMs > 150 ? 0.5f : latestBright;
		}
	}

	public float Level
	{
		get
		{
			float raw;
			if (TestMode)
			{
				double t = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
				// bursts of "words" with pauses
				double burst = Math.Sin(t * 1.3) > -0.2 ? 1.0 : 0.0;
				double syl = 0.5 + 0.5 * Math.Sin(t * 14.0);
				raw = (float)(burst * (0.35 + 0.55 * syl));
			}
			else
			{
				// Loopback delivers NO buffers while nothing plays -> treat stale data as silence
				double ageMs = (Stopwatch.GetTimestamp() - Interlocked.Read(ref lastDataTimestamp)) * 1000.0 / Stopwatch.Frequency;
				raw = ageMs > 150 ? 0f : latest;
			}
			return (float)Math.Clamp(raw * Sensitivity, 0.0, 1.0);
		}
	}

	// Names of all active playback devices (for the settings window)
	public static List<string> ListDevices()
	{
		var list = new List<string>();
		try
		{
			using var enumerator = new MMDeviceEnumerator();
			foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
			{
				list.Add(d.FriendlyName);
			}
		}
		catch
		{
			// no audio devices -> empty list
		}
		return list;
	}

	public void Restart(string? filter)
	{
		Stop();
		deviceFilter = filter;
		Start();
	}

	public void Start()
	{
		try
		{
			using var enumerator = new MMDeviceEnumerator();
			MMDevice? device = null;

			if (!string.IsNullOrWhiteSpace(deviceFilter))
			{
				foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
				{
					if (d.FriendlyName.Contains(deviceFilter, StringComparison.OrdinalIgnoreCase))
					{
						device = d;
						break;
					}
				}
			}

			device ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

			capture = new WasapiLoopbackCapture(device);
			capture.DataAvailable += OnData;
			capture.StartRecording();
			Status = "listening to: " + device.FriendlyName;
		}
		catch (Exception ex)
		{
			Status = "audio error: " + ex.Message;
		}
	}

	private void Stop()
	{
		try
		{
			capture?.StopRecording();
			capture?.Dispose();
		}
		catch
		{
			// shutting down anyway
		}
		capture = null;
		latest = 0f;
		latestBright = 0.5f;
	}

	private void OnData(object? sender, WaveInEventArgs e)
	{
		var cap = capture;
		if (cap == null || e.BytesRecorded == 0)
		{
			return;
		}

		double sumSq = 0;
		int count = 0;
		double diffSq = 0, monoSq = 0;
		int ch = Math.Max(1, cap.WaveFormat.Channels);
		var bytes = e.Buffer.AsSpan(0, e.BytesRecorded);

		if (cap.WaveFormat.BitsPerSample == 32)
		{
			// shared-mode loopback is normally 32-bit float
			var samples = MemoryMarshal.Cast<byte, float>(bytes);
			foreach (var s in samples)
			{
				sumSq += s * s;
			}
			count = samples.Length;
			for (int i = 0; i < samples.Length; i += ch)
			{
				float s = samples[i];
				double d = s - prevSample;
				diffSq += d * d;
				monoSq += s * s;
				prevSample = s;
			}
		}
		else if (cap.WaveFormat.BitsPerSample == 16)
		{
			var samples = MemoryMarshal.Cast<byte, short>(bytes);
			foreach (var s in samples)
			{
				double f = s / 32768.0;
				sumSq += f * f;
			}
			count = samples.Length;
			for (int i = 0; i < samples.Length; i += ch)
			{
				float s = samples[i] / 32768f;
				double d = s - prevSample;
				diffSq += d * d;
				monoSq += s * s;
				prevSample = s;
			}
		}

		if (count == 0)
		{
			return;
		}

		double rms = Math.Sqrt(sumSq / count);
		double db = 20.0 * Math.Log10(rms + 1e-6);
		latest = (float)Math.Clamp((db - FloorDb) / (CeilDb - FloorDb), 0.0, 1.0);

		// brightness: for a sine wave sqrt(energy of the difference / energy) = 2*pi*f/fs, so this gives a centre frequency
		if (monoSq > 1e-9 && db > FloorDb + 8.0)
		{
			double fEst = cap.WaveFormat.SampleRate / (2.0 * Math.PI) * Math.Sqrt(diffSq / monoSq);
			double b = Math.Clamp(Math.Log2(Math.Max(fEst, 1.0) / LowHz) / Math.Log2(HighHz / LowHz), 0.0, 1.0);
			latestBright = latestBright * 0.6f + (float)b * 0.4f;
		}
		Interlocked.Exchange(ref lastDataTimestamp, Stopwatch.GetTimestamp());
	}

	public void Dispose()
	{
		Stop();
	}
}
