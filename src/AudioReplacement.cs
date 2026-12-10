using System;
using System.IO;
using Path = System.IO.Path;
using BepInEx;
using Newtonsoft.Json.Linq;
using R2API;
using UnityEngine;
using System.Security.Permissions;

[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
[assembly: HG.Reflection.SearchableAttribute.OptInAttribute]

namespace NoAmboentNoise;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
public class AudioReplacement : BaseUnityPlugin
{
	public const string PluginGUID = "com." + PluginAuthor + "." + PluginName;
	public const string PluginAuthor = "Ehseezed";
	public const string PluginName = "Zedlish_Lang_Replacement";
	public const string PluginVersion = "0.0.3";

	private const string JadeElephantGameEvent = "Play_item_use_gainArmor";
	private const string JadeElephantReplacementEvent = "Play_JadeElephant";
	private const string LanguageFileName = "Zedlish.language";

	public void Awake()
	{
		On.RoR2.Util.PlaySound_string_GameObject += Util_PlaySound;

		var pluginDirectory = Path.GetDirectoryName(Info.Location);
		LoadLanguageOverrides(Path.Combine(pluginDirectory, LanguageFileName));
	}
	private void LoadLanguageOverrides(string languagePath)
	{
		if (!File.Exists(languagePath))
		{
			Logger.LogError($"{LanguageFileName} was not found next to the plugin DLL; Zedlish overrides were not loaded.");
			return;
		}

		try
		{
			var strings = JObject.Parse(File.ReadAllText(languagePath))["strings"] as JObject;
			if (strings == null)
			{
				Logger.LogError($"{LanguageFileName} must contain a 'strings' object.");
				return;
			}

			foreach (var entry in strings.Properties())
			{
				if (entry.Value.Type != JTokenType.String)
				{
					Logger.LogWarning($"Skipping non-string language token {entry.Name} in {LanguageFileName}.");
					continue;
				}

				LanguageAPI.Add(entry.Name, "en", entry.Value.Value<string>());
			}
		}
		catch (Exception exception)
		{
			Logger.LogError($"Failed to load {LanguageFileName}: {exception}");
		}
	}

	private static uint Util_PlaySound(
		On.RoR2.Util.orig_PlaySound_string_GameObject orig,
		string soundString,
		GameObject gameObject)
	{
		if (soundString == JadeElephantGameEvent && gameObject)
		{
			return orig(JadeElephantReplacementEvent, gameObject);
		}

		return orig(soundString, gameObject);
	}
}
