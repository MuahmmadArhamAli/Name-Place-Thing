using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Gives each independently changing part of the Bootstrap UI its own nested Canvas,
    /// so a change in one part rebuilds only that part's batches instead of the whole UI.
    /// Safe to run repeatedly: parts that already have a Canvas are left as they are.
    /// </summary>
    public static class UiCanvasSplitter
    {
        private const string SCENE_PATH = "Assets/Game/Scenes/Bootstrap.unity";

        // Paths are relative to the root UI canvas (the BootstrapUiSystem object).
        private static readonly string[] SECTION_PATHS =
        {
            // Never changes after load.
            "Background",
            // Persistent chrome, each changing on its own schedule.
            "SafeArea/Label",
            "SafeArea/Status Banner",
            "SafeArea/RoomTools",
            "SafeArea/Retry Public Status Publication",
            "SafeArea/TabBar",
            // Spinner animates every frame while shown.
            "Loading Overlay",
            // One canvas per screen and page.
            "SafeArea/Stage/Pager/Page Track/LivePhase/Entry",
            "SafeArea/Stage/Pager/Page Track/LivePhase/Room Screen",
            "SafeArea/Stage/Pager/Page Track/LivePhase/Writing Screen",
            "SafeArea/Stage/Pager/Page Track/LivePhase/Review Screen",
            "SafeArea/Stage/Pager/Page Track/LivePhase/Results Screen",
            "SafeArea/Stage/Pager/Page Track/Chat",
            "SafeArea/Stage/Pager/Page Track/History",
        };

        // Elements that change every second or tween continuously, isolated inside their screen.
        private static readonly string[] HOT_FIELDS =
        {
            "WritingClock",
            "ReviewClock",
            "ResultsClock",
            "StartButton",
            "RoundLetterTile",
        };

        #region Splitting
        [MenuItem("Tools/NamePlaceThing/Split UI Canvases")]
        public static void SplitFromMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != SCENE_PATH)
                throw new System.InvalidOperationException("Open the Bootstrap scene before splitting its UI canvases.");

            var view = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include);
            Split(view);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        public static void Split(BootstrapUiSystem view)
        {
            var root = view.transform;
            var rootCanvas = view.GetComponent<Canvas>();
            if (rootCanvas == null)
                throw new System.InvalidOperationException("BootstrapUiSystem must sit on the root UI Canvas.");

            int added = 0;
            foreach (var path in SECTION_PATHS)
            {
                var section = root.Find(path);
                if (section == null)
                {
                    Debug.LogWarning("Canvas split: section not found at " + path, view);
                    continue;
                }
                if (AddNestedCanvas(section.gameObject, rootCanvas)) added++;
            }

            var fields = new SerializedObject(view);
            foreach (var field in HOT_FIELDS)
            {
                var property = fields.FindProperty(field);
                var component = property == null ? null : property.objectReferenceValue as Component;
                if (component == null)
                {
                    Debug.LogWarning("Canvas split: field not assigned: " + field, view);
                    continue;
                }
                if (AddNestedCanvas(component.gameObject, rootCanvas)) added++;
            }

            Debug.Log("Canvas split: added " + added + " nested canvases.", view);
        }

        private static bool AddNestedCanvas(GameObject target, Canvas rootCanvas)
        {
            if (target.GetComponent<Canvas>() != null) return false;

            var canvas = Undo.AddComponent<Canvas>(target);
            canvas.overrideSorting = false;
            canvas.additionalShaderChannels = rootCanvas.additionalShaderChannels;

            bool receivesInput = HasRaycastTarget(target);
            if (receivesInput && target.GetComponent<GraphicRaycaster>() == null)
                Undo.AddComponent<GraphicRaycaster>(target);
            return true;
        }

        private static bool HasRaycastTarget(GameObject target)
        {
            var graphics = target.GetComponentsInChildren<Graphic>(true);
            foreach (var graphic in graphics)
            {
                if (graphic.raycastTarget) return true;
            }
            return false;
        }
        #endregion
    }
}
