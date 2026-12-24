using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class Preferences
{
	private readonly string file;

	private readonly Dictionary<string, int> saved = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, int> toggleValues = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> compatKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> peekKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	internal string PreferredKey { get; private set; }

	internal string PreferredTitle { get; private set; }

	internal bool SharedKey { get; private set; }

	internal bool HasProfiles => saved.Count != 0;

	internal int SavedCount => saved.Count;

	internal KeyMap Keys { get; private set; } = new KeyMap();

	internal WindowTheme Theme { get; private set; }

	internal bool Dirty { get; private set; }

	internal Preferences(string file)
	{
		this.file = file;
		if (!File.Exists(file))
		{
			return;
		}
		string[] array = File.ReadAllLines(file);
		foreach (string text in array)
		{
			if (text.StartsWith("keys\t") && int.TryParse(text.Substring(5), out var result) && result >= 0 && result <= 3)
			{
				Keys = KeyMap.FromLegacy(result);
			}
		}
		bool isV2Shortcuts = false;
		foreach (string text in array)
		{
			if (text == "version\t2")
			{
				isV2Shortcuts = true;
				break;
			}
		}
		for (int i = 0; i < array.Length; i++)
		{
			string[] parts = array[i].Split('\t');
			if (parts.Length == 2 && parts[0] == "autoApply")
			{
				Keys.AutoApply = parts[1] != "0";
			}
			else if (parts.Length == 2 && parts[0] == "closeToTray")
			{
				Keys.CloseToTray = parts[1] != "0";
			}
			else if (parts.Length == 2 && parts[0] == "startWithWindows")
			{
				Keys.StartWithWindows = parts[1] == "1";
			}
			else if (parts.Length == 2 && parts[0] == "smoothFade")
			{
				Keys.SmoothFade = parts[1] != "0";
			}
			else if (parts.Length == 2 && parts[0] == "compat")
			{
				try { string ck = Decode(parts[1]); if (ck.Length > 0) compatKeys.Add(ck); } catch (FormatException) { }
			}
			else if (parts.Length == 2 && parts[0] == "peek")
			{
				try { string pk = Decode(parts[1]); if (pk.Length > 0) peekKeys.Add(pk); } catch (FormatException) { }
			}
			else if (parts.Length == 2 && parts[0] == "targetForeground")
			{
				Keys.TargetForeground = parts[1] != "0";
			}
			else if (parts.Length == 2 && parts[0] == "minOpacity")
			{
				if (int.TryParse(parts[1], out var floor) && (floor == 0 || floor == 10 || floor == 15 || floor == 20))
				{
					Keys.MinOpacity = floor;
				}
			}
			else if (parts[0] == "target" && parts.Length == 4)
			{
				try
				{
					string k = Decode(parts[1]);
					string t = Decode(parts[2]);
					if (k.Length != 0)
					{
						PreferredKey = k;
						PreferredTitle = t;
						SharedKey = parts[3] == "1";
					}
				}
				catch (FormatException)
				{
				}
			}
			else if (parts[0] == "last" && parts.Length == 3)
			{
				if (int.TryParse(parts[2], out var v) && v >= 0 && v < 100)
				{
					try
					{
						toggleValues[Decode(parts[1])] = v;
					}
					catch (FormatException)
					{
					}
				}
			}
			else if (parts.Length == 2 && parts[0] == "appearance")
			{
				Theme = ((parts[1] == "dark") ? WindowTheme.Dark : ((parts[1] == "light") ? WindowTheme.Light : WindowTheme.System));
			}
			else if (parts[0] == "theme" || parts[0] == "version")
			{
				continue;
			}
			else if (parts.Length == 2 && parts[0] == "master")
			{
				Keys.Master = parts[1] != "0";
			}
			else if (parts.Length == 5 && parts[0] == "shortcut")
			{
				if (int.TryParse(parts[1], out var idx) && uint.TryParse(parts[3], out var mod) && mod != 0 && mod < 16 && uint.TryParse(parts[4], out var key))
				{
					int mappedIdx = idx;
					if (!isV2Shortcuts)
					{
						// Map v1 indices (0..3 unchanged, 6->7 Panel; skip old 4/5)
						if (idx == 6) mappedIdx = (int)ActionId.Panel;
						else if (idx > 3) continue;
					}
					if (mappedIdx >= 0 && mappedIdx < KeyMap.Count && ((mappedIdx == 0) ? (key == 0) : (KeyMap.KeyName(key) != null)))
					{
						Keys.Enabled[mappedIdx] = parts[2] != "0";
						Keys.Mod[mappedIdx] = mod;
						Keys.Key[mappedIdx] = key;
					}
				}
			}
			else if (parts.Length == 2 && int.TryParse(parts[1], out var savedVal) && parts[0] != "keys" && savedVal >= 0 && savedVal <= 100)
			{
				try
				{
					saved[Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]))] = savedVal;
				}
				catch (FormatException)
				{
				}
			}
		}
		if (PreferredKey != null || saved.Count != 1)
		{
			return;
		}
		foreach (string key in saved.Keys)
		{
			PreferredKey = key;
		}
	}

	private static string Encode(string value)
	{
		return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
	}

	private static string Decode(string value)
	{
		return Encoding.UTF8.GetString(Convert.FromBase64String(value));
	}

	internal void Select(string key, string title, bool shared)
	{
		if (PreferredKey != key || PreferredTitle != title || SharedKey != shared)
		{
			PreferredKey = key;
			PreferredTitle = title;
			SharedKey = shared;
			Dirty = true;
		}
	}

	internal int LastToggle(string key)
	{
		if (Lookup(key, out var p) && p < 99)
		{
			return p;
		}
		if (key == null || !toggleValues.TryGetValue(key, out p))
		{
			return 70;
		}
		return p;
	}

	internal bool Lookup(string key, out int p)
	{
		p = 0;
		if (key != null)
		{
			return saved.TryGetValue(key, out p);
		}
		return false;
	}

	internal void SetTheme(WindowTheme mode)
	{
		Theme = mode;
		Dirty = true;
	}

	internal void SetKeys(KeyMap map)
	{
		Keys = map;
		Dirty = true;
	}

	internal void ClearProfiles()
	{
		if (saved.Count > 0 || toggleValues.Count > 0 || compatKeys.Count > 0 || peekKeys.Count > 0)
		{
			saved.Clear();
			toggleValues.Clear();
			compatKeys.Clear();
			peekKeys.Clear();
			Dirty = true;
		}
	}

	internal bool IsCompat(string key) => key != null && compatKeys.Contains(key);

	internal void SetCompat(string key, bool enable)
	{
		if (key == null) return;
		bool changed = enable ? compatKeys.Add(key) : compatKeys.Remove(key);
		if (changed) Dirty = true;
	}

	internal bool IsPeek(string key) => key != null && peekKeys.Contains(key);

	internal void SetPeek(string key, bool enable)
	{
		if (key == null) return;
		bool changed = enable ? peekKeys.Add(key) : peekKeys.Remove(key);
		if (changed) Dirty = true;
	}

	internal void Set(string key, int? p)
	{
		if (key == null)
		{
			return;
		}
		if (p.HasValue)
		{
			if (p == 99 && (!toggleValues.TryGetValue(key, out var value) || value != 99))
			{
				toggleValues[key] = 99;
				Dirty = true;
			}
			if (Lookup(key, out value) && value == p.Value)
			{
				return;
			}
			if (p == 100 && Lookup(key, out value) && value < 99)
			{
				toggleValues[key] = value;
			}
			if (p < 99)
			{
				toggleValues.Remove(key);
			}
			saved[key] = p.Value;
		}
		else
		{
			toggleValues.Remove(key);
			if (!saved.Remove(key))
			{
				return;
			}
		}
		Dirty = true;
	}

	internal void Save()
	{
		if (!Dirty)
		{
			return;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(file));
		List<string> list = new List<string>
		{
			"version\t2",
			"master\t" + (Keys.Master ? "1" : "0"),
			"autoApply\t" + (Keys.AutoApply ? "1" : "0"),
			"closeToTray\t" + (Keys.CloseToTray ? "1" : "0"),
			"startWithWindows\t" + (Keys.StartWithWindows ? "1" : "0"),
			"smoothFade\t" + (Keys.SmoothFade ? "1" : "0"),
			"targetForeground\t" + (Keys.TargetForeground ? "1" : "0"),
			"minOpacity\t" + Keys.MinOpacity,
			"appearance\t" + (Theme == WindowTheme.Dark ? "dark" : (Theme == WindowTheme.Light ? "light" : "system"))
		};
		for (int i = 0; i < KeyMap.Count; i++)
		{
			list.Add(string.Join("\t", new object[5]
			{
				"shortcut",
				i,
				Keys.Enabled[i] ? 1 : 0,
				Keys.Mod[i],
				Keys.Key[i]
			}));
		}
		if (PreferredKey != null)
		{
			list.Add(string.Join("\t", new string[4]
			{
				"target",
				Encode(PreferredKey),
				Encode(PreferredTitle),
				SharedKey ? "1" : "0"
			}));
		}
		foreach (KeyValuePair<string, int> toggleValue in toggleValues)
		{
			list.Add("last\t" + Encode(toggleValue.Key) + "\t" + toggleValue.Value);
		}
		foreach (string ck in compatKeys)
		{
			list.Add("compat\t" + Encode(ck));
		}
		foreach (string pk in peekKeys)
		{
			list.Add("peek\t" + Encode(pk));
		}
		foreach (KeyValuePair<string, int> item in saved)
		{
			list.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Key)) + "\t" + item.Value);
		}
		string tmp = file + ".tmp";
		File.WriteAllLines(tmp, list);
		if (File.Exists(file))
		{
			File.Replace(tmp, file, null);
		}
		else
		{
			File.Move(tmp, file);
		}
		Dirty = false;
	}
}
