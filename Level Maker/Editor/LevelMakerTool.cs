using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LevelMaker
{
    /// <summary>
    /// Editor window of the Level Maker tool. It draws the UI, reacts to Unity events and handles the keyboard shortcuts.
    /// The data lives in <see cref="LevelMakerData"/> and the drawing logic in <see cref="DrawingMode"/>.
    /// </summary>
    public class LevelMakerTool : EditorWindow
    {
        private const string LegendText =
            "Click: place point (StickyWall: place the wall)\n" +
            "Shift + Click: delete the wall under the cursor\n" +
            "Esc: cancel the wall in progress, or stop drawing if there is none\n" +
            "1 / 2 / 3: select Wall / BadWall / StickyWall (while drawing)\n" +
            "Ctrl + Shift + D: start / stop drawing (works from any window)";

        // Internal Unity callback that receives the key events of every editor window, whichever has the focus.
        // It is accessed through reflection, so it could stop working in a future Unity version.
        private static readonly FieldInfo GlobalEventHandlerField =
            typeof(EditorApplication).GetField("globalEventHandler", BindingFlags.Static | BindingFlags.NonPublic);

        private static LevelMakerTool Instance;
        private static bool toggleKeyHeld; // The D key repeats while held down: toggle only once.

        [SerializeField] private LevelMakerData data = new LevelMakerData();
        [SerializeField] private Vector2 scrollPosition;
        private DrawingMode drawingMode;

        // Foldouts are not persisted on purpose: they start closed every time.
        private bool showWallParent;
        private bool showWallPrefabs;
        private bool showLegend;

        [MenuItem("Window/Tools/Level Maker")]
        public static void Init()
        {
            LevelMakerTool levelMaker = GetWindow<LevelMakerTool>();
            levelMaker.titleContent = new GUIContent("Level Maker");
        }

        #region Unity messages
        void OnEnable()
        {
            data.Load();
            data.RefreshWallParent();
            drawingMode = new DrawingMode(data);

            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;

            Instance = this;
        }

        void OnDisable()
        {
            // Also called before every script recompile, so the Scene View is always restored.
            drawingMode?.Stop();

            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;

            if (Instance == this)
                Instance = null;
        }

        void OnHierarchyChange()
        {
            // Only searches while there is no parent, so it costs nothing in the normal case.
            if (data.wallParent != null)
                return;

            data.RefreshWallParent();
            Repaint();
        }

        void Update()
        {
            // Keeps the transform gizmo of a selected object from stealing the clicks while drawing.
            if (drawingMode.IsDrawing && Selection.activeGameObject != null)
                Selection.activeGameObject = null;
        }

        private void OnSceneOpened(Scene scene, OpenSceneMode mode) => OnSceneChanged();

        private void OnActiveSceneChanged(Scene previousScene, Scene newScene) => OnSceneChanged();

        // A point placed in the previous scene makes no sense in the new one.
        private void OnSceneChanged()
        {
            drawingMode.CancelPendingPoint();
            data.RefreshWallParent();
            Repaint();
        }
        #endregion

        #region UI
        void OnGUI()
        {
            string setupProblem = data.GetSetupProblem();

            // Vertical scroll bar, shown only when the content doesn't fit in the window.
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUIStyle.none, GUI.skin.verticalScrollbar);

            DrawWallParentSection();
            EditorGUILayout.Space();
            DrawWallPrefabsSection();
            EditorGUILayout.Space();
            DrawGridSection();
            EditorGUILayout.Space();
            DrawDrawSection();
            EditorGUILayout.Space();
            DrawAlerts(setupProblem);
            DrawButtons(setupProblem);
            EditorGUILayout.Space();
            DrawLegend();

            EditorGUILayout.EndScrollView();
        }

        private void DrawWallParentSection()
        {
            showWallParent = EditorGUILayout.Foldout(showWallParent, "Wall Parent", true);
            if (!showWallParent)
                return;

            EditorGUI.indentLevel++;

            // Delayed: it only commits on Enter / losing focus, so it doesn't search or save on every keystroke.
            EditorGUI.BeginChangeCheck();
            data.wallParentName = EditorGUILayout.DelayedTextField(
                new GUIContent("Parent Name",
                    "Name of the parent object in the active scene, or a path from a root object (e.g. SceneBasics/Enviroment/Walls). Shared with the team."),
                data.wallParentName);
            if (EditorGUI.EndChangeCheck())
            {
                data.SaveShared();
                data.RefreshWallParent(true);
            }

            data.wallParent = EditorGUILayout.ObjectField(
                new GUIContent("Parent Object",
                    "Set automatically when an object with the Parent Name is found in the active scene. Assign it by hand if it isn't found."),
                data.wallParent, typeof(Transform), true) as Transform;

            EditorGUI.indentLevel--;
        }

        private void DrawWallPrefabsSection()
        {
            showWallPrefabs = EditorGUILayout.Foldout(showWallPrefabs, "Wall Prefabs", true);
            if (!showWallPrefabs)
                return;

            EditorGUI.indentLevel++;

            EditorGUI.BeginChangeCheck();
            for (int i = 0; i < data.wallPrefabs.Length; i++)
            {
                data.wallPrefabs[i] = EditorGUILayout.ObjectField(
                    $"{(WallType)i} Prefab", data.wallPrefabs[i], typeof(GameObject), false) as GameObject;
            }
            if (EditorGUI.EndChangeCheck())
                data.SaveShared();

            EditorGUI.indentLevel--;
        }

        private void DrawGridSection()
        {
            GUILayout.Label("Grid Settings", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            data.gridSize = EditorGUILayout.Vector2IntField("Grid Size", data.gridSize);
            data.cellSize = EditorGUILayout.FloatField("Cell Size", data.cellSize);
            data.defaultZPosition = EditorGUILayout.FloatField("Default Z Position", data.defaultZPosition);
            if (EditorGUI.EndChangeCheck())
            {
                data.SaveUser();
                SceneView.RepaintAll();
            }
        }

        private void DrawDrawSection()
        {
            GUILayout.Label("Draw Settings", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            WallType type = (WallType)EditorGUILayout.EnumPopup("Wall Type", data.selectedWallType);
            if (EditorGUI.EndChangeCheck())
                SelectWallType(type);
        }

        // Warnings are only shown when there is something to report.
        private void DrawAlerts(string setupProblem)
        {
            if (data.HasInvalidGrid)
            {
                EditorGUILayout.HelpBox(
                    $"Grid Size must be at least 1 and Cell Size at least {LevelMakerData.MinCellSize}. Lower values are clamped.",
                    MessageType.Warning);
            }

            if (setupProblem != null)
                EditorGUILayout.HelpBox(setupProblem, MessageType.Warning);

            if (data.HasInvalidGrid || setupProblem != null)
                EditorGUILayout.Space();
        }

        private void DrawButtons(string setupProblem)
        {
            bool drawing = drawingMode.IsDrawing;

            using (new EditorGUI.DisabledScope(!drawing && setupProblem != null))
            {
                if (GUILayout.Button(drawing ? "Stop Drawing" : "Draw"))
                    ToggleDrawing();
            }

            EditorGUILayout.Space(0.5f);

            using (new EditorGUI.DisabledScope(data.wallParent == null || data.wallParent.childCount == 0))
            {
                if (GUILayout.Button("Delete all Walls"))
                    drawingMode.DeleteAllWalls();
            }
        }

        private void DrawLegend()
        {
            showLegend = EditorGUILayout.Foldout(showLegend, "Controls & Shortcuts", true);

            if (showLegend)
                EditorGUILayout.HelpBox(LegendText, MessageType.None);
        }
        #endregion

        #region Drawing control
        private void ToggleDrawing()
        {
            if (drawingMode.IsDrawing)
            {
                drawingMode.Stop();
                return;
            }

            data.RefreshWallParent();

            string problem = data.GetSetupProblem();
            if (problem != null)
            {
                ShowNotification(new GUIContent(problem));
                Debug.LogWarning("Level Maker: " + problem);
                return;
            }

            drawingMode.Start();

            // Move the focus to the Scene View so the first click and the keys go straight to it.
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.Focus();
        }

        // Changing the wall type cancels the wall in progress.
        private void SelectWallType(WallType type)
        {
            if (type == data.selectedWallType)
                return;

            data.selectedWallType = type;
            data.SaveUser();
            drawingMode.CancelPendingPoint();
            Repaint();
        }
        #endregion

        #region Keyboard shortcuts
        // Fixed shortcuts handled in code (the custom contexts of Unity's Shortcut Manager need Unity 6):
        //   Ctrl + Shift + D   start / stop drawing, from any window
        //   1 / 2 / 3          select the wall type (while drawing)
        //   Esc                cancel the wall in progress, or stop drawing

        // Runs when the editor loads and after every recompile. The hook it registers receives key events
        // whichever window has the focus, unlike the callbacks of a single window.
        [InitializeOnLoadMethod]
        private static void RegisterGlobalKeyHandler()
        {
            if (GlobalEventHandlerField == null)
            {
                Debug.LogWarning("Level Maker: couldn't hook the global event handler, the keyboard shortcuts won't work.");
                return;
            }

            EditorApplication.CallbackFunction handler =
                (EditorApplication.CallbackFunction)GlobalEventHandlerField.GetValue(null);
            handler -= OnGlobalEvent; // Avoid registering twice.
            handler += OnGlobalEvent;
            GlobalEventHandlerField.SetValue(null, handler);
        }

        private static void OnGlobalEvent()
        {
            Event e = Event.current;

            if (e == null)
                return;

            if (e.type == EventType.KeyUp && e.keyCode == KeyCode.D)
                toggleKeyHeld = false;

            if (IsToggleDrawingKey(e))
            {
                e.Use();

                if (!toggleKeyHeld)
                {
                    toggleKeyHeld = true;
                    // Deferred: the window shouldn't be created in the middle of an event.
                    EditorApplication.delayCall += ToggleDrawingFromKey;
                }
            }
            else if (Instance != null)
            {
                Instance.HandleDrawingKeys(e);
            }
        }

        private static bool IsToggleDrawingKey(Event e)
        {
            return e.type == EventType.KeyDown &&
                   e.keyCode == KeyCode.D &&
                   (e.control || e.command) && e.shift && !e.alt &&
                   !EditorGUIUtility.editingTextField;
        }

        // Opens the tool window if needed, without taking the focus from the current window.
        private static void ToggleDrawingFromKey()
        {
            LevelMakerTool window = GetWindow<LevelMakerTool>(false, "Level Maker", false);
            window.ToggleDrawing();
            window.Repaint();
        }

        // Esc (on key release) and the number keys only act while drawing.
        private void HandleDrawingKeys(Event e)
        {
            if (!drawingMode.IsDrawing)
                return;

            if (e.type == EventType.KeyUp && e.keyCode == KeyCode.Escape)
            {
                drawingMode.CancelOrStop();
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.KeyDown && !EditorGUIUtility.editingTextField &&
                     !e.alt && !e.shift && !e.control && !e.command)
            {
                // 1 / 2 / 3 (top row or keypad) select the first three wall types.
                int index = e.keyCode - KeyCode.Alpha1;
                if (index < 0 || index > 2)
                    index = e.keyCode - KeyCode.Keypad1;

                if (index >= 0 && index <= 2)
                {
                    SelectWallType((WallType)index);
                    e.Use();
                }
            }
        }
        #endregion
    }
}
