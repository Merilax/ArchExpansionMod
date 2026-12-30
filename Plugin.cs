using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ArchEmperorLib;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization.Settings;

namespace ArchExpansionMod;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInProcess("BREAK ARTS III.exe")]
[BepInDependency("ArchEmperorLib", BepInDependency.DependencyFlags.HardDependency)]

public class Plugin : BasePlugin
{
	internal static new ManualLogSource Log;
	public static ConfigEntry<ModSettingsManager.ToggleEnum> debugMode;
	public static CycleConfigEntry<ModSettingsManager.ToggleEnum> confDebugMode;
	public static string BUNDLE_ROOT;
	public static string CUSTOM_MACHINE_PATH;
	public static JsonSerializerOptions jsonIndentedOptions;
	public static JsonSerializerOptions jsonInlineOptions;
	public static UniverseLib.AssetBundle assets;
	public static bool isDisabled = false;
	public override void Load()
	{
		Log = BepInEx.Logging.Logger.CreateLogSource("ExpansionMod");

		BUNDLE_ROOT = Path.Combine(Paths.PluginPath, "ArchExpansionMod");
		CUSTOM_MACHINE_PATH = Path.Combine(Application.persistentDataPath, "ArchExpansionData", "Machine");

		string assetBundlePath = Path.Combine(Paths.PluginPath, "ArchExpansionMod", "archexpansion_assets");
		try
		{
			assets = UniverseLib.AssetBundle.LoadFromFile(assetBundlePath);
		}
		catch (System.Exception ex)
		{
			Log.LogError("Failed to load essential mod assets! Aborting loading.");
			Log.LogError(ex);
			return;
		}

		debugMode = Config.Bind("Debug", "logVerbose", ModSettingsManager.ToggleEnum.off, "Log additional events for debugging purposes.");

		var harmony = Harmony.CreateAndPatchAll(typeof(Main));
		harmony.PatchAll(typeof(MainMenu));
		harmony.PatchAll(typeof(ModModuleLoader));
		harmony.PatchAll(typeof(ModMachineBuild));
		harmony.PatchAll(typeof(ModMachineDesigner));
		harmony.PatchAll(typeof(ModMachineDesignerUI));
		harmony.PatchAll(typeof(OnlineHelper));

		jsonIndentedOptions = new JsonSerializerOptions() { WriteIndented = true, IncludeFields = true };
		jsonIndentedOptions.Converters.Add(new ColorConverter());
		jsonIndentedOptions.Converters.Add(new MaterialDataConverter());
		jsonInlineOptions = new JsonSerializerOptions() { WriteIndented = false, IncludeFields = true };
		jsonInlineOptions.Converters.Add(new ColorConverter());
		jsonInlineOptions.Converters.Add(new MaterialDataConverter());

		List<RPCComms.RPCDefinition> RPCs = [new() { command = "SetCustomData", callable = OnlineHelper.RPC_SetCustomData }];
		ModRecord record = new()
		{
			Id = MyPluginInfo.PLUGIN_GUID,
			Name = MyPluginInfo.PLUGIN_NAME,
			Version = MyPluginInfo.PLUGIN_VERSION,
			Scope = RequirementScope.Everyone,
			Strictness = VersionStrictness.Exact,
			PluginLoader = SetLoadMod,
			BundleRetriever = static () => ModBundleParser.loadedModRecords,
			BundleFolder = Path.Combine(Paths.PluginPath, "ArchExpansionMod"),
			RPCDefinitions = RPCs,
		};
		ModRegistry.Register(record);

		IL2CPPChainloader.AddUnityComponent<ModModuleLoader>();

		ModBundleParser.ParseModBundles();
		ModuleRegistrator.PopulateModuleList();
		ModuleRegistrator.PopulateThumbnails();
	}

