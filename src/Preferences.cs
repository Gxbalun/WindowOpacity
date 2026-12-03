using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class Preferences
{
	private readonly string file;

	private readonly Dictionary<string, int> saved = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, int> toggleValues = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	internal string PreferredKey { get; private set; }

	internal string PreferredTitle { get; private set; }

	internal bool SharedKey { get; private set; }

	internal bool HasProfiles => saved.Count != 0;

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
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (text.StartsWith("keys\t") && int.TryParse(text.Substring(5), out var result) && result >= 0 && result <= 3)
			{
				Keys = KeyMap.FromLegacy(result);
			}
		}
		array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			string[] array3 = array2[i].Split(new char[1] { '\t' });
			if (array3.Length == 2 && array3[0] == "autoApply")
			{
				Keys.AutoApply = array3[1] != "0";
			}
			else if (array3[0] == "target" && array3.Length == 4)
			{
				try
				{
					string text2 = Decode(array3[1]);
					string preferredTitle = Decode(array3[2]);
					if (text2.Length != 0)
					{
						PreferredKey = text2;
						PreferredTitle = preferredTitle;
						SharedKey = array3[3] == "1";
					}
				}
				catch (FormatException)
				{
				}
			}
			else if (array3[0] == "last" && array3.Length == 3)
			{
				if (int.TryParse(array3[2], out var result2) && result2 >= 0 && result2 < 100)
				{
					try
					{
						toggleValues[Decode(array3[1])] = result2;
					}
					catch (FormatException)
					{
					}
				}
			}
			else if (array3.Length == 2 && array3[0] == "appearance")
			{
				Theme = ((array3[1] == "dark") ? WindowTheme.Dark : ((array3[1] == "light") ? WindowTheme.Light : WindowTheme.System));
			}
			else
			{
				if (array3[0] == "theme")
				{
					continue;
				}
				int result6;
				if (array3.Length == 2 && array3[0] == "master")
				{
					Keys.Master = array3[1] != "0";
				}
				else if (array3.Length == 5 && array3[0] == "shortcut")
				{
					if (int.TryParse(array3[1], out var result3) && result3 >= 0 && result3 < 7 && uint.TryParse(array3[3], out var result4) && result4 != 0 && result4 < 16 && uint.TryParse(array3[4], out var result5) && ((result3 == 0) ? (result5 == 0) : (KeyMap.KeyName(result5) != null)))
					{
						Keys.Enabled[result3] = array3[2] != "0";
						Keys.Mod[result3] = result4;
						Keys.Key[result3] = result5;
					}
				}
				else if (array3.Length == 2 && int.TryParse(array3[1], out result6) && !(array3[0] == "keys") && result6 >= 0 && result6 <= 100)
				{
					try
					{
						saved[Encoding.UTF8.GetString(Convert.FromBase64String(array3[0]))] = result6;
					}
					catch (FormatException)
					{
					}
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
		if (!(PreferredKey == key) || !(PreferredTitle == title) || SharedKey != shared)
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
		List<string> list = new List<string> { "master\t" + (int)(Keys.Master ? 1 : 0) };
		list.Add((!Keys.AutoApply) ? "autoApply\t0" : "autoApply\t1");
		List<string> list2 = list;
		string text;
		if (Theme == WindowTheme.Dark)
		{
			text = "dark";
		}
		else
		{
			text = ((Theme == WindowTheme.Light) ? "light" : "system");
		}
		list2.Add("appearance\t" + text);
		for (int i = 0; i < 7; i++)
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
		foreach (KeyValuePair<string, int> item in saved)
		{
			list.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Key)) + "\t" + item.Value);
		}
		string text2 = file + ".tmp";
		File.WriteAllLines(text2, list);
		if (File.Exists(file))
		{
			File.Replace(text2, file, null);
		}
		else
		{
			File.Move(text2, file);
		}
		Dirty = false;
	}
}
