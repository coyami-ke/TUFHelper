using System.Linq;
using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace TUFHelper.Multiplayer
{
    // Follow the current scene's font and language fallbacks. No older font
    // atlas or prefab bundle is substituted into the latest UI.
    internal static class TufFontTheme
    {
        private static TMP_FontAsset font;
        private static AssetBundle glyphBundle;
        private static TMP_FontAsset sameTypefaceGlyphs;
        internal static TMP_FontAsset Font { get { Initialize(); return font; } }
        internal static void Initialize()
        {
            if (font != null || Main.assets == null) return;
            var front = FrontPageScript.instance;
            var play = front?.frontPageObject?.GetComponentsInChildren<FrontPageButton>(true)
                .FirstOrDefault(b => b.showableCanvas == front.playCanvasObject);
            font = play?.text?.font;
            font ??= Main.assets.LoadAllAssets<TMP_FontAsset>().FirstOrDefault(f => f != null && f.name == "Gmarket Sans TTF Medium SDF");
            font ??= Main.assets.LoadAllAssets<TMP_FontAsset>().FirstOrDefault(f => f != null);
            EnsureNativeGlyphs();
        }
        private static void EnsureNativeGlyphs()
        {
            if (font == null || sameTypefaceGlyphs != null || Main.ModEntry == null) return;
            try
            {
                var platform = Application.platform == RuntimePlatform.WindowsPlayer ? "win" : Application.platform == RuntimePlatform.OSXPlayer ? "mac" : "linux";
                var path = Path.Combine(Main.ModEntry.Path, platform, "tuf_native_glyphs.bundle");
                if (!File.Exists(path)) { Main.Logger?.Error("[Font] Same-typeface Hangul glyph bundle is missing: " + path); return; }
                glyphBundle ??= AssetBundle.LoadFromFile(path);
                var source = glyphBundle?.LoadAllAssets<UnityEngine.Font>().FirstOrDefault();
                if (source == null) return;
                var glyphs = TMP_FontAsset.CreateFontAsset(source, Mathf.RoundToInt(font.faceInfo.pointSize), 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                if (glyphs == null || glyphs.faceInfo.familyName != font.faceInfo.familyName)
                    throw new InvalidOperationException("Glyph data must belong to the existing menu typeface.");
                // Keep the original SDF/material and every existing glyph. Only
                // missing glyphs resolve through another atlas of the same font.
                var face = glyphs.faceInfo; face.scale = font.faceInfo.scale; glyphs.faceInfo = face;
                glyphs.name = font.name + " / missing native glyphs"; sameTypefaceGlyphs = glyphs;
                font.fallbackFontAssetTable ??= new(); font.fallbackFontAssetTable.Insert(0, glyphs);
                if (font.sourceFontFile == null) font.atlasPopulationMode = AtlasPopulationMode.Static;
                glyphs.TryAddCharacters("크레딧 준비 완료 로그아웃 난이도 범위 게임 진행중", out _);
                Main.Logger?.Log("[Font] Added missing glyphs from the same typeface: " + glyphs.faceInfo.familyName);
            }
            catch (Exception ex) { Main.Logger?.Error("[Font] Native glyph repair failed: " + ex.Message); }
        }
        internal static void ApplyTo(GameObject root)
        {
            if (root == null) return; Initialize();
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                if (text.font == null && font != null) text.font = font;
        }
        internal static void Shutdown() { font = null; MultiplayerUI.ReleaseTheme(); }
    }
}
