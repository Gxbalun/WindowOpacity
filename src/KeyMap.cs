using System.Collections.Generic;

internal sealed class KeyMap
{
	internal const int Count = 8;

	internal static readonly string[] Labels = new string[8]
	{
		"滚轮调节",
		"透明 / 100%",
		"增加 5%",
		"降低 5%",
		"置顶 / 取消置顶",
		"鼠标穿透切换",
		"全部恢复 100%",
		"打开面板"
	};

	internal bool Master = true;

	internal bool TargetForeground = true;

	internal readonly bool[] Enabled = new bool[8] { true, true, true, true, true, true, false, true };

	// Mod flags: 1=Alt, 2=Ctrl, 4=Shift, 8=Win; 3 = Ctrl+Alt
	internal readonly uint[] Mod = new uint[8] { 3u, 3u, 3u, 3u, 3u, 3u, 3u, 3u };

	// VK codes: Wheel=0, F8=119, Up=38, Down=40, T=84, X=88, R=82, P=80
	internal readonly uint[] Key = new uint[8] { 0u, 119u, 38u, 40u, 84u, 88u, 82u, 80u };

	public bool AutoApply = true;

	public bool CloseToTray = true;

	public bool StartWithWindows = false;

	public bool SmoothFade = true;

	public int MinOpacity = 15;

	internal KeyMap Clone()
	{
		KeyMap copy = new KeyMap
		{
			Master = Master,
			TargetForeground = TargetForeground,
			AutoApply = AutoApply,
			CloseToTray = CloseToTray,
			StartWithWindows = StartWithWindows,
			SmoothFade = SmoothFade,
			MinOpacity = MinOpacity
		};
		for (int i = 0; i < Count; i++)
		{
			copy.Enabled[i] = Enabled[i];
			copy.Mod[i] = Mod[i];
			copy.Key[i] = Key[i];
		}
		return copy;
	}

	internal bool Active(ActionId id)
	{
		if (Master)
		{
			return Enabled[(int)id];
		}
		return false;
	}

	internal static KeyMap FromLegacy(int binding)
	{
		KeyMap keyMap = new KeyMap();
		if (binding == 3)
		{
			keyMap.Master = false;
		}
		uint num = binding switch
		{
			2 => 5u,
			1 => 6u,
			_ => 3u,
		};
		for (int i = 0; i < Count; i++)
		{
			keyMap.Mod[i] = num;
		}
		return keyMap;
	}

	internal string Conflict()
	{
		if (!Master)
		{
			return null;
		}
		for (int i = 1; i < Count; i++)
		{
			for (int j = 1; j < i; j++)
			{
				if (Enabled[i] && Enabled[j] && Mod[i] == Mod[j] && Key[i] == Key[j])
				{
					return "“" + Labels[i] + "”和“" + Labels[j] + "”使用了相同的快捷键。";
				}
			}
		}
		return null;
	}

	internal string DisplayCombo(int index)
	{
		string mod = ModifierName(Mod[index]);
		if (index == 0)
		{
			return mod + " + 滚轮";
		}
		string key = KeyName(Key[index]) ?? "?";
		return string.IsNullOrEmpty(mod) ? key : (mod + " + " + key);
	}

	internal static string ModifierName(uint mod)
	{
		List<string> list = new List<string>();
		if ((mod & 2) != 0)
		{
			list.Add("Ctrl");
		}
		if ((mod & 1) != 0)
		{
			list.Add("Alt");
		}
		if ((mod & 4) != 0)
		{
			list.Add("Shift");
		}
		if ((mod & 8) != 0)
		{
			list.Add("Win");
		}
		return string.Join(" + ", list);
	}

	internal static string KeyName(uint key)
	{
		if ((key >= 65 && key <= 90) || (key >= 48 && key <= 57))
		{
			return ((char)key).ToString();
		}
		if (key >= 112 && key <= 123)
		{
			return "F" + (key - 111);
		}
		return key switch
		{
			37u => "←",
			38u => "↑",
			39u => "→",
			40u => "↓",
			33u => "Page Up",
			34u => "Page Down",
			35u => "End",
			36u => "Home",
			32u => "Space",
			187u => "+",
			189u => "-",
			_ => null,
		};
	}
}
