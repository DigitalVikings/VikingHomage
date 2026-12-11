using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using VikingHomage.Configuration;

namespace VikingHomage.Core
{
    /// <summary>
    /// Loads, parses, and network-syncs the DivineOfferings.yml whitelist.
    /// </summary>
    public static class OfferingDatabase
    {
        public sealed class OfferingEntry
        {
            public string PrefabName { get; }
            public float BaseValue { get; set; }
            public Dictionary<DeityId, float> Affinities { get; } = new();

            public OfferingEntry(string prefabName, float baseValue)
            {
                PrefabName = prefabName;
                BaseValue = baseValue;
            }
        }

        private static readonly Dictionary<string, OfferingEntry> Entries = new(StringComparer.OrdinalIgnoreCase);
        private static string _rawYaml = string.Empty;
        private static CustomRPC? _syncRpc;

        public static int Count => Entries.Count;

        public static void Initialize(string pluginDirectory)
        {
            string ymlPath = Path.Combine(pluginDirectory, "DivineOfferings.yml");
            if (File.Exists(ymlPath))
            {
                _rawYaml = File.ReadAllText(ymlPath);
            }
            else
            {
                _rawYaml = LoadEmbeddedDefaultYaml() ?? DefaultYaml;
                try
                {
                    File.WriteAllText(ymlPath, _rawYaml);
                }
                catch (Exception ex)
                {
                    VikingHomagePlugin.Log.LogWarning($"[OfferingDatabase] Could not write default DivineOfferings.yml: {ex.Message}");
                }
            }

            ParseYaml(_rawYaml);

            _syncRpc ??= NetworkManager.Instance.AddRPC("VikingHomage_SyncOfferings", OnServerReceiveOfferings, OnClientReceiveOfferings);
            SynchronizationManager.OnConfigurationSynchronized += OnConfigSynchronized;
        }

        public static void Shutdown()
        {
            SynchronizationManager.OnConfigurationSynchronized -= OnConfigSynchronized;
        }

        private static string? LoadEmbeddedDefaultYaml()
        {
            var asm = typeof(OfferingDatabase).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith(".DivineOfferings.yml", StringComparison.OrdinalIgnoreCase))
                {
                    using Stream? stream = asm.GetManifestResourceStream(name);
                    if (stream == null) return null;
                    using var reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
            }
            return null;
        }

        public static bool IsWhitelisted(string? prefabName)
        {
            return !string.IsNullOrEmpty(prefabName) && Entries.ContainsKey(prefabName!);
        }

        public static bool IsRejectedByDeity(string? prefabName, DeityId deity)
        {
            if (string.IsNullOrEmpty(prefabName) || !Entries.TryGetValue(prefabName!, out OfferingEntry? entry))
            {
                return false;
            }

            return entry.Affinities.TryGetValue(deity, out float mult) && mult <= 0f;
        }

        public static bool TryEvaluateOffering(string? prefabName, DeityId deity, out float baseValue, out float multiplier)
        {
            baseValue = 0f;
            multiplier = 1f;
            if (string.IsNullOrEmpty(prefabName) || !Entries.TryGetValue(prefabName!, out OfferingEntry? entry))
            {
                return false;
            }

            baseValue = entry.BaseValue;
            multiplier = entry.Affinities.TryGetValue(deity, out float mult) ? mult : 1f;
            if (multiplier <= 0f)
            {
                multiplier = 0f;
                return false;
            }

            return baseValue > 0f;
        }

        public static IEnumerable<string> GetAllPrefabNames() => Entries.Keys;

        private static void OnConfigSynchronized(object sender, ConfigurationSynchronizationEventArgs e)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || _syncRpc == null) return;
            var pkg = new ZPackage();
            pkg.Write(_rawYaml);
            _syncRpc.SendPackage(ZRoutedRpc.Everybody, pkg);
        }

        private static IEnumerator OnServerReceiveOfferings(long sender, ZPackage package)
        {
            yield break;
        }

        private static IEnumerator OnClientReceiveOfferings(long sender, ZPackage package)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer()) yield break;
            if (package == null || package.Size() <= 0) yield break;

            string syncedYaml = package.ReadString();
            if (!string.IsNullOrWhiteSpace(syncedYaml))
            {
                _rawYaml = syncedYaml;
                ParseYaml(_rawYaml);
                if (ModConfig.EnableDebugLogging.Value)
                {
                    VikingHomagePlugin.Log.LogInfo($"[OfferingDatabase] Synced {Entries.Count} offerings from server.");
                }
            }
            yield break;
        }

        private static void ParseYaml(string yamlText)
        {
            Entries.Clear();
            OfferingEntry? currentEntry = null;
            bool inAffinities = false;

            using var reader = new StringReader(yamlText);
            string? rawLine;
            while ((rawLine = reader.ReadLine()) != null)
            {
                int commentIdx = rawLine.IndexOf('#');
                string line = commentIdx >= 0 ? rawLine.Substring(0, commentIdx) : rawLine;
                if (string.IsNullOrWhiteSpace(line)) continue;

                int indent = 0;
                while (indent < line.Length && line[indent] == ' ') indent++;
                string trimmed = line.Trim();

                if (indent == 0 && trimmed.EndsWith(":", StringComparison.Ordinal))
                {
                    string prefabName = trimmed.Substring(0, trimmed.Length - 1).Trim();
                    if (!string.IsNullOrEmpty(prefabName))
                    {
                        currentEntry = new OfferingEntry(prefabName, 0f);
                        Entries[prefabName] = currentEntry;
                        inAffinities = false;
                    }
                    continue;
                }

                if (currentEntry == null) continue;

                int colonIdx = trimmed.IndexOf(':');
                if (colonIdx <= 0) continue;

                string key = trimmed.Substring(0, colonIdx).Trim();
                string val = trimmed.Substring(colonIdx + 1).Trim();

                if (indent <= 2)
                {
                    if (string.Equals(key, "baseValue", StringComparison.OrdinalIgnoreCase))
                    {
                        inAffinities = false;
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float bv))
                        {
                            currentEntry.BaseValue = bv;
                        }
                    }
                    else if (string.Equals(key, "affinities", StringComparison.OrdinalIgnoreCase))
                    {
                        inAffinities = true;
                    }
                }
                else if (inAffinities && DeityDefinition.TryParse(key, out DeityId deity))
                {
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float mult))
                    {
                        currentEntry.Affinities[deity] = mult;
                    }
                }
            }
        }

        private const string DefaultYaml = @"TrophyDeer:
  baseValue: 12
  affinities:
    Odin: 1.5
    Freya: 1.25
    Heimdall: 1.1
Feathers:
  baseValue: 4
  affinities:
    Odin: 1.6
    Freya: 1.2
Flint:
  baseValue: 4
  affinities:
    Thor: 1.3
    Tyr: 1.25
Stone:
  baseValue: 2
  affinities:
    Thor: 1.2
    Heimdall: 1.2
Carrot:
  baseValue: 5
  affinities:
    Freya: 1.6
Honey:
  baseValue: 8
  affinities:
    Freya: 1.75
    Odin: 1.25
";
    }
}
