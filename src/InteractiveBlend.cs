using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

internal sealed class InteractiveBlend : IDisposable
{
	private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);

	private struct MonitorInfo
	{
		public int size;

		public Native.Rect monitor;

		public Native.Rect work;

		public uint flags;
	}

	internal const uint GeometryMessage = 32772u;

	private const uint LocationChanged = 32779u;

	private readonly IntPtr target;

	private readonly IntPtr panel;

	private readonly WinEventProc onLocation;

	private IntPtr locationHook;

	private bool noticePending;

	private bool geometryDirty;

	private long emptySince = -1L;

	private long failureSince = -1L;

	private IntPtr host;

	private IntPtr lens;

	private static int users;

	private bool initialized;

	private bool visible;

	private Native.Rect last;

	private Native.Rect canvas;

	private bool attached;

	private bool changedTransitions;

	private bool changedBorder;

	private int oldTransitions;

	private int oldBorder;

	private const int Transitions = 3;

	private const int BorderColor = 34;

	private static long Now => Stopwatch.GetTimestamp();

	internal bool Attached => attached;

	internal IntPtr Host => host;

	internal int Percent { get; private set; }

	[DllImport("user32")]
	private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

	[DllImport("user32")]
	private static extern bool UnhookWinEvent(IntPtr hook);

	[DllImport("dwmapi")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	[DllImport("user32")]
	private static extern bool GetClientRect(IntPtr hwnd, out Native.Rect rect);

	[DllImport("user32")]
	private static extern bool ClientToScreen(IntPtr hwnd, ref DesktopNative.Point pt);

	[DllImport("user32")]
	private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

	[DllImport("user32")]
	private static extern IntPtr MonitorFromRect(ref Native.Rect rect, uint flags);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

	[DllImport("user32")]
	private static extern int GetSystemMetrics(int index);

	[DllImport("gdi32")]
	private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

	[DllImport("user32")]
	private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

	[DllImport("Magnification")]
	private static extern bool MagInitialize();

	[DllImport("Magnification")]
	private static extern bool MagUninitialize();

	[DllImport("Magnification")]
	private static extern bool MagSetWindowSource(IntPtr lens, Native.Rect area);

	[DllImport("Magnification")]
	private static extern bool MagSetWindowFilterList(IntPtr lens, uint mode, int count, IntPtr[] windows);

	[DllImport("Magnification")]
	private static extern bool MagSetWindowTransform(IntPtr lens, [In] float[] transform);

	[DllImport("user32")]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32")]
	private static extern IntPtr GetWindow(IntPtr h, uint command);

	[DllImport("user32")]
	private static extern bool GetWindowRect(IntPtr h, out Native.Rect area);

	[DllImport("user32")]
	private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

	[DllImport("user32")]
	private static extern bool InvalidateRect(IntPtr h, IntPtr area, bool erase);

	[DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")]
	private static extern int FrameBounds(IntPtr h, int attribute, out Native.Rect rect, int size);

	private static IntPtr PhysicalCoordinates()
	{
		try
		{
			return SetThreadDpiAwarenessContext((IntPtr)(-3));
		}
		catch (EntryPointNotFoundException)
		{
			return IntPtr.Zero;
		}
	}

	internal InteractiveBlend(IntPtr target, IntPtr panel, IntPtr module, int percent)
	{
		this.target = target;
		this.panel = panel;
		onLocation = NoticeLocation;
		IntPtr intPtr = PhysicalCoordinates();
		try
		{
			if (users == 0 && !MagInitialize())
			{
				throw new InvalidOperationException("无法初始化 Windows 屏幕合成组件。");
			}
			users++;
			initialized = true;
			if (ClientBounds(out var rect) && FrameBounds(target, 9, out var rect2, 16) == 0 && rect.right > rect.left && rect.bottom > rect.top && rect2.right > rect2.left && rect2.bottom > rect2.top && rect.top <= rect2.top + 4 && rect.bottom >= rect2.bottom - 4 && rect.left <= rect2.left + 4 && rect.right >= rect2.right - 4)
			{
				attached = true;
				try
				{
					CreateLayer(module, percent);
					Sync();
				}
				catch (InvalidOperationException)
				{
					DiscardLayer();
					attached = false;
				}
			}
			if (!attached)
			{
				CreateLayer(module, percent);
				Sync();
			}
			changedTransitions = SetReversibleAttribute(3, 1, out oldTransitions);
			if (attached)
			{
				changedBorder = SetReversibleAttribute(34, -2, out oldBorder);
			}
			uint windowThreadProcessId = Native.GetWindowThreadProcessId(target, out var pid);
			if (windowThreadProcessId != 0)
			{
				locationHook = SetWinEventHook(32779u, 32779u, IntPtr.Zero, onLocation, pid, windowThreadProcessId, 2u);
			}
		}
		catch
		{
			Dispose();
			throw;
		}
		finally
		{
			if (intPtr != IntPtr.Zero)
			{
				SetThreadDpiAwarenessContext(intPtr);
			}
		}
	}

	private void CreateLayer(IntPtr module, int percent)
	{
		IntPtr intPtr = IntPtr.Zero;
		if (attached)
		{
			try
			{
				IntPtr windowDpiAwarenessContext = GetWindowDpiAwarenessContext(target);
				if (windowDpiAwarenessContext != IntPtr.Zero)
				{
					intPtr = SetThreadDpiAwarenessContext(windowDpiAwarenessContext);
				}
			}
			catch (EntryPointNotFoundException)
			{
			}
		}
		try
		{
			int ex2 = (attached ? 134742052 : 134742176);
			int style = (attached ? 1174405120 : (-2113929216));
			host = Native.CreateWindowEx(ex2, "STATIC", "", style, 0, 0, 1, 1, target, IntPtr.Zero, module, IntPtr.Zero);
			if (host == IntPtr.Zero)
			{
				throw new InvalidOperationException("无法创建透明层。");
			}
			SetPercent(percent);
			lens = Native.CreateWindowEx(36, "Magnifier", "", 1342177280, 0, 0, 1, 1, host, IntPtr.Zero, module, IntPtr.Zero);
			if (lens == IntPtr.Zero || !MagSetWindowTransform(lens, new float[9] { 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f }))
			{
				throw new InvalidOperationException("无法初始化背景画面。");
			}
			IntPtr[] array = ((!attached) ? new IntPtr[3] { target, host, panel } : new IntPtr[2] { target, panel });
			if (!MagSetWindowFilterList(lens, 0u, array.Length, array))
			{
				throw new InvalidOperationException("Windows 无法分离窗口背景。");
			}
		}
		finally
		{
			if (intPtr != IntPtr.Zero)
			{
				SetThreadDpiAwarenessContext(intPtr);
			}
		}
	}

	private bool ClientBounds(out Native.Rect rect)
	{
		DesktopNative.Point pt = default;
		if (!GetClientRect(target, out rect) || !ClientToScreen(target, ref pt))
		{
			return false;
		}
		rect.right += pt.x;
		rect.bottom += pt.y;
		rect.left = pt.x;
		rect.top = pt.y;
		return true;
	}

	private bool SetReversibleAttribute(int id, int value, out int previous)
	{
		if (Native.DwmGetWindowAttribute(target, id, out previous, 4) == 0 && previous != value)
		{
			return DwmSetWindowAttribute(target, id, ref value, 4) == 0;
		}
		return false;
	}

	private void RestoreAttribute(int id, int installed, int previous)
	{
		if (Native.DwmGetWindowAttribute(target, id, out var val, 4) == 0 && val == installed)
		{
			DwmSetWindowAttribute(target, id, ref previous, 4);
		}
	}

	private void DiscardLayer()
	{
		if (host != IntPtr.Zero)
		{
			Native.DestroyWindow(host);
		}
		host = (lens = IntPtr.Zero);
		last = (canvas = default);
		visible = false;
	}

	private void SyncChild()
	{
		if (!ClientBounds(out var rect))
		{
			throw new InvalidOperationException("无法读取窗口内容区域。");
		}
		if (rect.right <= rect.left || rect.bottom <= rect.top)
		{
			return;
		}
		Native.Rect rect2 = CaptureArea(rect);
		int num = rect2.right - rect2.left;
		int num2 = rect2.bottom - rect2.top;
		if (num <= 0 || num2 <= 0)
		{
			return;
		}
		bool flag = geometryDirty || !Same(canvas, rect2);
		int num3;
		if (!flag && last.left == rect.left)
		{
			num3 = ((last.top != rect.top) ? 1 : 0);
			if (num3 == 0)
			{
				goto IL_00f0;
			}
		}
		else
		{
			num3 = 1;
		}
		if (!Native.SetWindowPos(lens, IntPtr.Zero, rect2.left - rect.left, rect2.top - rect.top, num, num2, flag ? 20u : 21u))
		{
			throw new InvalidOperationException("无法对齐背景。");
		}
		goto IL_00f0;
		IL_00f0:
		if (flag && !MagSetWindowSource(lens, rect2))
		{
			throw new InvalidOperationException("无法读取屏幕背景。");
		}
		if ((flag || !visible || GetWindow(host, 3u) != IntPtr.Zero) && !Native.SetWindowPos(flags: (uint)(0x10 | ((!visible) ? 64 : 0) | ((!flag) ? 3 : 0)), h: host, after: IntPtr.Zero, x: 0, y: 0, width: num, height: num2))
		{
			throw new InvalidOperationException("无法定位随动透明层。");
		}
		canvas = rect2;
		last = rect;
		visible = true;
		geometryDirty = false;
		failureSince = -1L;
		if (num3 != 0)
		{
			Native.RedrawWindow(host, IntPtr.Zero, IntPtr.Zero, 417u);
		}
		else
		{
			InvalidateRect(lens, IntPtr.Zero, erase: false);
		}
	}

	private void NoticeLocation(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time)
	{
		if (!(hook != locationHook) && !(hwnd != target) && obj == 0 && child == 0 && !noticePending)
		{
			noticePending = DesktopNative.PostMessage(panel, 32772u, target, host);
		}
	}

	internal bool TakeGeometryNotice(IntPtr expectedHost)
	{
		if (!noticePending || host != expectedHost)
		{
			return false;
		}
		noticePending = false;
		return true;
	}

	internal bool CanRetry()
	{
		geometryDirty = true;
		if (failureSince < 0)
		{
			failureSince = Now;
		}
		return Now - failureSince < Stopwatch.Frequency / 2;
	}

	internal void SetPercent(int value)
	{
		byte alpha = (byte)(((100 - value) * 255 + 50) / 100);
		if (!Native.SetLayeredWindowAttributes(host, 0u, alpha, 2u))
		{
			throw new InvalidOperationException("无法调节背景混合比例。");
		}
		Percent = value;
	}

	private static bool Same(Native.Rect a, Native.Rect b)
	{
		if (a.left == b.left && a.top == b.top && a.right == b.right)
		{
			return a.bottom == b.bottom;
		}
		return false;
	}

	private static Native.Rect CaptureArea(Native.Rect frame)
	{
		IntPtr monitor = MonitorFromRect(ref frame, 2u);
		MonitorInfo info = new MonitorInfo
		{
			size = Marshal.SizeOf<MonitorInfo>()
		};
		Native.Rect rect = new Native.Rect
		{
			left = GetSystemMetrics(76),
			top = GetSystemMetrics(77)
		};
		rect.right = rect.left + GetSystemMetrics(78);
		rect.bottom = rect.top + GetSystemMetrics(79);
		Native.Rect a = Intersect(frame, rect);
		if (GetMonitorInfo(monitor, ref info) && Same(a, Intersect(a, info.monitor)))
		{
			return info.monitor;
		}
		return rect;
	}

	private static Native.Rect Intersect(Native.Rect a, Native.Rect b)
	{
		return new Native.Rect
		{
			left = Math.Max(a.left, b.left),
			top = Math.Max(a.top, b.top),
			right = Math.Min(a.right, b.right),
			bottom = Math.Min(a.bottom, b.bottom)
		};
	}

	private void SetClip(Native.Rect bounds, Native.Rect frame)
	{
		Native.Rect rect = Intersect(frame, bounds);
		IntPtr intPtr = CreateRectRgn(rect.left - bounds.left, rect.top - bounds.top, Math.Max(rect.left, rect.right) - bounds.left, Math.Max(rect.top, rect.bottom) - bounds.top);
		if (intPtr == IntPtr.Zero)
		{
			throw new InvalidOperationException("无法创建窗口裁剪区域。");
		}
		if (SetWindowRgn(host, intPtr, redraw: false) != 0)
		{
			return;
		}
		Native.DeleteObject(intPtr);
		throw new InvalidOperationException("无法更新窗口裁剪区域。");
	}

	internal void Sync()
	{
		IntPtr intPtr = PhysicalCoordinates();
		try
		{
			if (attached)
			{
				if (!IsIconic(target) && Native.IsWindowVisible(target))
				{
					SyncChild();
				}
				return;
			}
			if (IsIconic(target) || !Native.IsWindowVisible(target) || (Native.DwmGetWindowAttribute(target, 14, out var val, 4) == 0 && val != 0))
			{
				if (visible)
				{
					Native.ShowWindow(host, 0);
				}
				visible = false;
				failureSince = -1L;
				emptySince = -1L;
				return;
			}
			if (FrameBounds(target, 9, out var rect, 16) != 0 && !GetWindowRect(target, out rect))
			{
				throw new InvalidOperationException("无法读取目标窗口的位置。");
			}
			int num = rect.right - rect.left;
			int num2 = rect.bottom - rect.top;
			if (num <= 0 || num2 <= 0)
			{
				if (emptySince < 0)
				{
					emptySince = Now;
				}
				if (visible && Now - emptySince >= Stopwatch.Frequency / 2)
				{
					Native.ShowWindow(host, 0);
					visible = false;
				}
				return;
			}
			emptySince = -1L;
			Native.Rect rect2 = CaptureArea(rect);
			if (rect2.right <= rect2.left || rect2.bottom <= rect2.top)
			{
				return;
			}
			bool flag = geometryDirty || !Same(rect2, canvas);
			bool flag2 = flag || !visible || !Same(last, rect);
			IntPtr intPtr2 = GetWindow(target, 3u);
			if (flag && (!Native.SetWindowPos(lens, IntPtr.Zero, 0, 0, rect2.right - rect2.left, rect2.bottom - rect2.top, 28u) || !MagSetWindowSource(lens, rect2)))
			{
				throw new InvalidOperationException("无法更新屏幕背景。");
			}
			if (flag2)
			{
				SetClip(rect2, rect);
			}
			if (flag || !visible || intPtr2 != host)
			{
				uint num3 = 528u;
				if (!visible)
				{
					num3 |= 0x40;
				}
				if (!flag)
				{
					num3 |= 3;
				}
				if (intPtr2 == host)
				{
					num3 |= 4;
				}
				if (intPtr2 == IntPtr.Zero && (Native.GetWindowLong(target, -20) & 8) != 0)
				{
					intPtr2 = (IntPtr)(-1);
				}
				if (!Native.SetWindowPos(host, intPtr2, rect2.left, rect2.top, rect2.right - rect2.left, rect2.bottom - rect2.top, num3))
				{
					throw new InvalidOperationException("无法定位显示层。");
				}
			}
			geometryDirty = false;
			last = rect;
			canvas = rect2;
			visible = true;
			failureSince = -1L;
			if (flag2)
			{
				Native.RedrawWindow(host, IntPtr.Zero, IntPtr.Zero, 417u);
			}
			else
			{
				InvalidateRect(lens, IntPtr.Zero, erase: false);
			}
		}
		finally
		{
			if (intPtr != IntPtr.Zero)
			{
				SetThreadDpiAwarenessContext(intPtr);
			}
		}
	}

	public void Dispose()
	{
		if (locationHook != IntPtr.Zero)
		{
			UnhookWinEvent(locationHook);
			locationHook = IntPtr.Zero;
		}
		noticePending = false;
		if ((changedTransitions || changedBorder) && Program.OwnsBlend(target))
		{
			if (changedTransitions)
			{
				RestoreAttribute(3, 1, oldTransitions);
			}
			if (changedBorder)
			{
				RestoreAttribute(34, -2, oldBorder);
			}
		}
		changedTransitions = (changedBorder = false);
		DiscardLayer();
		if (initialized)
		{
			if (--users == 0)
			{
				MagUninitialize();
			}
			initialized = false;
		}
	}
}
