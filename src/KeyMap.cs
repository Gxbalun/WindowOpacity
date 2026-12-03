using System.Collections.Generic;

internal sealed class KeyMap
{
	internal const int Count = 7;

	internal static readonly string[] Labels = new string[7] { "滚轮调节", "透明 / 100%", "增加 5%", "降低 5%", "恢复此窗口", "回到上次", "打开面板" };

	internal bool Master = true;

	internal readonly bool[] Enabled = new bool[7] { true, true, true, true, true, true, true };

	internal readonly uint[] Mod = new uint[7] { 3u, 3u, 3u, 3u, 3u, 3u, 3u };

	internal readonly uint[] Key = new uint[7] { 0u, 119u, 38u, 40u, 120u, 121u, 80u };

	public bool AutoApply = true;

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
		for (int i = 0; i < 7; i++)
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
		for (int i = 1; i < 7; i++)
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
		if (key >= 112 && key <= 122)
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
			_ => null,
		};
	}
}
