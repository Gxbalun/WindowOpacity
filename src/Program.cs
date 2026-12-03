using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Program
{
	private struct Notification
	{
		public IntPtr sender;

		public UIntPtr id;

		public int code;
	}

	private struct CustomDraw
	{
		public Notification header;

		public uint stage;

		public IntPtr dc;

		public Native.Rect bounds;

		public UIntPtr part;

		public uint state;

		public IntPtr itemData;
	}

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

	private sealed class Plate
	{
		private readonly byte[] source;

		private readonly byte[] pixels;

		private readonly byte[] header;

		private readonly int width;

		private readonly int height;

		internal Plate(string name)
		{
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
			using BinaryReader binaryReader = new BinaryReader(stream);
			int num = BitConverter.ToInt32(binaryReader.ReadBytes(14), 10);
			header = binaryReader.ReadBytes(num - 14);
			width = BitConverter.ToInt32(header, 4);
			height = BitConverter.ToInt32(header, 8);
			source = binaryReader.ReadBytes((int)(stream.Length - num));
			pixels = (byte[])source.Clone();
		}

		internal void Recolor()
		{
			uint[] array = new uint[256];
			int num = (int)(Header & 0xFF);
			int num2 = (dark ? 154 : 160);
			for (int i = 0; i < array.Length; i++)
			{
				int num3 = ((i <= 37) ? num : (num + (num2 - num) * (i - 37) / 218));
				array[i] = (uint)(num3 * 65793);
			}
			int num4 = (width * 3 + 3) & -4;
			for (int j = 0; j < height; j++)
			{
				for (int k = 0; k < width; k++)
				{
					int num5 = j * num4 + k * 3;
					int num6 = source[num5];
					int num7 = source[num5 + 1];
					int num8 = source[num5 + 2];
					uint num9 = ((num8 == 243 && num7 == 244 && num6 == 250) ? Paper : array[54 * num8 + 183 * num7 + 19 * num6 >> 8]);
					pixels[num5] = (byte)(num9 >> 16);
					pixels[num5 + 1] = (byte)(num9 >> 8);
					pixels[num5 + 2] = (byte)num9;
				}
			}
		}

		internal void Draw(IntPtr dc, int x, int y)
		{
			int mode = SetStretchBltMode(dc, 4);
			StretchDIBits(dc, Px(x), Px(y), Px(width / 2), Px(height / 2), 0, 0, width, height, pixels, header, 0u, 13369376u);
			SetStretchBltMode(dc, mode);
		}
	}

	private static class Art
	{
		internal static readonly Plate Controls = new Plate("ControlPlate.bmp");

		internal static readonly Plate Settings = new Plate("SettingsPlate.bmp");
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

	private const int ActionStyle = 65547;

	private const uint WheelMessage = 32769u;

	private static readonly DesktopNative.MouseProc MouseCallback = MouseWheel;

	private static IntPtr hook;

	private static int wheelRemainder;

	private static IntPtr wheelTarget;

	private static IntPtr toastTarget;

	private static string startupError;

	private static IntPtr toggle;

	private static IntPtr gear;

	private static IntPtr toast;

	private static Preferences prefs;

	private static int ticks;

	private static long changeOrder;

	private static readonly Dictionary<IntPtr, Target> known = new Dictionary<IntPtr, Target>();

	private static Target pinned;

	private static readonly HashSet<Target> siblings = new HashSet<Target>();

	private static string preferredKey;

	private static string preferredTitle;

	private static bool sharedKey;

	private static IntPtr displayFont;

	private static IntPtr smallFont;

	private static IntPtr titleFont;

	private const int PanelWidth = 434;

	private const int RowHeight = 37;

	private const int ListY = 155;

	private const int SettingsHeight = 422;

	private static readonly Native.Rect SliderArea = Box(22, 79, 302, 26);

	private static readonly Native.Rect ToggleArea = Box(336, 77, 70, 27);

	private static readonly Native.Rect GearArea = Box(384, 18, 29, 29);

	private static readonly Native.Rect BackArea = Box(21, 19, 28, 28);

	private static int panelDpi = 96;

	private static int lastHeight;

	private static string statusText = "";

	private const string Title = "窗口透明度 1.13";

	private const int Layered = 524288;

	private const int ExStyle = -20;

	private const int MainStyle = 46792704;

	private static readonly IntPtr Zero = IntPtr.Zero;

	private static readonly IntPtr One = new IntPtr(1);

	private static readonly string Tag = "WindowOpacity." + Guid.NewGuid().ToString("N");

	private static readonly Native.WindowProc Handler = Events;

	private static readonly List<Target> Windows = new List<Target>();

	private static readonly Dictionary<IntPtr, State> Originals = new Dictionary<IntPtr, State>();

	private static readonly Dictionary<IntPtr, InteractiveBlend> Blends = new Dictionary<IntPtr, InteractiveBlend>();

	private static IntPtr main;

	private static IntPtr list;

	private static IntPtr slider;

	private static IntPtr percent;

	private static IntPtr status;

	private static IntPtr iconFont;

	private static IntPtr font;

	private static IntPtr heading;

	private static IntPtr module;

	private static uint ourPid;

	private const uint RefreshFrame = 567u;

	private static readonly IntPtr BlendTimer = (IntPtr)2;

	private static bool settingsOpen;

	private static string keyWarning;

	private static IntPtr masterBox;

	private static IntPtr settingsHint;

	private static readonly List<IntPtr> panelControls = new List<IntPtr>();

	private static readonly List<IntPtr> settingsControls = new List<IntPtr>();

	private static readonly IntPtr[] switches = new IntPtr[7];

	private static readonly IntPtr[] modBoxes = new IntPtr[7];

	private static readonly IntPtr[] keyBoxes = new IntPtr[7];

	private static readonly List<uint> keyOptions = BuildKeyOptions();

	private static readonly uint[] modOptions = new uint[15]
	{
		3u, 6u, 5u, 7u, 2u, 1u, 4u, 8u, 10u, 9u,
		12u, 11u, 14u, 13u, 15u
	};

	private const int HotkeyBase = 1200;

	private static readonly bool[] registered = new bool[7];

	private static KeyMap activeKeys = new KeyMap();

	private static readonly SubclassProc SliderCallback = SliderEvent;

	private static Target dragTarget;

	private static int dragStart;

	private static int dragPrevious;

	private static int trackLeft;

	private static int trackRight;

	private static WindowTheme themeMode;

	private static bool dark;

	private static bool paintedTheme;

	private static IntPtr themeBox;

	private const uint White = 16777215u;

	private static readonly SubclassProc ToastCallback = PaintToast;

	private const uint TrayMessage = 32773u;

	private const uint TrayId = 1u;

	private static bool trayReady;

	private static bool exiting;

	private static uint taskbarCreated;

	private static IntPtr autoApplyBox;

	private static int VisibleRows => Math.Max(1, Math.Min(4, Windows.Count));

	private static int ListBottom => 155 + VisibleRows * 37 + 5;

	private static uint Paper
	{
		get
		{
			if (!dark)
			{
				return 15987699u;
			}
			return 1644825u;
		}
	}

	private static uint Surface
	{
		get
		{
			if (!dark)
			{
				return 16777215u;
			}
			return 2434341u;
		}
	}

	private static uint Header
	{
		get
		{
			if (!dark)
			{
				return 15263976u;
			}
			return 2236962u;
		}
	}

	private static uint Ink
	{
		get
		{
			if (!dark)
			{
				return 1644825u;
			}
			return 16053492u;
		}
	}

	private static uint Muted
	{
		get
		{
			if (!dark)
			{
				return 5592405u;
			}
			return 12632256u;
		}
	}

	private static uint Soft
	{
		get
		{
			if (!dark)
			{
				return 15592941u;
			}
			return 3421236u;
		}
	}

	private static uint Selection
	{
		get
		{
			if (!dark)
			{
				return 14803425u;
			}
			return 4408131u;
		}
	}

	private static uint ErrorInk
	{
		get
		{
			if (!dark)
			{
				return 2368663u;
			}
			return 11974399u;
		}
	}

	[DllImport("gdi32")]
	private static extern IntPtr GetStockObject(int index);

	[DllImport("gdi32")]
	private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

	[DllImport("gdi32")]
	private static extern uint SetDCBrushColor(IntPtr dc, uint color);

	[DllImport("user32")]
	private static extern bool DrawFocusRect(IntPtr dc, ref Native.Rect rect);

	private static void RoundFill(IntPtr dc, Native.Rect rect, uint fill, int diameter)
	{
		SmoothFill.Draw(dc, rect, fill, Px(diameter));
	}

	private static void PaintBehind(IntPtr dc, Plate plate, Native.Rect placement)
	{
		plate.Draw(dc, 10 - placement.left, 10 - placement.top);
	}

	private static IntPtr DrawSlider(IntPtr data)
	{
		Notification notification = Marshal.PtrToStructure<Notification>(data);
		if (notification.sender != slider || notification.code != -12)
		{
			return Zero;
		}
		CustomDraw customDraw = Marshal.PtrToStructure<CustomDraw>(data);
		if (customDraw.stage != 1)
		{
			return Zero;
		}
		PaintBehind(customDraw.dc, Art.Controls, SliderArea);
		SliderRect(slider, 1049, Zero, out var rect);
		SliderRect(slider, 1050, Zero, out var rect2);
		int num = (rect.left + rect.right) / 2;
		int num2 = Px(13);
		bool flag = IsWindowEnabled(slider);
		Native.Rect rect3 = Box(rect2.left, num2 - Px(2), Math.Max(1, rect2.right - rect2.left), Px(4));
		RoundFill(customDraw.dc, rect3, dark ? 5921370u : 11842740u, 4);
		rect3.right = Math.Max(rect3.left, Math.Min(num, rect3.right));
		RoundFill(customDraw.dc, rect3, flag ? Ink : Muted, 4);
		int num3 = Px(7);
		RoundFill(customDraw.dc, Box(num - num3, num2 - num3, 2 * num3, 2 * num3), flag ? Ink : Muted, 14);
		if (DesktopNative.GetFocus() == slider)
		{
			Native.Rect rect4 = Physical(Box(1, 1, 300, 24));
			DrawFocusRect(customDraw.dc, ref rect4);
		}
		return (IntPtr)4;
	}

	[DllImport("user32")]
	private static extern bool IsWindowEnabled(IntPtr hwnd);

	private static bool IsActionButton(int id)
	{
		if (id != 16 && id != 18 && id != 1 && id != 2)
		{
			return id == 102;
		}
		return true;
	}

	private static void DrawAction(IntPtr data)
	{
		DesktopNative.DrawItem drawItem = Marshal.PtrToStructure<DesktopNative.DrawItem>(data);
		bool flag = drawItem.id == 16 || drawItem.id == 1;
		bool flag2 = drawItem.id == 18 || drawItem.id == 2;
		bool flag3 = (drawItem.state & 4) != 0;
		bool flag4 = (drawItem.state & 1) != 0;
		Native.Rect rect = drawItem.rect;
		if (drawItem.id == 16)
		{
			PaintBehind(drawItem.dc, Art.Controls, ToggleArea);
		}
		else if (drawItem.id == 18)
		{
			PaintBehind(drawItem.dc, Art.Controls, GearArea);
		}
		else if (drawItem.id == 2)
		{
			PaintBehind(drawItem.dc, Art.Settings, BackArea);
		}
		else
		{
			Solid(drawItem.dc, rect, Paper);
		}
		uint num;
		if (flag)
		{
			num = (flag4 ? Muted : Ink);
		}
		else
		{
			num = (flag4 ? Selection : Soft);
		}
		RoundFill(drawItem.dc, rect, flag3 ? Selection : num, flag2 ? 14 : 26);
		IntPtr obj = SelectObject(drawItem.dc, flag2 ? iconFont : font);
		DesktopNative.SetBkMode(drawItem.dc, 1);
		IntPtr dc = drawItem.dc;
		uint color;
		if (flag3)
		{
			color = Muted;
		}
		else
		{
			color = (flag ? Surface : Ink);
		}
		DesktopNative.SetTextColor(dc, color);
		string text;
		if (drawItem.id == 18)
		{
			text = "\ue713";
		}
		else if (drawItem.id == 2)
		{
			text = "\ue72b";
		}
		else if (drawItem.id == 16)
		{
			text = "切换";
		}
		else
		{
			text = ((drawItem.id == 102) ? "恢复默认" : "保存");
		}
		DesktopNative.DrawText(drawItem.dc, text, -1, ref rect, 2085u);
		SelectObject(drawItem.dc, obj);
		if ((drawItem.state & 0x10) != 0 && (drawItem.state & 0x200) == 0)
		{
			rect.left += 4;
			rect.right -= 4;
			rect.top += 4;
			rect.bottom -= 4;
			DrawFocusRect(drawItem.dc, ref rect);
		}
	}

	private static void SetStartupError(string message)
	{
		startupError = message;
	}

	private static void StartDesktop()
	{
		activeKeys = ((prefs == null) ? new KeyMap() : prefs.Keys);
		keyWarning = RegisterKeys(activeKeys);
		if (keyWarning != null)
		{
			SetStartupError(keyWarning);
		}
		if (startupError != null)
		{
			SetStatus(startupError);
		}
	}

	private static Target AtRoot(IntPtr root)
	{
		if (root != Zero && root == toast)
		{
			root = toastTarget;
		}
		if (known.TryGetValue(root, out var value))
		{
			if (!value.refusedStyle.HasValue)
			{
				return value;
			}
			return null;
		}
		foreach (KeyValuePair<IntPtr, InteractiveBlend> blend in Blends)
		{
			if (blend.Value.Host == root && known.TryGetValue(blend.Key, out value))
			{
				return value;
			}
		}
		return null;
	}

	private static IntPtr MouseWheel(int code, IntPtr msg, IntPtr data)
	{
		if (code >= 0 && (int)msg == 522 && activeKeys.Active(ActionId.Wheel))
		{
			uint num = 0u;
			if (DesktopNative.GetAsyncKeyState(18) < 0)
			{
				num |= 1;
			}
			if (DesktopNative.GetAsyncKeyState(17) < 0)
			{
				num |= 2;
			}
			if (DesktopNative.GetAsyncKeyState(16) < 0)
			{
				num |= 4;
			}
			if (DesktopNative.GetAsyncKeyState(91) < 0 || DesktopNative.GetAsyncKeyState(92) < 0)
			{
				num |= 8;
			}
			if (num == activeKeys.Mod[0])
			{
				DesktopNative.MouseEvent mouseEvent = Marshal.PtrToStructure<DesktopNative.MouseEvent>(data);
				Target target = AtRoot(DesktopNative.GetAncestor(DesktopNative.WindowFromPhysicalPoint(mouseEvent.pt), 2u));
				if (target != null && DesktopNative.PostMessage(main, 32769u, target.handle, (IntPtr)(short)(mouseEvent.data >> 16)))
				{
					return One;
				}
			}
		}
		return DesktopNative.CallNextHookEx(Zero, code, msg, data);
	}

	private static void Wheel(IntPtr h, int delta)
	{
		if (!known.TryGetValue(h, out var value) || value.refusedStyle.HasValue)
		{
			return;
		}
		if (wheelTarget != h)
		{
			wheelRemainder = 0;
			wheelTarget = h;
		}
		wheelRemainder += delta;
		int num = wheelRemainder / 120;
		wheelRemainder %= 120;
		if (num == 0)
		{
			return;
		}
		int num2 = Value(value);
		if (num2 >= 0)
		{
			int num3 = Math.Min(100, Math.Max(0, num2 + num * 5));
			if (ApplyValue(value, num3, remember: true))
			{
				ShowPercent(value, num3);
			}
		}
	}

	private static void ShowPercent(Target t, int value)
	{
		if (!DesktopNative.GetWindowRect(t.handle, out var rect))
		{
			return;
		}
		if (toast == Zero)
		{
			toast = Native.CreateWindowEx(134742176, "STATIC", "", -2147483135, 0, 0, 82, 36, Zero, Zero, module, Zero);
			if (toast == Zero)
			{
				return;
			}
			SetWindowSubclass(toast, ToastCallback, (UIntPtr)1uL, UIntPtr.Zero);
			Native.SetLayeredWindowAttributes(toast, 0u, 235, 2u);
			Native.SendMessage(toast, 48, heading, One);
		}
		toastTarget = t.handle;
		Native.SetWindowText(toast, value + "%");
		Native.SetWindowPos(toast, (IntPtr)(-1), Math.Max(rect.left, rect.right - 104), rect.top + 20, 82, 36, 80u);
		Native.SetTimer(main, (IntPtr)3, 750u, Zero);
	}

	private static void ShowPanel()
	{
		Native.ShowWindow(main, 9);
		DesktopNative.SetForegroundWindow(main);
		Refresh();
	}

	private static void SavePreferences()
	{
		if (prefs == null || !prefs.Dirty)
		{
			return;
		}
		try
		{
			prefs.Save();
		}
		catch (IOException)
		{
			SetStatus("写入设置失败，请检查当前用户目录权限。");
		}
		catch (UnauthorizedAccessException)
		{
			SetStatus("当前用户没有写入设置的权限。");
		}
	}

	private static void Maintenance()
	{
		if (++ticks % 8 == 0)
		{
			if (!trayReady)
			{
				EnsureTray();
			}
			if (themeMode == WindowTheme.System)
			{
				UpdateTheme();
			}
			Refresh();
			SavePreferences();
		}
	}

	private static void StopDesktop()
	{
		SavePreferences();
		ReleaseKeys();
		if (toast != Zero)
		{
			Native.DestroyWindow(toast);
		}
	}

	private static bool DesktopEvent(IntPtr h, uint msg, IntPtr w, IntPtr l)
	{
		switch (msg)
		{
		case 32771u:
			ShowPanel();
			return true;
		case 32769u:
			if (hook != Zero && activeKeys.Active(ActionId.Wheel))
			{
				Wheel(w, (int)l);
			}
			return true;
		case 275u:
			if (w == (IntPtr)3)
			{
				Native.KillTimer(main, w);
				Native.ShowWindow(toast, 0);
				return true;
			}
			break;
		}
		if (msg == 273 && l != Zero)
		{
			int num = (int)(w.ToInt64() & 0xFFFF);
			int num2 = (int)(w.ToInt64() >> 16);
			if (num == 16 && num2 == 0)
			{
				Flip(ActionTarget());
				return true;
			}
			if (num == 18 && num2 == 0)
			{
				OpenSettings();
				return true;
			}
		}
		return false;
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
			SetStartupError("设置文件暂时无法读取。");
		}
		catch (UnauthorizedAccessException)
		{
			SetStartupError("没有读取设置文件的权限。");
		}
		preferredKey = prefs?.PreferredKey;
		preferredTitle = prefs?.PreferredTitle;
		sharedKey = prefs != null && prefs.SharedKey;
		themeMode = prefs?.Theme ?? WindowTheme.System;
		gear = ControlAt("BUTTON", "设置", 65547, GearArea, 18, font);
		percent = Child("EDIT", "100", 73858, 20, 34, 68, 43, 20, displayFont);
		Send(percent, 197, 3);
		slider = ControlAt("msctls_trackbar32", "不透明度", 65552, SliderArea, 13, font);
		Send(slider, 1030, 1, 6553600);
		InstallSlider();
		toggle = ControlAt("BUTTON", "切换", 65547, ToggleArea, 16, font);
		list = Child("LISTBOX", "窗口", 2163025, 16, 155, 402, 37, 12, font);
		Send(list, 416, 0, Px(37));
		status = Child("STATIC", "", 0, 20, 0, 394, 0, 0, smallFont);
		UpdateTheme();
	}

	private static string AppPath(uint pid)
	{
		IntPtr intPtr = DesktopNative.OpenProcess(4096u, inherit: false, pid);
		if (intPtr == Zero)
		{
			return null;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(2048);
			int length = stringBuilder.Capacity;
			return DesktopNative.QueryFullProcessImageName(intPtr, 0u, stringBuilder, ref length) ? stringBuilder.ToString() : null;
		}
		finally
		{
			DesktopNative.CloseHandle(intPtr);
		}
	}

	private static IntPtr WindowIcon(IntPtr h)
	{
		IntPtr result = ((IntPtr.Size == 8) ? DesktopNative.ClassIcon64(h, -34) : ((IntPtr)(int)Native.GetClassLong(h, -34)));
		if (result == Zero)
		{
			DesktopNative.SendMessageTimeout(h, 127u, (IntPtr)2, Zero, 2u, 25u, out result);
		}
		if (!(result == Zero))
		{
			return result;
		}
		return DesktopNative.LoadIcon(Zero, (IntPtr)32512);
	}

	private static bool SameKey(string a, string b)
	{
		if (a != null)
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static void RememberTarget(Target target)
	{
		if (target == null)
		{
			return;
		}
		bool flag = SameKey(target.key, preferredKey);
		if (pinned != target)
		{
			siblings.Clear();
		}
		foreach (Target window in Windows)
		{
			if (window != target && SameKey(window.key, target.key))
			{
				siblings.Add(window);
			}
		}
		sharedKey = (flag && sharedKey) || Windows.Exists((Target other) => other != target && SameKey(other.key, target.key));
		pinned = target;
		preferredKey = target.key;
		preferredTitle = target.title;
		prefs?.Select(preferredKey, preferredTitle, sharedKey);
	}

	private static Target ResolveSelection(List<Target> candidates, Target old)
	{
		siblings.RemoveWhere((Target t) => !candidates.Contains(t));
		if (pinned != null && candidates.Contains(pinned))
		{
			foreach (Target candidate in candidates)
			{
				if (candidate != pinned && SameKey(candidate.key, pinned.key))
				{
					siblings.Add(candidate);
				}
			}
			if (siblings.Count > 0)
			{
				sharedKey = true;
			}
			preferredKey = pinned.key;
			preferredTitle = pinned.title;
			prefs?.Select(preferredKey, preferredTitle, sharedKey);
			return pinned;
		}
		if (preferredKey == null)
		{
			if (pinned != null)
			{
				return null;
			}
			if (candidates.Contains(old))
			{
				return old;
			}
			if (candidates.Count != 0 && (prefs == null || !prefs.HasProfiles))
			{
				return candidates[0];
			}
			return null;
		}
		List<Target> list = candidates.FindAll((Target t) => SameKey(t.key, preferredKey));
		if (list.Count > 1)
		{
			sharedKey = true;
			prefs?.Select(preferredKey, preferredTitle, shared: true);
		}
		List<Target> list2 = list.FindAll((Target t) => !siblings.Contains(t) && t.title == preferredTitle);
		Target target;
		if (list2.Count == 1)
		{
			target = list2[0];
		}
		else
		{
			target = ((list.Count == 1 && !sharedKey) ? list[0] : null);
		}
		if (target != null)
		{
			pinned = target;
			preferredTitle = target.title;
			prefs?.Select(preferredKey, preferredTitle, sharedKey);
		}
		return target;
	}

	private static Target ActionTarget()
	{
		Target target = Current();
		if (!Alive(target))
		{
			Refresh();
			target = Current();
		}
		return target;
	}

	private static void Refresh()
	{
		Target target = Current();
		List<Target> found = new List<Target>();
		List<Target> added = new List<Target>();
		HashSet<IntPtr> seen = new HashSet<IntPtr>();
		IntPtr shell = Native.GetShellWindow();
		bool changed = false;
		Native.EnumWindows((IntPtr h, IntPtr unused) =>
		{
			uint windowThreadProcessId = Native.GetWindowThreadProcessId(h, out var pid);
			if (pid == ourPid || h == shell || windowThreadProcessId == 0)
			{
				return true;
			}
			if (!Originals.ContainsKey(h) && !Blends.ContainsKey(h) && (!Native.IsWindowVisible(h) || (Native.DwmGetWindowAttribute(h, 14, out var val, 4) == 0 && val != 0)))
			{
				return true;
			}
			StringBuilder stringBuilder = new StringBuilder(512);
			Native.GetClassName(h, stringBuilder, stringBuilder.Capacity);
			string text = stringBuilder.ToString();
			bool flag = text == "Qt51519QWindowIcon";
			if (!flag && ((Native.GetClassLong(h, -26) & 0x60) != 0 || Read(h) == null))
			{
				return true;
			}
			stringBuilder.Clear();
			Native.GetWindowText(h, stringBuilder, stringBuilder.Capacity);
			string text2 = stringBuilder.ToString();
			if (text2.Length == 0 && ((Native.GetWindowLong(h, -20) & 0x80) != 0 || text == "WorkerW" || text.Contains("TrayWnd")))
			{
				return true;
			}
			if (text2.Length == 0)
			{
				text2 = text;
			}
			bool flag2 = !known.TryGetValue(h, out var value) || value.pid != pid || value.thread != windowThreadProcessId || value.cls != text;
			if (flag2)
			{
				value = new Target
				{
					handle = h,
					pid = pid,
					thread = windowThreadProcessId,
					cls = text,
					path = AppPath(pid),
					interactive = flag,
					icon = WindowIcon(h)
				};
				known[h] = value;
			}
			seen.Add(h);
			if (value.refusedStyle.HasValue)
			{
				if (Native.GetWindowLong(h, -20) == value.refusedStyle.Value)
				{
					return true;
				}
				value.refusedStyle = null;
				flag2 = true;
			}
			if ((value.title != text2) | flag2)
			{
				string? appName = ((value.path == null) ? "" : Path.GetFileNameWithoutExtension(value.path));
				string text3 = (value.appName = appName);
				bool flag3 = text3.IndexOf("uu", StringComparison.OrdinalIgnoreCase) >= 0 && value.interactive;
				ref string label = ref value.label;
				string text4 = (flag3 ? "UU 远程 · " : ((text3.Length == 0 || text2.IndexOf(text3, StringComparison.OrdinalIgnoreCase) >= 0) ? "" : (text3 + " · ")));
				label = text4 + text2;
				string text5 = ((value.path == null) ? null : (value.path + "|" + text + (value.interactive ? ("|" + text2) : "")));
				if (flag2 || text5 != value.key)
				{
					added.Add(value);
				}
				value.key = text5;
				value.title = text2;
				changed = true;
			}
			found.Add(value);
			return true;
		}, Zero);
		foreach (IntPtr item in new List<IntPtr>(known.Keys))
		{
			if (!seen.Contains(item))
			{
				known.Remove(item);
			}
		}
		foreach (IntPtr item2 in new List<IntPtr>(Originals.Keys))
		{
			if (Native.GetProp(item2, Tag) != One)
			{
				Originals.Remove(item2);
			}
		}
		found.Sort((Target x, Target y) =>
		{
			int num4 = y.recent.CompareTo(x.recent);
			if (num4 == 0)
			{
				num4 = StringComparer.CurrentCultureIgnoreCase.Compare(x.label, y.label);
			}
			return (num4 != 0) ? num4 : x.handle.ToInt64().CompareTo(y.handle.ToInt64());
		});
		Target target2 = ResolveSelection(found, target);
		changed |= target2 != target;
		if (!changed && found.Count == Windows.Count)
		{
			for (int num = 0; num < found.Count; num++)
			{
				if (found[num] != Windows[num])
				{
					changed = true;
					break;
				}
			}
		}
		else
		{
			changed = true;
		}
		if (changed)
		{
			int num2 = Send(list, 398);
			if (!settingsOpen)
			{
				Send(list, 11);
			}
			Send(list, 388);
			Windows.Clear();
			foreach (Target item3 in found)
			{
				if ((int)Native.AddString(list, 384, Zero, item3.label) >= 0)
				{
					Windows.Add(item3);
				}
			}
			int num3 = Windows.IndexOf(target2);
			Send(list, 390, num3);
			if (num3 >= 0 && target2 == target && num2 >= 0)
			{
				Send(list, 407, Math.Min(num2, Math.Max(0, Windows.Count - 1)));
			}
			if (!settingsOpen)
			{
				Send(list, 11, 1);
				Native.RedrawWindow(list, Zero, Zero, 261u);
			}
			if (DesktopNative.GetFocus() != percent || Current() != target)
			{
				Display();
			}
			ResizePanel();
			RepaintPanel();
		}
		if (target2 != null && target2 != target && pinned == target2 && !added.Contains(target2) && !target2.profileApplied)
		{
			added.Add(target2);
		}
		foreach (Target item4 in added)
		{
			if ((!sharedKey || !SameKey(item4.key, preferredKey) || item4 == target2) && prefs != null && prefs.Lookup(item4.key, out var p))
			{
				if (prefs.Keys.AutoApply)
				{
					item4.profileApplied = ApplyValue(item4, p, remember: false);
				}
				item4.last = prefs.LastToggle(item4.key);
			}
		}
	}

	private static void DrawRow(IntPtr data)
	{
		DesktopNative.DrawItem drawItem = Marshal.PtrToStructure<DesktopNative.DrawItem>(data);
		bool flag = (drawItem.state & 1) != 0;
		Native.Rect rect = drawItem.rect;
		Solid(drawItem.dc, rect, Surface);
		if (drawItem.index < Windows.Count)
		{
			Target target = Windows[(int)drawItem.index];
			rect.left += Px(2);
			rect.right -= Px(2);
			rect.top += Px(1);
			rect.bottom -= Px(1);
			if (flag)
			{
				RoundFill(drawItem.dc, rect, Selection, 13);
			}
			int num = rect.left + Px(7);
			int num2 = (rect.top + rect.bottom) / 2;
			RoundFill(drawItem.dc, new Native.Rect
			{
				left = num,
				top = num2 - Px(12),
				right = num + Px(24),
				bottom = num2 + Px(12)
			}, flag ? Surface : Soft, 10);
			DesktopNative.DrawIconEx(drawItem.dc, num + Px(3), num2 - Px(9), target.icon, Px(18), Px(18), 0u, Zero, 3u);
			Native.Rect r = new Native.Rect
			{
				left = num + Px(33),
				right = rect.right - Px(26),
				top = rect.top,
				bottom = rect.bottom
			};
			if (!string.IsNullOrWhiteSpace(target.appName) && !string.Equals(target.title, target.appName, StringComparison.OrdinalIgnoreCase))
			{
				r.top = num2 - Px(16);
				r.bottom = num2 + Px(2);
				Label(drawItem.dc, target.title, r, titleFont, Ink);
				r.top = num2 + Px(1);
				r.bottom = num2 + Px(16);
				Label(drawItem.dc, target.appName, r, smallFont, Muted);
			}
			else
			{
				Label(drawItem.dc, target.label, r, titleFont, Ink);
			}
			if (flag)
			{
				Label(drawItem.dc, "\ue73e", new Native.Rect
				{
					left = rect.right - Px(27),
					right = rect.right - Px(6),
					top = rect.top,
					bottom = rect.bottom
				}, iconFont, Ink, 34853u);
			}
			if ((drawItem.state & 0x10) != 0 && (drawItem.state & 0x200) == 0)
			{
				DrawFocusRect(drawItem.dc, ref rect);
			}
		}
	}

	private static int Value(Target t)
	{
		if (!Alive(t))
		{
			return -1;
		}
		if (t.interactive)
		{
			if (!Blends.TryGetValue(t.handle, out var value))
			{
				return 100;
			}
			return value.Percent;
		}
		State state = Read(t.handle);
		if (state != null)
		{
			if ((state.flags & 2) != 0)
			{
				return (state.alpha * 100 + 127) / 255;
			}
			return 100;
		}
		return -1;
	}

	private static void Changed(Target t, int p, bool remember, int before)
	{
		if (before >= 0 && before != p)
		{
			ref int previous = ref t.previous;
			int num;
			if (t != dragTarget)
			{
				num = before;
			}
			else
			{
				num = ((p == dragStart) ? dragPrevious : dragStart);
			}
			previous = num;
		}
		if (remember)
		{
			RememberTarget(t);
			if (Current() != t)
			{
				int num2 = Windows.IndexOf(t);
				if (num2 >= 0)
				{
					Send(list, 390, num2);
					Display();
				}
			}
			t.recent = ++changeOrder;
			t.profileApplied = true;
		}
		if (p < 100)
		{
			t.last = p;
		}
		if (remember && prefs != null)
		{
			prefs.Set(t.key, p);
		}
	}

	private static void ReturnPrevious(Target t)
	{
		if (t != null && t.previous >= 0 && ApplyValue(t, t.previous, remember: true))
		{
			ShowPercent(t, Value(t));
		}
	}

	private static void RestoreTarget(Target t)
	{
		int num = Value(t);
		if (num < 0)
		{
			return;
		}
		if (Blends.ContainsKey(t.handle))
		{
			RemoveBlend(t.handle);
		}
		else
		{
			if (!Originals.ContainsKey(t.handle))
			{
				return;
			}
			if (!Restore(t.handle))
			{
				Display("恢复失败，请重试。");
				return;
			}
		}
		if (Value(t) != num)
		{
			t.previous = num;
		}
		Display();
	}

	private static void CommitPercent()
	{
		Target t = Current();
		if (Alive(t))
		{
			StringBuilder stringBuilder = new StringBuilder(16);
			Native.GetWindowText(percent, stringBuilder, stringBuilder.Capacity);
			if (int.TryParse(stringBuilder.ToString(), out var result) && result >= 0 && result <= 100)
			{
				ApplyValue(t, result, remember: true);
			}
			else
			{
				Display("请输入 0–100 的整数。");
			}
		}
	}

	private static void Flip(Target t)
	{
		int num = Value(t);
		if (num >= 0)
		{
			int num2 = ((num == 100 || (num == 99 && t.last != 99)) ? t.last : 100);
			if (ApplyValue(t, num2, num2 < 100))
			{
				RememberTarget(t);
				ShowPercent(t, num2);
			}
		}
	}

	[DllImport("gdi32")]
	private static extern uint SetBkColor(IntPtr dc, uint color);

	[DllImport("user32")]
	private static extern IntPtr BeginPaint(IntPtr hwnd, out PaintInfo paint);

	[DllImport("user32")]
	private static extern bool EndPaint(IntPtr hwnd, ref PaintInfo paint);

	[DllImport("user32", EntryPoint = "InvalidateRect")]
	private static extern bool InvalidatePanel(IntPtr hwnd, IntPtr rect, bool erase);

	[DllImport("gdi32")]
	private static extern int SetStretchBltMode(IntPtr dc, int mode);

	[DllImport("gdi32")]
	private static extern int StretchDIBits(IntPtr dc, int x, int y, int width, int height, int sx, int sy, int sw, int sh, byte[] bits, byte[] info, uint usage, uint rop);

	private static void Label(IntPtr dc, string text, Native.Rect r, IntPtr face, uint color, uint flags = 34852u)
	{
		IntPtr obj = SelectObject(dc, face);
		DesktopNative.SetBkMode(dc, 1);
		DesktopNative.SetTextColor(dc, color);
		DesktopNative.DrawText(dc, text, -1, ref r, flags);
		SelectObject(dc, obj);
	}

	private static void Solid(IntPtr dc, Native.Rect r, uint color)
	{
		uint color2 = SetDCBrushColor(dc, color);
		DesktopNative.FillRect(dc, ref r, GetStockObject(18));
		SetDCBrushColor(dc, color2);
	}

	private static Native.Rect Box(int x, int y, int w, int h)
	{
		return new Native.Rect
		{
			left = x,
			top = y,
			right = x + w,
			bottom = y + h
		};
	}

	private static void RepaintPanel()
	{
		if (main != Zero)
		{
			InvalidatePanel(main, Zero, erase: false);
		}
	}

	private static void PaintPanel(IntPtr hwnd)
	{
		IntPtr dc = BeginPaint(hwnd, out var paint);
		try
		{
			Solid(dc, paint.rect, Paper);
			int num = (settingsOpen ? 68 : 122);
			int num2 = (settingsOpen ? 342 : ListBottom);
			RoundFill(dc, Physical(Box(10, num + 1, 414, num2 - num)), dark ? 1184274u : 14606046u, 18);
			RoundFill(dc, Physical(Box(10, num, 414, num2 - num)), Surface, 18);
			if (settingsOpen)
			{
				Art.Settings.Draw(dc, 10, 10);
				Label(dc, "设置", Physical(Box(60, 17, 150, 32)), heading, Ink);
				return;
			}
			Art.Controls.Draw(dc, 10, 10);
			Label(dc, "不透明度", Physical(Box(24, 16, 100, 21)), font, Muted);
			Label(dc, "%", Physical(Box(92, 47, 26, 24)), titleFont, Ink);
			Label(dc, "窗口", Physical(Box(23, 127, 40, 24)), heading, Ink);
			RoundFill(dc, Physical(Box(62, 131, 25, 16)), Soft, 16);
			Label(dc, Windows.Count.ToString(), Physical(Box(62, 129, 25, 20)), smallFont, Muted, 2085u);
		}
		finally
		{
			EndPaint(hwnd, ref paint);
		}
	}

	[DllImport("user32")]
	private static extern IntPtr GetDC(IntPtr h);

	[DllImport("user32")]
	private static extern int ReleaseDC(IntPtr h, IntPtr dc);

	[DllImport("gdi32")]
	private static extern int GetDeviceCaps(IntPtr dc, int capability);

	[DllImport("user32")]
	private static extern bool IsIconic(IntPtr h);

	private static void ReadScale()
	{
		IntPtr dC = GetDC(IntPtr.Zero);
		if (dC == IntPtr.Zero)
		{
			return;
		}
		try
		{
			panelDpi = Math.Max(96, GetDeviceCaps(dC, 88));
		}
		finally
		{
			ReleaseDC(IntPtr.Zero, dC);
		}
	}

	private static int Px(int logical)
	{
		return (int)Math.Round((double)(logical * panelDpi) / 96.0, MidpointRounding.AwayFromZero);
	}

	private static Native.Rect Physical(Native.Rect r)
	{
		return new Native.Rect
		{
			left = Px(r.left),
			top = Px(r.top),
			right = Px(r.right),
			bottom = Px(r.bottom)
		};
	}

	private static Native.Rect ClientFrame(int height)
	{
		Native.Rect r = Physical(Box(0, 0, 434, height));
		Native.AdjustWindowRect(ref r, 46792704, menu: false);
		return r;
	}

	private static void SetStatus(string text)
	{
		Native.SetWindowText(status, text);
		if (!(statusText == text))
		{
			statusText = text;
			ResizePanel();
		}
	}

	private static void ResizePanel()
	{
		if (main == Zero || list == Zero || IsIconic(main))
		{
			return;
		}
		int num = ((!string.IsNullOrEmpty(statusText)) ? ((statusText.Contains("\n") || statusText.Length > 28) ? 38 : 21) : 0);
		int num2 = (settingsOpen ? 422 : (ListBottom + 11 + num));
		if (num2 != lastHeight)
		{
			lastHeight = num2;
			if (!settingsOpen)
			{
				Native.SetWindowPos(list, Zero, Px(16), Px(155), Px(402), VisibleRows * Px(37), 20u);
				Native.SetWindowPos(status, Zero, Px(20), Px(ListBottom + 4), Px(394), Px(num), 20u);
			}
			Native.Rect rect = ClientFrame(num2);
			Native.SetWindowPos(main, Zero, 0, 0, rect.right - rect.left, rect.bottom - rect.top, 22u);
		}
	}

	private static IntPtr MakeFont(int size, int weight, string family)
	{
		return Native.CreateFont(-Px(size), 0, 0, 0, weight, 0u, 0u, 0u, 1u, 0u, 0u, 5u, 0u, family);
	}

	private static IntPtr ControlAt(string type, string label, int style, Native.Rect r, int id, IntPtr face)
	{
		return Child(type, label, style, r.left, r.top, r.right - r.left, r.bottom - r.top, id, face);
	}

	[STAThread]
	private static void Main()
	{
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "Local\\WindowOpacity.714582", out createdNew))
		{
			if (!createdNew)
			{
				IntPtr intPtr = DesktopNative.FindWindow("WindowOpacity.Panel", "窗口透明度 1.13");
				if (intPtr != Zero)
				{
					DesktopNative.PostMessage(intPtr, 32771u, Zero, Zero);
				}
				else
				{
					Native.MessageBox(Zero, "请先退出已运行的旧版窗口透明度工具。", "窗口透明度 1.13", 64u);
				}
				return;
			}
			try
			{
				Run();
			}
			catch (Exception ex)
			{
				Native.MessageBox(Zero, ex.Message, "窗口透明度 1.13", 16u);
			}
		}
	}

	private static void Run()
	{
		module = Native.GetModuleHandle(null);
		ourPid = Native.GetCurrentProcessId();
		Native.Controls c = new Native.Controls
		{
			size = 8,
			flags = 4
		};
		if (!Native.InitCommonControlsEx(ref c))
		{
			throw new Exception("无法初始化滑块控件。");
		}
		Native.WindowClass wc = new Native.WindowClass
		{
			proc = Handler,
			instance = module,
			name = "WindowOpacity.Panel",
			icon = AppIcon(),
			cursor = Native.LoadCursor(Zero, (IntPtr)32512),
			background = (IntPtr)6
		};
		if (Native.RegisterClass(ref wc) == 0)
		{
			throw new Exception("无法创建主窗口。");
		}
		ReadScale();
		SmoothFill.Start();
		Native.Rect rect = ClientFrame(282);
		main = Native.CreateWindowEx(0, wc.name, "窗口透明度 1.13", 46792704, int.MinValue, 0, rect.right - rect.left, rect.bottom - rect.top, Zero, Zero, module, Zero);
		if (main == Zero)
		{
			throw new Exception("无法打开主窗口。");
		}
		font = MakeFont(13, 400, "Microsoft YaHei UI");
		heading = MakeFont(15, 600, "Microsoft YaHei UI");
		titleFont = MakeFont(14, 400, "Segoe UI");
		smallFont = MakeFont(11, 400, "Segoe UI");
		displayFont = MakeFont(35, 400, "Segoe UI");
		iconFont = MakeFont(15, 400, "Segoe MDL2 Assets");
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
		Native.ShowWindow(main, 1);
		Native.Message msg;
		while (Native.GetMessage(out msg, Zero, 0u, 0u) > 0)
		{
			if (msg.hwnd == Zero && msg.msg == 786)
			{
				DispatchHotkey(msg.w, msg.l);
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
				DesktopNative.SetFocus(slider);
			}
			else if (!Native.IsDialogMessage(main, ref msg))
			{
				Native.TranslateMessage(ref msg);
				Native.DispatchMessage(ref msg);
			}
		}
		Native.DeleteObject(font);
		Native.DeleteObject(heading);
		Native.DeleteObject(iconFont);
		Native.DeleteObject(displayFont);
		Native.DeleteObject(smallFont);
		Native.DeleteObject(titleFont);
		SmoothFill.Stop();
	}

	private static IntPtr Child(string type, string label, int style, int x, int y, int w, int h, int id, IntPtr face, int ex = 0)
	{
		IntPtr intPtr = Native.CreateWindowEx(ex, type, label, 0x50000000 | style, Px(x), Px(y), Px(x + w) - Px(x), Px(y + h) - Px(y), main, (IntPtr)id, module, Zero);
		if (intPtr == Zero)
		{
			throw new Exception("无法创建控件：" + type);
		}
		(settingsOpen ? settingsControls : panelControls).Add(intPtr);
		if (type == "COMBOBOX")
		{
			ThemeControl(intPtr);
		}
		Native.SendMessage(intPtr, 48, face, One);
		return intPtr;
	}

	private static int Send(IntPtr h, int msg, int w = 0, int l = 0)
	{
		return (int)Native.SendMessage(h, msg, (IntPtr)w, (IntPtr)l);
	}

	private static Target Current()
	{
		int num = Send(list, 392);
		if (num < 0 || num >= Windows.Count)
		{
			return null;
		}
		return Windows[num];
	}

	private static bool Alive(Target t)
	{
		if (t != null && Native.GetWindowThreadProcessId(t.handle, out var pid) == t.thread)
		{
			return pid == t.pid;
		}
		return false;
	}

	private static State Read(IntPtr h)
	{
		State state = new State
		{
			layered = ((Native.GetWindowLong(h, -20) & 0x80000) != 0),
			alpha = byte.MaxValue
		};
		if (state.layered && !Native.GetLayeredWindowAttributes(h, out state.key, out state.alpha, out state.flags))
		{
			return null;
		}
		return state;
	}

	private static void Display(string message = null)
	{
		Target target = Current();
		bool enable = Value(target) >= 0;
		Native.EnableWindow(percent, enable);
		Native.EnableWindow(toggle, enable);
		if (Alive(target) && target.interactive)
		{
			int l = (Blends.TryGetValue(target.handle, out var value) ? value.Percent : 100);
			Native.EnableWindow(slider, enable: true);
			Send(slider, 1029, 1, l);
			Native.SetWindowText(percent, l.ToString());
			SetStatus(message ?? ((value != null && !value.Attached) ? "兼容模式" : ""));
			return;
		}
		State state = (Alive(target) ? Read(target.handle) : null);
		Native.EnableWindow(slider, state != null);
		if (state != null)
		{
			int l2 = (((state.flags & 2) == 0) ? 100 : ((state.alpha * 100 + 127) / 255));
			Send(slider, 1029, 1, l2);
			Native.SetWindowText(percent, l2.ToString());
		}
		else
		{
			Send(slider, 1029, 1);
			Native.SetWindowText(percent, "—");
		}
		SetStatus(message ?? ((state != null) ? "" : ((target != null) ? "窗口状态已变化" : ((preferredKey != null || pinned != null) ? "等待上次操作的窗口，也可手动选择其他窗口" : ((Windows.Count == 0) ? "暂无可调节窗口" : "请选择要调节的窗口")))));
	}

	private static bool ChangeLayer(IntPtr h, bool enable)
	{
		int windowLong = Native.GetWindowLong(h, -20);
		Native.SetLastError(0u);
		if (Native.SetWindowLong(h, -20, enable ? (windowLong | 0x80000) : (windowLong & -524289)) == 0)
		{
			return Marshal.GetLastWin32Error() == 0;
		}
		return true;
	}

	private static bool Restore(IntPtr h)
	{
		State state = Originals[h];
		state.checks = 0;
		if (Native.GetProp(h, Tag) == One)
		{
			if (state.layered && (Native.GetWindowLong(h, -20) & 0x80000) == 0 && !ChangeLayer(h, enable: true))
			{
				return false;
			}
			if (!(state.layered ? Native.SetLayeredWindowAttributes(h, state.key, state.alpha, state.flags) : ChangeLayer(h, enable: false)))
			{
				return false;
			}
			Native.RemoveProp(h, Tag);
			Native.RedrawWindow(h, Zero, Zero, 1157u);
		}
		Originals.Remove(h);
		return true;
	}

	private static void Apply()
	{
		Target t = Current();
		if (!Alive(t))
		{
			Refresh();
		}
		else
		{
			ApplyValue(t, Send(slider, 1024), remember: true);
		}
	}

	private static bool ApplyValue(Target t, int p, [Optional] bool remember)
	{
		if (!Alive(t) || p < 0 || p > 100)
		{
			return false;
		}
		int before = Value(t);
		IntPtr handle = t.handle;
		if (t.interactive)
		{
			if (!ApplyBlend(handle, p))
			{
				return false;
			}
			Changed(t, p, remember, before);
			return true;
		}
		bool flag = !Originals.TryGetValue(handle, out var value) || Native.GetProp(handle, Tag) != One;
		if (flag)
		{
			Originals.Remove(handle);
			value = Read(handle);
			if (value == null)
			{
				if (Current() == t)
				{
					Display();
				}
				return false;
			}
			if (!Native.SetProp(handle, Tag, One))
			{
				Failure(handle, "标记窗口", Marshal.GetLastWin32Error());
				return false;
			}
			Originals[handle] = value;
		}
		byte b = (byte)((p * 255 + 50) / 100);
		value.checks = 0;
		if (!WriteOpacity(handle, value, b, out var stage, out var error))
		{
			if (flag)
			{
				Restore(handle);
			}
			Failure(handle, stage, error);
			return false;
		}
		value.requested = b;
		value.checks = 12;
		value.retried = false;
		Changed(t, p, remember, before);
		if (Current() == t)
		{
			Send(slider, 1029, 1, p);
			Native.SetWindowText(percent, p.ToString());
			SetStatus("");
		}
		return true;
	}

	internal static bool OwnsBlend(IntPtr h)
	{
		return Native.GetProp(h, Tag) == One;
	}

	private static void RemoveBlend(IntPtr h)
	{
		if (Blends.TryGetValue(h, out var value))
		{
			Blends.Remove(h);
			value.Dispose();
			if (Native.GetProp(h, Tag) == One)
			{
				Native.RemoveProp(h, Tag);
			}
			if (Blends.Count == 0)
			{
				Native.KillTimer(main, BlendTimer);
			}
		}
	}

	private static bool ApplyBlend(IntPtr h, int p)
	{
		try
		{
			InteractiveBlend value;
			if (p == 100)
			{
				RemoveBlend(h);
			}
			else if (Blends.TryGetValue(h, out value) && Native.GetProp(h, Tag) == One)
			{
				value.SetPercent(p);
			}
			else
			{
				RemoveBlend(h);
				if (!Native.SetProp(h, Tag, One))
				{
					Failure(h, "标记窗口", Marshal.GetLastWin32Error());
					return false;
				}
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
			Target target = Current();
			if (target != null && target.handle == h)
			{
				Display();
			}
			return true;
		}
		catch (Exception ex)
		{
			Display("交互透明模式未生效：" + ex.Message);
			return false;
		}
	}

	private static void UpdateBlends()
	{
		foreach (IntPtr item in new List<IntPtr>(Blends.Keys))
		{
			SyncBlend(item);
		}
	}

	private static void SyncBlend(IntPtr h)
	{
		if (!Blends.TryGetValue(h, out var value))
		{
			return;
		}
		if (Native.GetProp(h, Tag) != One)
		{
			RemoveBlend(h);
			return;
		}
		try
		{
			value.Sync();
		}
		catch (Exception ex)
		{
			if (!value.CanRetry())
			{
				RemoveBlend(h);
				Target target = Current();
				if (target != null && target.handle == h)
				{
					Display("交互透明模式已停止：" + ex.Message);
				}
			}
		}
	}

	private static bool WriteOpacity(IntPtr h, State s, byte alpha, out string stage, out int error)
	{
		stage = "启用分层样式";
		error = 0;
		if ((Native.GetWindowLong(h, -20) & 0x80000) == 0)
		{
			if (!ChangeLayer(h, enable: true))
			{
				error = Marshal.GetLastWin32Error();
				return false;
			}
			if ((Native.GetWindowLong(h, -20) & 0x80000) == 0)
			{
				stage = "窗口未接受分层样式";
				return false;
			}
		}
		stage = "设置透明度";
		uint flags = (s.flags & 1) | 2;
		if (Native.SetLayeredWindowAttributes(h, s.key, alpha, flags))
		{
			return true;
		}
		error = Marshal.GetLastWin32Error();
		if (error != 87 || (Native.GetClassLong(h, -26) & 0x60) != 0)
		{
			return false;
		}
		if ((Native.GetWindowLong(h, -20) & 0x80000) == 0 && !ChangeLayer(h, enable: true))
		{
			stage = "重新启用分层样式";
			error = Marshal.GetLastWin32Error();
			return false;
		}
		if (!Native.SetWindowPos(h, Zero, 0, 0, 0, 0, 567u))
		{
			stage = "刷新窗口样式";
			error = Marshal.GetLastWin32Error();
			return false;
		}
		if (Native.SetLayeredWindowAttributes(h, s.key, alpha, flags))
		{
			return true;
		}
		error = Marshal.GetLastWin32Error();
		return false;
	}

	private static void CheckRecentChanges()
	{
		foreach (KeyValuePair<IntPtr, State> original in Originals)
		{
			State value = original.Value;
			if (value.checks == 0)
			{
				continue;
			}
			value.checks--;
			IntPtr key = original.Key;
			if (Native.GetProp(key, Tag) != One)
			{
				value.checks = 0;
				continue;
			}
			State state = Read(key);
			if (state != null && (((state.flags & 2) != 0) ? state.alpha : byte.MaxValue) == value.requested)
			{
				continue;
			}
			Target target = Current();
			bool flag = target != null && target.handle == key;
			string stage = "透明设置被再次重置";
			int error = 0;
			if (state != null && !value.retried)
			{
				value.retried = true;
				if (WriteOpacity(key, value, value.requested, out stage, out error))
				{
					value.checks = 12;
					if (flag)
					{
						SetStatus("检测到透明度被重置，已重新应用一次。");
					}
					continue;
				}
			}
			value.checks = 0;
			if (state == null)
			{
				stage = "无法读回窗口透明状态";
			}
			if (flag)
			{
				Failure(key, stage, error);
			}
		}
	}

	private static void Failure(IntPtr h, string stage, int error)
	{
		if ((error == 5 || error == 87) && known.TryGetValue(h, out var value) && !value.interactive)
		{
			value.refusedStyle = Native.GetWindowLong(h, -20);
		}
		StringBuilder stringBuilder = new StringBuilder(128);
		Native.GetClassName(h, stringBuilder, stringBuilder.Capacity);
		string text;
		if (error == 5)
		{
			text = "目标权限较高时，请以管理员身份启动本工具。";
		}
		else
		{
			text = (((Native.GetClassLong(h, -26) & 0x60) != 0) ? "此窗口类使用独占或共享设备上下文，与分层透明样式不兼容。" : "请保留此提示以便定位。");
		}
		string text2 = ((error == 0) ? "" : ("，Windows 错误 " + error));
		Display(stage + text2 + "（" + stringBuilder?.ToString() + "）" + Environment.NewLine + text);
	}

	private static IntPtr Events(IntPtr h, uint msg, IntPtr w, IntPtr l)
	{
		if (main != Zero && h == main)
		{
			if (TrayEvent(msg, w, l))
			{
				return Zero;
			}
			if ((msg == 794 || msg == 26) && themeMode == WindowTheme.System)
			{
				UpdateTheme();
			}
		}
		if (msg == 5 && w == Zero)
		{
			ResizePanel();
		}
		switch (msg)
		{
		case 15u:
			PaintPanel(h);
			return Zero;
		case 20u:
			return One;
		case 78u:
			if (w == (IntPtr)13 && l != Zero)
			{
				return DrawSlider(l);
			}
			break;
		}
		int num = (int)w.ToInt64();
		if (msg == 78)
		{
			switch (num)
			{
			case 101:
			case 110:
			case 111:
			case 112:
			case 113:
			case 114:
			case 115:
			case 116:
			case 117:
				if (l != Zero)
				{
					return DrawCheck(l);
				}
				break;
			}
		}
		if (msg == 44 && IsComboId(num) && l != Zero)
		{
			Marshal.WriteInt32(l, 16, Px(18));
			return One;
		}
		if (msg == 43 && IsComboId(num))
		{
			DrawCombo(l);
			return One;
		}
		switch (msg)
		{
		case 307u:
		case 308u:
		case 309u:
		case 312u:
		{
			uint color;
			if (l == percent)
			{
				color = Header;
			}
			else
			{
				color = ((l == status || l == settingsHint) ? Paper : Surface);
			}
			SetBkColor(w, color);
			DesktopNative.SetBkMode(w, 1);
			DesktopNative.SetTextColor(w, (l == status || l == settingsHint) ? ErrorInk : Ink);
			SetDCBrushColor(w, color);
			return GetStockObject(18);
		}
		case 43u:
			if (IsActionButton(w.ToInt32()))
			{
				DrawAction(l);
				return One;
			}
			break;
		}
		if (settingsOpen && msg == 273 && SettingsCommand(w))
		{
			return Zero;
		}
		if (msg == 43 && w == (IntPtr)12)
		{
			DrawRow(l);
			return One;
		}
		if (msg == 32772)
		{
			if (Blends.TryGetValue(w, out var value) && value.TakeGeometryNotice(l))
			{
				SyncBlend(w);
			}
			return Zero;
		}
		if (DesktopEvent(h, msg, w, l))
		{
			return Zero;
		}
		if (msg == 275 && w == BlendTimer)
		{
			UpdateBlends();
			return Zero;
		}
		if (msg == 275 && w == One)
		{
			CheckRecentChanges();
			Maintenance();
			return Zero;
		}
		if (msg == 273 && l != Zero)
		{
			int num2 = (int)(w.ToInt64() & 0xFFFF);
			int num3 = (int)(w.ToInt64() >> 16);
			if (num2 == 12 && num3 == 1)
			{
				RememberTarget(Current());
				Display();
			}
			return Zero;
		}
		if (msg == 276 && slider != Zero && l == slider)
		{
			if ((w.ToInt64() & 0xFFFF) != 8)
			{
				Apply();
			}
			return Zero;
		}
		if (msg == 2)
		{
			Native.PostQuitMessage(0);
			return Zero;
		}
		return Native.DefWindowProc(h, msg, w, l);
	}

	private static List<uint> BuildKeyOptions()
	{
		List<uint> list = new List<uint>();
		for (uint num = 1u; num < 256; num++)
		{
			if (KeyMap.KeyName(num) != null)
			{
				list.Add(num);
			}
		}
		return list;
	}

	private static void OpenSettings()
	{
		if (settingsOpen)
		{
			return;
		}
		settingsOpen = true;
		foreach (IntPtr panelControl in panelControls)
		{
			Native.ShowWindow(panelControl, 0);
		}
		try
		{
			if (settingsControls.Count == 0)
			{
				BuildSettings();
			}
			else
			{
				foreach (IntPtr settingsControl in settingsControls)
				{
					Native.ShowWindow(settingsControl, 5);
				}
			}
			ResizePanel();
			RepaintPanel();
			SetFields(activeKeys);
			Send(themeBox, 334, (int)themeMode);
			Native.SetWindowText(settingsHint, keyWarning ?? "");
			DesktopNative.SetFocus(masterBox);
		}
		catch (Exception ex)
		{
			foreach (IntPtr settingsControl2 in settingsControls)
			{
				Native.DestroyWindow(settingsControl2);
			}
			settingsControls.Clear();
			CloseSettings();
			Display(ex.Message);
		}
	}

	private static void BuildSettings()
	{
		ControlAt("BUTTON", "返回", 65547, BackArea, 2, font);
		masterBox = Child("BUTTON", "启用快捷键", 65539, 23, 75, 150, 23, 101, font);
		for (int i = 0; i < 7; i++)
		{
			int num = 104 + i * 28;
			switches[i] = Child("BUTTON", KeyMap.Labels[i], 65539, 23, num, 111, 25, 110 + i, font);
			modBoxes[i] = Child("COMBOBOX", "", 2163219, 135, num, 155, 210, 130 + i, font);
			uint[] array = modOptions;
			foreach (uint mod in array)
			{
				Native.AddString(modBoxes[i], 323, Zero, KeyMap.ModifierName(mod));
			}
			if (i == 0)
			{
				Child("STATIC", "滚轮", 0, 304, num + 3, 88, 22, 0, font);
				continue;
			}
			keyBoxes[i] = Child("COMBOBOX", "", 2163219, 302, num, 103, 210, 150 + i, font);
			foreach (uint keyOption in keyOptions)
			{
				Native.AddString(keyBoxes[i], 323, Zero, KeyMap.KeyName(keyOption));
			}
		}
		Child("STATIC", "外观", 0, 23, 309, 72, 23, 0, font);
		themeBox = Child("COMBOBOX", "", 2163219, 135, 304, 155, 122, 104, font);
		string[] array2 = new string[3] { "跟随系统", "白色", "暗色" };
		foreach (string value in array2)
		{
			Native.AddString(themeBox, 323, Zero, value);
		}
		settingsHint = Child("STATIC", "", 0, 19, 348, 396, 36, 0, font);
		Child("BUTTON", "恢复默认", 65547, 14, 383, 88, 28, 102, font);
		Child("BUTTON", "保存", 65547, 348, 383, 72, 28, 1, font);
		autoApplyBox = Child("BUTTON", "自动应用已记住的透明度", 65539, 179, 75, 229, 23, 117, font);
	}

	private static void SetFields(KeyMap map)
	{
		Send(autoApplyBox, 241, map.AutoApply ? 1 : 0);
		Send(masterBox, 241, map.Master ? 1 : 0);
		for (int i = 0; i < 7; i++)
		{
			Send(switches[i], 241, map.Enabled[i] ? 1 : 0);
			Send(modBoxes[i], 334, Array.IndexOf(modOptions, map.Mod[i]));
			if (i > 0)
			{
				Send(keyBoxes[i], 334, keyOptions.IndexOf(map.Key[i]));
			}
		}
		UpdateFields();
	}

	private static void UpdateFields()
	{
		bool flag = Send(masterBox, 240) == 1;
		for (int i = 0; i < 7; i++)
		{
			Native.EnableWindow(switches[i], flag);
			bool enable = flag && Send(switches[i], 240) == 1;
			Native.EnableWindow(modBoxes[i], enable);
			if (i > 0)
			{
				Native.EnableWindow(keyBoxes[i], enable);
			}
		}
		Native.SetWindowText(settingsHint, "");
	}

	private static void ApplySettings()
	{
		KeyMap keyMap = new KeyMap
		{
			Master = (Send(masterBox, 240) == 1)
		};
		for (int i = 0; i < 7; i++)
		{
			keyMap.Enabled[i] = Send(switches[i], 240) == 1;
			keyMap.Mod[i] = modOptions[Send(modBoxes[i], 327)];
			if (i > 0)
			{
				keyMap.Key[i] = keyOptions[Send(keyBoxes[i], 327)];
			}
		}
		keyMap.AutoApply = Send(autoApplyBox, 240) == 1;
		WindowTheme windowTheme = (WindowTheme)Send(themeBox, 327);
		if (windowTheme < WindowTheme.System || windowTheme > WindowTheme.Dark)
		{
			windowTheme = themeMode;
		}
		string text = keyMap.Conflict();
		if (text == null)
		{
			ReleaseKeys();
			text = RegisterKeys(keyMap);
			if (text == null && prefs != null)
			{
				prefs.SetKeys(keyMap);
				prefs.SetTheme(windowTheme);
				try
				{
					prefs.Save();
				}
				catch (IOException ex)
				{
					text = ex.Message;
				}
				catch (UnauthorizedAccessException ex2)
				{
					text = ex2.Message;
				}
				if (text != null)
				{
					prefs.SetKeys(activeKeys);
					prefs.SetTheme(themeMode);
				}
			}
			if (text == null)
			{
				activeKeys = keyMap;
				keyWarning = null;
				themeMode = windowTheme;
				UpdateTheme();
				CloseSettings();
				Display((prefs == null) ? "设置仅本次有效" : null);
				return;
			}
			ReleaseKeys();
			keyWarning = RegisterKeys(activeKeys);
			if (keyWarning != null && keyWarning != text)
			{
				text = text + " " + keyWarning;
			}
		}
		Native.SetWindowText(settingsHint, text);
	}

	private static void CloseSettings()
	{
		foreach (IntPtr settingsControl in settingsControls)
		{
			Native.ShowWindow(settingsControl, 0);
		}
		settingsOpen = false;
		foreach (IntPtr panelControl in panelControls)
		{
			Native.ShowWindow(panelControl, 5);
		}
		RepaintPanel();
		ResizePanel();
		DesktopNative.SetFocus(gear);
		if (keyWarning != null)
		{
			SetStatus(keyWarning);
		}
	}

	private static bool SettingsCommand(IntPtr w)
	{
		if (((w.ToInt64() >> 16) & 0xFFFF) != 0L)
		{
			return false;
		}
		switch ((int)(w.ToInt64() & 0xFFFF))
		{
		case 1:
			ApplySettings();
			break;
		case 2:
			CloseSettings();
			break;
		case 102:
			SetFields(new KeyMap());
			Send(themeBox, 334);
			break;
		case 101:
		case 110:
		case 111:
		case 112:
		case 113:
		case 114:
		case 115:
		case 116:
			UpdateFields();
			break;
		default:
			return false;
		}
		return true;
	}

	private static IntPtr AppIcon()
	{
		return DesktopNative.LoadIcon(module, (IntPtr)32512);
	}

	private static void ReleaseKeys()
	{
		if (hook != Zero)
		{
			DesktopNative.UnhookWindowsHookEx(hook);
			hook = Zero;
		}
		for (int i = 1; i < 7; i++)
		{
			if (registered[i])
			{
				DesktopNative.UnregisterHotKey(Zero, 1200 + i);
			}
			registered[i] = false;
		}
		wheelRemainder = 0;
		wheelTarget = Zero;
	}

	private static string RegisterKeys(KeyMap map)
	{
		List<string> list = new List<string>();
		if (map.Active(ActionId.Wheel))
		{
			hook = DesktopNative.SetWindowsHookEx(14, MouseCallback, module, 0u);
			if (hook == Zero)
			{
				list.Add(KeyMap.Labels[0]);
			}
		}
		for (int i = 1; i < 7; i++)
		{
			if (map.Active((ActionId)i))
			{
				registered[i] = DesktopNative.RegisterHotKey(Zero, 1200 + i, map.Mod[i] | 0x4000, map.Key[i]);
				if (!registered[i])
				{
					list.Add(KeyMap.Labels[i]);
				}
			}
		}
		if (list.Count != 0)
		{
			return string.Join("、", list) + "：快捷键不可用，请更换组合或关闭该项。";
		}
		return null;
	}

	private static void DispatchHotkey(IntPtr w, IntPtr l)
	{
		int num = w.ToInt32() - 1200;
		if (num > 0 && num < 7 && registered[num] && activeKeys.Active((ActionId)num))
		{
			uint num2 = (uint)l.ToInt64();
			if ((num2 & 0xF) == activeKeys.Mod[num] && num2 >> 16 == activeKeys.Key[num])
			{
				RunShortcut((ActionId)num);
			}
		}
	}

	private static void RunShortcut(ActionId id)
	{
		if (id == ActionId.Panel)
		{
			ShowPanel();
			return;
		}
		Target t = ActionTarget();
		if (!Alive(t))
		{
			return;
		}
		switch (id)
		{
		case ActionId.Toggle:
			Flip(t);
			break;
		case ActionId.Restore:
			RestoreTarget(t);
			break;
		case ActionId.Previous:
			ReturnPrevious(t);
			break;
		case ActionId.Increase:
		case ActionId.Decrease:
		{
			int num = Value(t);
			if (num >= 0)
			{
				int num2 = Math.Max(0, Math.Min(100, num + ((id == ActionId.Increase) ? 5 : (-5))));
				if (num2 != num && ApplyValue(t, num2, remember: true))
				{
					ShowPercent(t, num2);
				}
			}
			break;
		}
		}
	}

	[DllImport("comctl32")]
	private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr data);

	[DllImport("comctl32")]
	private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

	[DllImport("user32")]
	private static extern IntPtr SetCapture(IntPtr hwnd);

	[DllImport("user32")]
	private static extern bool ReleaseCapture();

	[DllImport("user32", EntryPoint = "SendMessageW")]
	private static extern IntPtr SliderRect(IntPtr hwnd, int msg, IntPtr unused, out Native.Rect rect);

	private static void InstallSlider()
	{
		if (!SetWindowSubclass(slider, SliderCallback, (UIntPtr)1uL, UIntPtr.Zero))
		{
			throw new InvalidOperationException("无法初始化滑条。");
		}
	}

	private static int ThumbCenter(int value)
	{
		Send(slider, 1029, 0, value);
		SliderRect(slider, 1049, Zero, out var rect);
		return (rect.left + rect.right) / 2;
	}

	private static int PositionValue(int x, int left, int right)
	{
		int num = right - left;
		if (num > 0)
		{
			return (Math.Max(0, Math.Min(num, x - left)) * 100 + num / 2) / num;
		}
		return 0;
	}

	private static void Scrub(int x)
	{
		if (Alive(dragTarget) && dragTarget == Current())
		{
			int num = PositionValue(x, trackLeft, trackRight);
			if (Value(dragTarget) != num)
			{
				ApplyValue(dragTarget, num, remember: true);
			}
		}
	}

	private static IntPtr SliderEvent(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
	{
		int x = (short)l.ToInt64();
		if (msg == 513 || msg == 515)
		{
			Target target = Current();
			int num = Value(target);
			if (num < 0)
			{
				return Zero;
			}
			DesktopNative.SetFocus(hwnd);
			trackLeft = ThumbCenter(0);
			trackRight = ThumbCenter(100);
			Send(slider, 1029, 1, num);
			if (trackRight <= trackLeft)
			{
				SliderRect(hwnd, 1050, Zero, out var rect);
				trackLeft = rect.left;
				trackRight = rect.right - 1;
			}
			dragTarget = target;
			dragStart = num;
			dragPrevious = target.previous;
			SetCapture(hwnd);
			Scrub(x);
			return Zero;
		}
		if (dragTarget != null)
		{
			switch (msg)
			{
			case 512u:
				Scrub(x);
				return Zero;
			case 514u:
				Scrub(x);
				dragTarget = null;
				ReleaseCapture();
				return Zero;
			case 31u:
			case 533u:
				dragTarget = null;
				break;
			}
		}
		return DefSubclassProc(hwnd, msg, w, l);
	}

	[DllImport("advapi32", CharSet = CharSet.Unicode)]
	private static extern int RegGetValue(IntPtr key, string path, string name, uint flags, IntPtr type, out uint value, ref uint size);

	[DllImport("dwmapi")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	[DllImport("uxtheme", CharSet = CharSet.Unicode)]
	private static extern int SetWindowTheme(IntPtr hwnd, string app, string classes);

	[DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
	private static extern IntPtr ComboText(IntPtr hwnd, int msg, IntPtr index, StringBuilder output);

	private static bool ReadSystemDark()
	{
		uint size = 4u;
		if (RegGetValue((IntPtr)(-2147483647), "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme", 16u, Zero, out var value, ref size) == 0)
		{
			return value == 0;
		}
		return false;
	}

	private static void ThemeControl(IntPtr h)
	{
		SetWindowTheme(h, dark ? "DarkMode_Explorer" : "Explorer", null);
	}

	private static void UpdateTheme()
	{
		bool flag = themeMode == WindowTheme.Dark || (themeMode == WindowTheme.System && ReadSystemDark());
		if (paintedTheme && flag == dark)
		{
			return;
		}
		dark = flag;
		paintedTheme = true;
		Art.Controls.Recolor();
		Art.Settings.Recolor();
		int value = (dark ? 1 : 0);
		int value2 = (int)Paper;
		int value3 = (int)Ink;
		if (DwmSetWindowAttribute(main, 20, ref value, 4) != 0)
		{
			DwmSetWindowAttribute(main, 19, ref value, 4);
		}
		DwmSetWindowAttribute(main, 35, ref value2, 4);
		DwmSetWindowAttribute(main, 36, ref value3, 4);
		if (list != Zero)
		{
			ThemeControl(list);
		}
		IntPtr[] array = modBoxes;
		foreach (IntPtr intPtr in array)
		{
			if (intPtr != Zero)
			{
				ThemeControl(intPtr);
			}
		}
		array = keyBoxes;
		foreach (IntPtr intPtr2 in array)
		{
			if (intPtr2 != Zero)
			{
				ThemeControl(intPtr2);
			}
		}
		if (themeBox != Zero)
		{
			ThemeControl(themeBox);
		}
		Native.RedrawWindow(main, Zero, Zero, 1157u);
		if (toast != Zero)
		{
			InvalidatePanel(toast, Zero, erase: false);
		}
	}

	private static bool IsComboId(int id)
	{
		switch (id)
		{
		default:
			if (id > 150)
			{
				return id < 157;
			}
			return false;
		case 104:
		case 130:
		case 131:
		case 132:
		case 133:
		case 134:
		case 135:
		case 136:
			return true;
		}
	}

	private static void DrawCombo(IntPtr data)
	{
		DesktopNative.DrawItem drawItem = Marshal.PtrToStructure<DesktopNative.DrawItem>(data);
		bool flag = (drawItem.state & 1) != 0;
		Solid(drawItem.dc, drawItem.rect, flag ? Selection : Surface);
		if (drawItem.index != uint.MaxValue)
		{
			IntPtr index = (IntPtr)(int)drawItem.index;
			int num = Send(drawItem.window, 329, (int)drawItem.index);
			if (num >= 0)
			{
				StringBuilder stringBuilder = new StringBuilder(num + 1);
				ComboText(drawItem.window, 328, index, stringBuilder);
				Native.Rect rect = drawItem.rect;
				rect.left += Px(5);
				Label(drawItem.dc, stringBuilder.ToString(), rect, font, ((drawItem.state & 4) != 0) ? Muted : Ink);
			}
		}
		if ((drawItem.state & 0x210) == 16)
		{
			DrawFocusRect(drawItem.dc, ref drawItem.rect);
		}
	}

	private static IntPtr DrawCheck(IntPtr data)
	{
		CustomDraw customDraw = Marshal.PtrToStructure<CustomDraw>(data);
		if (customDraw.header.code != -12 || customDraw.stage != 1)
		{
			return Zero;
		}
		IntPtr sender = customDraw.header.sender;
		bool flag = IsWindowEnabled(sender);
		bool flag2 = Send(sender, 240) == 1;
		Native.Rect rect = customDraw.bounds;
		Solid(customDraw.dc, rect, Surface);
		Native.Rect rect2 = Box(y: (rect.top + rect.bottom - Px(15)) / 2, x: rect.left + Px(1), w: Px(15), h: Px(15));
		RoundFill(customDraw.dc, rect2, flag ? Muted : Selection, 4);
		rect2.left++;
		rect2.right--;
		rect2.top++;
		rect2.bottom--;
		RoundFill(customDraw.dc, rect2, flag2 ? Ink : Surface, 4);
		if (flag2)
		{
			Label(customDraw.dc, "\ue73e", rect2, iconFont, Surface, 2085u);
		}
		StringBuilder stringBuilder = new StringBuilder(64);
		Native.GetWindowText(sender, stringBuilder, stringBuilder.Capacity);
		rect.left += Px(22);
		Label(customDraw.dc, stringBuilder.ToString(), rect, font, flag ? Ink : Muted);
		if ((customDraw.state & 0x10) != 0)
		{
			DrawFocusRect(customDraw.dc, ref rect);
		}
		return (IntPtr)4;
	}

	private static IntPtr PaintToast(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
	{
		switch (msg)
		{
		case 20u:
			return One;
		default:
			return DefSubclassProc(hwnd, msg, w, l);
		case 15u:
		{
			IntPtr dc = BeginPaint(hwnd, out var paint);
			try
			{
				GetClientRect(hwnd, out var r);
				Solid(dc, r, Surface);
				StringBuilder stringBuilder = new StringBuilder(16);
				Native.GetWindowText(hwnd, stringBuilder, stringBuilder.Capacity);
				Label(dc, stringBuilder.ToString(), r, heading, Ink, 2085u);
			}
			finally
			{
				EndPaint(hwnd, ref paint);
			}
			return Zero;
		}
		}
	}

	[DllImport("user32")]
	private static extern bool GetClientRect(IntPtr h, out Native.Rect r);

	[DllImport("shell32", CharSet = CharSet.Unicode)]
	private static extern bool Shell_NotifyIcon(uint operation, ref TrayData data);

	[DllImport("user32", CharSet = CharSet.Unicode)]
	private static extern uint RegisterWindowMessage(string name);

	[DllImport("user32")]
	private static extern IntPtr CreatePopupMenu();

	[DllImport("user32", CharSet = CharSet.Unicode)]
	private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string label);

	[DllImport("user32")]
	private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr owner, IntPtr rect);

	[DllImport("user32")]
	private static extern bool DestroyMenu(IntPtr menu);

	private static TrayData IconData()
	{
		return new TrayData
		{
			size = (uint)Marshal.SizeOf<TrayData>(),
			window = main,
			id = 1u
		};
	}

	private static bool EnsureTray()
	{
		if (trayReady || exiting)
		{
			return trayReady;
		}
		TrayData data = IconData();
		data.flags = 7u;
		data.icon = AppIcon();
		if (data.icon == Zero)
		{
			data.icon = DesktopNative.LoadIcon(Zero, (IntPtr)32512);
		}
		data.message = 32773u;
		data.tip = "窗口透明度 · 双击切换，右键打开菜单";
		trayReady = Shell_NotifyIcon(0u, ref data);
		return trayReady;
	}

	private static void TrayMenu()
	{
		if (!DesktopNative.GetCursorPos(out var pt))
		{
			return;
		}
		IntPtr intPtr = CreatePopupMenu();
		if (!(intPtr == Zero))
		{
			int num;
			try
			{
				AppendMenu(intPtr, 0u, (UIntPtr)1uL, "打开面板");
				AppendMenu(intPtr, 2048u, UIntPtr.Zero, null);
				AppendMenu(intPtr, 0u, (UIntPtr)2uL, "退出");
				DesktopNative.SetForegroundWindow(main);
				num = TrackPopupMenu(intPtr, 258u, pt.x, pt.y, 0, main, Zero);
				DesktopNative.PostMessage(main, 0u, Zero, Zero);
			}
			finally
			{
				DestroyMenu(intPtr);
			}
			if (num == 1)
			{
				ShowPanel();
			}
			if (num == 2)
			{
				ExitApplication();
			}
		}
	}

	private static void ExitApplication()
	{
		if (exiting)
		{
			return;
		}
		exiting = true;
		if (trayReady)
		{
			TrayData data = IconData();
			Shell_NotifyIcon(2u, ref data);
			trayReady = false;
		}
		foreach (IntPtr item in new List<IntPtr>(Blends.Keys))
		{
			RemoveBlend(item);
		}
		foreach (IntPtr item2 in new List<IntPtr>(Originals.Keys))
		{
			Restore(item2);
		}
		StopDesktop();
		Native.DestroyWindow(main);
	}

	private static bool TrayEvent(uint message, IntPtr w, IntPtr l)
	{
		if (message == taskbarCreated && taskbarCreated != 0 && !exiting)
		{
			trayReady = false;
			EnsureTray();
			return true;
		}
		if (message == 32773 && w == (IntPtr)1L && trayReady)
		{
			if (l == (IntPtr)515)
			{
				Flip(ActionTarget());
			}
			else if (l == (IntPtr)517 && IsWindowEnabled(main))
			{
				TrayMenu();
			}
			return true;
		}
		switch (message)
		{
		case 16u:
			ExitApplication();
			return true;
		case 5u:
			if (w == One)
			{
				if (EnsureTray())
				{
					Native.ShowWindow(main, 0);
					return true;
				}
				return false;
			}
			break;
		}
		if (message == 22 && w != Zero)
		{
			ExitApplication();
			return true;
		}
		return false;
	}
}