	public static bool UnloadMod()
	{
		try
		{
			isDisabled = true;
			// GameObject.FindFirstObjectByType<MachineDesignerMain>().CloseDesigner();
			ModMachineDesignerUI.UnloadUI();

			ModuleRegistrator.ClearModulelist();
			ModuleRegistrator.ClearLocalization();
			ModModuleLoader.thumbnails.Clear();

			foreach (var loc in ModAssetHandler.allLocators)
				Addressables.RemoveResourceLocator(loc);

			ModBundleParser.UnloadMod();
			ModMachineBuild.LoadDefaultMachine();

			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.Unloaded);
			return true;
		}
		catch (System.Exception ex)
		{
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.Error);
			LogError(ex);
		}
		return false;
	}
	public static bool LoadMod()
	{
		try
		{
			ModBundleParser.ParseModBundles();
			ModuleRegistrator.PopulateModuleList();
			ModuleRegistrator.PopulateThumbnails();
			var designerUI = GameObject.FindFirstObjectByType<MachineDesignerUI>();
			ModMachineDesignerUI.MachineDesignerUI_Start(designerUI);

			isDisabled = false;
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.OK);
			return true;
		}
		catch (System.Exception ex)
		{
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.Error);
			LogError(ex);
		}
		return false;
	}
	public static bool ReloadMod()
	{
		try
		{
			UnloadMod();
			LoadMod();
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.OK);
			return true;
		}
		catch (System.Exception ex)
		{
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.Error);
			LogError(ex);
		}
		return false;
	}
	public static bool SetLoadMod(bool load)
	{
		try
		{
			if (load) return LoadMod();
			else return UnloadMod();
		}
		catch (System.Exception ex)
		{
			ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.Error);
			LogError(ex);
		}
		return false;
	}

	public static void LogInfo(object data) => Log.LogInfo(data);
	public static void LogWarning(object data) => Log.LogWarning(data);
	public static void LogError(object data) => Log.LogError(data);
	public static void LogDebug(object data) { if (debugMode.Value == ModSettingsManager.ToggleEnum.on) Log.LogInfo(data); }


}

public class Main
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(Scene_GameInit), nameof(Scene_GameInit.Start))]
	public static void GameInitStart_Pre()
	{
		ModAssetHandler.AcquireVanillaAssets();
	}
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Scene_GameInit), nameof(Scene_GameInit.Start))]
	public static void GameInitStart_Post()
	{
		ModuleRegistrator.PopulateLocalization();
		LocalizationSettings.add_SelectedLocaleChanged((Il2CppSystem.Action<UnityEngine.Localization.Locale>)((locale) => ModuleRegistrator.PopulateLocalization()));


	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LeaderBoardsManager), nameof(LeaderBoardsManager.AddScore))]
	public static void LeaderBoardsManager_AddScore(ref bool __runOriginal, ref Il2CppSystem.Threading.Tasks.Task<bool> __result)
	{
		if (Plugin.isDisabled) return;
		__runOriginal = false;
		__result = new(true); // Dumb but works
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(DataManager), nameof(DataManager.GetUnlockStatus))]
	public static void GetUnlockStatus(ref string key, ref bool __runOriginal, ref DataManager.UnlockStatus __result)
	{
		if (Plugin.isDisabled) return;
		if (ModBundleParser.IsValidPrefix(key))
		{
			__runOriginal = false;
			__result = DataManager.UnlockStatus.unlocked;
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(Pooler), nameof(Pooler.InstantiateModuleSync))]
	public static void InstantiateModuleSync(ref string name, ref GameObject __result)
	{
		if (Plugin.isDisabled) return;
		Plugin.LogDebug("InstantiateModuleSync: " + name);
		if (ModBundleParser.IsValidPrefix(name))
		{
			ModModuleLoader.SetupModule(__result, name);
		}
		else if (name.Length == 0) // Untested
		{
			if (AllPlayerData.ins.TryGetMyPlayer(out var data))
			{
				data.Relay.buildMachine.StopAllCoroutines();
				ModMachineBuild.LoadDefaultMachine();
			}
		}
	}

	// [HarmonyPrefix]
	// [HarmonyPatch(typeof(MachineDesignerUI), nameof(MachineDesignerUI.Install_ShowModuleInfo))]
	public static void Install_ShowModuleInfo(int sumbNum, int dataNum)
	{
		if (Plugin.isDisabled) return;
		Plugin.LogDebug($"Install_ShowModuleInfo: {sumbNum} / {dataNum}");
	}
	// [HarmonyPrefix]
	// [HarmonyPatch(typeof(MyUtility), nameof(MyUtility.GetModuleInfo))]
	public static void GetModuleInfo(ref ModuleDataDef data, ref bool IsSmall)
	{
		if (Plugin.isDisabled) return;
		Plugin.LogDebug($"GetModuleInfo: {data._Name} / {IsSmall}");
	}


	[HarmonyPrefix]
	[HarmonyPatch(typeof(ModuleAnimator), nameof(ModuleAnimator.UpdateFloatingJoint))]
	public static void ModuleAnimator_UpdateFloatingJoint(ModuleAnimator __instance, ref bool __runOriginal)
	{
		if (Plugin.isDisabled) return;
		if (__instance._Type == ModuleAnimator.AnimType.FloatJoint)
		{
			ModuleData moduleData = __instance.transform.GetComponent<ModuleData>();
			if (moduleData != null && moduleData._FileName != "Module/Joint_24")
			{
				__runOriginal = false;
				__instance.FJ_part?.localPosition = __instance.FJ_currentPos;
				__instance.FJ_vfx?.gameObject?.active = !(__instance.CurrentVal <= 10 && __instance.CurrentVal != 10);
			}
		}
	}
}

