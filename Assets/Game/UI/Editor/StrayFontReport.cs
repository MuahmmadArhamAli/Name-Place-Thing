using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 B: lists every text that is not drawn with the game's fonts. Checks the open scenes (inactive objects
    /// too), every prefab under Assets/Game and TextMesh Pro's default font. In Play mode it also checks the letters
    /// actually drawn, so a character that falls back to another font (such as LiberationSans) is caught, and texts
    /// created by code are included. Button labels must use the heading font.
    /// </summary>
    public static class StrayFontReport
    {
        private const string GAME_FOLDER = "Assets/Game";
        private const string HEADING_FONT = "HollyBerryPop SDF";
        private static readonly HashSet<string> GAME_FONTS = new()
        {
            HEADING_FONT, "Nunito-SemiBold SDF", "Nunito-Bold SDF", "Nunito-ExtraBold SDF"
        };

        [MenuItem("Tools/NamePlaceThing/List Stray Fonts")]
        public static void LogStrayFonts()
        {
            var problems = Collect();
            if (problems.Count == 0)
            {
                Debug.Log("[Fonts] No stray fonts: every text uses the game's fonts.");
                return;
            }

            var report = new StringBuilder();
            report.AppendLine("[Fonts] " + problems.Count + " stray font use(s):");
            foreach (var problem in problems) report.AppendLine("  " + problem);
            Debug.LogWarning(report.ToString());
        }

        #region Checks
        /// <summary>One line per text that is not in the game's fonts. Empty when everything is in order.</summary>
        public static List<string> Collect()
        {
            var problems = new List<string>();
            CheckDefaultFont(problems);
            if (Application.isPlaying)
            {
                // Play mode: every live text, including ones code made and ones moved out of the scene.
                foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    CheckText(text, text.gameObject.scene.name, problems);
            }
            else
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (var root in scene.GetRootGameObjects())
                        CheckObject(root, scene.name, problems);
                }
            }
            CheckPrefabs(problems);
            return problems;
        }

        private static void CheckDefaultFont(List<string> problems)
        {
            var defaultFont = TMP_Settings.defaultFontAsset;
            if (defaultFont == null || !GAME_FONTS.Contains(defaultFont.name))
                problems.Add("TMP Settings default font is " + NameOf(defaultFont) + ", not a game font.");
        }

        private static void CheckPrefabs(List<string> problems)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { GAME_FOLDER }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) CheckObject(prefab, path, problems);
            }
        }

        private static void CheckObject(GameObject root, string source, List<string> problems)
        {
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                CheckText(text, source, problems);
        }

        private static void CheckText(TMP_Text text, string source, List<string> problems)
        {
            string where = source + ": " + PathOf(text.transform);
            var font = text.font;
            if (font == null || !GAME_FONTS.Contains(font.name))
            {
                problems.Add(where + " uses " + NameOf(font));
                return;
            }
            if (IsButtonLabel(text) && font.name != HEADING_FONT)
                problems.Add(where + " is a button label in " + font.name + " (buttons use " + HEADING_FONT + ")");
            if (Application.isPlaying && text.isActiveAndEnabled) CheckDrawnLetters(text, where, problems);
        }

        // The letters TextMesh Pro drew, with the font each came from (fallbacks included).
        private static void CheckDrawnLetters(TMP_Text text, string where, List<string> problems)
        {
            var info = text.textInfo;
            if (info == null) return;

            for (int i = 0; i < info.characterCount; i++)
            {
                var character = info.characterInfo[i];
                if (!character.isVisible || character.fontAsset == null) continue;
                if (GAME_FONTS.Contains(character.fontAsset.name)) continue;

                problems.Add(where + " draws '" + character.character + "' (U+" + ((int)character.character).ToString("X4") +
                    ") with " + character.fontAsset.name);
                return;
            }
        }

        // Labels of the game's word buttons; glyph buttons (+, −, ×) and list rows keep the body font.
        private static bool IsButtonLabel(TMP_Text text)
        {
            return text.name == "Label" && text.transform.parent != null &&
                text.transform.parent.GetComponent<Button>() != null;
        }

        private static string NameOf(Object asset)
        {
            return asset == null ? "no font" : asset.name;
        }

        private static string PathOf(Transform transform)
        {
            var path = transform.name;
            for (var parent = transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }
        #endregion
    }
}
