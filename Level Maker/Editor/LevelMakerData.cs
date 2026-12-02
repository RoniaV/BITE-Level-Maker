using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LevelMaker
{
    /// <summary>
    /// Wall types the tool can draw. StickyWall is a circle placed with a single click,
    /// the other ones are drawn between two points.
    /// </summary>
    internal enum WallType
    {
        Wall = 0,
        BadWall = 1,
        StickyWall = 2
    }

    /// <summary>
    /// Settings shared with the team through version control.
    /// Stored as JSON in ProjectSettings/LevelMakerSettings.json.
    /// </summary>
    [System.Serializable]
    internal class LevelMakerSharedSettings
    {
        public const string DefaultWallParentName = "Walls";

        public string wallParentName = DefaultWallParentName;

        // Prefab asset GUIDs, indexed by wall type. GUIDs survive moving or renaming the prefab.
        public string[] prefabGuids = new string[3];
    }

    /// <summary>
    /// Data of the Level Maker window: grid, selected wall type, wall prefabs and wall parent.
    /// It also loads and saves them, finds the wall parent in the scene and checks that everything is ready to draw.
    /// </summary>
    [System.Serializable]
    internal class LevelMakerData
    {
        public const float MinCellSize = 0.01f;

        // Per user, persisted with EditorPrefs.
        public float defaultZPosition;
        public Vector2Int gridSize = new Vector2Int(24, 40);
        public float cellSize = 0.25f;
        public WallType selectedWallType = WallType.Wall;

        // Shared with the team, persisted in ProjectSettings.
        public string wallParentName = LevelMakerSharedSettings.DefaultWallParentName;
        public GameObject[] wallPrefabs = new GameObject[3];

        // Scene object that holds the walls. It is set automatically when an object with the parent name
        // is found in the active scene, or assigned by hand otherwise.
        public Transform wallParent;

        public bool HasInvalidGrid => gridSize.x < 1 || gridSize.y < 1 || cellSize < MinCellSize;
        public GameObject SelectedPrefab => wallPrefabs[(int)selectedWallType];
        public bool SelectedWallIsPoint => selectedWallType == WallType.StickyWall;

        // Invalid values typed in the window are not overwritten (that would fight with typing),
        // they are just clamped whenever they are used.
        public Vector2Int SafeGridSize => new Vector2Int(Mathf.Max(1, gridSize.x), Mathf.Max(1, gridSize.y));
        public float SafeCellSize => Mathf.Max(MinCellSize, cellSize);

        #region Persistence
        // Keys include a hash of the project path because EditorPrefs is shared by every Unity project on the machine.
        private static string Key(string name) => $"LevelMaker_{Hash128.Compute(Application.dataPath)}_{name}";

        private static string SharedSettingsPath =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath), "ProjectSettings", "LevelMakerSettings.json");

        public void Load()
        {
            defaultZPosition = EditorPrefs.GetFloat(Key("DefaultZPosition"), 0f);
            gridSize = new Vector2Int(EditorPrefs.GetInt(Key("GridSize_X"), 24), EditorPrefs.GetInt(Key("GridSize_Y"), 40));
            cellSize = EditorPrefs.GetFloat(Key("CellSize"), 0.25f);
            selectedWallType = (WallType)Mathf.Clamp(EditorPrefs.GetInt(Key("SelectedWallType"), 0), 0, wallPrefabs.Length - 1);

            LoadShared();
        }

        public void SaveUser()
        {
            EditorPrefs.SetFloat(Key("DefaultZPosition"), defaultZPosition);
            EditorPrefs.SetInt(Key("GridSize_X"), gridSize.x);
            EditorPrefs.SetInt(Key("GridSize_Y"), gridSize.y);
            EditorPrefs.SetFloat(Key("CellSize"), cellSize);
            EditorPrefs.SetInt(Key("SelectedWallType"), (int)selectedWallType);
        }

        private void LoadShared()
        {
            LevelMakerSharedSettings shared = null;

            try
            {
                if (File.Exists(SharedSettingsPath))
                    shared = JsonUtility.FromJson<LevelMakerSharedSettings>(File.ReadAllText(SharedSettingsPath));
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Level Maker: couldn't read the shared settings. " + exception.Message);
            }

            shared ??= new LevelMakerSharedSettings();
            wallParentName = shared.wallParentName ?? LevelMakerSharedSettings.DefaultWallParentName;

            for (int i = 0; i < wallPrefabs.Length; i++)
            {
                string guid = shared.prefabGuids != null && i < shared.prefabGuids.Length ? shared.prefabGuids[i] : "";
                string path = string.IsNullOrEmpty(guid) ? "" : AssetDatabase.GUIDToAssetPath(guid);
                wallPrefabs[i] = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        }

        public void SaveShared()
        {
            LevelMakerSharedSettings shared = new LevelMakerSharedSettings
            {
                wallParentName = wallParentName,
                prefabGuids = new string[wallPrefabs.Length]
            };

            for (int i = 0; i < wallPrefabs.Length; i++)
            {
                shared.prefabGuids[i] = wallPrefabs[i] != null
                    ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wallPrefabs[i]))
                    : "";
            }

            try
            {
                File.WriteAllText(SharedSettingsPath, JsonUtility.ToJson(shared, true));
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Level Maker: couldn't save the shared settings. " + exception.Message);
            }
        }
        #endregion

        #region Wall parent
        /// <summary>
        /// Looks for the parent by name and assigns it. Unless forced, a parent that is already valid
        /// (found earlier or assigned by hand, in the active scene) is kept.
        /// If nothing is found, the parent stays empty until one is assigned by hand.
        /// </summary>
        public void RefreshWallParent(bool force = false)
        {
            if (!force && wallParent != null && wallParent.gameObject.scene == SceneManager.GetActiveScene())
                return;

            wallParent = FindWallParent();
        }

        // Looks for the parent in the active scene.
        // The name can be a plain object name, or a path starting at a root object (e.g. SceneBasics/Enviroment/Walls).
        // Inactive objects are found too.
        private Transform FindWallParent()
        {
            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrWhiteSpace(wallParentName))
                return null;

            string name = wallParentName.Trim();
            int slash = name.IndexOf('/');

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (slash < 0)
                {
                    Transform found = FindByName(root.transform, name);
                    if (found != null)
                        return found;
                }
                else if (root.name == name.Substring(0, slash))
                {
                    Transform found = root.transform.Find(name.Substring(slash + 1));
                    if (found != null)
                        return found;
                }
            }

            return null;
        }

        private static Transform FindByName(Transform transform, string name)
        {
            if (transform.name == name)
                return transform;

            foreach (Transform child in transform)
            {
                Transform found = FindByName(child, name);
                if (found != null)
                    return found;
            }

            return null;
        }
        #endregion

        /// <summary>
        /// Returns a message describing what is missing, or null if everything is ready to draw.
        /// Only the prefab of the selected wall type is checked.
        /// </summary>
        public string GetSetupProblem()
        {
            // A parent that isn't an object of the scene (e.g. an asset) is as good as no parent.
            if (wallParent == null || !wallParent.gameObject.scene.IsValid())
                return $"Wall Parent '{wallParentName}' not found in the active scene. Check the Parent Name or assign the Parent Object by hand.";

            if (SelectedPrefab == null)
                return $"Assign the {selectedWallType} prefab.";

            // Point walls are placed as they are, they don't need to be resized.
            if (SelectedWallIsPoint)
                return null;

            SpriteRenderer sprite = SelectedPrefab.GetComponent<SpriteRenderer>();
            bool isValid = sprite != null &&
                           sprite.drawMode != SpriteDrawMode.Simple &&
                           SelectedPrefab.GetComponent<BoxCollider2D>() != null;

            return isValid
                ? null
                : $"The {selectedWallType} prefab needs a SpriteRenderer (Draw Mode Sliced or Tiled) and a BoxCollider2D on its root object.";
        }
    }
}
