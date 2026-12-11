using System;
using System.Collections.Generic;
using UnityEngine;
using VikingLib.UI;

namespace VikingHomage.UI
{
    /// <summary>
    /// Lazily loads and caches embedded Blót Wheel PNGs from the mod assembly.
    /// </summary>
    public static class WheelSpriteAtlas
    {
        private static readonly Dictionary<string, Sprite?> Cache = new(StringComparer.OrdinalIgnoreCase);

        public static Sprite? Load(string fileName)
        {
            if (Cache.TryGetValue(fileName, out Sprite? cached))
            {
                return cached;
            }

            Sprite? sprite = LoadEmbeddedSprite($".assets.wheel.{fileName}");
            Cache[fileName] = sprite;
            return sprite;
        }

        public static Sprite? LoadSpellIcon(string spellId)
        {
            string key = $"spells/{spellId}.png";
            if (Cache.TryGetValue(key, out Sprite? cached))
            {
                return cached;
            }

            Sprite? sprite = LoadEmbeddedSprite($".assets.spells.{spellId}.png");
            Cache[key] = sprite;
            return sprite;
        }

        private static Sprite? LoadEmbeddedSprite(string suffix)
        {
            Sprite? sprite = AssetLoader.LoadEmbeddedSprite(
                typeof(WheelSpriteAtlas).Assembly,
                suffix,
                filterMode: FilterMode.Trilinear,
                mipChain: true,
                anisoLevel: 4);

            if (sprite == null)
            {
                VikingHomagePlugin.Log.LogWarning($"[WheelSpriteAtlas] Embedded resource not found: {suffix}");
            }

            return sprite;
        }
    }
}