public class MainMenu
{
	private static bool once = false;
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Scene_MainMenu), nameof(Scene_MainMenu.Start))]
	public static void InitializeMain(ref Scene_MainMenu __instance)
	{
		if (once) return; once = true;

		Localization.AddTranslation(MyPluginInfo.PLUGIN_GUID, new() { { Localization.Locales.DEFAULT, Locale.englishDict } });

		ModManager.SetCredits(MyPluginInfo.PLUGIN_GUID, MakeCredits());

		Plugin.confDebugMode = new(ArchEmperorLib.MyPluginInfo.PLUGIN_GUID, Plugin.debugMode, ModSettingsManager.ConfigEnums.toggleEnums);

		SettingBlock settingBlock = new();
		settingBlock.AddSetting(Locale.Items.DEBUG_MODE, Plugin.confDebugMode);
		ModManager.SetSettings(MyPluginInfo.PLUGIN_GUID, settingBlock);

		ModManager.OnModSettignsApply += static (guid) => { if (MyPluginInfo.PLUGIN_GUID == guid) Plugin.confDebugMode.Confirm(); };
		ModManager.OnModSettignsCancel += static (guid) => { if (MyPluginInfo.PLUGIN_GUID == guid) Plugin.confDebugMode.Cancel(); };
		ModManager.OnModSettignsRefresh += static (guid) => { if (MyPluginInfo.PLUGIN_GUID == guid) Plugin.confDebugMode.Cancel(); };

		ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.OK);
	}
	private static CreditBlock MakeCredits()
	{
		CreditBlock creditData = new();
		if (Plugin.assets)
			creditData.AddLogo(Plugin.assets.LoadAsset<Sprite>("ExpansionModLogo"));
		creditData.AddText(CreditBlock.FONT_SIZE.TITLE, "ARCHITECT'S EXPANSION MOD");
		creditData.AddSeparator();
		creditData.AddText(CreditBlock.FONT_SIZE.ROLE, "DEVELOPER");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "Merilax");
		return creditData;
	}
}

public class Locale()
{
	public static class Items
	{
		public const string DEBUG_MODE = "DEBUG_MODE";
	}
	public readonly static Dictionary<string, string> englishDict = new()
	{ {Items.DEBUG_MODE, "Debug mode"} };
}