using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Path = System.IO.Path;
using BepInEx;
using BepInEx.Bootstrap;
using Newtonsoft.Json.Linq;
using R2API;
using UnityEngine;
using System.Security.Permissions;
using System.Text.RegularExpressions;
using RiskOfOptions;
using RiskOfOptions.Options;
using RiskOfOptions.OptionConfigs;
using static ZedlishAndExtras.PluginConfig;

using BepInEx.Configuration;
using HarmonyLib;

[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
[assembly: HG.Reflection.SearchableAttribute.OptInAttribute]

namespace ZedlishAndExtras;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
[BepInDependency(QualityPluginGUID, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.rune580.riskofoptions", BepInDependency.DependencyFlags.SoftDependency)]
public class AudioReplacement : BaseUnityPlugin
{
	public const string PluginGUID = "com." + PluginAuthor + "." + PluginName;
	public const string PluginAuthor = "Ehseezed";
	public const string PluginName = "Zedlish_Lang_Replacement";
	public const string PluginVersion = "0.0.8";
	
	private const string QualityPluginGUID = "com.Gorakh.ItemQualities";

	private const string LanguageFileName = "Zedlish.language";
	private const string BaseLanguageFileName = "Zedlish_Base.language";
	private const string QualityLanguageFileName = "Zedlish_Quality.language";
	
	private const string MusicDirectoryName = "ZedlishMusic";
	private const string InitBankName = "Zedlish_Init";
	private const string SoundBankName = "Zedlish_SoundBank";
	
	private const string GildedCoastMusicSystemEventName = "Play_Zedlish_Music_System";
	private const string GildedCoastDirectEventName = "Play_Zedlish_GildedCoast_Direct";
	private const string GildedCoastTrackName = "Zedlish_GildedCoast";
	private const uint MusicSystemStateGroupId = 792781730;
	private const uint GameplayMusicStateId = 89505537;
	
	private const string HauntedVendingMachineName = "HauntedVendingMachine";
	private const string HauntedVendingMachineSoundEventName = "Play_soda";
	
	private const string JadeElephantSoundEventName = "Play_JadeElephant";
	private const string JadeElephantTrackName = "Play_item_use_gainArmor";
	
	

	private static readonly MusicScenePlaylist[] MusicPlaylists = {};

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
	private uint _gildedCoastPlayingId;
	private bool _gildedCoastPostAttempted;
	private RoR2.ItemIndex _gummyCloneIdentifierItemIndex = RoR2.ItemIndex.None;
	private bool _gummyCloneIdentifierItemIndexResolved;
	private readonly ConditionalWeakTable<RoR2.CharacterBody, BodyItemState> _bodyItemStates = new();

	public AudioReplacement()
	{
		InitConfig();
	}
	
	public void Awake()
	{
		On.RoR2.Util.PlaySound_string_GameObject += Util_PlaySound;
		On.RoR2.CharacterBody.OnInventoryChanged += CharacterBody_OnInventoryChanged;
		RoR2.Run.onRunStartGlobal += Run_onRunStartGlobal;
		On.RoR2.PurchaseInteraction.OnInteractionBegin += PurchaseInteraction_OnInteractionBegin;
		ApplyLanguageOverrides();
		RegisterGildedCoastMusic();
		On.RoR2.MusicController.UpdateState += MusicController_UpdateState;
	}

	public void OnDestroy()
	{
		On.RoR2.Util.PlaySound_string_GameObject -= Util_PlaySound;
		On.RoR2.CharacterBody.OnInventoryChanged -= CharacterBody_OnInventoryChanged;
		RoR2.Run.onRunStartGlobal -= Run_onRunStartGlobal;
		On.RoR2.PurchaseInteraction.OnInteractionBegin -= PurchaseInteraction_OnInteractionBegin;
		On.RoR2.MusicController.UpdateState -= MusicController_UpdateState;
		StopGildedCoastMusic();
		_bodyItemStates.Clear();
	}

	private void PurchaseInteraction_OnInteractionBegin(On.RoR2.PurchaseInteraction.orig_OnInteractionBegin orig, RoR2.PurchaseInteraction self, RoR2.Interactor activator)
	{
		orig(self, activator);

		if (!self)
			return;

		if (!activator)
			return;

		if (IsHauntedVendingMachine(self.transform))
		{
			var playingId = AkSoundEngine.PostEvent(HauntedVendingMachineSoundEventName, self.gameObject);
			if (playingId == 0)
			{
				Logger.LogError($"Could not post {HauntedVendingMachineSoundEventName} for the haunted vending machine.");
				return;
				
			}
			
			Logger.LogInfo($"Played {HauntedVendingMachineSoundEventName} for the haunted vending machine.");
			return;
		}
	}

	private static bool IsHauntedVendingMachine(Transform target)
	{
		for (var current = target; current; current = current.parent)
		{
			if (current.name.IndexOf(HauntedVendingMachineName, StringComparison.OrdinalIgnoreCase) >= 0 || current.name.IndexOf("VendingMachine", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}

		return false;
	}

	private void CharacterBody_OnInventoryChanged(On.RoR2.CharacterBody.orig_OnInventoryChanged orig, RoR2.CharacterBody self)
	{
		orig(self);

		if (!self)
		{
			return;
		}

		if (!_gummyCloneIdentifierItemIndexResolved)
		{
			_gummyCloneIdentifierItemIndex = RoR2.ItemCatalog.FindItemIndex("gummycloneidentifier");
			_gummyCloneIdentifierItemIndexResolved = true;
			if (_gummyCloneIdentifierItemIndex == RoR2.ItemIndex.None)
			{
				return;
			}
		}

		var hasItem = self.inventory && self.inventory.GetItemCountEffective(_gummyCloneIdentifierItemIndex) > 0;
		var state = _bodyItemStates.GetValue(self, _ => new BodyItemState());
		if (hasItem && !state.HasItem)
		{
			var playingId = AkSoundEngine.PostEvent("Play_GummyCloneIdentifier", self.gameObject);
			if (playingId == 0)
			{
				Logger.LogError($"Could not post Play_GummyCloneIdentifier for a body granted gummycloneidentifier.");
			}
			else
			{
				Logger.LogInfo($"Played Play_GummyCloneIdentifier for a body granted gummycloneidentifier.");
			}
		}

		state.HasItem = hasItem;
	}

	private sealed class BodyItemState
	{
		public bool HasItem;
	}

	private void MusicController_UpdateState(On.RoR2.MusicController.orig_UpdateState orig, RoR2.MusicController self)
	{
		orig(self);

		if (self && self.currentTrack is SoundAPI.Music.CustomMusicTrackDef track &&
		    track.cachedName == GildedCoastTrackName)
		{
			if (_gildedCoastPlayingId != 0 || _gildedCoastPostAttempted)
			{
				return;
			}

			_gildedCoastPostAttempted = true;
			_gildedCoastPlayingId = AkSoundEngine.PostEvent(GildedCoastDirectEventName, self.gameObject);
			if (_gildedCoastPlayingId == 0)
			{
				Logger.LogError(
					$"Could not post {GildedCoastDirectEventName} for the active {GildedCoastTrackName} track.");
				return;
			}

			Logger.LogInfo($"Started {GildedCoastTrackName} using {GildedCoastDirectEventName}.");
			return;
		}

		StopGildedCoastMusic();
		_gildedCoastPostAttempted = false;
	}

	private void StopGildedCoastMusic()
	{
		if (_gildedCoastPlayingId == 0)
		{
			return;
		}

		AkSoundEngine.StopPlayingID(_gildedCoastPlayingId);
		_gildedCoastPlayingId = 0;
	}

	private void RegisterGildedCoastMusic()
	{
		MusicPlaylists.AddItem(new MusicScenePlaylist
		{
			SceneName = "goldshores",
			VanillaWeight = GildedCoastChance.Value,
			Tracks = new[]
			{
				new MusicTrackOption
				{
					TrackName = GildedCoastTrackName,
					Weight = EmeraldLakesideChance.Value,
					StateGroupId = 366627692,
					StateId = 937740440
				}
			}
		});
		
		var sceneTracks = new Dictionary<RoR2.SceneDef, IEnumerable<SoundAPI.Music.MainAndBossTracks>>();
		var banksFolderPath = Path.Combine(Path.GetDirectoryName(Info.Location), MusicDirectoryName);
		var initBankPath = Path.Combine(banksFolderPath, $"{InitBankName}.bnk");
		var soundBankPath = Path.Combine(banksFolderPath, $"{SoundBankName}.bnk");
		if (!File.Exists(initBankPath) || !File.Exists(soundBankPath))
		{
			Logger.LogError(
				$"Custom music banks were not found. Expected '{initBankPath}' and '{soundBankPath}'.");
			return;
		}

		foreach (var playlist in MusicPlaylists)
		{
			if (playlist.VanillaWeight < 0)
			{
				Logger.LogError($"Music playlist for {playlist.SceneName} has a negative vanilla weight.");
				continue;
			}

			var sceneDef = Resources.Load<RoR2.SceneDef>($"SceneDefs/{playlist.SceneName}");
			if (!sceneDef)
			{
				Logger.LogError($"Could not load SceneDefs/{playlist.SceneName}; its custom music was not registered.");
				continue;
			}

			var choices = new List<SoundAPI.Music.MainAndBossTracks>();
			for (var i = 0; i < playlist.VanillaWeight; i++)
			{
				choices.Add(new SoundAPI.Music.MainAndBossTracks(null, null));
			}

			foreach (var trackOption in playlist.Tracks)
			{
				if (trackOption.Weight <= 0)
				{
					Logger.LogError($"Music track {trackOption.TrackName} has a non-positive weight and was skipped.");
					continue;
				}

				var track = ScriptableObject.CreateInstance<SoundAPI.Music.CustomMusicTrackDef>();
				track.cachedName = trackOption.TrackName;
				track.SoundBankName = SoundBankName;
				track.CustomStates = new List<SoundAPI.Music.CustomMusicTrackDef.CustomState>
				{
					new() { GroupId = trackOption.StateGroupId, StateId = trackOption.StateId },
					new() { GroupId = MusicSystemStateGroupId, StateId = GameplayMusicStateId }
				};

				var weightedChoice = trackOption.IsBossTrack
					? new SoundAPI.Music.MainAndBossTracks(null, track)
					: new SoundAPI.Music.MainAndBossTracks(track, null);
				for (var i = 0; i < trackOption.Weight; i++)
				{
					choices.Add(weightedChoice);
				}
			}

			if (choices.Count == 0)
			{
				Logger.LogError($"Music playlist for {playlist.SceneName} has no selectable tracks.");
				continue;
			}

			sceneTracks[sceneDef] = choices;
		}

		if (sceneTracks.Count == 0)
		{
			Logger.LogError("No valid custom music playlists were configured.");
			return;
		}

		var musicData = new SoundAPI.Music.CustomMusicData
		{
			BepInPlugin = Info.Metadata,
			BanksFolderPath = banksFolderPath,
			InitBankName = InitBankName,
			PlayMusicSystemEventName = GildedCoastMusicSystemEventName,
			SoundBankName = SoundBankName,
			SceneDefToTracks = sceneTracks
		};

		if (!SoundAPI.Music.Add(musicData))
		{
			Logger.LogError("R2API Sound rejected the Gilded Coast custom music registration.");
			return;
		}

		Logger.LogInfo(
			$"Registered custom music for {sceneTracks.Count} scene(s) using banks at '{banksFolderPath}'.");
	}

	private sealed class MusicScenePlaylist
	{
		public string SceneName;
		public int VanillaWeight;
		public MusicTrackOption[] Tracks;
	}

	private sealed class MusicTrackOption
	{
		public string TrackName;
		public int Weight;
		public uint StateGroupId;
		public uint StateId;
		public bool IsBossTrack { get; set; }
	}

	private void Run_onRunStartGlobal(RoR2.Run run)
	{
		ApplyLanguageOverrides();
	}

	private void ApplyLanguageOverrides()
	{
		var pluginDirectory = Path.GetDirectoryName(Info.Location);
		GenerateLanguageFile(Path.Combine(pluginDirectory, BaseLanguageFileName), Path.Combine(pluginDirectory, LanguageFileName));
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

				entry.Value = ReplaceSpecialPlaceholders(entry.Value.Value<string>(), replacements);
			}

			File.WriteAllText(outputLanguagePath, language.ToString());
			LoadLanguageOverrides(outputLanguagePath, replacements);
		}
		catch (Exception exception)
		{
			Logger.LogError($"Failed to generate {LanguageFileName} from {BaseLanguageFileName}: {exception}");
		}
	}

	private static string ReplaceSpecialPlaceholders(string value, Dictionary<int, string> replacements)
	{
		return SpecialPlaceholder.Replace(value, match => { var index = int.Parse(match.Groups["index"].Value);
			if (!replacements.TryGetValue(index, out var replacement))
			{
				throw new InvalidDataException($"No replacement group is configured for {{SPECIAL{index}}}.");
			}

			return replacement;
		});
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

	private void LoadLanguageOverrides(string languagePath, Dictionary<int, string> replacements)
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

			if (Chainloader.PluginInfos.ContainsKey(QualityPluginGUID))
			{
				LoadQualityLanguageOverrides(languageOverrides, Path.Combine(Path.GetDirectoryName(languagePath), QualityLanguageFileName), replacements);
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

	private void LoadQualityLanguageOverrides(
		Dictionary<string, string> languageOverrides,
		string languagePath,
		Dictionary<int, string> replacements)
	{
		if (!File.Exists(languagePath))
		{
			return;
		}

		try
		{
			var strings = JObject.Parse(File.ReadAllText(languagePath))["strings"] as JObject;
			if (strings == null)
			{
				Logger.LogError($"{QualityLanguageFileName} must contain a 'strings' object.");
				return;
			}

			foreach (var entry in strings.Properties())
			{
				if (entry.Value.Type != JTokenType.String)
				{
					Logger.LogWarning($"Skipping non-string language token {entry.Name} in {QualityLanguageFileName}.");
					continue;
				}

				languageOverrides[entry.Name] = ReplaceSpecialPlaceholders(entry.Value.Value<string>(), replacements);
			}
		}
		catch (Exception exception)
		{
			Logger.LogError($"Failed to load {QualityLanguageFileName}: {exception}");
		}
	}

	private static uint Util_PlaySound(On.RoR2.Util.orig_PlaySound_string_GameObject orig, string soundString, GameObject gameObject)
	{
		int randomValue = UnityEngine.Random.Range(0, 100);

		if (gameObject)
		{
			switch (soundString)
			{
				case JadeElephantTrackName:
				{
					if (randomValue < JadeElephantChance.Value)
					{
						return orig(JadeElephantSoundEventName, gameObject);
					}
					break;
				}
			}
		}
		return orig(soundString, gameObject);
	}

	private void InitConfig()
	{
		GildedCoastChance = Config.Bind<int>(
			"Gilded Coast Music",
			"Vanilla Weight",
			9,
			"The weight of the vanilla Gilded Coast music track in the random selection.  If everything is set to 0, this track will be used."
		);
		EmeraldLakesideChance = Config.Bind<int>(
			"Gilded Coast Music",
			"Emerald Lakeside Weight",
			1,
			"The weight of Emerald Lakeside music track in the random selection."
		);
		
		JadeElephantChance = Config.Bind<int>(
			"Jade Elephant",
			"Replacement Chance",
			50,
			"The chance in 100 that the Jade Elephant will play a small segment of Emerald Lakeside Off Vocal music when used"
		);

		if (Chainloader.PluginInfos.ContainsKey("com.rune580.riskofoptions"))
		{
			AddConfigOptions();
		}
	}
	
	[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
	private static void AddConfigOptions()
	{
		ModSettingsManager.AddOption(new IntFieldOption(GildedCoastChance));
		ModSettingsManager.AddOption(new IntFieldOption(EmeraldLakesideChance));
		ModSettingsManager.AddOption(new IntSliderOption(JadeElephantChance, new IntSliderConfig() { min = 0, max = 100 }));
	}
}

public class PluginConfig
{
	public static ConfigEntry<int> 
		GildedCoastChance,
		EmeraldLakesideChance,
		JadeElephantChance;

}