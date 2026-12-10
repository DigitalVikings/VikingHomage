using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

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

            Sprite? sprite = LoadEmbeddedSprite(typeof(WheelSpriteAtlas).Assembly, $".assets.wheel.{fileName}");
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

            Sprite? sprite = LoadEmbeddedSprite(typeof(WheelSpriteAtlas).Assembly, $".assets.spells.{spellId}.png");
            Cache[key] = sprite;
            return sprite;
        }

        private static Sprite? LoadEmbeddedSprite(Assembly assembly, string suffix)
        {
            string? resourceName = null;
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    resourceName = name;
                    break;
                }
            }

            if (resourceName == null)
            {
                Plugin.Log.LogWarning($"[WheelSpriteAtlas] Embedded resource not found: {suffix}");
                return null;
            }

            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null) return null;

            byte[] data = new byte[stream.Length];
            int read = 0;
            while (read < data.Length)
            {
                int n = stream.Read(data, read, data.Length - read);
                if (n <= 0) break;
                read += n;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (!tex.LoadImage(data))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }

            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
