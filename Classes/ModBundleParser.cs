using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ArchEmperorLib;
using BepInEx;

namespace ArchExpansionMod;

public class ModBundleParser
{
	public class ModDefinition
	{
		public string bundleName = "";
		public string bundleVersion = "";
		public int moduleCount = 0;
		public List<string> armors = [];
		public List<string> coolers = [];
		public List<string> generators = [];
		public List<string> radars = [];
		public List<string> thrusters = [];
		public List<string> physics = [];
		public List<string> specials = [];
		public List<string> weapons = [];
		public List<string> joints = [];
		public List<string> ornaments = [];
		public List<string> framesTop = [];
		public List<string> framesBottom = [];
		public List<TranslationTable> translationTables = [];
	}

	public static List<ModDefinition> pendingLoadModDefs = [];
	public static List<ModDefinition> loadedModDefs = [];
	public static List<BundleRecord> loadedModRecords = [];
	public static List<string> registeredPrefixes = [];

	private static bool parsedOnce = false;
	public static List<string> allManifestPaths = [];
	public static Dictionary<string, string> bundleRootPaths = [];

	public static void ParseModBundles()
	{
		if (parsedOnce) return;

		string contentRoot = Path.Combine(Paths.PluginPath, Plugin.BUNDLE_ROOT);
		if (!Directory.Exists(contentRoot)) Directory.CreateDirectory(contentRoot);
		GatherManifests(contentRoot);

		foreach (var manifestPath in allManifestPaths)
		{
			Plugin.LogInfo("Loading mod bundle: " + manifestPath);

			if (!File.Exists(manifestPath))
			{
				Plugin.Log.LogError("Could not find a manifest.json file in path: " + manifestPath);
				continue;
			}

			var dirPath = Path.GetDirectoryName(manifestPath);

			try
			{
				string jsonStr = File.ReadAllText(manifestPath);

				ModDefinition modDef = JsonSerializer.Deserialize<ModDefinition>(jsonStr, new JsonSerializerOptions() { IncludeFields = true }); // WriteIndented = true

				if (modDef.bundleName == null || modDef.bundleName.Length <= 0)
				{
					Plugin.Log.LogError("Manifest error: bundleName is empty.");
					continue;
				}

				if (!File.Exists(Path.Combine(dirPath, modDef.bundleName)))
				{
					Plugin.Log.LogError("Could not find mod bundle file at: " + Path.Combine(dirPath, modDef.bundleName));
					continue;
				}

				pendingLoadModDefs.Add(modDef);
				bundleRootPaths.Add(modDef.bundleName, dirPath);
				loadedModRecords.Add(new(modDef.bundleName, modDef.bundleVersion));
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogError("Unexpected error while loading mod bundle: " + dirPath);
				Plugin.Log.LogError(ex);
				continue;
			}
		}
		Plugin.LogInfo($"Detected and loaded {pendingLoadModDefs.Count} module bundles.");

		ModAssetHandler.PrepareAssets();

		ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.OK);
	}

	public static void UnloadMod()
	{
		pendingLoadModDefs.Clear();
		loadedModDefs.Clear();
		loadedModRecords.Clear();
		registeredPrefixes.Clear();
		allManifestPaths.Clear();
		bundleRootPaths.Clear();
		ModAssetHandler.moduleDefLists.Clear();
		ModModuleLoader.thumbnails.Clear();
		ModModuleLoader.partIsFrame.Clear();
	}

	private static bool GatherManifests(string searchPath)
	{
		if (parsedOnce) return false;
		if (!Directory.Exists(searchPath)) return false;

		if (File.Exists(Path.Join(searchPath, "manifest.json")))
			if (Directory.GetFiles(searchPath).Length >= 2)
				allManifestPaths.Add(Path.Join(searchPath, "manifest.json"));
			else
				Plugin.LogWarning($"There were not enough files found at bundle path: {searchPath}");

		foreach (var folder in Directory.GetDirectories(searchPath))
			if (GatherManifests(folder) == false)
				return false;

		return true;
	}

	public static bool IsValidPrefix(string key)
	{
		bool flag = false;
		registeredPrefixes.ForEach(prefix => { if (key.Contains(prefix)) flag = true; });
		return flag;
	}
}

public class TranslationTable
{
	public string ID;
	public bool isFrame;
	public string English;
	public string Japanese;
	public string SimplifiedChinese;
	public string TraditionalChinese;
}