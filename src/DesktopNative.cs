using System;
using System.Runtime.InteropServices;
using System.Text;

internal static class DesktopNative
{
	internal struct Point
	{
		public int x;

		public int y;
	}

	internal struct MouseEvent
	{
		public Point pt;

		public int data;

		public uint flags;

		public uint time;

		public IntPtr extra;
	}

	internal struct DrawItem
	{
		public uint type;

		public uint id;

		public uint index;

		public uint action;

		public uint state;

		public IntPtr window;

		public IntPtr dc;

		public Native.Rect rect;

		public IntPtr data;
	}

	internal delegate IntPtr MouseProc(int code, IntPtr msg, IntPtr data);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr SetWindowsHookEx(int type, MouseProc fn, IntPtr instance, uint thread);

	[DllImport("user32")]
	internal static extern bool UnhookWindowsHookEx(IntPtr hook);

	[DllImport("user32")]
	internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr msg, IntPtr data);

	[DllImport("user32")]
	internal static extern short GetAsyncKeyState(int key);

	[DllImport("user32")]
	internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);

	[DllImport("user32")]
	internal static extern bool UnregisterHotKey(IntPtr h, int id);

	[DllImport("user32")]
	internal static extern IntPtr WindowFromPhysicalPoint(Point pt);

	[DllImport("user32")]
	internal static extern IntPtr WindowFromPoint(Point pt);

	[DllImport("user32")]
	internal static extern IntPtr GetAncestor(IntPtr h, uint flags);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

	[DllImport("user32")]
	internal static extern bool GetCursorPos(out Point pt);

	[DllImport("user32")]
	internal static extern bool GetWindowRect(IntPtr h, out Native.Rect rect);

	[DllImport("user32")]
	internal static extern IntPtr GetFocus();

	[DllImport("user32")]
	internal static extern IntPtr SetFocus(IntPtr h);

	[DllImport("user32")]
	internal static extern bool SetForegroundWindow(IntPtr h);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr FindWindow(string cls, string title);

	[DllImport("user32")]
	internal static extern IntPtr GetForegroundWindow();

	[DllImport("kernel32")]
	internal static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32", CharSet = CharSet.Unicode)]
	internal static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder text, ref int length);

	[DllImport("kernel32")]
	internal static extern bool CloseHandle(IntPtr handle);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

	[DllImport("user32")]
	internal static extern IntPtr LoadIcon(IntPtr module, IntPtr id);

	[DllImport("user32")]
	internal static extern int FillRect(IntPtr dc, ref Native.Rect rect, IntPtr brush);

	[DllImport("user32")]
	internal static extern IntPtr GetSysColorBrush(int color);

	[DllImport("user32")]
	internal static extern uint GetSysColor(int color);

	[DllImport("gdi32")]
	internal static extern uint SetTextColor(IntPtr dc, uint color);

	[DllImport("gdi32")]
	internal static extern int SetBkMode(IntPtr dc, int mode);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int DrawText(IntPtr dc, string text, int length, ref Native.Rect rect, uint format);

	[DllImport("user32")]
	internal static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint frame, IntPtr brush, uint flags);

	[DllImport("user32", EntryPoint = "GetClassLongPtrW")]
	internal static extern IntPtr ClassIcon64(IntPtr h, int index);
}
