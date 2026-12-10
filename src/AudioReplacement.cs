using System;
using System.Collections.Generic;
using System.IO;
using Path = System.IO.Path;
using BepInEx;
using Newtonsoft.Json.Linq;
using R2API;
using UnityEngine;
using System.Security.Permissions;
using System.Text.RegularExpressions;

[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
[assembly: HG.Reflection.SearchableAttribute.OptInAttribute]

namespace ZedlishAndExtras;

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
	private const string BaseLanguageFileName = "Zedlish_Base.language";

	private static readonly Regex SpecialPlaceholder = new(@"\{SPECIAL(?<index>\d+)\}", RegexOptions.Compiled);
	private static readonly System.Random ReplacementRandom = new();
	private static readonly Dictionary<int, Queue<int>> ReplacementChoiceQueues = new();
	private static readonly Dictionary<int, string[]>[] SpecialReplacementGroups =
	{
		new Dictionary<int, string[]>
		{
			[0] = new[]
			{
				"",
				" (Strawberry Flavor)",
				" (Blueberry Flavor)",
				" (Orange Flavor)",
				" (Grape Flavor)",
				" (Lemon Flavor)",
				" (Watermelon Flavor)",
				" (Cherry Flavor)",
				" (Pineapple Flavor)",
				" (Mango Flavor)",
				" (Peach Flavor)",
				" (Raspberry Flavor)",
				" (Coconut Flavor)",
				" (Vanilla Flavor)",
				" (Chocolate Flavor)",
				" (Mint Flavor)",
				" (Cinnamon Flavor)",
				" (Caramel Flavor)",
				" (Coffee Flavor)",
				" (Tea Flavor)",
				" (Ginger Flavor)",
				" (Honey Flavor)"
			},
			[1] = new[]
			{
				"Does nothing.",
				"Still smells like strawberry. Still does nothing.",
				"Still smells like blueberry. Still does nothing.",
				"Still smells like orange. Still does nothing.",
				"Still smells like grape. Still does nothing.",
				"Still smells like lemon. Still does nothing.",
				"Still smells like watermelon. Still does nothing.",
				"Still smells like cherry. Still does nothing.",
				"Still smells like pineapple. Still does nothing.",
				"Still smells like mango. Still does nothing.",
				"Still smells like peach. Still does nothing.",
				"Still smells like raspberry. Still does nothing.",
				"Still smells like coconut. Still does nothing.",
				"Still smells like vanilla. Still does nothing.",
				"Still smells like chocolate. Still does nothing.",
				"Still smells like mint. Still does nothing.",
				"Still smells like cinnamon. Still does nothing.",
				"Still smells like caramel. Still does nothing.",
				"Still smells like coffee. Still does nothing.",
				"Still smells like tea. Still does nothing.",
				"Still smells like ginger. Still does nothing.",
				"Still smells like honey. Still does nothing."
			}
		}
	};

	private LanguageAPI.LanguageOverlay _languageOverlay;

	public void Awake()
	{
		On.RoR2.Util.PlaySound_string_GameObject += Util_PlaySound;
		RoR2.Run.onRunStartGlobal += Run_onRunStartGlobal;
	}

	private void Run_onRunStartGlobal(RoR2.Run run)
	{
		var pluginDirectory = Path.GetDirectoryName(Info.Location);
		GenerateLanguageFile(
			Path.Combine(pluginDirectory, BaseLanguageFileName),
			Path.Combine(pluginDirectory, LanguageFileName));
	}

	private void GenerateLanguageFile(string baseLanguagePath, string outputLanguagePath)
	{
		if (!File.Exists(baseLanguagePath))
		{
			Logger.LogError($"{BaseLanguageFileName} was not found next to the plugin DLL; Zedlish overrides were not generated.");
			return;
		}
		try
		{
			var language = JObject.Parse(File.ReadAllText(baseLanguagePath));
			var strings = language["strings"] as JObject;
			if (strings == null)
			{
				Logger.LogError($"{BaseLanguageFileName} must contain a 'strings' object.");
				return;
			}

			var replacements = new Dictionary<int, string>();
			for (int groupIndex = 0; groupIndex < SpecialReplacementGroups.Length; groupIndex++)
			{
				var group = SpecialReplacementGroups[groupIndex];
				if (group.Count == 0)
				{
					throw new InvalidDataException("Special replacement groups cannot be empty.");
				}

				int choiceCount = -1;
				foreach (var entry in group)
				{
					if (choiceCount == -1)
					{
						choiceCount = entry.Value.Length;
					}
					else if (entry.Value.Length != choiceCount)
					{
						throw new InvalidDataException(
							"Linked special replacement entries must have the same number of choices.");
					}

					if (replacements.ContainsKey(entry.Key))
					{
						throw new InvalidDataException(
							$"SPECIAL{entry.Key} appears in more than one replacement group.");
					}
				}

				if (choiceCount == 0)
				{
					throw new InvalidDataException("Special replacement groups must contain at least one choice.");
				}

				int choiceIndex = GetNextReplacementChoice(groupIndex, choiceCount);
				foreach (var entry in group)
				{
					replacements.Add(entry.Key, entry.Value[choiceIndex]);
				}
			}

			foreach (var entry in strings.Properties())
			{
				if (entry.Value.Type != JTokenType.String)
				{
					Logger.LogWarning($"Skipping non-string language token {entry.Name} in {BaseLanguageFileName}.");
					continue;
				}

				entry.Value = SpecialPlaceholder.Replace(
					entry.Value.Value<string>(),
					match =>
					{
						var index = int.Parse(match.Groups["index"].Value);
						if (!replacements.TryGetValue(index, out var replacement))
						{
							throw new InvalidDataException($"No replacement group is configured for {{SPECIAL{index}}}.");
						}

						return replacement;
					});
			}

			File.WriteAllText(outputLanguagePath, language.ToString());
			LoadLanguageOverrides(outputLanguagePath);
		}
		catch (Exception exception)
		{
			Logger.LogError($"Failed to generate {LanguageFileName} from {BaseLanguageFileName}: {exception}");
		}
	}

	private static int GetNextReplacementChoice(int groupIndex, int choiceCount)
	{
		if (!ReplacementChoiceQueues.TryGetValue(groupIndex, out var choices) || choices.Count == 0)
		{
			var shuffledChoices = new int[choiceCount];
			for (int i = 0; i < shuffledChoices.Length; i++)
			{
				shuffledChoices[i] = i;
			}

			for (int i = shuffledChoices.Length - 1; i > 0; i--)
			{
				int swapIndex = ReplacementRandom.Next(i + 1);
				(shuffledChoices[i], shuffledChoices[swapIndex]) = (shuffledChoices[swapIndex], shuffledChoices[i]);
			}

			choices = new Queue<int>(shuffledChoices);
			ReplacementChoiceQueues[groupIndex] = choices;
		}

		return choices.Dequeue();
	}

	private void LoadLanguageOverrides(string languagePath)
	{
		try
		{
			var strings = JObject.Parse(File.ReadAllText(languagePath))["strings"] as JObject;
			if (strings == null)
			{
				Logger.LogError($"{LanguageFileName} must contain a 'strings' object.");
				return;
			}

			var languageOverrides = new Dictionary<string, string>();
			foreach (var entry in strings.Properties())
			{
				if (entry.Value.Type != JTokenType.String)
				{
					Logger.LogWarning($"Skipping non-string language token {entry.Name} in {LanguageFileName}.");
					continue;
				}

				languageOverrides[entry.Name] = entry.Value.Value<string>();
			}

			var newOverlay = LanguageAPI.AddOverlay(languageOverrides, "en");
			_languageOverlay?.Remove();
			_languageOverlay = newOverlay;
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
