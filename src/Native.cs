using System;
using System.Runtime.InteropServices;
using System.Text;

internal static class Native
{
	internal delegate IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

	internal delegate bool Enumerator(IntPtr h, IntPtr context);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	internal struct WindowClass
	{
		public uint style;

		public WindowProc proc;

		public int classExtra;

		public int windowExtra;

		public IntPtr instance;

		public IntPtr icon;

		public IntPtr cursor;

		public IntPtr background;

		public string menu;

		public string name;
	}

	internal struct Message
	{
		public IntPtr hwnd;

		public uint msg;

		public IntPtr w;

		public IntPtr l;

		public uint time;

		public int x;

		public int y;

		public uint privateData;
	}

	internal struct Rect
	{
		public int left;

		public int top;

		public int right;

		public int bottom;
	}

	internal struct Controls
	{
		public int size;

		public int flags;
	}

	[DllImport("kernel32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr GetModuleHandle(string name);

	[DllImport("kernel32")]
	internal static extern uint GetCurrentProcessId();

	[DllImport("kernel32")]
	internal static extern void SetLastError(uint value);

	[DllImport("comctl32")]
	internal static extern bool InitCommonControlsEx(ref Controls c);

	[DllImport("dwmapi")]
	internal static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern ushort RegisterClass(ref WindowClass wc);

	[DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
	internal static extern IntPtr CreateWindowEx(int ex, string type, string text, int style, int x, int y, int width, int height, IntPtr parent, IntPtr id, IntPtr instance, IntPtr param);

	[DllImport("user32")]
	internal static extern bool AdjustWindowRect(ref Rect r, int style, bool menu);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int GetMessage(out Message msg, IntPtr h, uint min, uint max);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern bool IsDialogMessage(IntPtr h, ref Message msg);

	[DllImport("user32")]
	internal static extern bool TranslateMessage(ref Message msg);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr DispatchMessage(ref Message msg);

	[DllImport("user32")]
	internal static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint interval, IntPtr callback);

	[DllImport("user32")]
	internal static extern bool KillTimer(IntPtr h, IntPtr id);

	[DllImport("user32")]
	internal static extern void PostQuitMessage(int code);

	[DllImport("user32")]
	internal static extern bool DestroyWindow(IntPtr h);

	[DllImport("user32")]
	internal static extern bool ShowWindow(IntPtr h, int cmd);

	[DllImport("user32")]
	internal static extern IntPtr LoadCursor(IntPtr instance, IntPtr id);

	[DllImport("user32")]
	internal static extern bool EnableWindow(IntPtr h, bool enable);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int MessageBox(IntPtr h, string msg, string title, uint style);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

	[DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
	internal static extern IntPtr AddString(IntPtr h, int msg, IntPtr w, string value);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern bool SetWindowText(IntPtr h, string value);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int GetWindowText(IntPtr h, StringBuilder title, int capacity);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int GetClassName(IntPtr h, StringBuilder title, int capacity);

	[DllImport("user32")]
	internal static extern bool EnumWindows(Enumerator e, IntPtr context);

	[DllImport("user32")]
	internal static extern bool IsWindowVisible(IntPtr h);

	[DllImport("user32")]
	internal static extern IntPtr GetShellWindow();

	[DllImport("user32")]
	internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern int GetWindowLong(IntPtr h, int index);

	[DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
	internal static extern int SetWindowLong(IntPtr h, int index, int style);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern uint GetClassLong(IntPtr h, int index);

	[DllImport("user32", SetLastError = true)]
	internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, uint flags);

	[DllImport("user32", SetLastError = true)]
	internal static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);

	[DllImport("user32")]
	internal static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);

	[DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
	internal static extern bool SetProp(IntPtr h, string tag, IntPtr data);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr GetProp(IntPtr h, string tag);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr RemoveProp(IntPtr h, string tag);

	[DllImport("user32")]
	internal static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr region, uint flags);

	[DllImport("gdi32", CharSet = CharSet.Unicode)]
	internal static extern IntPtr CreateFont(int height, int width, int angle, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint family, string face);

	[DllImport("gdi32")]
	internal static extern bool DeleteObject(IntPtr h);
}
