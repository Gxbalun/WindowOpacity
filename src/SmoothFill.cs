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
	private static extern int GdipCreateSolidFill(uint argb, out IntPtr brush);

	[DllImport("gdiplus")]
	private static extern int GdipCreatePath(int mode, out IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipAddPathArc(IntPtr path, float x, float y, float w, float h, float start, float sweep);

	[DllImport("gdiplus")]
	private static extern int GdipClosePathFigure(IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipFillPath(IntPtr g, IntPtr brush, IntPtr path);

	[DllImport("gdiplus")]
	private static extern int GdipFillEllipse(IntPtr g, IntPtr brush, float x, float y, float w, float h);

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

	internal static void Draw(IntPtr dc, Native.Rect r, uint color, int diameter)
	{
		int num = r.right - r.left;
		int num2 = r.bottom - r.top;
		int num3 = Math.Min(diameter, Math.Min(num, num2));
		if (num3 <= 0)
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
			if (GdipCreateSolidFill(0xFF000000u | ((color & 0xFF) << 16) | (color & 0xFF00) | ((color >> 16) & 0xFF), out brush) == 0)
			{
				if (num3 == num && num3 == num2)
				{
					GdipFillEllipse(g, brush, r.left, r.top, num, num2);
				}
				else if (GdipCreatePath(0, out path) == 0)
				{
					GdipAddPathArc(path, r.left, r.top, num3, num3, 180f, 90f);
					GdipAddPathArc(path, r.right - num3, r.top, num3, num3, 270f, 90f);
					GdipAddPathArc(path, r.right - num3, r.bottom - num3, num3, num3, 0f, 90f);
					GdipAddPathArc(path, r.left, r.bottom - num3, num3, num3, 90f, 90f);
					GdipClosePathFigure(path);
					GdipFillPath(g, brush, path);
				}
			}
		}
		finally
		{
			if (path != IntPtr.Zero)
			{
				GdipDeletePath(path);
			}
			if (brush != IntPtr.Zero)
			{
				GdipDeleteBrush(brush);
			}
			GdipDeleteGraphics(g);
		}
	}
}
