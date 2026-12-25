using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group B: turns every TMP_InputField in the open scene into a GameInputField (keeping all its
    /// settings and references) and wires the keyboard lift. Run it again after adding new text fields.
    /// </summary>
    public static class TextFieldUpgrader
    {
        private const string LIFT_CONTENT_PATH = "SafeArea/Stage/Pager/Page Track";

        [MenuItem("Tools/NamePlaceThing/Upgrade Text Fields")]
        public static void UpgradeOpenScene()
        {
            int upgraded = UpgradeFields();
            bool wired = WireKeyboardLift();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Input] Upgraded " + upgraded + " text fields; keyboard lift wired: " + wired);
        }

        #region Fields
        private static int UpgradeFields()
        {
            var script = FindGameInputFieldScript();
            int upgraded = 0;
            foreach (var field in Object.FindObjectsByType<TMP_InputField>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!(field is GameInputField))
                {
                    var serialized = new SerializedObject(field);
                    serialized.FindProperty("m_Script").objectReferenceValue = script;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    upgraded++;
                }
            }

            // The script swap gives the same objects a new type; apply the phone options so they are saved.
            foreach (var field in Object.FindObjectsByType<GameInputField>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                field.ApplyPhoneDefaults();
                EditorUtility.SetDirty(field);
            }
            return upgraded;
        }

        private static MonoScript FindGameInputFieldScript()
        {
            foreach (var guid in AssetDatabase.FindAssets("GameInputField t:MonoScript"))
            {
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
                if (script != null && script.GetClass() == typeof(GameInputField)) return script;
            }
            throw new System.InvalidOperationException("GameInputField script not found.");
        }
        #endregion

        #region Keyboard lift
        private static bool WireKeyboardLift()
        {
            var ui = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include);
            if (ui == null) return false;

            var content = ui.transform.Find(LIFT_CONTENT_PATH) as RectTransform;
            if (content == null) return false;

            var lift = ui.GetComponent<KeyboardLift>();
            if (lift == null) lift = ui.gameObject.AddComponent<KeyboardLift>();

            var serialized = new SerializedObject(ui);
            serialized.FindProperty("KeyboardLift").objectReferenceValue = lift;
            serialized.FindProperty("KeyboardLiftContent").objectReferenceValue = content;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
        #endregion
    }
}
