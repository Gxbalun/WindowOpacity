using System;
using System.Runtime.InteropServices;

internal static class SmoothFill
{
	private struct Startup
	{
		public uint version;

		public IntPtr callback;

		public int noThread;

		public int noCodecs;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct RectF
	{
		public float x;

		public float y;

		public float w;

		public float h;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct PointF
	{
		public float x;

		public float y;
	}

	private static UIntPtr token;

	[DllImport("gdiplus")]
	private static extern int GdiplusStartup(out UIntPtr token, ref Startup input, IntPtr output);

	[DllImport("gdiplus")]
	private static extern void GdiplusShutdown(UIntPtr token);

	[DllImport("gdiplus")]
	private static extern int GdipCreateFromHDC(IntPtr dc, out IntPtr g);

	[DllImport("gdiplus")]
	private static extern int GdipSetSmoothingMode(IntPtr g, int mode);

	[DllImport("gdiplus")]
	private static extern int GdipSetPixelOffsetMode(IntPtr g, int mode);

	[DllImport("gdiplus")]
	private static extern int GdipSetClipPath(IntPtr g, IntPtr path, int combineMode);

	[DllImport("gdiplus")]
	private static extern int GdipCreateSolidFill(uint argb, out IntPtr brush);

	[DllImport("gdiplus")]
	private static extern int GdipCreateLineBrushFromRectWithAngle(ref RectF rect, uint color1, uint color2, float angle, bool isAngleScalable, int wrapMode, out IntPtr brush);

	[DllImport("gdiplus")]
	private static extern int GdipCreatePathGradientFromPath(IntPtr path, out IntPtr brush);

	[DllImport("gdiplus")]
	private static extern int GdipSetPathGradientCenterColor(IntPtr brush, uint argb);

	[DllImport("gdiplus")]
	private static extern int GdipSetPathGradientSurroundColorsWithCount(IntPtr brush, uint[] colors, ref int count);

	[DllImport("gdiplus")]
	private static extern int GdipCreatePen1(uint argb, float width, int unit, out IntPtr pen);

	[DllImport("gdiplus")]
	private static extern int GdipSetPenLineCap197819(IntPtr pen, int startCap, int endCap, int dashCap);

	[DllImport("gdiplus")]
	private static extern int GdipSetPenLineJoin(IntPtr pen, int lineJoin);

	[DllImport("gdiplus")]
	private static extern int GdipDeletePen(IntPtr pen);

	[DllImport("gdiplus")]
	private static extern int GdipCreatePath(int mode, out IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipAddPathArc(IntPtr path, float x, float y, float w, float h, float start, float sweep);

	[DllImport("gdiplus")]
	private static extern int GdipAddPathEllipse(IntPtr path, float x, float y, float w, float h);

	[DllImport("gdiplus")]
	private static extern int GdipAddPathPolygon(IntPtr path, PointF[] points, int count);

	[DllImport("gdiplus")]
	private static extern int GdipClosePathFigure(IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipFillPath(IntPtr g, IntPtr brush, IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipDrawPath(IntPtr g, IntPtr pen, IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipFillEllipse(IntPtr g, IntPtr brush, float x, float y, float w, float h);

	[DllImport("gdiplus")]
	private static extern int GdipDrawEllipse(IntPtr g, IntPtr pen, float x, float y, float w, float h);

	[DllImport("gdiplus")]
	private static extern int GdipDrawLines(IntPtr g, IntPtr pen, PointF[] points, int count);

	[DllImport("gdiplus")]
	private static extern int GdipDeletePath(IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipDeleteBrush(IntPtr brush);

	[DllImport("gdiplus")]
	private static extern int GdipDeleteGraphics(IntPtr g);

	internal static void Start()
	{
		Startup input = new Startup
		{
			version = 1u
		};
		if (GdiplusStartup(out token, ref input, IntPtr.Zero) != 0)
		{
			throw new InvalidOperationException("无法初始化界面绘图。");
		}
	}

	internal static void Stop()
	{
		if (token != UIntPtr.Zero)
		{
			GdiplusShutdown(token);
		}
	}

	private static uint Argb(uint colorRef, byte alpha = 255)
	{
		return ((uint)alpha << 24) | ((colorRef & 0xFF) << 16) | (colorRef & 0xFF00) | ((colorRef >> 16) & 0xFF);
	}

	private static IntPtr MakeRoundPath(float x, float y, float w, float h, float d)
	{
		if (GdipCreatePath(0, out var path) != 0)
		{
			return IntPtr.Zero;
		}
		float num = Math.Min(d, Math.Min(w, h));
		if (num <= 0.5f)
		{
			GdipAddPathPolygon(path, new PointF[4]
			{
				new PointF { x = x, y = y },
				new PointF { x = x + w, y = y },
				new PointF { x = x + w, y = y + h },
				new PointF { x = x, y = y + h }
			}, 4);
		}
		else
		{
			GdipAddPathArc(path, x, y, num, num, 180f, 90f);
			GdipAddPathArc(path, x + w - num, y, num, num, 270f, 90f);
			GdipAddPathArc(path, x + w - num, y + h - num, num, num, 0f, 90f);
			GdipAddPathArc(path, x, y + h - num, num, num, 90f, 90f);
		}
		GdipClosePathFigure(path);
		return path;
	}

	internal static void Draw(IntPtr dc, Native.Rect r, uint color, int diameter, byte alpha = 255)
	{
		int w = r.right - r.left;
		int h = r.bottom - r.top;
		if (w <= 0 || h <= 0)
		{
			return;
		}
		int d = Math.Min(diameter, Math.Min(w, h));
		IntPtr brush = IntPtr.Zero;
		IntPtr path = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			if (GdipCreateSolidFill(Argb(color, alpha), out brush) == 0)
			{
				if (d == w && d == h)
				{
					GdipFillEllipse(g, brush, r.left, r.top, w, h);
				}
				else
				{
					path = MakeRoundPath(r.left, r.top, w, h, d);
					if (path != IntPtr.Zero)
					{
						GdipFillPath(g, brush, path);
					}
				}
			}
		}
		finally
		{
			if (path != IntPtr.Zero) GdipDeletePath(path);
			if (brush != IntPtr.Zero) GdipDeleteBrush(brush);
			GdipDeleteGraphics(g);
		}
	}

	internal static void Stroke(IntPtr dc, Native.Rect r, uint color, int diameter, float width = 1f, byte alpha = 255)
	{
		float w = r.right - r.left - width;
		float h = r.bottom - r.top - width;
		if (w <= 0f || h <= 0f)
		{
			return;
		}
		IntPtr pen = IntPtr.Zero;
		IntPtr path = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			if (GdipCreatePen1(Argb(color, alpha), width, 2, out pen) == 0)
			{
				float x = r.left + width * 0.5f;
				float y = r.top + width * 0.5f;
				path = MakeRoundPath(x, y, w, h, Math.Max(0f, diameter - width));
				if (path != IntPtr.Zero)
				{
					GdipDrawPath(g, pen, path);
				}
			}
		}
		finally
		{
			if (path != IntPtr.Zero) GdipDeletePath(path);
			if (pen != IntPtr.Zero) GdipDeletePen(pen);
			GdipDeleteGraphics(g);
		}
	}

	internal static void Gradient(IntPtr dc, Native.Rect r, uint color1, uint color2, int diameter, float angle = 0f, byte alpha = 255)
	{
		int w = r.right - r.left;
		int h = r.bottom - r.top;
		if (w <= 0 || h <= 0)
		{
			return;
		}
		IntPtr brush = IntPtr.Zero;
		IntPtr path = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			RectF rf = new RectF { x = r.left, y = r.top, w = w, h = h };
			if (GdipCreateLineBrushFromRectWithAngle(ref rf, Argb(color1, alpha), Argb(color2, alpha), angle, false, 3, out brush) == 0)
			{
				path = MakeRoundPath(r.left, r.top, w, h, Math.Min(diameter, Math.Min(w, h)));
				if (path != IntPtr.Zero)
				{
					GdipFillPath(g, brush, path);
				}
			}
		}
		finally
		{
			if (path != IntPtr.Zero) GdipDeletePath(path);
			if (brush != IntPtr.Zero) GdipDeleteBrush(brush);
			GdipDeleteGraphics(g);
		}
	}

	internal static void Glow(IntPtr dc, Native.Rect clipRect, int clipDiameter, float cx, float cy, float radius, uint color, byte centerAlpha)
	{
		if (radius <= 1f)
		{
			return;
		}
		IntPtr clipPath = IntPtr.Zero;
		IntPtr glowPath = IntPtr.Zero;
		IntPtr brush = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			clipPath = MakeRoundPath(clipRect.left, clipRect.top, clipRect.right - clipRect.left, clipRect.bottom - clipRect.top, clipDiameter);
			if (clipPath != IntPtr.Zero)
			{
				GdipSetClipPath(g, clipPath, 0);
			}
			if (GdipCreatePath(0, out glowPath) == 0)
			{
				GdipAddPathEllipse(glowPath, cx - radius, cy - radius, radius * 2f, radius * 2f);
				if (GdipCreatePathGradientFromPath(glowPath, out brush) == 0)
				{
					GdipSetPathGradientCenterColor(brush, Argb(color, centerAlpha));
					uint[] surround = new uint[1] { Argb(color, 0) };
					int count = 1;
					GdipSetPathGradientSurroundColorsWithCount(brush, surround, ref count);
					GdipFillPath(g, brush, glowPath);
				}
			}
		}
		finally
		{
			if (brush != IntPtr.Zero) GdipDeleteBrush(brush);
			if (glowPath != IntPtr.Zero) GdipDeletePath(glowPath);
			if (clipPath != IntPtr.Zero) GdipDeletePath(clipPath);
			GdipDeleteGraphics(g);
		}
	}

	internal static void DrawGear(IntPtr dc, Native.Rect r, uint color, uint bgHoleColor)
	{
		float w = r.right - r.left;
		float h = r.bottom - r.top;
		float size = Math.Min(w, h);
		if (size <= 4f)
		{
			return;
		}
		float cx = (r.left + r.right) * 0.5f;
		float cy = (r.top + r.bottom) * 0.5f;
		float rOuter = size * 0.45f;
		float rInner = size * 0.33f;
		float rHole = size * 0.16f;
		const int teeth = 8;
		PointF[] pts = new PointF[teeth * 4];
		double step = Math.PI * 2.0 / teeth;
		for (int i = 0; i < teeth; i++)
		{
			double a0 = i * step - Math.PI / 2.0;
			double a1 = a0 + step * 0.18;
			double a2 = a0 + step * 0.46;
			double a3 = a0 + step * 0.64;
			pts[i * 4 + 0] = new PointF { x = cx + (float)(Math.Cos(a0) * rInner), y = cy + (float)(Math.Sin(a0) * rInner) };
			pts[i * 4 + 1] = new PointF { x = cx + (float)(Math.Cos(a1) * rOuter), y = cy + (float)(Math.Sin(a1) * rOuter) };
			pts[i * 4 + 2] = new PointF { x = cx + (float)(Math.Cos(a2) * rOuter), y = cy + (float)(Math.Sin(a2) * rOuter) };
			pts[i * 4 + 3] = new PointF { x = cx + (float)(Math.Cos(a3) * rInner), y = cy + (float)(Math.Sin(a3) * rInner) };
		}

		IntPtr path = IntPtr.Zero;
		IntPtr fillBrush = IntPtr.Zero;
		IntPtr holeBrush = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			if (GdipCreatePath(0, out path) == 0 && GdipCreateSolidFill(Argb(color), out fillBrush) == 0)
			{
				GdipAddPathPolygon(path, pts, pts.Length);
				GdipClosePathFigure(path);
				GdipFillPath(g, fillBrush, path);
				if (GdipCreateSolidFill(Argb(bgHoleColor), out holeBrush) == 0)
				{
					GdipFillEllipse(g, holeBrush, cx - rHole, cy - rHole, rHole * 2f, rHole * 2f);
				}
			}
		}
		finally
		{
			if (holeBrush != IntPtr.Zero) GdipDeleteBrush(holeBrush);
			if (fillBrush != IntPtr.Zero) GdipDeleteBrush(fillBrush);
			if (path != IntPtr.Zero) GdipDeletePath(path);
			GdipDeleteGraphics(g);
		}
	}

	internal static void DrawCheckMark(IntPtr dc, Native.Rect r, uint color, float strokeWidth)
	{
		float w = r.right - r.left;
		float h = r.bottom - r.top;
		if (w <= 4f || h <= 4f)
		{
			return;
		}
		PointF[] pts = new PointF[3]
		{
			new PointF { x = r.left + w * 0.24f, y = r.top + h * 0.52f },
			new PointF { x = r.left + w * 0.43f, y = r.top + h * 0.72f },
			new PointF { x = r.left + w * 0.77f, y = r.top + h * 0.30f }
		};
		IntPtr pen = IntPtr.Zero;
		if (GdipCreateFromHDC(dc, out var g) != 0)
		{
			return;
		}
		try
		{
			GdipSetSmoothingMode(g, 4);
			GdipSetPixelOffsetMode(g, 4);
			if (GdipCreatePen1(Argb(color), strokeWidth, 2, out pen) == 0)
			{
				GdipSetPenLineCap197819(pen, 2, 2, 2);
				GdipSetPenLineJoin(pen, 2);
				GdipDrawLines(g, pen, pts, 3);
			}
		}
		finally
		{
			if (pen != IntPtr.Zero) GdipDeletePen(pen);
			GdipDeleteGraphics(g);
		}
	}

	internal static void DrawToggle(IntPtr dc, Native.Rect r, bool isOn, uint accent1, uint accent2, uint offBg, uint offBorder, uint knobOff)
	{
		int h = r.bottom - r.top;
		if (h <= 4)
		{
			return;
		}
		if (isOn)
		{
			Gradient(dc, r, accent1, accent2, h, 0f);
		}
		else
		{
			Draw(dc, r, offBg, h);
			Stroke(dc, r, offBorder, h, 1f);
		}
		int pad = Math.Max(2, h / 7);
		int knob = h - pad * 2;
		int kx = isOn ? (r.right - pad - knob) : (r.left + pad);
		Native.Rect kr = new Native.Rect { left = kx, top = r.top + pad, right = kx + knob, bottom = r.top + pad + knob };
		Draw(dc, kr, isOn ? 0xFFFFFFu : knobOff, knob);
	}

	internal static void DrawAppLogo(IntPtr dc, Native.Rect r, uint accent1, uint accent2)
	{
		int w = r.right - r.left;
		int h = r.bottom - r.top;
		if (w <= 4 || h <= 4)
		{
			return;
		}
		Gradient(dc, r, accent1, accent2, Math.Max(4, w / 2), 45f);
		Native.Rect b1 = new Native.Rect
		{
			left = r.left + (int)(w * 0.18f),
			top = r.top + (int)(h * 0.22f),
			right = r.left + (int)(w * 0.64f),
			bottom = r.top + (int)(h * 0.62f)
		};
		Native.Rect b2 = new Native.Rect
		{
			left = r.left + (int)(w * 0.36f),
			top = r.top + (int)(h * 0.38f),
			right = r.left + (int)(w * 0.82f),
			bottom = r.top + (int)(h * 0.78f)
		};
		Draw(dc, b1, 0xFFFFFFu, 4, 120);
		Draw(dc, b2, 0xFFFFFFu, 4, 240);
	}
}
