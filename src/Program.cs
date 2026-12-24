using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Program
{
	private struct PaintInfo
	{
		public IntPtr dc;

		public int erase;

		public Native.Rect rect;

		public int restore;

		public int incUpdate;

		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
		public byte[] reserved;
	}

	private struct TrackMouse
	{
		public uint cbSize;

		public uint dwFlags;

		public IntPtr hwndTrack;

		public uint dwHoverTime;
	}

	private sealed class Target
	{
		public IntPtr handle;

		public uint pid;

		public uint thread;

		public bool interactive;

		public bool profileApplied;

		public string title;

		public string label;

		public string appName;

		public string path;

		public string cls;

		public string key;

		public IntPtr icon;

		public int? refusedStyle;

		public int last = 70;

		public int previous = -1;

		public long recent;
	}

	private sealed class State
	{
		public bool layered;

		public uint key;

		public uint flags;

		public byte alpha;

		public byte requested;

		public int checks;

		public bool retried;
	}

	private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct TrayData
	{
		public uint size;

		public IntPtr window;

		public uint id;

		public uint flags;

		public uint message;

		public IntPtr icon;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string tip;

		public uint state;

		public uint stateMask;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string info;

		public uint version;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string infoTitle;

		public uint infoFlags;

		public Guid guid;

		public IntPtr balloonIcon;
	}

	private sealed class MenuEntry
	{
		public int id;
		public string text;
		public bool checkedState;
		public bool disabled;
		public bool separator;
	}

	private sealed class FadeJob
	{
		public Target target;
		public int from;
		public int to;
		public long startTick;
		public int durationMs;
		public bool remember;
	}

	// Layout constants (logical px at 96 DPI)
	private const int PanelWidth = 442;
	private const int RowHeight = 48;
	private const int ListY = 278;
	private const int MaxVisibleRows = 5;
	private const int SettingsBaseHeight = 674;

	// Hit-test regions (Main Panel)
	private static readonly Native.Rect GearArea = Box(392, 8, 36, 36);
	private static readonly Native.Rect ControlCardArea = Box(14, 52, 414, 174);
	private static readonly Native.Rect PinArea = Box(264, 66, 46, 26);
	private static readonly Native.Rect PassArea = Box(314, 66, 46, 26);
	private static readonly Native.Rect PeekArea = Box(364, 66, 48, 26);
	private static readonly Native.Rect MinusArea = Box(34, 111, 26, 26);
	private static readonly Native.Rect PercentBoxArea = Box(28, 104, 152, 40);
	private static readonly Native.Rect PlusArea = Box(148, 111, 26, 26);
	private static readonly Native.Rect ToggleArea = Box(312, 108, 100, 32);
	private static readonly Native.Rect SliderArea = Box(28, 152, 384, 24);
	private static readonly Native.Rect PresetBarArea = Box(28, 184, 384, 28);
	private static readonly int[] Presets = new int[5] { 30, 50, 70, 85, 100 };

	private static readonly Native.Rect FilterAllArea = Box(29, 241, 56, 22);
	private static readonly Native.Rect FilterModArea = Box(85, 241, 56, 22);
	private static readonly Native.Rect SearchBoxArea = Box(150, 239, 184, 26);
	private static readonly Native.Rect ResetAllArea = Box(342, 239, 72, 26);

	// Hit-test regions (Settings Panel)
	private static readonly Native.Rect BackArea = Box(14, 12, 68, 28);
	private static readonly Native.Rect GenCardArea = Box(14, 52, 414, 268);
	private static readonly Native.Rect ThemeSegArea = Box(222, 82, 190, 28);
	private static readonly Native.Rect CloseSegArea = Box(262, 122, 150, 28);
	private static readonly Native.Rect AutoApplyToggleArea = Box(374, 165, 38, 20);
	private static readonly Native.Rect StartupToggleArea = Box(374, 205, 38, 20);
	private static readonly Native.Rect SmoothFadeToggleArea = Box(374, 245, 38, 20);
	private static readonly Native.Rect FloorSegArea = Box(232, 282, 180, 26);
	private static readonly int[] FloorOptions = new int[4] { 0, 10, 15, 20 };

	private static readonly Native.Rect HkCardArea = Box(14, 330, 414, 286);
	private static readonly Native.Rect TargetModeSegArea = Box(108, 341, 134, 24);
	private static readonly Native.Rect MasterToggleArea = Box(374, 343, 38, 20);
	private static readonly uint[] WheelModCycle = new uint[6] { 3u, 6u, 5u, 2u, 1u, 9u };

	private const string Title = "窗口透明度 2.1";
	private const uint WheelMessage = 32769u;
	private const uint ShowPanelMessage = 32771u;
	private const uint TrayMessage = 32773u;
	private const uint TrayId = 1u;
	private const int HotkeyBase = 1200;
	private const int MainStyle = 46792704; // WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN
	private const int ExStyle = -20;
	private const int Layered = 524288;
	private const int Transparent = 32;
	private const int TopmostEx = 8;

	private static readonly IntPtr Zero = IntPtr.Zero;
	private static readonly IntPtr One = new IntPtr(1);
	private static readonly string Tag = "WindowOpacity." + Guid.NewGuid().ToString("N");
	private static readonly Native.WindowProc Handler = Events;
	private static readonly Native.WindowProc MenuHandler = PopupMenuEvents;
	private static readonly DesktopNative.MouseProc MouseCallback = MouseWheel;
	private static readonly SubclassProc ToastCallback = PaintToast;
	private static readonly SubclassProc EditCallback = EditSubclass;
	private static readonly SubclassProc ListCallback = ListSubclass;

	private static readonly List<Target> AllWindows = new List<Target>();
	private static readonly List<Target> Windows = new List<Target>();
	private static readonly Dictionary<IntPtr, Target> known = new Dictionary<IntPtr, Target>();
	private static readonly Dictionary<IntPtr, State> Originals = new Dictionary<IntPtr, State>();
	private static readonly Dictionary<IntPtr, InteractiveBlend> Blends = new Dictionary<IntPtr, InteractiveBlend>();
	private static readonly Dictionary<IntPtr, bool> TopmostOriginal = new Dictionary<IntPtr, bool>();
	private static readonly HashSet<IntPtr> ClickThroughOwned = new HashSet<IntPtr>();
	private static readonly HashSet<IntPtr> PeekHandles = new HashSet<IntPtr>();
	private static readonly Dictionary<IntPtr, int> PeekHovered = new Dictionary<IntPtr, int>();
	private static readonly Dictionary<IntPtr, FadeJob> Fades = new Dictionary<IntPtr, FadeJob>();
	private static readonly HashSet<Target> siblings = new HashSet<Target>();
	private static IntPtr lastClickThrough;
	private static bool isAdmin;
	private static bool lastErrorWasAccessDenied;

	private static IntPtr main;
	private static IntPtr list;
	private static IntPtr percent;
	private static IntPtr search;
	private static IntPtr toast;
	private static IntPtr popupMenu;
	private static readonly List<MenuEntry> popupItems = new List<MenuEntry>();
	private static Target popupTarget;
	private static int popupHoverIndex = -1;
	private static bool popupTracking;
	private static IntPtr module;
	private static uint ourPid;

	private static IntPtr font;
	private static IntPtr fontMed;
	private static IntPtr fontBold;
	private static IntPtr heading;
	private static IntPtr smallFont;
	private static IntPtr smallBold;
	private static IntPtr displayFont;

	private static int panelDpi = 96;
	private static int lastHeight;
	private static string statusText = "";
	private static bool statusIsError;
	private static string startupError;
	private static string keyWarning;
	private static string searchQuery = "";
	private static bool filterModifiedOnly;

	private static IntPtr hook;
	private static int wheelRemainder;
	private static IntPtr wheelTarget;
	private static IntPtr toastTarget;
	private static string toastText = "";

	private static Preferences prefs;
	private static KeyMap activeKeys = new KeyMap();
	private static KeyMap draftKeys = new KeyMap();
	private static readonly bool[] registered = new bool[KeyMap.Count];

	private static WindowTheme themeMode;
	private static WindowTheme savedThemeMode;
	private static bool dark;
	private static bool paintedTheme;

	private static bool settingsOpen;
	private static string settingsError = "";
	private static int recordingSlot = -1;

	private static Target pinned;
	private static string preferredKey;
	private static string preferredTitle;
	private static bool sharedKey;
	private static int ticks;
	private static long changeOrder;

	private static bool draggingSlider;
	private static Target dragTarget;
	private static int dragStart;
	private static int dragPrevious;

	private static string hoverId = "";
	private static bool trackingMouse;

	private static bool trayReady;
	private static bool exiting;
	private static uint taskbarCreated;
	private static bool startSilent;
	private static bool ignoreNextTrayUp;

	private static readonly IntPtr BlendTimer = (IntPtr)2;
	private static readonly IntPtr TrayClickTimer = (IntPtr)4;
	private static readonly IntPtr FadeTimer = (IntPtr)5;
	private static readonly IntPtr PeekTimer = (IntPtr)6;

	private static int VisibleRows => Math.Max(1, Math.Min(MaxVisibleRows, Windows.Count));
	private static int ListHeight => VisibleRows * RowHeight;
	private static int ListCardBottom => ListY + ListHeight + 10;

	// Aurora Frosted Style D Palette (Win32 COLORREF = 0x00BBGGRR)
	private static uint Rgb(int r, int g, int b) => (uint)(r | (g << 8) | (b << 16));
	private static uint Paper => dark ? Rgb(0x16, 0x17, 0x24) : Rgb(0xF1, 0xEE, 0xFA);
	private static uint Surface => dark ? Rgb(0x1E, 0x20, 0x30) : Rgb(0xFF, 0xFF, 0xFF);
	private static uint SurfaceAlt => dark ? Rgb(0x28, 0x2B, 0x40) : Rgb(0xF0, 0xED, 0xF9);
	private static uint TopStart => dark ? Rgb(0x23, 0x25, 0x3C) : Rgb(0xFF, 0xFF, 0xFF);
	private static uint TopEnd => dark ? Rgb(0x1D, 0x29, 0x3E) : Rgb(0xEF, 0xEB, 0xFF);
	private static uint Border => dark ? Rgb(0x32, 0x36, 0x52) : Rgb(0xE3, 0xDE, 0xF4);
	private static uint Ink => dark ? Rgb(0xF3, 0xF4, 0xFA) : Rgb(0x1D, 0x1B, 0x2E);
	private static uint Muted => dark ? Rgb(0x97, 0x9B, 0xB5) : Rgb(0x6F, 0x6A, 0x88);
	private static uint Accent => dark ? Rgb(0x80, 0x72, 0xFF) : Rgb(0x6D, 0x5E, 0xF8);
	private static uint Accent2 => Rgb(0x2D, 0xD4, 0xBF);
	private static uint AccentSoft => dark ? Rgb(0x2A, 0x27, 0x50) : Rgb(0xEE, 0xEA, 0xFC);
	private static uint AccentText => dark ? Rgb(0xB8, 0xB0, 0xFF) : Rgb(0x56, 0x46, 0xE2);
	private static uint HoverFill => dark ? Rgb(0x30, 0x34, 0x4E) : Rgb(0xE8, 0xE3, 0xF8);
	private static uint ErrorInk => dark ? Rgb(0xFF, 0x8A, 0x8A) : Rgb(0xC9, 0x35, 0x35);
	private static uint White => Rgb(0xFF, 0xFF, 0xFF);

	// P/Invoke
	[DllImport("gdi32")] private static extern IntPtr GetStockObject(int index);
	[DllImport("gdi32")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
	[DllImport("gdi32")] private static extern uint SetDCBrushColor(IntPtr dc, uint color);
	[DllImport("gdi32")] private static extern uint SetBkColor(IntPtr dc, uint color);
	[DllImport("gdi32")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
	[DllImport("gdi32")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
	[DllImport("gdi32")] private static extern bool BitBlt(IntPtr dest, int dx, int dy, int w, int h, IntPtr src, int sx, int sy, uint rop);
	[DllImport("gdi32")] private static extern bool DeleteDC(IntPtr dc);
	[DllImport("gdi32")] private static extern int GetDeviceCaps(IntPtr dc, int capability);
	[DllImport("gdi32")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
	[DllImport("user32")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);

	[DllImport("user32")] private static extern IntPtr BeginPaint(IntPtr hwnd, out PaintInfo paint);
	[DllImport("user32")] private static extern bool EndPaint(IntPtr hwnd, ref PaintInfo paint);
	[DllImport("user32", EntryPoint = "InvalidateRect")] private static extern bool InvalidatePanel(IntPtr hwnd, IntPtr rect, bool erase);
	[DllImport("user32")] private static extern bool GetClientRect(IntPtr h, out Native.Rect r);
	[DllImport("user32")] private static extern IntPtr GetDC(IntPtr h);
	[DllImport("user32")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
	[DllImport("user32")] private static extern bool IsIconic(IntPtr h);
	[DllImport("user32")] private static extern bool IsWindowEnabled(IntPtr hwnd);
	[DllImport("user32")] private static extern IntPtr SetCapture(IntPtr hwnd);
	[DllImport("user32")] private static extern bool ReleaseCapture();
	[DllImport("user32")] private static extern bool TrackMouseEvent(ref TrackMouse tme);
	[DllImport("user32")] private static extern int GetSystemMetrics(int index);
	[DllImport("user32")] private static extern uint GetDpiForWindow(IntPtr hwnd);
	[DllImport("user32")] private static extern uint GetDoubleClickTime();
	[DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
	[DllImport("user32")] private static extern IntPtr CreatePopupMenu();
	[DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string label);
	[DllImport("user32")] private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr owner, IntPtr rect);
	[DllImport("user32")] private static extern bool DestroyMenu(IntPtr menu);
	[DllImport("comctl32")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr data);
	[DllImport("comctl32")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
	[DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
	[DllImport("uxtheme", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string classes);
	[DllImport("shell32", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint operation, ref TrayData data);
	[DllImport("shell32", CharSet = CharSet.Unicode)] private static extern IntPtr ShellExecute(IntPtr hwnd, string op, string file, string parameters, string dir, int showCmd);
	[DllImport("kernel32")] private static extern IntPtr GetCurrentProcess();
	[DllImport("advapi32")] private static extern bool OpenProcessToken(IntPtr proc, uint access, out IntPtr token);
	[DllImport("advapi32")] private static extern bool GetTokenInformation(IntPtr token, int infoClass, out uint info, uint len, out uint retLen);

	[DllImport("advapi32", CharSet = CharSet.Unicode)]
	private static extern int RegGetValue(IntPtr key, string path, string name, uint flags, IntPtr type, out uint value, ref uint size);

	[DllImport("advapi32", CharSet = CharSet.Unicode)]
	private static extern int RegCreateKeyEx(IntPtr hKey, string subKey, uint reserved, string cls, uint options, uint samDesired, IntPtr secAttr, out IntPtr phkResult, out uint disp);

	[DllImport("advapi32", CharSet = CharSet.Unicode)]
	private static extern int RegSetValueEx(IntPtr hKey, string valueName, uint reserved, uint type, string data, int cbData);

	[DllImport("advapi32", CharSet = CharSet.Unicode)]
	private static extern int RegDeleteValue(IntPtr hKey, string valueName);

	[DllImport("advapi32")]
	private static extern int RegCloseKey(IntPtr hKey);

	[STAThread]
	private static void Main(string[] args)
	{
		bool waitElevate = false;
		if (args != null)
		{
			foreach (string a in args)
			{
				if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase)) startSilent = true;
				if (string.Equals(a, "--wait-elevate", StringComparison.OrdinalIgnoreCase)) waitElevate = true;
			}
		}

		isAdmin = CheckIsAdmin();
		Mutex mutex = null;
		bool createdNew = false;
		int attempts = waitElevate ? 20 : 1;
		for (int i = 0; i < attempts; i++)
		{
			mutex = new Mutex(initiallyOwned: true, "Local\\WindowOpacity.714582", out createdNew);
			if (createdNew) break;
			mutex.Dispose();
			mutex = null;
			if (i + 1 < attempts) Thread.Sleep(150);
		}

		using (mutex)
		{
			if (!createdNew)
			{
				IntPtr existing = DesktopNative.FindWindow("WindowOpacity.Panel", null);
				if (existing != Zero)
				{
					DesktopNative.PostMessage(existing, ShowPanelMessage, Zero, Zero);
				}
				else
				{
					Native.MessageBox(Zero, "请先退出已运行的旧版窗口透明度工具。", Title, 64u);
				}
				return;
			}
			try
			{
				Run();
			}
			catch (Exception ex)
			{
				Native.MessageBox(Zero, ex.Message, Title, 16u);
			}
		}
	}

	private static bool CheckIsAdmin()
	{
		if (!OpenProcessToken(GetCurrentProcess(), 0x0008u, out var token)) return false;
		try
		{
			return GetTokenInformation(token, 20, out var elevated, 4u, out _) && elevated != 0;
		}
		finally
		{
			DesktopNative.CloseHandle(token);
		}
	}

	private static void RestartAsAdmin()
	{
		string exe = Assembly.GetExecutingAssembly().Location;
		if (string.IsNullOrEmpty(exe)) return;
		IntPtr res = ShellExecute(main, "runas", exe, "--wait-elevate", Path.GetDirectoryName(exe), 1);
		if (res.ToInt64() > 32)
		{
			ExitApplication();
		}
	}

	private static void Run()
	{
		module = Native.GetModuleHandle(null);
		ourPid = Native.GetCurrentProcessId();
		Native.Controls c = new Native.Controls { size = 8, flags = 4 };
		Native.InitCommonControlsEx(ref c);

		Native.WindowClass wc = new Native.WindowClass
		{
			proc = Handler,
			instance = module,
			name = "WindowOpacity.Panel",
			icon = DesktopNative.LoadIcon(module, (IntPtr)32512),
			cursor = Native.LoadCursor(Zero, (IntPtr)32512),
			background = (IntPtr)6
		};
		if (Native.RegisterClass(ref wc) == 0)
		{
			throw new Exception("无法创建主窗口。");
		}
		Native.WindowClass mwc = new Native.WindowClass
		{
			style = 0x00020000u, // CS_DROPSHADOW
			proc = MenuHandler,
			instance = module,
			name = "WindowOpacity.Menu",
			cursor = Native.LoadCursor(Zero, (IntPtr)32512),
			background = Zero
		};
		Native.RegisterClass(ref mwc);

		ReadScale();
		SmoothFill.Start();
		Native.Rect rect = ClientFrame(360);
		main = Native.CreateWindowEx(0, wc.name, Title, MainStyle, int.MinValue, 0, rect.right - rect.left, rect.bottom - rect.top, Zero, Zero, module, Zero);
		if (main == Zero)
		{
			throw new Exception("无法打开主窗口。");
		}

		ReadScale();
		BuildFonts();
		BuildPanel();
		Refresh();
		Display();

		if (Native.SetTimer(main, One, 250u, Zero) == Zero)
		{
			throw new Exception("无法启动窗口状态检查。");
		}
		StartDesktop();
		taskbarCreated = RegisterWindowMessage("TaskbarCreated");
		EnsureTray();

		if (!startSilent)
		{
			Native.ShowWindow(main, 1);
		}

		Native.Message msg;
		while (Native.GetMessage(out msg, Zero, 0u, 0u) > 0)
		{
			if (msg.hwnd == Zero && msg.msg == 786)
			{
				DispatchHotkey(msg.w, msg.l);
			}
			else if (settingsOpen && recordingSlot >= 1 && (msg.msg == 256 || msg.msg == 260))
			{
				HandleHotkeyRecord((uint)msg.w.ToInt64());
			}
			else if (msg.msg == 256 && msg.hwnd == percent && (msg.w == (IntPtr)13 || msg.w == (IntPtr)27))
			{
				if (msg.w == (IntPtr)13)
				{
					CommitPercent();
				}
				else
				{
					Display();
				}
				DesktopNative.SetFocus(main);
			}
			else if (msg.msg == 256 && msg.hwnd == search && msg.w == (IntPtr)27)
			{
				Native.SetWindowText(search, "");
				searchQuery = "";
				ApplyFilter();
				DesktopNative.SetFocus(main);
			}
			else if (!Native.IsDialogMessage(main, ref msg))
			{
				Native.TranslateMessage(ref msg);
				Native.DispatchMessage(ref msg);
			}
		}

		DisposeFonts();
		SmoothFill.Stop();
	}

	private static void BuildFonts()
	{
		DisposeFonts();
		font = MakeFont(12, 400, "Microsoft YaHei UI");
		fontMed = MakeFont(12, 500, "Microsoft YaHei UI");
		fontBold = MakeFont(13, 600, "Microsoft YaHei UI");
		heading = MakeFont(14, 600, "Microsoft YaHei UI");
		smallFont = MakeFont(10, 400, "Microsoft YaHei UI");
		smallBold = MakeFont(10, 600, "Microsoft YaHei UI");
		displayFont = MakeFont(26, 700, "Segoe UI");
	}

	private static void DisposeFonts()
	{
		DeleteFont(ref font);
		DeleteFont(ref fontMed);
		DeleteFont(ref fontBold);
		DeleteFont(ref heading);
		DeleteFont(ref smallFont);
		DeleteFont(ref smallBold);
		DeleteFont(ref displayFont);
	}

	private static void DeleteFont(ref IntPtr f)
	{
		if (f != Zero)
		{
			Native.DeleteObject(f);
			f = Zero;
		}
	}

	private static IntPtr MakeFont(int size, int weight, string family)
	{
		return Native.CreateFont(-Px(size), 0, 0, 0, weight, 0u, 0u, 0u, 1u, 0u, 0u, 5u, 0u, family);
	}

	private static void ReadScale()
	{
		if (main != Zero)
		{
			try
			{
				uint dpi = GetDpiForWindow(main);
				if (dpi >= 96)
				{
					panelDpi = (int)dpi;
					return;
				}
			}
			catch (EntryPointNotFoundException)
			{
			}
		}
		IntPtr dc = GetDC(Zero);
		if (dc == Zero) return;
		try
		{
			panelDpi = Math.Max(96, GetDeviceCaps(dc, 88));
		}
		finally
		{
			ReleaseDC(Zero, dc);
		}
	}

	private static int Px(int logical) => (int)Math.Round(logical * panelDpi / 96.0, MidpointRounding.AwayFromZero);

	private static Native.Rect Box(int x, int y, int w, int h) => new Native.Rect { left = x, top = y, right = x + w, bottom = y + h };

	private static Native.Rect Physical(Native.Rect r) => new Native.Rect { left = Px(r.left), top = Px(r.top), right = Px(r.right), bottom = Px(r.bottom) };

	private static bool Hit(Native.Rect logicalBox, int px, int py)
	{
		Native.Rect r = Physical(logicalBox);
		return px >= r.left && px < r.right && py >= r.top && py < r.bottom;
	}

	private static Native.Rect ClientFrame(int height)
	{
		Native.Rect r = Physical(Box(0, 0, PanelWidth, height));
		Native.AdjustWindowRect(ref r, MainStyle, menu: false);
		return r;
	}

	private static void BuildPanel()
	{
		string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowOpacity", "settings.txt");
		try
		{
			prefs = new Preferences(file);
		}
		catch (IOException)
		{
			startupError = "设置文件暂时无法读取。";
		}
		catch (UnauthorizedAccessException)
		{
			startupError = "没有读取设置文件的权限。";
		}
		preferredKey = prefs?.PreferredKey;
		preferredTitle = prefs?.PreferredTitle;
		sharedKey = prefs != null && prefs.SharedKey;
		themeMode = prefs?.Theme ?? WindowTheme.System;

		// Editable percentage box inside the stepper pill
		percent = CreateChild("EDIT", "100", 73858, 66, 108, 52, 32, 20, displayFont);
		Send(percent, 197, 3);
		SetWindowSubclass(percent, EditCallback, (UIntPtr)1uL, UIntPtr.Zero);

		// Search box inside the painted search pill
		search = CreateChild("EDIT", "", 0x00010080, 172, 244, 156, 17, 21, font);
		Native.AddString(search, 0x1501, One, "搜索窗口…");
		SetWindowSubclass(search, EditCallback, (UIntPtr)2uL, UIntPtr.Zero);

		// Owner-drawn ListBox
		list = CreateChild("LISTBOX", "", 2163025, 22, ListY, 398, RowHeight, 12, font);
		Send(list, 416, 0, Px(RowHeight));
		SetWindowSubclass(list, ListCallback, (UIntPtr)3uL, UIntPtr.Zero);

		UpdateTheme();
	}

	private static IntPtr CreateChild(string type, string label, int style, int x, int y, int w, int h, int id, IntPtr face)
	{
		IntPtr hWnd = Native.CreateWindowEx(0, type, label, 0x50000000 | style, Px(x), Px(y), Px(w), Px(h), main, (IntPtr)id, module, Zero);
		if (hWnd == Zero)
		{
			throw new Exception("无法创建控件：" + type);
		}
		Native.SendMessage(hWnd, 48, face, One);
		return hWnd;
	}

	private static void LayoutChildren()
	{
		if (percent != Zero)
		{
			Native.SendMessage(percent, 48, displayFont, One);
			Native.SetWindowPos(percent, Zero, Px(66), Px(108), Px(52), Px(32), 20u);
		}
		if (search != Zero)
		{
			Native.SendMessage(search, 48, font, One);
			Native.SetWindowPos(search, Zero, Px(172), Px(244), Px(156), Px(17), 20u);
		}
		if (list != Zero)
		{
			Native.SendMessage(list, 48, font, One);
			Send(list, 416, 0, Px(RowHeight));
			Native.SetWindowPos(list, Zero, Px(22), Px(ListY), Px(398), VisibleRows * Px(RowHeight), 20u);
		}
	}

	private static int Send(IntPtr h, int msg, int w = 0, int l = 0) => (int)Native.SendMessage(h, msg, (IntPtr)w, (IntPtr)l);

	private static IntPtr EditSubclass(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
	{
		if (msg == 8 && hwnd == percent) // WM_KILLFOCUS -> auto-commit!
		{
			CommitPercent();
		}
		return DefSubclassProc(hwnd, msg, w, l);
	}

	private static void StartDesktop()
	{
		activeKeys = prefs == null ? new KeyMap() : prefs.Keys.Clone();
		keyWarning = RegisterKeys(activeKeys);
		if (keyWarning != null)
		{
			SetStatus(keyWarning, isError: true);
		}
		else if (startupError != null)
		{
			SetStatus(startupError, isError: true);
		}
	}

	private static void StopDesktop()
	{
		SavePreferences();
		ReleaseKeys();
		if (popupMenu != Zero)
		{
			Native.DestroyWindow(popupMenu);
			popupMenu = Zero;
		}
		if (toast != Zero)
		{
			Native.DestroyWindow(toast);
		}
	}

	private static void SavePreferences()
	{
		if (prefs == null || !prefs.Dirty) return;
		try
		{
			prefs.Save();
		}
		catch (IOException)
		{
			SetStatus("写入设置失败，请检查当前用户目录权限。", isError: true);
		}
		catch (UnauthorizedAccessException)
		{
			SetStatus("当前用户没有写入设置的权限。", isError: true);
		}
	}

	private static void ApplyStartupRegistry(bool enable)
	{
		IntPtr key;
		uint disp;
		const uint KEY_SET_VALUE = 0x0002;
		if (RegCreateKeyEx((IntPtr)(-2147483647), "Software\\Microsoft\\Windows\\CurrentVersion\\Run", 0u, null, 0u, KEY_SET_VALUE, Zero, out key, out disp) != 0)
		{
			return;
		}
		try
		{
			if (enable)
			{
				string exe = Assembly.GetExecutingAssembly().Location;
				if (!string.IsNullOrEmpty(exe))
				{
					string val = "\"" + exe + "\" --silent";
					RegSetValueEx(key, "WindowOpacity", 0u, 1u, val, (val.Length + 1) * 2);
				}
			}
			else
			{
				RegDeleteValue(key, "WindowOpacity");
			}
		}
		finally
		{
			RegCloseKey(key);
		}
	}

	private static void SetStatus(string text, bool isError = false, bool accessDenied = false)
	{
		statusIsError = isError;
		lastErrorWasAccessDenied = isError && accessDenied && !isAdmin;
		if (statusText != (text ?? ""))
		{
			statusText = text ?? "";
			ResizePanel();
			RepaintPanel();
		}
	}

	private static void ResizePanel()
	{
		if (main == Zero || list == Zero || IsIconic(main)) return;
		int extra = (!settingsOpen && statusIsError && (statusText.Contains("\n") || statusText.Length > 34)) ? 18 : 0;
		int errExtra = (settingsOpen && !string.IsNullOrEmpty(settingsError)) ? 26 : 0;
		int h = settingsOpen ? (SettingsBaseHeight + errExtra) : (ListCardBottom + 32 + extra);
		if (h != lastHeight)
		{
			lastHeight = h;
			if (!settingsOpen)
			{
				Native.SetWindowPos(list, Zero, Px(22), Px(ListY), Px(398), VisibleRows * Px(RowHeight), 20u);
			}
			Native.Rect r = ClientFrame(h);
			Native.SetWindowPos(main, Zero, 0, 0, r.right - r.left, r.bottom - r.top, 22u);
		}
	}

	private static void RepaintPanel()
	{
		if (main != Zero)
		{
			InvalidatePanel(main, Zero, erase: false);
		}
	}

	private static void Label(IntPtr dc, string text, Native.Rect r, IntPtr face, uint color, uint flags = 34852u)
	{
		IntPtr old = SelectObject(dc, face);
		DesktopNative.SetBkMode(dc, 1);
		DesktopNative.SetTextColor(dc, color);
		DesktopNative.DrawText(dc, text ?? "", -1, ref r, flags);
		SelectObject(dc, old);
	}

	private static void Solid(IntPtr dc, Native.Rect r, uint color)
	{
		uint prev = SetDCBrushColor(dc, color);
		DesktopNative.FillRect(dc, ref r, GetStockObject(18));
		SetDCBrushColor(dc, prev);
	}

	private static void PaintPanel(IntPtr hwnd)
	{
		IntPtr screenDc = BeginPaint(hwnd, out var paint);
		try
		{
			GetClientRect(hwnd, out var client);
			int cw = client.right - client.left;
			int ch = client.bottom - client.top;
			if (cw <= 0 || ch <= 0) return;

			IntPtr memDc = CreateCompatibleDC(screenDc);
			IntPtr bmp = CreateCompatibleBitmap(screenDc, cw, ch);
			IntPtr oldBmp = SelectObject(memDc, bmp);
			try
			{
				Solid(memDc, client, Paper);
				if (settingsOpen)
				{
					PaintSettings(memDc, client);
				}
				else
				{
					PaintMain(memDc, client);
				}
				BitBlt(screenDc, 0, 0, cw, ch, memDc, 0, 0, 0x00CC0020u);
			}
			finally
			{
				SelectObject(memDc, oldBmp);
				Native.DeleteObject(bmp);
				DeleteDC(memDc);
			}
		}
		finally
		{
			EndPaint(hwnd, ref paint);
		}
	}

	private static void PaintMain(IntPtr dc, Native.Rect client)
	{
		// Top app bar inside client area
		SmoothFill.DrawAppLogo(dc, Physical(Box(16, 15, 22, 22)), Accent, Accent2);
		Label(dc, "窗口透明度", Physical(Box(46, 13, 120, 26)), heading, Ink);
		Native.Rect verPill = Physical(Box(126, 17, 34, 18));
		SmoothFill.Draw(dc, verPill, AccentSoft, Px(10));
		Label(dc, "2.1", verPill, smallBold, AccentText, 2085u);
		if (isAdmin)
		{
			Native.Rect admPill = Physical(Box(164, 17, 44, 18));
			SmoothFill.Draw(dc, admPill, SurfaceAlt, Px(10));
			Label(dc, "管理员", admPill, smallFont, Muted, 2085u);
		}

		// Large, restyled Settings Gear button (36x36)
		Native.Rect gRect = Physical(GearArea);
		bool gearHover = hoverId == "gear";
		uint gearBg = gearHover ? HoverFill : Surface;
		SmoothFill.Draw(dc, gRect, gearBg, Px(22));
		SmoothFill.Stroke(dc, gRect, gearHover ? Accent : Border, Px(22), gearHover ? 1.3f : 1f);
		Native.Rect gearIconBox = Physical(Box(GearArea.left + 7, GearArea.top + 7, 22, 22));
		SmoothFill.DrawGear(dc, gearIconBox, gearHover ? AccentText : Ink, gearBg);

		// 1. Control Card
		Native.Rect cc = Physical(ControlCardArea);
		SmoothFill.Gradient(dc, cc, TopStart, TopEnd, Px(28), 155f);
		SmoothFill.Glow(dc, cc, Px(28), cc.right - Px(30), cc.top + Px(26), Px(105), Accent2, (byte)(dark ? 38 : 34));
		SmoothFill.Glow(dc, cc, Px(28), cc.left + Px(55), cc.bottom - Px(18), Px(95), Accent, (byte)(dark ? 32 : 22));
		SmoothFill.Stroke(dc, cc, Border, Px(28), 1f);

		Target cur = Current();
		int curVal = Value(cur);
		bool hasTarget = curVal >= 0;
		bool isPinned = hasTarget && IsTopmost(cur.handle);
		bool isPass = hasTarget && IsClickThrough(cur.handle);
		bool isPeek = hasTarget && PeekHandles.Contains(cur.handle);

		// Row 1: Target icon + title + subtitle
		Native.Rect icBg = Physical(Box(28, 66, 26, 26));
		SmoothFill.Draw(dc, icBg, SurfaceAlt, Px(14));
		if (hasTarget && cur.icon != Zero)
		{
			DesktopNative.DrawIconEx(dc, icBg.left + Px(4), icBg.top + Px(4), cur.icon, Px(18), Px(18), 0u, Zero, 3u);
		}
		else
		{
			SmoothFill.DrawAppLogo(dc, Physical(Box(32, 70, 18, 18)), Accent, Accent2);
		}

		string tName = hasTarget ? cur.title : "未选择窗口";
		string tSub = hasTarget
			? (string.IsNullOrEmpty(cur.appName) ? "当前目标" : cur.appName) + (cur.interactive ? " · 兼容透明" : (prefs != null && prefs.Lookup(cur.key, out _) ? " · 已记住规则" : ""))
			: "请从下方列表选择一个窗口";
		Label(dc, tName, Physical(Box(62, 62, 194, 18)), fontBold, Ink);
		Label(dc, tSub, Physical(Box(62, 80, 194, 15)), smallFont, Muted);

		// Pin, Click-through & Peek pills
		PaintPillButton(dc, PinArea, "置顶", isPinned, hasTarget, hoverId == "pin");
		PaintPillButton(dc, PassArea, "穿透", isPass, hasTarget, hoverId == "pass");
		PaintPillButton(dc, PeekArea, "悬停", isPeek, hasTarget, hoverId == "peek");

		// Row 2: Stepper pill ( -  70 %  + )
		Native.Rect pb = Physical(PercentBoxArea);
		SmoothFill.Draw(dc, pb, Surface, Px(22));
		SmoothFill.Stroke(dc, pb, DesktopNative.GetFocus() == percent ? Accent : Border, Px(22), DesktopNative.GetFocus() == percent ? 1.4f : 1f);

		Native.Rect minusR = Physical(MinusArea);
		SmoothFill.Draw(dc, minusR, hoverId == "minus" ? HoverFill : SurfaceAlt, Px(14));
		Label(dc, "−", minusR, heading, hasTarget ? Ink : Muted, 2085u);

		Label(dc, "%", Physical(Box(120, 114, 22, 22)), fontBold, Muted, 2085u);

		Native.Rect plusR = Physical(PlusArea);
		SmoothFill.Draw(dc, plusR, hoverId == "plus" ? HoverFill : SurfaceAlt, Px(14));
		Label(dc, "+", plusR, heading, hasTarget ? Ink : Muted, 2085u);

		// Dynamic primary action button
		Native.Rect tg = Physical(ToggleArea);
		string toggleLbl = !hasTarget ? "切换" : (curVal == 100 ? ("切到 " + cur.last + "%") : "恢复 100%");
		if (hasTarget)
		{
			SmoothFill.Gradient(dc, tg, hoverId == "toggle" ? Accent2 : Accent, Accent2, Px(32), 18f);
			Label(dc, toggleLbl, tg, fontBold, White, 2085u);
		}
		else
		{
			SmoothFill.Draw(dc, tg, SurfaceAlt, Px(32));
			Label(dc, toggleLbl, tg, fontBold, Muted, 2085u);
		}

		// Row 3: Custom Aurora Gradient Slider
		Native.Rect sl = Physical(SliderArea);
		int trackY = (sl.top + sl.bottom) / 2;
		int trackH = Math.Max(4, Px(6));
		int padX = Px(9);
		Native.Rect track = new Native.Rect { left = sl.left + padX, top = trackY - trackH / 2, right = sl.right - padX, bottom = trackY + trackH / 2 };
		SmoothFill.Draw(dc, track, SurfaceAlt, trackH);

		int displayVal = hasTarget ? curVal : 100;
		int span = Math.Max(1, track.right - track.left);
		int thumbX = track.left + (span * displayVal) / 100;
		Native.Rect filled = new Native.Rect { left = track.left, top = track.top, right = Math.Max(track.left, thumbX), bottom = track.bottom };
		if (hasTarget)
		{
			SmoothFill.Gradient(dc, filled, Accent, Accent2, trackH, 0f);
		}
		else
		{
			SmoothFill.Draw(dc, filled, Muted, trackH);
		}

		int thumbR = Px(9);
		Native.Rect thumb = new Native.Rect { left = thumbX - thumbR, top = trackY - thumbR, right = thumbX + thumbR, bottom = trackY + thumbR };
		SmoothFill.Draw(dc, thumb, White, thumbR * 2);
		SmoothFill.Stroke(dc, thumb, hasTarget ? Accent : Muted, thumbR * 2, Px(2));
		int dotR = Px(3);
		SmoothFill.Draw(dc, new Native.Rect { left = thumbX - dotR, top = trackY - dotR, right = thumbX + dotR, bottom = trackY + dotR }, hasTarget ? Accent : Muted, dotR * 2);

		// Row 4: Unified Borderless Segmented Preset Bar
		Native.Rect pre = Physical(PresetBarArea);
		SmoothFill.Draw(dc, pre, SurfaceAlt, Px(16));
		int segW = (pre.right - pre.left - Px(6)) / Presets.Length;
		for (int i = 0; i < Presets.Length; i++)
		{
			int val = Presets[i];
			Native.Rect sr = new Native.Rect
			{
				left = pre.left + Px(3) + i * segW,
				top = pre.top + Px(3),
				right = pre.left + Px(3) + (i + 1) * segW,
				bottom = pre.bottom - Px(3)
			};
			bool active = hasTarget && curVal == val;
			bool hov = hoverId == ("preset_" + i);
			if (active)
			{
				SmoothFill.Draw(dc, sr, dark ? Accent : White, Px(12));
				if (!dark) SmoothFill.Stroke(dc, sr, Border, Px(12), 1f);
			}
			else if (hov && hasTarget)
			{
				SmoothFill.Draw(dc, sr, HoverFill, Px(12));
			}
			Label(dc, val + "%", sr, active ? smallBold : smallFont, active ? (dark ? White : AccentText) : Muted, 2085u);
		}

		// 2. Window List Card
		Native.Rect lc = Physical(Box(14, 232, 414, ListCardBottom - 232));
		SmoothFill.Draw(dc, lc, Surface, Px(28));
		SmoothFill.Stroke(dc, lc, Border, Px(28), 1f);

		// Filter segmented pill ("全部 N" | "已调 M")
		int modCount = CountModifiedWindows();
		Native.Rect fWrap = Physical(Box(26, 239, 118, 26));
		SmoothFill.Draw(dc, fWrap, SurfaceAlt, Px(16));
		Native.Rect fa = Physical(FilterAllArea);
		Native.Rect fm = Physical(FilterModArea);
		if (!filterModifiedOnly)
		{
			SmoothFill.Draw(dc, fa, dark ? Accent : White, Px(12));
		}
		else
		{
			SmoothFill.Draw(dc, fm, dark ? Accent : White, Px(12));
		}
		Label(dc, "全部 " + AllWindows.Count, fa, !filterModifiedOnly ? smallBold : smallFont, !filterModifiedOnly ? (dark ? White : Ink) : Muted, 2085u);
		Label(dc, "已调 " + modCount, fm, filterModifiedOnly ? smallBold : smallFont, filterModifiedOnly ? (dark ? White : AccentText) : Muted, 2085u);

		// Search pill container
		Native.Rect sb = Physical(SearchBoxArea);
		SmoothFill.Draw(dc, sb, SurfaceAlt, Px(16));
		if (DesktopNative.GetFocus() == search)
		{
			SmoothFill.Stroke(dc, sb, Accent, Px(16), 1.2f);
		}
		Label(dc, "⌕", Physical(Box(154, 240, 16, 24)), font, Muted, 2085u);

		// Reset All button
		Native.Rect ra = Physical(ResetAllArea);
		bool canReset = modCount > 0;
		SmoothFill.Draw(dc, ra, canReset ? (hoverId == "resetall" ? HoverFill : AccentSoft) : SurfaceAlt, Px(16));
		Label(dc, "全部恢复", ra, smallBold, canReset ? AccentText : Muted, 2085u);

		// 3. Neutral / Error Footer Status Bar
		int stY = ListCardBottom + 8;
		Native.Rect dot = Physical(Box(20, stY + 5, 6, 6));
		SmoothFill.Draw(dc, dot, statusIsError ? ErrorInk : Accent2, Px(6));
		string footerMsg = !string.IsNullOrEmpty(statusText)
			? statusText
			: (activeKeys.Master
				? ("快捷键作用于" + (activeKeys.TargetForeground ? "当前前台窗口" : "面板选中窗口") + " · " + activeKeys.DisplayCombo(0) + " 随指调节")
				: "全局快捷键已关闭 · 可在设置中重新开启");
		int msgW = lastErrorWasAccessDenied ? 314 : 396;
		Label(dc, footerMsg, Physical(Box(32, stY, msgW, statusIsError ? 34 : 18)), smallFont, statusIsError ? ErrorInk : Muted, statusIsError ? 0x0010u : 34852u);
		if (lastErrorWasAccessDenied)
		{
			Native.Rect admBtn = Physical(Box(352, stY, 76, 20));
			SmoothFill.Draw(dc, admBtn, hoverId == "admin_inline" ? HoverFill : AccentSoft, Px(12));
			Label(dc, "管理员重启", admBtn, smallBold, AccentText, 2085u);
		}
	}

	private static void PaintPillButton(IntPtr dc, Native.Rect logicalBox, string text, bool active, bool enabled, bool hovered)
	{
		Native.Rect r = Physical(logicalBox);
		uint bg = active ? AccentSoft : (hovered && enabled ? HoverFill : Surface);
		SmoothFill.Draw(dc, r, bg, Px(24));
		SmoothFill.Stroke(dc, r, active ? Accent : Border, Px(24), active ? 1.2f : 1f);
		uint fg = !enabled ? Muted : (active ? AccentText : Muted);
		Label(dc, text, r, active ? smallBold : smallFont, fg, 2085u);
	}

	private static void PaintSettings(IntPtr dc, Native.Rect client)
	{
		// Merged single top navigation bar
		Native.Rect bk = Physical(BackArea);
		SmoothFill.Draw(dc, bk, hoverId == "back" ? HoverFill : Surface, Px(16));
		SmoothFill.Stroke(dc, bk, Border, Px(16), 1f);
		Label(dc, "← 返回", bk, fontMed, Ink, 2085u);
		Label(dc, "设置", Physical(Box(140, 14, 162, 24)), heading, Ink, 2085u);

		// Card 1: 常规与行为
		Native.Rect gc = Physical(GenCardArea);
		SmoothFill.Draw(dc, gc, Surface, Px(28));
		SmoothFill.Stroke(dc, gc, Border, Px(28), 1f);
		Label(dc, "常规与行为", Physical(Box(30, 60, 120, 18)), smallBold, Muted);

		// Row 1: Theme
		Label(dc, "外观", Physical(Box(30, 86, 120, 20)), fontMed, Ink);
		PaintSegmented(dc, ThemeSegArea, new string[3] { "跟随系统", "浅色", "暗色" }, (int)themeMode, "theme_");
		PaintDivider(dc, 115);

		// Row 2: Close button behavior
		Label(dc, "关闭按钮", Physical(Box(30, 126, 140, 20)), fontMed, Ink);
		PaintSegmented(dc, CloseSegArea, new string[2] { "收进托盘", "直接退出" }, draftKeys.CloseToTray ? 0 : 1, "close_");
		PaintDivider(dc, 155);

		// Row 3: Auto-apply
		Label(dc, "自动应用已记住的透明度", Physical(Box(30, 165, 240, 20)), fontMed, Ink);
		SmoothFill.DrawToggle(dc, Physical(AutoApplyToggleArea), draftKeys.AutoApply, Accent, Accent2, SurfaceAlt, Border, Muted);
		PaintDivider(dc, 195);

		// Row 4: Startup with Windows
		Label(dc, "开机自启并静默收进托盘", Physical(Box(30, 205, 240, 20)), fontMed, Ink);
		SmoothFill.DrawToggle(dc, Physical(StartupToggleArea), draftKeys.StartWithWindows, Accent, Accent2, SurfaceAlt, Border, Muted);
		PaintDivider(dc, 235);

		// Row 5: Smooth Fade Animation
		Label(dc, "切换时平滑淡入淡出", Physical(Box(30, 245, 240, 20)), fontMed, Ink);
		SmoothFill.DrawToggle(dc, Physical(SmoothFadeToggleArea), draftKeys.SmoothFade, Accent, Accent2, SurfaceAlt, Border, Muted);
		PaintDivider(dc, 275);

		// Row 6: Min opacity safety floor
		Label(dc, "最低透明度安全下限", Physical(Box(30, 285, 180, 20)), fontMed, Ink);
		int floorIdx = Math.Max(0, Array.IndexOf(FloorOptions, draftKeys.MinOpacity));
		PaintSegmented(dc, FloorSegArea, new string[4] { "0%", "10%", "15%", "20%" }, floorIdx, "floor_");

		// Card 2: 全局快捷键
		Native.Rect hc = Physical(HkCardArea);
		SmoothFill.Draw(dc, hc, Surface, Px(28));
		SmoothFill.Stroke(dc, hc, Border, Px(28), 1f);
		Label(dc, "全局快捷键", Physical(Box(30, 343, 76, 20)), smallBold, Muted);
		PaintSegmented(dc, TargetModeSegArea, new string[2] { "当前前台", "面板选中" }, draftKeys.TargetForeground ? 0 : 1, "tmode_");
		SmoothFill.DrawToggle(dc, Physical(MasterToggleArea), draftKeys.Master, Accent, Accent2, SurfaceAlt, Border, Muted);
		PaintDivider(dc, 371);

		for (int i = 0; i < KeyMap.Count; i++)
		{
			int ry = 378 + i * 29;
			bool enabled = draftKeys.Master && draftKeys.Enabled[i];
			Native.Rect cb = Physical(Box(30, ry + 5, 16, 16));
			if (draftKeys.Enabled[i] && draftKeys.Master)
			{
				SmoothFill.Gradient(dc, cb, Accent, Accent2, Px(8), 30f);
				SmoothFill.DrawCheckMark(dc, cb, White, Math.Max(1.6f, Px(2)));
			}
			else
			{
				SmoothFill.Draw(dc, cb, SurfaceAlt, Px(8));
				SmoothFill.Stroke(dc, cb, Border, Px(8), 1f);
			}

			Label(dc, KeyMap.Labels[i], Physical(Box(54, ry + 3, 146, 20)), fontMed, enabled ? Ink : Muted);

			Native.Rect kb = Physical(Box(242, ry + 1, 170, 24));
			bool rec = recordingSlot == i;
			bool hov = hoverId == ("hk_key_" + i);
			SmoothFill.Draw(dc, kb, rec ? AccentSoft : (hov && enabled ? HoverFill : SurfaceAlt), Px(14));
			SmoothFill.Stroke(dc, kb, rec ? Accent : Border, Px(14), rec ? 1.4f : 1f);
			string comboText = rec ? "请按下组合键 (Esc取消)" : draftKeys.DisplayCombo(i);
			Label(dc, comboText, kb, rec ? smallBold : smallFont, rec ? AccentText : (enabled ? Ink : Muted), 2085u);
		}

		// Optional error hint
		int btnY = SettingsBaseHeight - 44;
		if (!string.IsNullOrEmpty(settingsError))
		{
			Label(dc, settingsError, Physical(Box(18, 622, 406, 22)), smallFont, ErrorInk);
			btnY += 26;
		}

		// Footer buttons cleanly aligned with cards
		Native.Rect rst = Physical(Box(14, btnY, 72, 30));
		SmoothFill.Draw(dc, rst, hoverId == "reset_def" ? HoverFill : Surface, Px(28));
		SmoothFill.Stroke(dc, rst, Border, Px(28), 1f);
		Label(dc, "恢复默认", rst, fontMed, Ink, 2085u);

		Native.Rect clr = Physical(Box(92, btnY, 82, 30));
		SmoothFill.Draw(dc, clr, hoverId == "clear_mem" ? HoverFill : Surface, Px(28));
		SmoothFill.Stroke(dc, clr, Border, Px(28), 1f);
		Label(dc, "清除记忆(" + (prefs?.SavedCount ?? 0) + ")", clr, smallFont, Muted, 2085u);

		if (!isAdmin)
		{
			Native.Rect adm = Physical(Box(180, btnY, 82, 30));
			SmoothFill.Draw(dc, adm, hoverId == "admin_restart" ? HoverFill : AccentSoft, Px(28));
			Label(dc, "管理员重启", adm, smallBold, AccentText, 2085u);
		}

		Native.Rect can = Physical(Box(284, btnY, 62, 30));
		SmoothFill.Draw(dc, can, hoverId == "cancel" ? HoverFill : Surface, Px(28));
		SmoothFill.Stroke(dc, can, Border, Px(28), 1f);
		Label(dc, "取消", can, fontMed, Muted, 2085u);

		Native.Rect sav = Physical(Box(352, btnY, 76, 30));
		SmoothFill.Gradient(dc, sav, hoverId == "save" ? Accent2 : Accent, Accent2, Px(28), 18f);
		Label(dc, "保存", sav, fontBold, White, 2085u);
	}

	private static void PaintDivider(IntPtr dc, int logicalY)
	{
		Native.Rect d = Physical(Box(30, logicalY, 382, 1));
		SmoothFill.Draw(dc, d, Border, 0, 160);
	}

	private static void PaintSegmented(IntPtr dc, Native.Rect area, string[] labels, int activeIdx, string idPrefix)
	{
		Native.Rect r = Physical(area);
		SmoothFill.Draw(dc, r, SurfaceAlt, Px(16));
		int pad = Px(3);
		int segW = (r.right - r.left - pad * 2) / labels.Length;
		for (int i = 0; i < labels.Length; i++)
		{
			Native.Rect sr = new Native.Rect { left = r.left + pad + i * segW, top = r.top + pad, right = r.left + pad + (i + 1) * segW, bottom = r.bottom - pad };
			bool active = i == activeIdx;
			if (active)
			{
				SmoothFill.Draw(dc, sr, dark ? Accent : White, Px(12));
				if (!dark) SmoothFill.Stroke(dc, sr, Border, Px(12), 1f);
			}
			else if (hoverId == idPrefix + i)
			{
				SmoothFill.Draw(dc, sr, HoverFill, Px(12));
			}
			Label(dc, labels[i], sr, active ? smallBold : smallFont, active ? (dark ? White : AccentText) : Muted, 2085u);
		}
	}

	private static void DrawRow(IntPtr data)
	{
		DesktopNative.DrawItem drawItem = Marshal.PtrToStructure<DesktopNative.DrawItem>(data);
		bool selected = (drawItem.state & 1) != 0;
		Native.Rect rect = drawItem.rect;
		Solid(drawItem.dc, rect, Surface);
		if (drawItem.index >= Windows.Count) return;

		Target target = Windows[(int)drawItem.index];
		rect.left += Px(2);
		rect.right -= Px(4);
		rect.top += Px(2);
		rect.bottom -= Px(2);

		if (selected)
		{
			SmoothFill.Draw(drawItem.dc, rect, AccentSoft, Px(20));
			Native.Rect bar = new Native.Rect { left = rect.left + Px(2), top = rect.top + Px(10), right = rect.left + Px(5), bottom = rect.bottom - Px(10) };
			SmoothFill.Draw(drawItem.dc, bar, Accent, Px(3));
		}

		int midY = (rect.top + rect.bottom) / 2;
		int iconX = rect.left + Px(12);
		Native.Rect icBg = new Native.Rect { left = iconX, top = midY - Px(14), right = iconX + Px(28), bottom = midY + Px(14) };
		SmoothFill.Draw(drawItem.dc, icBg, selected ? Surface : SurfaceAlt, Px(14));
		DesktopNative.DrawIconEx(drawItem.dc, iconX + Px(5), midY - Px(9), target.icon, Px(18), Px(18), 0u, Zero, 3u);

		int val = Value(target);
		bool isTop = IsTopmost(target.handle);
		bool isPass = IsClickThrough(target.handle);

		int rightEdge = rect.right - Px(8);
		Native.Rect pctPill = new Native.Rect { left = rightEdge - Px(44), top = midY - Px(10), right = rightEdge, bottom = midY + Px(10) };
		if (val >= 0 && val < 100)
		{
			if (selected)
			{
				SmoothFill.Gradient(drawItem.dc, pctPill, Accent, Accent2, Px(20), 15f);
			}
			else
			{
				SmoothFill.Draw(drawItem.dc, pctPill, AccentSoft, Px(20));
			}
			Label(drawItem.dc, val + "%", pctPill, smallBold, selected ? White : AccentText, 2085u);
		}
		else
		{
			Label(drawItem.dc, "100%", pctPill, smallFont, Muted, 2085u);
		}

		int badgeX = pctPill.left - Px(5);
		if (PeekHandles.Contains(target.handle))
		{
			Native.Rect pk = new Native.Rect { left = badgeX - Px(22), top = midY - Px(9), right = badgeX, bottom = midY + Px(9) };
			SmoothFill.Draw(drawItem.dc, pk, SurfaceAlt, Px(10));
			Label(drawItem.dc, "悬", pk, smallBold, AccentText, 2085u);
			badgeX = pk.left - Px(4);
		}
		if (isPass)
		{
			Native.Rect pr = new Native.Rect { left = badgeX - Px(22), top = midY - Px(9), right = badgeX, bottom = midY + Px(9) };
			SmoothFill.Draw(drawItem.dc, pr, SurfaceAlt, Px(10));
			Label(drawItem.dc, "穿", pr, smallBold, AccentText, 2085u);
			badgeX = pr.left - Px(4);
		}
		if (isTop)
		{
			Native.Rect tr = new Native.Rect { left = badgeX - Px(22), top = midY - Px(9), right = badgeX, bottom = midY + Px(9) };
			SmoothFill.Draw(drawItem.dc, tr, SurfaceAlt, Px(10));
			Label(drawItem.dc, "顶", tr, smallBold, AccentText, 2085u);
			badgeX = tr.left - Px(4);
		}

		Native.Rect textRect = new Native.Rect { left = iconX + Px(38), right = badgeX - Px(4), top = rect.top, bottom = rect.bottom };
		if (!string.IsNullOrWhiteSpace(target.appName) && !string.Equals(target.title, target.appName, StringComparison.OrdinalIgnoreCase))
		{
			textRect.top = midY - Px(17);
			textRect.bottom = midY + Px(1);
			Label(drawItem.dc, target.title, textRect, selected ? fontBold : fontMed, Ink);
			textRect.top = midY + Px(2);
			textRect.bottom = midY + Px(17);
			Label(drawItem.dc, target.appName, textRect, smallFont, Muted);
		}
		else
		{
			Label(drawItem.dc, target.label, textRect, selected ? fontBold : fontMed, Ink);
		}
	}

	// Hit-testing & Mouse interaction
	private static string HitTest(int x, int y)
	{
		if (settingsOpen)
		{
			if (Hit(BackArea, x, y)) return "back";
			for (int i = 0; i < 3; i++)
			{
				if (HitSegment(ThemeSegArea, 3, i, x, y)) return "theme_" + i;
			}
			for (int i = 0; i < 2; i++)
			{
				if (HitSegment(CloseSegArea, 2, i, x, y)) return "close_" + i;
			}
			if (Hit(AutoApplyToggleArea, x, y)) return "auto_apply";
			if (Hit(StartupToggleArea, x, y)) return "startup";
			if (Hit(SmoothFadeToggleArea, x, y)) return "smooth_fade";
			for (int i = 0; i < 4; i++)
			{
				if (HitSegment(FloorSegArea, 4, i, x, y)) return "floor_" + i;
			}
			for (int i = 0; i < 2; i++)
			{
				if (HitSegment(TargetModeSegArea, 2, i, x, y)) return "tmode_" + i;
			}
			if (Hit(MasterToggleArea, x, y)) return "master";
			for (int i = 0; i < KeyMap.Count; i++)
			{
				int ry = 378 + i * 29;
				if (Hit(Box(26, ry, 180, 26), x, y)) return "hk_chk_" + i;
				if (Hit(Box(242, ry + 1, 170, 24), x, y)) return "hk_key_" + i;
			}
			int btnY = SettingsBaseHeight - 44 + (!string.IsNullOrEmpty(settingsError) ? 26 : 0);
			if (Hit(Box(14, btnY, 72, 30), x, y)) return "reset_def";
			if (Hit(Box(92, btnY, 82, 30), x, y)) return "clear_mem";
			if (!isAdmin && Hit(Box(180, btnY, 82, 30), x, y)) return "admin_restart";
			if (Hit(Box(284, btnY, 62, 30), x, y)) return "cancel";
			if (Hit(Box(352, btnY, 76, 30), x, y)) return "save";
			return "";
		}

		if (Hit(GearArea, x, y)) return "gear";
		if (Hit(PinArea, x, y)) return "pin";
		if (Hit(PassArea, x, y)) return "pass";
		if (Hit(PeekArea, x, y)) return "peek";
		if (Hit(MinusArea, x, y)) return "minus";
		if (Hit(PlusArea, x, y)) return "plus";
		if (Hit(ToggleArea, x, y)) return "toggle";
		if (Hit(SliderArea, x, y)) return "slider";
		for (int i = 0; i < Presets.Length; i++)
		{
			if (HitSegment(PresetBarArea, Presets.Length, i, x, y)) return "preset_" + i;
		}
		if (Hit(FilterAllArea, x, y)) return "filter_all";
		if (Hit(FilterModArea, x, y)) return "filter_mod";
		if (Hit(SearchBoxArea, x, y)) return "search_box";
		if (Hit(ResetAllArea, x, y)) return "resetall";
		if (lastErrorWasAccessDenied && Hit(Box(352, ListCardBottom + 8, 76, 20), x, y)) return "admin_inline";
		return "";
	}

	private static bool HitSegment(Native.Rect area, int count, int index, int px, int py)
	{
		Native.Rect r = Physical(area);
		if (py < r.top || py >= r.bottom || px < r.left || px >= r.right) return false;
		int w = (r.right - r.left) / count;
		int sx = r.left + index * w;
		return px >= sx && px < (index == count - 1 ? r.right : sx + w);
	}

	private static void HandleClick(int x, int y)
	{
		string hit = HitTest(x, y);
		if (settingsOpen)
		{
			if (!hit.StartsWith("hk_key_")) recordingSlot = -1;
			if (hit == "back" || hit == "cancel")
			{
				CancelSettings();
				return;
			}
			if (hit.StartsWith("theme_") && int.TryParse(hit.Substring(6), out var ti))
			{
				themeMode = (WindowTheme)ti;
				UpdateTheme();
				RepaintPanel();
				return;
			}
			if (hit.StartsWith("close_") && int.TryParse(hit.Substring(6), out var ci))
			{
				draftKeys.CloseToTray = ci == 0;
				RepaintPanel();
				return;
			}
			if (hit == "auto_apply")
			{
				draftKeys.AutoApply = !draftKeys.AutoApply;
				RepaintPanel();
				return;
			}
			if (hit == "startup")
			{
				draftKeys.StartWithWindows = !draftKeys.StartWithWindows;
				RepaintPanel();
				return;
			}
			if (hit == "smooth_fade")
			{
				draftKeys.SmoothFade = !draftKeys.SmoothFade;
				RepaintPanel();
				return;
			}
			if (hit.StartsWith("floor_") && int.TryParse(hit.Substring(6), out var fi) && fi >= 0 && fi < FloorOptions.Length)
			{
				draftKeys.MinOpacity = FloorOptions[fi];
				RepaintPanel();
				return;
			}
			if (hit.StartsWith("tmode_") && int.TryParse(hit.Substring(6), out var mi))
			{
				draftKeys.TargetForeground = mi == 0;
				RepaintPanel();
				return;
			}
			if (hit == "master")
			{
				draftKeys.Master = !draftKeys.Master;
				RepaintPanel();
				return;
			}
			if (hit.StartsWith("hk_chk_") && int.TryParse(hit.Substring(7), out var hci))
			{
				if (draftKeys.Master)
				{
					draftKeys.Enabled[hci] = !draftKeys.Enabled[hci];
					RepaintPanel();
				}
				return;
			}
			if (hit.StartsWith("hk_key_") && int.TryParse(hit.Substring(7), out var hki))
			{
				if (!draftKeys.Master || !draftKeys.Enabled[hki]) return;
				if (hki == 0)
				{
					int curIdx = Array.IndexOf(WheelModCycle, draftKeys.Mod[0]);
					draftKeys.Mod[0] = WheelModCycle[(curIdx + 1) % WheelModCycle.Length];
					recordingSlot = -1;
				}
				else
				{
					recordingSlot = (recordingSlot == hki) ? -1 : hki;
				}
				settingsError = "";
				RepaintPanel();
				return;
			}
			if (hit == "reset_def")
			{
				draftKeys = new KeyMap();
				themeMode = WindowTheme.System;
				settingsError = "";
				recordingSlot = -1;
				UpdateTheme();
				RepaintPanel();
				return;
			}
			if (hit == "clear_mem")
			{
				prefs?.ClearProfiles();
				SavePreferences();
				settingsError = "";
				RepaintPanel();
				return;
			}
			if (hit == "admin_restart")
			{
				RestartAsAdmin();
				return;
			}
			if (hit == "save")
			{
				ApplySettings();
				return;
			}
			RepaintPanel();
			return;
		}

		// Main panel clicks
		if (hit == "gear")
		{
			OpenSettings();
			return;
		}
		if (hit == "filter_all")
		{
			if (filterModifiedOnly) { filterModifiedOnly = false; ApplyFilter(); }
			return;
		}
		if (hit == "filter_mod")
		{
			if (!filterModifiedOnly) { filterModifiedOnly = true; ApplyFilter(); }
			return;
		}
		if (hit == "search_box")
		{
			DesktopNative.SetFocus(search);
			return;
		}
		if (hit == "resetall")
		{
			RestoreAllWindows();
			return;
		}
		if (hit == "admin_inline")
		{
			RestartAsAdmin();
			return;
		}

		Target cur = Current();
		if (!Alive(cur)) return;

		if (hit == "pin")
		{
			ToggleTopmost(cur, showToast: false);
		}
		else if (hit == "pass")
		{
			ToggleClickThrough(cur, showToast: false);
		}
		else if (hit == "peek")
		{
			TogglePeek(cur);
		}
		else if (hit == "minus")
		{
			int v = ClampOpacity(Value(cur) - 5);
			ApplyValue(cur, v, remember: true);
		}
		else if (hit == "plus")
		{
			int v = ClampOpacity(Value(cur) + 5);
			ApplyValue(cur, v, remember: true);
		}
		else if (hit == "toggle")
		{
			Flip(cur);
		}
		else if (hit == "slider")
		{
			Fades.Remove(cur.handle);
			draggingSlider = true;
			dragTarget = cur;
			dragStart = Value(cur);
			dragPrevious = cur.previous;
			SetCapture(main);
			ScrubSlider(x);
		}
		else if (hit.StartsWith("preset_") && int.TryParse(hit.Substring(7), out var pi) && pi >= 0 && pi < Presets.Length)
		{
			AnimateTo(cur, ClampOpacity(Presets[pi]), remember: true);
		}
	}

	private static void ScrubSlider(int px)
	{
		if (!Alive(dragTarget) || dragTarget != Current()) return;
		Native.Rect sl = Physical(SliderArea);
		int left = sl.left + Px(9);
		int right = sl.right - Px(9);
		int span = Math.Max(1, right - left);
		int raw = (Math.Max(0, Math.Min(span, px - left)) * 100 + span / 2) / span;
		int clamped = ClampOpacity(raw);
		if (Value(dragTarget) != clamped)
		{
			ApplyValue(dragTarget, clamped, remember: true);
		}
	}

	private static int ClampOpacity(int value)
	{
		if (value >= 100) return 100;
		return Math.Max(activeKeys.MinOpacity, Math.Min(100, value));
	}

	private static void HandleHotkeyRecord(uint vk)
	{
		if (vk == 27) // Esc cancels recording
		{
			recordingSlot = -1;
			RepaintPanel();
			return;
		}
		if (KeyMap.KeyName(vk) == null) return;
		uint mod = CurrentModifiers();
		if (mod == 0)
		{
			settingsError = "请至少按住一个修饰键（Ctrl / Alt / Shift / Win）再按主键。";
			ResizePanel();
			RepaintPanel();
			return;
		}
		draftKeys.Mod[recordingSlot] = mod;
		draftKeys.Key[recordingSlot] = vk;
		recordingSlot = -1;
		settingsError = "";
		ResizePanel();
		RepaintPanel();
	}

	private static uint CurrentModifiers()
	{
		uint mod = 0u;
		if (DesktopNative.GetAsyncKeyState(18) < 0) mod |= 1u;
		if (DesktopNative.GetAsyncKeyState(17) < 0) mod |= 2u;
		if (DesktopNative.GetAsyncKeyState(16) < 0) mod |= 4u;
		if (DesktopNative.GetAsyncKeyState(91) < 0 || DesktopNative.GetAsyncKeyState(92) < 0) mod |= 8u;
		return mod;
	}

	// Settings lifecycle
	private static void OpenSettings()
	{
		if (settingsOpen) return;
		settingsOpen = true;
		recordingSlot = -1;
		settingsError = keyWarning ?? "";
		draftKeys = activeKeys.Clone();
		savedThemeMode = themeMode;
		Native.ShowWindow(percent, 0);
		Native.ShowWindow(search, 0);
		Native.ShowWindow(list, 0);
		ResizePanel();
		RepaintPanel();
	}

	private static void CancelSettings()
	{
		if (!settingsOpen) return;
		themeMode = savedThemeMode;
		UpdateTheme();
		CloseSettings();
	}

	private static void CloseSettings()
	{
		settingsOpen = false;
		recordingSlot = -1;
		settingsError = "";
		Native.ShowWindow(percent, 5);
		Native.ShowWindow(search, 5);
		Native.ShowWindow(list, 5);
		ResizePanel();
		RepaintPanel();
		Display();
	}

	private static void ApplySettings()
	{
		string err = draftKeys.Conflict();
		if (err == null)
		{
			ReleaseKeys();
			err = RegisterKeys(draftKeys);
			if (err == null)
			{
				if (prefs != null)
				{
					prefs.SetKeys(draftKeys);
					prefs.SetTheme(themeMode);
					try
					{
						prefs.Save();
					}
					catch (Exception ex)
					{
						err = ex.Message;
						prefs.SetKeys(activeKeys);
						prefs.SetTheme(savedThemeMode);
					}
				}
				if (err == null)
				{
					activeKeys = draftKeys.Clone();
					savedThemeMode = themeMode;
					keyWarning = null;
					ApplyStartupRegistry(activeKeys.StartWithWindows);
					CloseSettings();
					SetStatus(prefs == null ? "设置仅本次有效" : "", isError: false);
					return;
				}
			}
			ReleaseKeys();
			keyWarning = RegisterKeys(activeKeys);
			if (keyWarning != null && keyWarning != err) err = err + " " + keyWarning;
		}
		settingsError = err;
		ResizePanel();
		RepaintPanel();
	}

	// Window enumeration & filtering
	private static Target Current()
	{
		int idx = Send(list, 392);
		return (idx >= 0 && idx < Windows.Count) ? Windows[idx] : null;
	}

	private static bool Alive(Target t) => t != null && Native.GetWindowThreadProcessId(t.handle, out var pid) == t.thread && pid == t.pid;

	private static int CountModifiedWindows()
	{
		int count = 0;
		foreach (Target t in AllWindows)
		{
			int v = Value(t);
			if ((v >= 0 && v < 100) || IsTopmost(t.handle) || IsClickThrough(t.handle))
			{
				count++;
			}
		}
		return count;
	}

	private static bool IsTopmost(IntPtr h) => (Native.GetWindowLong(h, ExStyle) & TopmostEx) != 0;

	private static bool IsClickThrough(IntPtr h) => (Native.GetWindowLong(h, ExStyle) & Transparent) != 0;

	private static void ToggleTopmost(Target t, bool showToast)
	{
		if (!Alive(t)) return;
		bool currently = IsTopmost(t.handle);
		if (!TopmostOriginal.ContainsKey(t.handle))
		{
			TopmostOriginal[t.handle] = currently;
		}
		bool next = !currently;
		if (Native.SetWindowPos(t.handle, next ? (IntPtr)(-1) : (IntPtr)(-2), 0, 0, 0, 0, 0x0013u))
		{
			if (!next && TopmostOriginal.TryGetValue(t.handle, out var orig) && orig == next)
			{
				TopmostOriginal.Remove(t.handle);
			}
			if (showToast) ShowToast(t, next ? "已置顶" : "取消置顶");
			RepaintPanel();
			Native.RedrawWindow(list, Zero, Zero, 261u);
		}
		else
		{
			SetStatus("无法修改置顶状态（目标权限较高）。", isError: true, accessDenied: true);
		}
	}

	private static void ToggleClickThrough(Target t, bool showToast)
	{
		if (!Alive(t)) return;
		if (t.interactive)
		{
			SetStatus("此窗口使用兼容透明模式（如 UU 远程），不支持鼠标穿透。", isError: true);
			return;
		}
		int ex = Native.GetWindowLong(t.handle, ExStyle);
		bool currently = (ex & Transparent) != 0;
		bool next = !currently;
		if (next)
		{
			bool needLayer = (ex & Layered) == 0;
			if (needLayer)
			{
				if (!Originals.ContainsKey(t.handle))
				{
					State orig = Read(t.handle);
					if (orig != null && Native.SetProp(t.handle, Tag, One))
					{
						Originals[t.handle] = orig;
					}
				}
				if (!ChangeLayer(t.handle, true) || (Native.GetWindowLong(t.handle, ExStyle) & Layered) == 0)
				{
					SetStatus("无法开启鼠标穿透：目标权限较高或不支持分层样式。", isError: true, accessDenied: true);
					return;
				}
				Native.SetLayeredWindowAttributes(t.handle, 0u, 255, 2u);
			}
			int updated = Native.GetWindowLong(t.handle, ExStyle) | Transparent;
			Native.SetLastError(0u);
			Native.SetWindowLong(t.handle, ExStyle, updated);
			Native.SetWindowPos(t.handle, Zero, 0, 0, 0, 0, 55u);
			if ((Native.GetWindowLong(t.handle, ExStyle) & (Layered | Transparent)) != (Layered | Transparent))
			{
				SetStatus("目标窗口拒绝了鼠标穿透（权限较高）。", isError: true, accessDenied: true);
				return;
			}
			ClickThroughOwned.Add(t.handle);
			lastClickThrough = t.handle;
		}
		else
		{
			int updated = ex & ~Transparent;
			Native.SetLastError(0u);
			Native.SetWindowLong(t.handle, ExStyle, updated);
			Native.SetWindowPos(t.handle, Zero, 0, 0, 0, 0, 55u);
			ClickThroughOwned.Remove(t.handle);
			if (lastClickThrough == t.handle) lastClickThrough = Zero;
		}
		SetStatus("", isError: false);
		if (showToast) ShowToast(t, next ? "已开启穿透" : "已关闭穿透");
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
	}

	private static void ClearAllClickThrough()
	{
		foreach (IntPtr h in new List<IntPtr>(ClickThroughOwned))
		{
			int ex = Native.GetWindowLong(h, ExStyle);
			Native.SetWindowLong(h, ExStyle, ex & ~Transparent);
			Native.SetWindowPos(h, Zero, 0, 0, 0, 0, 55u);
		}
		ClickThroughOwned.Clear();
		lastClickThrough = Zero;
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
	}

	private static void TogglePeek(Target t)
	{
		if (!Alive(t)) return;
		bool next = !PeekHandles.Contains(t.handle);
		if (next)
		{
			PeekHandles.Add(t.handle);
			Native.SetTimer(main, PeekTimer, 120u, Zero);
		}
		else
		{
			PeekHandles.Remove(t.handle);
			if (PeekHovered.TryGetValue(t.handle, out var origVal))
			{
				PeekHovered.Remove(t.handle);
				AnimateTo(t, origVal, remember: false);
			}
			if (PeekHandles.Count == 0) Native.KillTimer(main, PeekTimer);
		}
		prefs?.SetPeek(t.key, next);
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
	}

	private static void UpdatePeek()
	{
		if (PeekHandles.Count == 0)
		{
			Native.KillTimer(main, PeekTimer);
			return;
		}
		if (!DesktopNative.GetCursorPos(out var pt)) return;
		IntPtr topUnderCursor = DesktopNative.GetAncestor(DesktopNative.WindowFromPhysicalPoint(pt), 2u);
		foreach (IntPtr h in new List<IntPtr>(PeekHandles))
		{
			if (!known.TryGetValue(h, out var t) || !Alive(t))
			{
				PeekHandles.Remove(h);
				PeekHovered.Remove(h);
				continue;
			}
			bool hovered = false;
			if (!IsIconic(h) && Native.IsWindowVisible(h) && DesktopNative.GetWindowRect(h, out var r))
			{
				bool inRect = pt.x >= r.left && pt.x < r.right && pt.y >= r.top && pt.y < r.bottom;
				if (inRect)
				{
					// Click-through windows are skipped by WindowFromPhysicalPoint, so rect hit suffices for them
					if (IsClickThrough(h) || topUnderCursor == h || (Blends.TryGetValue(h, out var bl) && bl.Host == topUnderCursor))
					{
						hovered = true;
					}
				}
			}
			if (hovered)
			{
				if (!PeekHovered.ContainsKey(h))
				{
					int curVal = Value(t);
					if (curVal >= 0 && curVal < 95)
					{
						PeekHovered[h] = curVal;
						AnimateTo(t, 100, remember: false);
					}
				}
			}
			else if (PeekHovered.TryGetValue(h, out var baseVal))
			{
				PeekHovered.Remove(h);
				AnimateTo(t, baseVal, remember: false);
			}
		}
	}

	private static void ToggleCompatMode(Target t)
	{
		if (!Alive(t)) return;
		if (t.cls == "Qt51519QWindowIcon")
		{
			SetStatus("UU 远程默认使用兼容透明模式，无需切换。", isError: false);
			return;
		}
		int curVal = Value(t);
		bool next = !t.interactive;
		if (next)
		{
			if (Originals.ContainsKey(t.handle)) Restore(t.handle);
			if (ClickThroughOwned.Contains(t.handle)) ToggleClickThrough(t, showToast: false);
		}
		else
		{
			RemoveBlend(t.handle);
		}
		t.interactive = next;
		prefs?.SetCompat(t.key, next);
		if (curVal >= 0 && curVal < 100)
		{
			ApplyValue(t, curVal, remember: false);
		}
		Display();
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
	}

	private static void AnimateTo(Target t, int targetVal, bool remember)
	{
		if (!Alive(t)) return;
		if (!activeKeys.SmoothFade)
		{
			ApplyValue(t, targetVal, remember, updateLast: remember);
			return;
		}
		int from = Value(t);
		if (from < 0 || from == targetVal)
		{
			ApplyValue(t, targetVal, remember, updateLast: remember);
			return;
		}
		Fades[t.handle] = new FadeJob
		{
			target = t,
			from = from,
			to = targetVal,
			startTick = Environment.TickCount,
			durationMs = 120,
			remember = remember
		};
		Native.SetTimer(main, FadeTimer, 15u, Zero);
	}

	private static void StepFades()
	{
		if (Fades.Count == 0)
		{
			Native.KillTimer(main, FadeTimer);
			return;
		}
		long now = Environment.TickCount;
		foreach (IntPtr h in new List<IntPtr>(Fades.Keys))
		{
			FadeJob job = Fades[h];
			if (!Alive(job.target))
			{
				Fades.Remove(h);
				continue;
			}
			double p = Math.Max(0.0, Math.Min(1.0, (now - job.startTick) / (double)job.durationMs));
			double eased = 1.0 - Math.Pow(1.0 - p, 3.0);
			int cur = (p >= 1.0) ? job.to : (int)Math.Round(job.from + (job.to - job.from) * eased);
			bool isFinal = p >= 1.0;
			ApplyValue(job.target, cur, remember: isFinal && job.remember, updateLast: isFinal && job.remember);
			if (isFinal)
			{
				Fades.Remove(h);
			}
		}
		if (Fades.Count == 0)
		{
			Native.KillTimer(main, FadeTimer);
		}
	}

	private static IntPtr ListSubclass(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
	{
		if (msg == 513) // WM_LBUTTONDOWN: click right-side opacity pill to quick-flip!
		{
			int mx = (short)(l.ToInt64() & 0xFFFF);
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			GetClientRect(hwnd, out var cr);
			if (mx >= cr.right - Px(56))
			{
				int hit = Send(hwnd, 425, 0, (my << 16) | (mx & 0xFFFF)); // LB_ITEMFROMPOINT
				int idx = hit & 0xFFFF;
				if ((hit >> 16) == 0 && idx >= 0 && idx < Windows.Count)
				{
					Send(hwnd, 390, idx);
					Target t = Windows[idx];
					RememberTarget(t);
					Flip(t);
					return Zero;
				}
			}
		}
		else if (msg == 517) // WM_RBUTTONUP: context menu
		{
			int mx = (short)(l.ToInt64() & 0xFFFF);
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			int hit = Send(hwnd, 425, 0, (my << 16) | (mx & 0xFFFF));
			int idx = hit & 0xFFFF;
			if ((hit >> 16) == 0 && idx >= 0 && idx < Windows.Count)
			{
				Send(hwnd, 390, idx);
				Target t = Windows[idx];
				RememberTarget(t);
				Display();
				ShowRowContextMenu(t);
				return Zero;
			}
		}
		return DefSubclassProc(hwnd, msg, w, l);
	}

	private static void ClosePopupMenu()
	{
		if (popupMenu != Zero)
		{
			Native.ShowWindow(popupMenu, 0);
		}
		popupHoverIndex = -1;
		popupTracking = false;
	}

	private static void ShowRowContextMenu(Target t)
	{
		if (!Alive(t) || !DesktopNative.GetCursorPos(out var pt)) return;
		int v = Value(t);
		bool isTop = IsTopmost(t.handle);
		bool isPass = IsClickThrough(t.handle);
		bool isPeek = PeekHandles.Contains(t.handle);

		popupTarget = t;
		popupHoverIndex = -1;
		popupItems.Clear();
		popupItems.Add(new MenuEntry { id = 1, text = v == 100 ? ("切到 " + t.last + "%") : "恢复 100%" });
		popupItems.Add(new MenuEntry { id = 2, text = "窗口置顶", checkedState = isTop });
		popupItems.Add(new MenuEntry { id = 3, text = "鼠标穿透", checkedState = isPass, disabled = t.interactive });
		popupItems.Add(new MenuEntry { id = 4, text = "悬停自动清晰 (Peek)", checkedState = isPeek });
		popupItems.Add(new MenuEntry { id = 5, text = "兼容透明模式", checkedState = t.interactive, disabled = t.cls == "Qt51519QWindowIcon" });
		popupItems.Add(new MenuEntry { separator = true });
		popupItems.Add(new MenuEntry { id = 6, text = "恢复此窗口全部状态" });
		popupItems.Add(new MenuEntry { id = 7, text = "清除此窗口记忆" });

		int w = Px(198);
		int h = Px(12);
		foreach (MenuEntry item in popupItems) h += item.separator ? Px(9) : Px(30);

		int vx = GetSystemMetrics(76);
		int vy = GetSystemMetrics(77);
		int vw = GetSystemMetrics(78);
		int vh = GetSystemMetrics(79);
		int x = Math.Min(pt.x, vx + vw - w - Px(6));
		int y = Math.Min(pt.y, vy + vh - h - Px(6));
		if (x < vx) x = vx;
		if (y < vy) y = vy;

		if (popupMenu == Zero)
		{
			popupMenu = Native.CreateWindowEx(0x00080088, "WindowOpacity.Menu", "", unchecked((int)0x80000000u), x, y, w, h, main, Zero, module, Zero);
			if (popupMenu == Zero) return;
			Native.SetLayeredWindowAttributes(popupMenu, 0u, 248, 2u);
		}
		Native.SetWindowPos(popupMenu, (IntPtr)(-1), x, y, w, h, 0x0040u);
		IntPtr rgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, Px(14), Px(14));
		if (rgn != Zero && SetWindowRgn(popupMenu, rgn, true) == 0) Native.DeleteObject(rgn);
		DesktopNative.SetForegroundWindow(popupMenu);
		InvalidatePanel(popupMenu, Zero, erase: false);
	}

	private static int PopupIndexAt(int py)
	{
		int y = Px(6);
		for (int i = 0; i < popupItems.Count; i++)
		{
			int ih = popupItems[i].separator ? Px(9) : Px(30);
			if (!popupItems[i].separator && py >= y && py < y + ih) return i;
			y += ih;
		}
		return -1;
	}

	private static void PaintPopupMenu(IntPtr hwnd)
	{
		IntPtr screenDc = BeginPaint(hwnd, out var paint);
		try
		{
			GetClientRect(hwnd, out var client);
			int cw = client.right - client.left;
			int ch = client.bottom - client.top;
			if (cw <= 0 || ch <= 0) return;

			IntPtr memDc = CreateCompatibleDC(screenDc);
			IntPtr bmp = CreateCompatibleBitmap(screenDc, cw, ch);
			IntPtr oldBmp = SelectObject(memDc, bmp);
			try
			{
				Solid(memDc, client, Surface);
				SmoothFill.Stroke(memDc, client, Border, Px(14), Math.Max(1.2f, Px(1)));
				int y = Px(6);
				for (int i = 0; i < popupItems.Count; i++)
				{
					MenuEntry item = popupItems[i];
					if (item.separator)
					{
						SmoothFill.Draw(memDc, new Native.Rect { left = Px(12), top = y + Px(4), right = cw - Px(12), bottom = y + Px(5) }, Border, 0, 180);
						y += Px(9);
						continue;
					}
					int ih = Px(30);
					Native.Rect row = new Native.Rect { left = Px(6), top = y + Px(1), right = cw - Px(6), bottom = y + ih - Px(1) };
					bool hov = i == popupHoverIndex && !item.disabled;
					if (hov)
					{
						SmoothFill.Draw(memDc, row, AccentSoft, Px(14));
					}
					if (item.checkedState)
					{
						int cy = (row.top + row.bottom) / 2;
						Native.Rect cb = new Native.Rect { left = row.left + Px(9), top = cy - Px(7), right = row.left + Px(23), bottom = cy + Px(7) };
						if (item.disabled)
						{
							SmoothFill.Draw(memDc, cb, SurfaceAlt, Px(6));
							SmoothFill.DrawCheckMark(memDc, cb, Muted, Math.Max(1.4f, Px(1)));
						}
						else
						{
							SmoothFill.Gradient(memDc, cb, Accent, Accent2, Px(6), 30f);
							SmoothFill.DrawCheckMark(memDc, cb, White, Math.Max(1.4f, Px(1)));
						}
					}
					uint fg = item.disabled ? Muted : (hov ? AccentText : Ink);
					Native.Rect tr = new Native.Rect { left = row.left + Px(30), top = row.top, right = row.right - Px(8), bottom = row.bottom };
					Label(memDc, item.text, tr, hov ? fontBold : fontMed, fg);
					y += ih;
				}
				BitBlt(screenDc, 0, 0, cw, ch, memDc, 0, 0, 0x00CC0020u);
			}
			finally
			{
				SelectObject(memDc, oldBmp);
				Native.DeleteObject(bmp);
				DeleteDC(memDc);
			}
		}
		finally
		{
			EndPaint(hwnd, ref paint);
		}
	}

	private static IntPtr PopupMenuEvents(IntPtr h, uint msg, IntPtr w, IntPtr l)
	{
		if (msg == 20) return One;
		if (msg == 15) { PaintPopupMenu(h); return Zero; }
		if (msg == 6 && (w.ToInt64() & 0xFFFF) == 0) // WM_ACTIVATE -> WA_INACTIVE
		{
			ClosePopupMenu();
			return Zero;
		}
		if (msg == 256 && w == (IntPtr)27) // Esc
		{
			ClosePopupMenu();
			return Zero;
		}
		if (msg == 512) // WM_MOUSEMOVE
		{
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			if (!popupTracking)
			{
				TrackMouse tm = new TrackMouse { cbSize = (uint)Marshal.SizeOf<TrackMouse>(), dwFlags = 2u, hwndTrack = h };
				TrackMouseEvent(ref tm);
				popupTracking = true;
			}
			int next = PopupIndexAt(my);
			if (next != popupHoverIndex)
			{
				popupHoverIndex = next;
				InvalidatePanel(h, Zero, erase: false);
			}
			return Zero;
		}
		if (msg == 675) // WM_MOUSELEAVE
		{
			popupTracking = false;
			if (popupHoverIndex != -1)
			{
				popupHoverIndex = -1;
				InvalidatePanel(h, Zero, erase: false);
			}
			return Zero;
		}
		if (msg == 514) // WM_LBUTTONUP
		{
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			int idx = PopupIndexAt(my);
			Target t = popupTarget;
			int cmd = (idx >= 0 && idx < popupItems.Count && !popupItems[idx].disabled) ? popupItems[idx].id : 0;
			ClosePopupMenu();
			if (cmd > 0 && Alive(t)) ExecuteRowMenuAction(t, cmd);
			return Zero;
		}
		return Native.DefWindowProc(h, msg, w, l);
	}

	private static void ExecuteRowMenuAction(Target t, int cmd)
	{
		if (cmd == 1) Flip(t);
		else if (cmd == 2) ToggleTopmost(t, showToast: false);
		else if (cmd == 3) ToggleClickThrough(t, showToast: false);
		else if (cmd == 4) TogglePeek(t);
		else if (cmd == 5) ToggleCompatMode(t);
		else if (cmd == 6)
		{
			Fades.Remove(t.handle);
			PeekHovered.Remove(t.handle);
			if (IsClickThrough(t.handle)) ToggleClickThrough(t, showToast: false);
			if (IsTopmost(t.handle)) ToggleTopmost(t, showToast: false);
			if (Blends.ContainsKey(t.handle)) RemoveBlend(t.handle);
			else if (Originals.ContainsKey(t.handle)) Restore(t.handle);
			Display();
			RepaintPanel();
			Native.RedrawWindow(list, Zero, Zero, 261u);
		}
		else if (cmd == 7)
		{
			prefs?.Set(t.key, null);
			prefs?.SetCompat(t.key, false);
			prefs?.SetPeek(t.key, false);
			SavePreferences();
			RepaintPanel();
		}
	}

	private static void RestoreAllWindows()
	{
		Fades.Clear();
		Native.KillTimer(main, FadeTimer);
		PeekHovered.Clear();
		ClearAllClickThrough();

		foreach (KeyValuePair<IntPtr, bool> kv in new List<KeyValuePair<IntPtr, bool>>(TopmostOriginal))
		{
			Native.SetWindowPos(kv.Key, kv.Value ? (IntPtr)(-1) : (IntPtr)(-2), 0, 0, 0, 0, 0x0013u);
		}
		TopmostOriginal.Clear();

		foreach (IntPtr h in new List<IntPtr>(Blends.Keys))
		{
			RemoveBlend(h);
		}
		foreach (IntPtr h in new List<IntPtr>(Originals.Keys))
		{
			Restore(h);
		}

		Display();
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
	}

	private static string AppPath(uint pid)
	{
		IntPtr h = DesktopNative.OpenProcess(4096u, inherit: false, pid);
		if (h == Zero) return null;
		try
		{
			StringBuilder sb = new StringBuilder(2048);
			int len = sb.Capacity;
			return DesktopNative.QueryFullProcessImageName(h, 0u, sb, ref len) ? sb.ToString() : null;
		}
		finally
		{
			DesktopNative.CloseHandle(h);
		}
	}

	private static IntPtr WindowIcon(IntPtr h)
	{
		IntPtr icon = IntPtr.Size == 8 ? DesktopNative.ClassIcon64(h, -34) : (IntPtr)(int)Native.GetClassLong(h, -34);
		if (icon == Zero) DesktopNative.SendMessageTimeout(h, 127u, (IntPtr)2, Zero, 2u, 25u, out icon);
		return icon != Zero ? icon : DesktopNative.LoadIcon(Zero, (IntPtr)32512);
	}

	private static bool SameKey(string a, string b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

	private static void RememberTarget(Target target)
	{
		if (target == null) return;
		bool flag = SameKey(target.key, preferredKey);
		if (pinned != target) siblings.Clear();
		foreach (Target w in AllWindows)
		{
			if (w != target && SameKey(w.key, target.key)) siblings.Add(w);
		}
		sharedKey = (flag && sharedKey) || AllWindows.Exists(other => other != target && SameKey(other.key, target.key));
		pinned = target;
		preferredKey = target.key;
		preferredTitle = target.title;
		prefs?.Select(preferredKey, preferredTitle, sharedKey);
	}

	private static Target ResolveSelection(List<Target> candidates, Target old)
	{
		siblings.RemoveWhere(t => !candidates.Contains(t));
		if (pinned != null && candidates.Contains(pinned))
		{
			foreach (Target c in candidates)
			{
				if (c != pinned && SameKey(c.key, pinned.key)) siblings.Add(c);
			}
			if (siblings.Count > 0) sharedKey = true;
			preferredKey = pinned.key;
			preferredTitle = pinned.title;
			prefs?.Select(preferredKey, preferredTitle, sharedKey);
			return pinned;
		}
		if (preferredKey == null)
		{
			if (pinned != null) return null;
			if (candidates.Contains(old)) return old;
			return (candidates.Count != 0 && (prefs == null || !prefs.HasProfiles)) ? candidates[0] : null;
		}
		List<Target> byKey = candidates.FindAll(t => SameKey(t.key, preferredKey));
		if (byKey.Count > 1)
		{
			sharedKey = true;
			prefs?.Select(preferredKey, preferredTitle, shared: true);
		}
		List<Target> exact = byKey.FindAll(t => !siblings.Contains(t) && t.title == preferredTitle);
		Target resolved = exact.Count == 1 ? exact[0] : (byKey.Count == 1 && !sharedKey ? byKey[0] : null);
		if (resolved != null)
		{
			pinned = resolved;
			preferredTitle = resolved.title;
			prefs?.Select(preferredKey, preferredTitle, sharedKey);
		}
		return resolved;
	}

	private static Target ActionTarget()
	{
		if (activeKeys.TargetForeground)
		{
			IntPtr fg = DesktopNative.GetForegroundWindow();
			if (fg != Zero && fg != main)
			{
				Target fgTarget = AtRoot(DesktopNative.GetAncestor(fg, 2u));
				if (Alive(fgTarget)) return fgTarget;
			}
		}
		Target cur = Current();
		if (!Alive(cur))
		{
			Refresh();
			cur = Current();
		}
		return cur;
	}

	private static void Refresh()
	{
		Target oldSel = Current();
		List<Target> found = new List<Target>();
		List<Target> added = new List<Target>();
		HashSet<IntPtr> seen = new HashSet<IntPtr>();
		IntPtr shell = Native.GetShellWindow();
		bool changed = false;

		Native.EnumWindows((IntPtr h, IntPtr unused) =>
		{
			uint thread = Native.GetWindowThreadProcessId(h, out var pid);
			if (pid == ourPid || h == shell || thread == 0) return true;
			if (!Originals.ContainsKey(h) && !Blends.ContainsKey(h) && (!Native.IsWindowVisible(h) || (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0)))
			{
				return true;
			}
			StringBuilder sb = new StringBuilder(512);
			Native.GetClassName(h, sb, sb.Capacity);
			string cls = sb.ToString();
			bool interactive = cls == "Qt51519QWindowIcon";
			if (!interactive && ((Native.GetClassLong(h, -26) & 0x60) != 0 || Read(h) == null)) return true;

			sb.Clear();
			Native.GetWindowText(h, sb, sb.Capacity);
			string title = sb.ToString();
			if (title.Length == 0 && ((Native.GetWindowLong(h, ExStyle) & 0x80) != 0 || cls == "WorkerW" || cls.Contains("TrayWnd"))) return true;
			if (title.Length == 0) title = cls;

			bool isNew = !known.TryGetValue(h, out var t) || t.pid != pid || t.thread != thread || t.cls != cls;
			if (isNew)
			{
				t = new Target { handle = h, pid = pid, thread = thread, cls = cls, path = AppPath(pid), interactive = interactive, icon = WindowIcon(h) };
				known[h] = t;
			}
			seen.Add(h);
			if (t.refusedStyle.HasValue)
			{
				if (Native.GetWindowLong(h, ExStyle) == t.refusedStyle.Value) return true;
				t.refusedStyle = null;
				isNew = true;
			}
			if (t.title != title || isNew)
			{
				string appName = t.path == null ? "" : Path.GetFileNameWithoutExtension(t.path);
				t.appName = appName;
				bool isUu = appName.IndexOf("uu", StringComparison.OrdinalIgnoreCase) >= 0 && t.interactive;
				string prefix = isUu ? "UU 远程 · " : ((appName.Length == 0 || title.IndexOf(appName, StringComparison.OrdinalIgnoreCase) >= 0) ? "" : (appName + " · "));
				t.label = prefix + title;
				string newKey = t.path == null ? null : (t.path + "|" + cls + (t.interactive ? ("|" + title) : ""));
				if (isNew || newKey != t.key) added.Add(t);
				t.key = newKey;
				if (!t.interactive && prefs != null && prefs.IsCompat(newKey)) t.interactive = true;
				if (prefs != null && prefs.IsPeek(newKey) && PeekHandles.Add(h)) Native.SetTimer(main, PeekTimer, 120u, Zero);
				t.title = title;
				changed = true;
			}
			found.Add(t);
			return true;
		}, Zero);

		foreach (IntPtr h in new List<IntPtr>(known.Keys))
		{
			if (!seen.Contains(h)) known.Remove(h);
		}
		foreach (IntPtr h in new List<IntPtr>(Originals.Keys))
		{
			if (Native.GetProp(h, Tag) != One) Originals.Remove(h);
		}

		found.Sort((a, b) =>
		{
			int cmp = b.recent.CompareTo(a.recent);
			if (cmp == 0) cmp = StringComparer.CurrentCultureIgnoreCase.Compare(a.label, b.label);
			return cmp != 0 ? cmp : a.handle.ToInt64().CompareTo(b.handle.ToInt64());
		});

		Target resolved = ResolveSelection(found, oldSel);
		if (!changed && found.Count == AllWindows.Count)
		{
			for (int i = 0; i < found.Count; i++)
			{
				if (found[i] != AllWindows[i]) { changed = true; break; }
			}
		}
		else
		{
			changed = true;
		}
		changed |= resolved != oldSel;

		if (changed)
		{
			AllWindows.Clear();
			AllWindows.AddRange(found);
			ApplyFilter(resolved, oldSel);
		}

		if (resolved != null && resolved != oldSel && pinned == resolved && !added.Contains(resolved) && !resolved.profileApplied)
		{
			added.Add(resolved);
		}
		foreach (Target t in added)
		{
			if ((!sharedKey || !SameKey(t.key, preferredKey) || t == resolved) && prefs != null && prefs.Lookup(t.key, out var p))
			{
				if (prefs.Keys.AutoApply)
				{
					t.profileApplied = ApplyValue(t, p, remember: false);
				}
				t.last = prefs.LastToggle(t.key);
			}
		}
	}

	private static void ApplyFilter(Target preferSel = null, Target oldSel = null)
	{
		Target targetSel = preferSel ?? Current();
		int topIdx = Send(list, 398);
		if (!settingsOpen) Send(list, 11, 0);
		Send(list, 388);
		Windows.Clear();
		string q = (searchQuery ?? "").Trim();
		foreach (Target t in AllWindows)
		{
			if (filterModifiedOnly)
			{
				int v = Value(t);
				if (!(v >= 0 && v < 100) && !IsTopmost(t.handle) && !IsClickThrough(t.handle)) continue;
			}
			if (q.Length > 0 && t.label.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && (t.appName ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			if ((int)Native.AddString(list, 384, Zero, t.label) >= 0)
			{
				Windows.Add(t);
			}
		}
		int idx = Windows.IndexOf(targetSel);
		if (idx < 0 && Windows.Count > 0 && preferSel == null) idx = 0;
		Send(list, 390, idx);
		if (idx >= 0 && targetSel == oldSel && topIdx >= 0)
		{
			Send(list, 407, Math.Min(topIdx, Math.Max(0, Windows.Count - 1)));
		}
		if (!settingsOpen)
		{
			Send(list, 11, 1);
			Native.RedrawWindow(list, Zero, Zero, 261u);
		}
		if (DesktopNative.GetFocus() != percent || Current() != oldSel)
		{
			Display();
		}
		ResizePanel();
		RepaintPanel();
	}

	// Opacity engine (preserved & enhanced)
	private static State Read(IntPtr h)
	{
		State s = new State { layered = (Native.GetWindowLong(h, ExStyle) & Layered) != 0, alpha = byte.MaxValue };
		if (s.layered && !Native.GetLayeredWindowAttributes(h, out s.key, out s.alpha, out s.flags)) return null;
		return s;
	}

	private static int Value(Target t)
	{
		if (!Alive(t)) return -1;
		if (t.interactive) return Blends.TryGetValue(t.handle, out var b) ? b.Percent : 100;
		State s = Read(t.handle);
		if (s == null) return -1;
		return (s.flags & 2) != 0 ? (s.alpha * 100 + 127) / 255 : 100;
	}

	private static void Display(string message = null, bool isError = false)
	{
		Target cur = Current();
		int v = Value(cur);
		bool enable = v >= 0;
		Native.EnableWindow(percent, enable);
		if (enable)
		{
			Native.SetWindowText(percent, v.ToString());
		}
		else
		{
			Native.SetWindowText(percent, "—");
		}
		if (message != null)
		{
			SetStatus(message, isError);
		}
		else if (!enable && cur != null)
		{
			SetStatus("窗口状态已变化", isError: false);
		}
		else if (keyWarning != null)
		{
			SetStatus(keyWarning, isError: true);
		}
		else
		{
			SetStatus("", isError: false);
		}
		RepaintPanel();
	}

	private static bool ChangeLayer(IntPtr h, bool enable)
	{
		int ex = Native.GetWindowLong(h, ExStyle);
		Native.SetLastError(0u);
		return Native.SetWindowLong(h, ExStyle, enable ? (ex | Layered) : (ex & ~Layered)) != 0 || Marshal.GetLastWin32Error() == 0;
	}

	private static bool Restore(IntPtr h)
	{
		State s = Originals[h];
		s.checks = 0;
		if (Native.GetProp(h, Tag) == One)
		{
			if (s.layered && (Native.GetWindowLong(h, ExStyle) & Layered) == 0 && !ChangeLayer(h, true)) return false;
			if (!(s.layered ? Native.SetLayeredWindowAttributes(h, s.key, s.alpha, s.flags) : ChangeLayer(h, false))) return false;
			Native.RemoveProp(h, Tag);
			Native.RedrawWindow(h, Zero, Zero, 1157u);
		}
		Originals.Remove(h);
		return true;
	}

	private static bool ApplyValue(Target t, int p, bool remember = false, bool updateLast = true)
	{
		if (!Alive(t) || p < 0 || p > 100) return false;
		int before = Value(t);
		IntPtr h = t.handle;
		if (t.interactive)
		{
			if (!ApplyBlend(h, p)) return false;
			Changed(t, p, remember, before, updateLast);
			return true;
		}
		bool first = !Originals.TryGetValue(h, out var orig) || Native.GetProp(h, Tag) != One;
		if (first)
		{
			Originals.Remove(h);
			orig = Read(h);
			if (orig == null) { if (Current() == t) Display(); return false; }
			if (!Native.SetProp(h, Tag, One)) { Failure(h, "标记窗口", Marshal.GetLastWin32Error()); return false; }
			Originals[h] = orig;
		}
		byte alpha = (byte)((p * 255 + 50) / 100);
		orig.checks = 0;
		if (!WriteOpacity(h, orig, alpha, out var stage, out var err))
		{
			if (first) Restore(h);
			Failure(h, stage, err);
			return false;
		}
		orig.requested = alpha;
		orig.checks = 12;
		orig.retried = false;
		Changed(t, p, remember, before, updateLast);
		if (Current() == t)
		{
			Native.SetWindowText(percent, p.ToString());
			SetStatus("", isError: false);
		}
		RepaintPanel();
		Native.RedrawWindow(list, Zero, Zero, 261u);
		return true;
	}

	private static void Changed(Target t, int p, bool remember, int before, bool updateLast = true)
	{
		if (updateLast && before >= 0 && before != p)
		{
			t.previous = (t != dragTarget) ? before : (p == dragStart ? dragPrevious : dragStart);
		}
		if (remember)
		{
			RememberTarget(t);
			t.recent = ++changeOrder;
			t.profileApplied = true;
		}
		if (updateLast && p < 100) t.last = p;
		if (remember && prefs != null) prefs.Set(t.key, p);
	}

	private static void CommitPercent()
	{
		Target t = Current();
		if (!Alive(t)) return;
		StringBuilder sb = new StringBuilder(16);
		Native.GetWindowText(percent, sb, sb.Capacity);
		if (int.TryParse(sb.ToString(), out var v) && v >= 0 && v <= 100)
		{
			ApplyValue(t, ClampOpacity(v), remember: true);
		}
		else
		{
			Display("请输入 0–100 的整数。", isError: true);
		}
	}

	private static void Flip(Target t)
	{
		int v = Value(t);
		if (v < 0) return;
		PeekHovered.Remove(t.handle);
		int next = (v == 100 || (v == 99 && t.last != 99)) ? ClampOpacity(t.last) : 100;
		RememberTarget(t);
		ShowToast(t, next + "%");
		AnimateTo(t, next, remember: next < 100);
	}

	internal static bool OwnsBlend(IntPtr h) => Native.GetProp(h, Tag) == One;

	private static void RemoveBlend(IntPtr h)
	{
		if (Blends.TryGetValue(h, out var b))
		{
			Blends.Remove(h);
			b.Dispose();
			if (Native.GetProp(h, Tag) == One) Native.RemoveProp(h, Tag);
			if (Blends.Count == 0) Native.KillTimer(main, BlendTimer);
		}
	}

	private static bool ApplyBlend(IntPtr h, int p)
	{
		try
		{
			if (p == 100)
			{
				RemoveBlend(h);
			}
			else if (Blends.TryGetValue(h, out var b) && Native.GetProp(h, Tag) == One)
			{
				b.SetPercent(p);
			}
			else
			{
				RemoveBlend(h);
				if (!Native.SetProp(h, Tag, One)) { Failure(h, "标记窗口", Marshal.GetLastWin32Error()); return false; }
				try
				{
					Blends[h] = new InteractiveBlend(h, main, module, p);
					if (Blends.Count == 1 && Native.SetTimer(main, BlendTimer, 40u, Zero) == Zero)
					{
						throw new InvalidOperationException("无法启动背景更新。");
					}
				}
				catch
				{
					RemoveBlend(h);
					Native.RemoveProp(h, Tag);
					throw;
				}
			}
			if (Current()?.handle == h) Display();
			return true;
		}
		catch (Exception ex)
		{
			Display("交互透明模式未生效：" + ex.Message, isError: true);
			return false;
		}
	}

	private static void UpdateBlends()
	{
		foreach (IntPtr h in new List<IntPtr>(Blends.Keys)) SyncBlend(h);
	}

	private static void SyncBlend(IntPtr h)
	{
		if (!Blends.TryGetValue(h, out var b)) return;
		if (Native.GetProp(h, Tag) != One) { RemoveBlend(h); return; }
		try { b.Sync(); }
		catch (Exception ex)
		{
			if (!b.CanRetry())
			{
				RemoveBlend(h);
				if (Current()?.handle == h) Display("交互透明模式已停止：" + ex.Message, isError: true);
			}
		}
	}

	private static bool WriteOpacity(IntPtr h, State s, byte alpha, out string stage, out int error)
	{
		stage = "启用分层样式";
		error = 0;
		if ((Native.GetWindowLong(h, ExStyle) & Layered) == 0)
		{
			if (!ChangeLayer(h, true)) { error = Marshal.GetLastWin32Error(); return false; }
			if ((Native.GetWindowLong(h, ExStyle) & Layered) == 0) { stage = "窗口未接受分层样式"; return false; }
		}
		stage = "设置透明度";
		uint flags = (s.flags & 1) | 2;
		if (Native.SetLayeredWindowAttributes(h, s.key, alpha, flags)) return true;
		error = Marshal.GetLastWin32Error();
		if (error != 87 || (Native.GetClassLong(h, -26) & 0x60) != 0) return false;
		if ((Native.GetWindowLong(h, ExStyle) & Layered) == 0 && !ChangeLayer(h, true)) { stage = "重新启用分层样式"; error = Marshal.GetLastWin32Error(); return false; }
		if (!Native.SetWindowPos(h, Zero, 0, 0, 0, 0, 567u)) { stage = "刷新窗口样式"; error = Marshal.GetLastWin32Error(); return false; }
		if (Native.SetLayeredWindowAttributes(h, s.key, alpha, flags)) return true;
		error = Marshal.GetLastWin32Error();
		return false;
	}

	private static void CheckRecentChanges()
	{
		foreach (KeyValuePair<IntPtr, State> kv in Originals)
		{
			State s = kv.Value;
			if (s.checks == 0) continue;
			s.checks--;
			IntPtr h = kv.Key;
			if (Native.GetProp(h, Tag) != One) { s.checks = 0; continue; }
			State cur = Read(h);
			if (cur != null && (((cur.flags & 2) != 0) ? cur.alpha : byte.MaxValue) == s.requested) continue;
			bool isCur = Current()?.handle == h;
			string stage = "透明设置被再次重置";
			int err = 0;
			if (cur != null && !s.retried)
			{
				s.retried = true;
				if (WriteOpacity(h, s, s.requested, out stage, out err))
				{
					s.checks = 12;
					if (isCur) SetStatus("检测到透明度被重置，已重新应用一次。", isError: false);
					continue;
				}
			}
			s.checks = 0;
			if (cur == null) stage = "无法读回窗口透明状态";
			if (isCur) Failure(h, stage, err);
		}
	}

	private static void Failure(IntPtr h, string stage, int error)
	{
		if ((error == 5 || error == 87) && known.TryGetValue(h, out var t) && !t.interactive)
		{
			t.refusedStyle = Native.GetWindowLong(h, ExStyle);
		}
		StringBuilder sb = new StringBuilder(128);
		Native.GetClassName(h, sb, sb.Capacity);
		string tip = error == 5
			? "目标权限较高，可点击右侧提权重启。"
			: ((Native.GetClassLong(h, -26) & 0x60) != 0 ? "此窗口类与分层透明不兼容，可右键启用兼容透明。" : "错误码 " + error);
		SetStatus(stage + "（" + sb + "）：" + tip, isError: true, accessDenied: error == 5);
	}

	// Mouse wheel hook & Hotkeys
	private static Target AtRoot(IntPtr root)
	{
		if (root != Zero && root == toast) root = toastTarget;
		if (known.TryGetValue(root, out var t)) return !t.refusedStyle.HasValue ? t : null;
		foreach (KeyValuePair<IntPtr, InteractiveBlend> kv in Blends)
		{
			if (kv.Value.Host == root && known.TryGetValue(kv.Key, out t)) return t;
		}
		return null;
	}

	private static IntPtr MouseWheel(int code, IntPtr msg, IntPtr data)
	{
		if (code >= 0 && (int)msg == 522 && activeKeys.Active(ActionId.Wheel))
		{
			if (CurrentModifiers() == activeKeys.Mod[0])
			{
				DesktopNative.MouseEvent ev = Marshal.PtrToStructure<DesktopNative.MouseEvent>(data);
				Target t = AtRoot(DesktopNative.GetAncestor(DesktopNative.WindowFromPhysicalPoint(ev.pt), 2u));
				if (t != null && DesktopNative.PostMessage(main, WheelMessage, t.handle, (IntPtr)(short)(ev.data >> 16)))
				{
					return One;
				}
			}
		}
		return DesktopNative.CallNextHookEx(Zero, code, msg, data);
	}

	private static void Wheel(IntPtr h, int delta)
	{
		if (!known.TryGetValue(h, out var t) || t.refusedStyle.HasValue) return;
		if (wheelTarget != h) { wheelRemainder = 0; wheelTarget = h; }
		wheelRemainder += delta;
		int steps = wheelRemainder / 120;
		wheelRemainder %= 120;
		if (steps == 0) return;
		int cur = Value(t);
		if (cur >= 0)
		{
			int next = ClampOpacity(cur + steps * 5);
			if (ApplyValue(t, next, remember: true)) ShowToast(t, next + "%");
		}
	}

	private static void ReleaseKeys()
	{
		if (hook != Zero) { DesktopNative.UnhookWindowsHookEx(hook); hook = Zero; }
		for (int i = 1; i < KeyMap.Count; i++)
		{
			if (registered[i]) DesktopNative.UnregisterHotKey(Zero, HotkeyBase + i);
			registered[i] = false;
		}
		wheelRemainder = 0;
		wheelTarget = Zero;
	}

	private static string RegisterKeys(KeyMap map)
	{
		List<string> failed = new List<string>();
		if (map.Active(ActionId.Wheel))
		{
			hook = DesktopNative.SetWindowsHookEx(14, MouseCallback, module, 0u);
			if (hook == Zero) failed.Add(KeyMap.Labels[0]);
		}
		for (int i = 1; i < KeyMap.Count; i++)
		{
			if (map.Active((ActionId)i))
			{
				registered[i] = DesktopNative.RegisterHotKey(Zero, HotkeyBase + i, map.Mod[i] | 0x4000, map.Key[i]);
				if (!registered[i]) failed.Add(KeyMap.Labels[i]);
			}
		}
		return failed.Count != 0 ? (string.Join("、", failed) + "：快捷键被占用，请更换组合或关闭。") : null;
	}

	private static void DispatchHotkey(IntPtr w, IntPtr l)
	{
		int id = w.ToInt32() - HotkeyBase;
		if (id <= 0 || id >= KeyMap.Count || !registered[id] || !activeKeys.Active((ActionId)id)) return;
		uint lp = (uint)l.ToInt64();
		if ((lp & 0xF) != activeKeys.Mod[id] || lp >> 16 != activeKeys.Key[id]) return;

		ActionId act = (ActionId)id;
		if (act == ActionId.Panel) { ShowPanel(); return; }
		if (act == ActionId.RestoreAll) { RestoreAllWindows(); return; }

		Target t = ActionTarget();
		if (!Alive(t)) return;
		switch (act)
		{
			case ActionId.Toggle:
				Flip(t);
				break;
			case ActionId.Increase:
			case ActionId.Decrease:
			{
				int v = Value(t);
				if (v >= 0)
				{
					int next = ClampOpacity(v + (act == ActionId.Increase ? 5 : -5));
					if (next != v && ApplyValue(t, next, remember: true)) ShowToast(t, next + "%");
				}
				break;
			}
			case ActionId.Topmost:
				ToggleTopmost(t, showToast: true);
				break;
			case ActionId.ClickThrough:
				// Anti-lockout: if target isn't click-through but we own a click-through window, turn off the most recent one!
				if (!IsClickThrough(t.handle) && ClickThroughOwned.Count > 0)
				{
					Target fallback = null;
					if (lastClickThrough != Zero && ClickThroughOwned.Contains(lastClickThrough) && known.TryGetValue(lastClickThrough, out var lt) && Alive(lt))
					{
						fallback = lt;
					}
					else
					{
						foreach (IntPtr ch in ClickThroughOwned)
						{
							if (known.TryGetValue(ch, out var ct) && Alive(ct)) { fallback = ct; break; }
						}
					}
					if (fallback != null)
					{
						ToggleClickThrough(fallback, showToast: true);
						break;
					}
				}
				ToggleClickThrough(t, showToast: true);
				break;
		}
	}

	// DPI-scaled Rounded Aurora Toast
	private static void ShowToast(Target t, string text)
	{
		if (!DesktopNative.GetWindowRect(t.handle, out var rect)) return;
		int tw = Px(text.Length > 4 ? 124 : 96);
		int th = Px(38);
		if (toast == Zero)
		{
			toast = Native.CreateWindowEx(134742176, "STATIC", "", -2147483135, 0, 0, tw, th, Zero, Zero, module, Zero);
			if (toast == Zero) return;
			SetWindowSubclass(toast, ToastCallback, (UIntPtr)1uL, UIntPtr.Zero);
			Native.SetLayeredWindowAttributes(toast, 0u, 242, 2u);
		}
		toastTarget = t.handle;
		toastText = text;
		Native.SetWindowText(toast, text);
		Native.SetWindowPos(toast, (IntPtr)(-1), Math.Max(rect.left + Px(12), rect.right - tw - Px(18)), rect.top + Px(20), tw, th, 80u);
		IntPtr rgn = CreateRoundRectRgn(0, 0, tw + 1, th + 1, th, th);
		if (rgn != Zero && SetWindowRgn(toast, rgn, true) == 0) Native.DeleteObject(rgn);
		InvalidatePanel(toast, Zero, erase: false);
		Native.SetTimer(main, (IntPtr)3, 850u, Zero);
	}

	private static IntPtr PaintToast(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
	{
		if (msg == 20) return One;
		if (msg == 15)
		{
			IntPtr dc = BeginPaint(hwnd, out var paint);
			try
			{
				GetClientRect(hwnd, out var r);
				int h = r.bottom - r.top;
				uint bg = dark ? Rgb(0x1B, 0x1D, 0x2E) : White;
				Solid(dc, r, bg);
				SmoothFill.Stroke(dc, r, Accent, h, Math.Max(1.5f, Px(1)));
				int dot = Px(8);
				int dy = (r.top + r.bottom - dot) / 2;
				SmoothFill.Draw(dc, new Native.Rect { left = r.left + Px(13), top = dy, right = r.left + Px(13) + dot, bottom = dy + dot }, Accent2, dot);
				Native.Rect tr = new Native.Rect { left = r.left + Px(26), top = r.top, right = r.right - Px(10), bottom = r.bottom };
				Label(dc, toastText, tr, heading, Ink, 2085u);
			}
			finally
			{
				EndPaint(hwnd, ref paint);
			}
			return Zero;
		}
		return DefSubclassProc(hwnd, msg, w, l);
	}

	// Theme & DWM
	private static bool ReadSystemDark()
	{
		uint size = 4u;
		return RegGetValue((IntPtr)(-2147483647), "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme", 16u, Zero, out var val, ref size) == 0 && val == 0;
	}

	private static void UpdateTheme()
	{
		bool nextDark = themeMode == WindowTheme.Dark || (themeMode == WindowTheme.System && ReadSystemDark());
		if (paintedTheme && nextDark == dark) return;
		dark = nextDark;
		paintedTheme = true;

		int darkVal = dark ? 1 : 0;
		int capColor = (int)Paper;
		int txtColor = (int)Ink;
		int corner = 2; // DWMWCP_ROUND
		if (DwmSetWindowAttribute(main, 20, ref darkVal, 4) != 0) DwmSetWindowAttribute(main, 19, ref darkVal, 4);
		DwmSetWindowAttribute(main, 35, ref capColor, 4);
		DwmSetWindowAttribute(main, 36, ref txtColor, 4);
		DwmSetWindowAttribute(main, 33, ref corner, 4);

		if (list != Zero) SetWindowTheme(list, dark ? "DarkMode_Explorer" : "Explorer", null);
		Native.RedrawWindow(main, Zero, Zero, 1157u);
		if (toast != Zero) InvalidatePanel(toast, Zero, erase: false);
	}

	// Tray & Window Lifecycle
	private static void ShowPanel()
	{
		Native.ShowWindow(main, 9);
		DesktopNative.SetForegroundWindow(main);
		Refresh();
		RepaintPanel();
	}

	private static TrayData IconData() => new TrayData { size = (uint)Marshal.SizeOf<TrayData>(), window = main, id = TrayId };

	private static bool EnsureTray()
	{
		if (trayReady || exiting) return trayReady;
		TrayData data = IconData();
		data.flags = 7u;
		data.icon = DesktopNative.LoadIcon(module, (IntPtr)32512);
		if (data.icon == Zero) data.icon = DesktopNative.LoadIcon(Zero, (IntPtr)32512);
		data.message = TrayMessage;
		data.tip = "窗口透明度 2.0 · 单击打开面板，双击切换透明，右键菜单";
		trayReady = Shell_NotifyIcon(0u, ref data);
		return trayReady;
	}

	private static void TrayMenu()
	{
		if (!DesktopNative.GetCursorPos(out var pt)) return;
		IntPtr menu = CreatePopupMenu();
		if (menu == Zero) return;
		List<Target> modified = new List<Target>();
		foreach (Target t in AllWindows)
		{
			if (!Alive(t)) continue;
			int v = Value(t);
			if ((v >= 0 && v < 100) || IsTopmost(t.handle) || IsClickThrough(t.handle))
			{
				modified.Add(t);
				if (modified.Count >= 10) break;
			}
		}
		int cmd;
		try
		{
			if (modified.Count > 0)
			{
				for (int i = 0; i < modified.Count; i++)
				{
					Target mt = modified[i];
					int mv = Value(mt);
					string name = mt.title.Length > 22 ? (mt.title.Substring(0, 22) + "…") : mt.title;
					string tags = (IsTopmost(mt.handle) ? " [顶]" : "") + (IsClickThrough(mt.handle) ? " [穿]" : "");
					AppendMenu(menu, mv < 100 ? 8u : 0u, (UIntPtr)(100u + (uint)i), name + " · " + mv + "%" + tags);
				}
				AppendMenu(menu, 2048u, UIntPtr.Zero, null);
			}
			AppendMenu(menu, 0u, (UIntPtr)1uL, "打开面板");
			AppendMenu(menu, 0u, (UIntPtr)3uL, "切换当前窗口透明度");
			AppendMenu(menu, 0u, (UIntPtr)4uL, "全部恢复 100%");
			if (ClickThroughOwned.Count > 0)
			{
				AppendMenu(menu, 0u, (UIntPtr)5uL, "解除全部鼠标穿透");
			}
			AppendMenu(menu, 2048u, UIntPtr.Zero, null);
			AppendMenu(menu, 0u, (UIntPtr)2uL, "退出");
			DesktopNative.SetForegroundWindow(main);
			cmd = TrackPopupMenu(menu, 258u, pt.x, pt.y, 0, main, Zero);
			DesktopNative.PostMessage(main, 0u, Zero, Zero);
		}
		finally
		{
			DestroyMenu(menu);
		}
		if (cmd >= 100 && cmd < 100 + modified.Count) Flip(modified[cmd - 100]);
		else if (cmd == 1) ShowPanel();
		else if (cmd == 3) Flip(ActionTarget());
		else if (cmd == 4) RestoreAllWindows();
		else if (cmd == 5) ClearAllClickThrough();
		else if (cmd == 2) ExitApplication();
	}

	private static void ExitApplication()
	{
		if (exiting) return;
		exiting = true;
		if (trayReady)
		{
			TrayData data = IconData();
			Shell_NotifyIcon(2u, ref data);
			trayReady = false;
		}
		RestoreAllWindows();
		StopDesktop();
		Native.DestroyWindow(main);
	}

	private static bool TrayEvent(uint msg, IntPtr w, IntPtr l)
	{
		if (msg == taskbarCreated && taskbarCreated != 0 && !exiting)
		{
			trayReady = false;
			EnsureTray();
			return true;
		}
		if (msg == TrayMessage && w == (IntPtr)TrayId && trayReady)
		{
			if (l == (IntPtr)515) // Double-click: toggle transparency (v1.13 behavior)
			{
				Native.KillTimer(main, TrayClickTimer);
				ignoreNextTrayUp = true;
				Flip(ActionTarget());
			}
			else if (l == (IntPtr)514) // Single-click: open panel if no 2nd click follows
			{
				if (ignoreNextTrayUp)
				{
					ignoreNextTrayUp = false;
				}
				else
				{
					uint delay = Math.Max(200u, Math.Min(350u, GetDoubleClickTime()));
					Native.SetTimer(main, TrayClickTimer, delay, Zero);
				}
			}
			else if (l == (IntPtr)517 && IsWindowEnabled(main))
			{
				TrayMenu();
			}
			return true;
		}
		if (msg == 16u) // WM_CLOSE: hide to tray if CloseToTray is enabled, else exit
		{
			if (activeKeys.CloseToTray && EnsureTray())
			{
				Native.ShowWindow(main, 0);
				return true;
			}
			ExitApplication();
			return true;
		}
		// NOTE: WM_SIZE (SIZE_MINIMIZED) is intentionally NOT intercepted, so Minimize minimizes normally to the taskbar!
		if (msg == 22u && w != Zero) // WM_ENDSESSION
		{
			ExitApplication();
			return true;
		}
		return false;
	}

	private static void Maintenance()
	{
		if (++ticks % 8 == 0)
		{
			if (!trayReady) EnsureTray();
			if (themeMode == WindowTheme.System) UpdateTheme();
			Refresh();
			SavePreferences();
		}
	}

	private static IntPtr Events(IntPtr h, uint msg, IntPtr w, IntPtr l)
	{
		if (main != Zero && h == main)
		{
			if (TrayEvent(msg, w, l)) return Zero;
			if ((msg == 794 || msg == 26) && themeMode == WindowTheme.System) UpdateTheme();
		}

		// Per-Monitor DPI change (WM_DPICHANGED = 0x02E0 = 736)
		if (msg == 736)
		{
			int newDpi = (int)(w.ToInt64() & 0xFFFF);
			if (newDpi >= 96 && newDpi != panelDpi)
			{
				panelDpi = newDpi;
				BuildFonts();
				LayoutChildren();
				lastHeight = 0;
				ResizePanel();
				RepaintPanel();
			}
			return Zero;
		}

		if (msg == 5 && w == Zero) ResizePanel();
		if (msg == 15) { PaintPanel(h); return Zero; }
		if (msg == 20) return One;

		if (msg == 512) // WM_MOUSEMOVE
		{
			int mx = (short)(l.ToInt64() & 0xFFFF);
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			if (draggingSlider)
			{
				ScrubSlider(mx);
				return Zero;
			}
			if (!trackingMouse)
			{
				TrackMouse tm = new TrackMouse { cbSize = (uint)Marshal.SizeOf<TrackMouse>(), dwFlags = 2u, hwndTrack = h };
				TrackMouseEvent(ref tm);
				trackingMouse = true;
			}
			string nextHover = HitTest(mx, my);
			if (nextHover != hoverId)
			{
				hoverId = nextHover;
				RepaintPanel();
			}
			return Zero;
		}
		if (msg == 675) // WM_MOUSELEAVE
		{
			trackingMouse = false;
			if (hoverId != "")
			{
				hoverId = "";
				RepaintPanel();
			}
			return Zero;
		}
		if (msg == 513) // WM_LBUTTONDOWN
		{
			int mx = (short)(l.ToInt64() & 0xFFFF);
			int my = (short)((l.ToInt64() >> 16) & 0xFFFF);
			HandleClick(mx, my);
			return Zero;
		}
		if (msg == 514 && draggingSlider) // WM_LBUTTONUP
		{
			int mx = (short)(l.ToInt64() & 0xFFFF);
			ScrubSlider(mx);
			draggingSlider = false;
			dragTarget = null;
			ReleaseCapture();
			return Zero;
		}
		if ((msg == 31 || msg == 533) && draggingSlider)
		{
			draggingSlider = false;
			dragTarget = null;
		}

		// Edit / ListBox colors
		if (msg == 307 || msg == 308 || msg == 312)
		{
			uint bg = (l == search) ? SurfaceAlt : Surface;
			SetBkColor(w, bg);
			DesktopNative.SetBkMode(w, 1);
			DesktopNative.SetTextColor(w, Ink);
			SetDCBrushColor(w, bg);
			return GetStockObject(18);
		}

		if (msg == 43 && w == (IntPtr)12) { DrawRow(l); return One; }

		if (msg == 32772)
		{
			if (Blends.TryGetValue(w, out var b) && b.TakeGeometryNotice(l)) SyncBlend(w);
			return Zero;
		}
		if (msg == ShowPanelMessage) { ShowPanel(); return Zero; }
		if (msg == WheelMessage)
		{
			if (hook != Zero && activeKeys.Active(ActionId.Wheel)) Wheel(w, (int)l);
			return Zero;
		}
		if (msg == 275)
		{
			if (w == (IntPtr)3) { Native.KillTimer(main, w); Native.ShowWindow(toast, 0); return Zero; }
			if (w == TrayClickTimer) { Native.KillTimer(main, w); ShowPanel(); return Zero; }
			if (w == FadeTimer) { StepFades(); return Zero; }
			if (w == PeekTimer) { UpdatePeek(); return Zero; }
			if (w == BlendTimer) { UpdateBlends(); return Zero; }
			if (w == One) { CheckRecentChanges(); Maintenance(); return Zero; }
		}
		if (msg == 273 && l != Zero)
		{
			int id = (int)(w.ToInt64() & 0xFFFF);
			int code = (int)(w.ToInt64() >> 16);
			if (id == 12 && code == 1) // LBN_SELCHANGE
			{
				RememberTarget(Current());
				Display();
			}
			else if (id == 21 && code == 768) // EN_CHANGE on search
			{
				StringBuilder sb = new StringBuilder(128);
				Native.GetWindowText(search, sb, sb.Capacity);
				string next = sb.ToString();
				if (next != searchQuery)
				{
					searchQuery = next;
					ApplyFilter();
				}
			}
			else if ((id == 20 || id == 21) && (code == 256 || code == 512)) // EN_SETFOCUS / EN_KILLFOCUS
			{
				RepaintPanel();
			}
			return Zero;
		}
		if (msg == 2) { Native.PostQuitMessage(0); return Zero; }

		return Native.DefWindowProc(h, msg, w, l);
	}
}
