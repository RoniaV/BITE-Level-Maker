using UnityEditor;
using UnityEngine;

namespace LevelMaker
{
    /// <summary>
    /// The drawing mode of the tool: while it is active it listens to the Scene View, shows the grid and the
    /// point under the mouse, and turns clicks into walls. The window controls it through its public methods.
    /// </summary>
    internal class DrawingMode
    {
        private const float PointHandleScale = 0.08f; // Size of the point discs relative to the zoom level.

        private readonly LevelMakerData data;
        private readonly DrawingGrid grid;
        private readonly WallBuilder builder;

        private Vector3? firstPoint;       // Null while no point has been placed.
        private bool hasMousePoint;
        private Vector3 mouseWorldPoint;   // Raw mouse position projected on the drawing plane.
        private Vector3 snappedPoint;      // Same point, snapped and clamped to the grid.

        public bool IsDrawing { get; private set; }

        public DrawingMode(LevelMakerData data)
        {
            this.data = data;
            grid = new DrawingGrid(data);
            builder = new WallBuilder(data);
        }

        #region Public API
        public void Start()
        {
            if (IsDrawing)
                return;

            IsDrawing = true;
            firstPoint = null;
            hasMousePoint = false;

            SceneView.duringSceneGui += OnSceneGUI;
            SetSceneViewAlwaysRefresh(true);
            SceneView.RepaintAll();
        }

        public void Stop()
        {
            if (!IsDrawing)
                return;

            IsDrawing = false;
            firstPoint = null;

            SceneView.duringSceneGui -= OnSceneGUI;
            SetSceneViewAlwaysRefresh(false);
            SceneView.RepaintAll();
        }

        /// <summary>Cancels the wall in progress, or stops drawing if there isn't one.</summary>
        public void CancelOrStop()
        {
            if (firstPoint.HasValue)
                CancelPendingPoint();
            else
                Stop();
        }

        /// <summary>Discards the first point without creating a wall. Stays in drawing mode.</summary>
        public void CancelPendingPoint()
        {
            firstPoint = null;
            SceneView.RepaintAll();
        }

        public void DeleteAllWalls() => builder.DeleteAll();
        #endregion

        #region Scene View
        // Called for every event of the Scene View while drawing.
        private void OnSceneGUI(SceneView sceneView)
        {
            Event e = Event.current;

            // Claim the default control so clicks don't select objects in the scene.
            if (e.type == EventType.Layout)
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

            if (e.isMouse || e.type == EventType.Repaint)
                UpdateMousePoint(e);

            if (e.type == EventType.Repaint)
            {
                grid.Draw();
                DrawPoints(e.shift);
            }

            // Left click only. Alt + click is reserved for the Scene View navigation.
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && hasMousePoint)
            {
                if (e.shift)
                    builder.TryDestroyWallAt(mouseWorldPoint);
                else
                    PlacePoint(snappedPoint);

                e.Use();
            }
        }

        // Projects the mouse on the drawing plane (z = defaultZPosition).
        // Works with any Scene View camera and any screen scaling, since it uses GUI points.
        private void UpdateMousePoint(Event e)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);

            // The ray is parallel to the plane: no intersection.
            if (Mathf.Abs(ray.direction.z) < 1e-6f)
            {
                hasMousePoint = false;
                return;
            }

            // Not using Plane.Raycast because it ignores intersections behind the ray origin,
            // which is a valid case with an orthographic camera.
            float distance = (data.defaultZPosition - ray.origin.z) / ray.direction.z;
            mouseWorldPoint = ray.GetPoint(distance);
            snappedPoint = grid.Snap(mouseWorldPoint);
            hasMousePoint = true;
        }

        // Draws the placed point and the point under the mouse. Red while Shift (delete mode) is held.
        private void DrawPoints(bool deleteMode)
        {
            Handles.color = deleteMode ? Color.red : Color.blue;

            if (firstPoint.HasValue)
            {
                DrawDisc(firstPoint.Value);

                if (hasMousePoint)
                    Handles.DrawLine(firstPoint.Value, snappedPoint);
            }

            if (hasMousePoint)
                DrawDisc(snappedPoint);
        }

        private static void DrawDisc(Vector3 center)
        {
            Handles.DrawSolidDisc(center, Vector3.back, HandleUtility.GetHandleSize(center) * PointHandleScale);
        }

        // Keeps the Scene View refreshing so the point follows the mouse.
        private static void SetSceneViewAlwaysRefresh(bool value)
        {
            SceneView sceneView = SceneView.lastActiveSceneView;

            if (sceneView == null)
                return;

            SceneView.SceneViewState state = sceneView.sceneViewState;
            state.alwaysRefresh = value;
            sceneView.sceneViewState = state;
        }
        #endregion

        private void PlacePoint(Vector3 point)
        {
            if (data.GetSetupProblem() != null)
                return;

            // Point walls (StickyWall) are created with a single click.
            if (data.SelectedWallIsPoint)
            {
                firstPoint = null;
                builder.CreatePointWall(point);
                return;
            }

            // First click: save the point.
            if (!firstPoint.HasValue)
            {
                firstPoint = point;
                return;
            }

            Vector3 start = firstPoint.Value;
            firstPoint = null;

            // Second click on the same point: cancel instead of creating a zero-length wall.
            if (Vector2.Distance(start, point) > 0.0001f)
                builder.CreateLineWall(start, point);
        }
    }

    /// <summary>
    /// The grid of the tool: centered on the origin, it snaps points to its lines and limits where walls can be drawn.
    /// </summary>
    internal class DrawingGrid
    {
        private readonly LevelMakerData data;

        public DrawingGrid(LevelMakerData data)
        {
            this.data = data;
        }

        // Bottom left corner of the grid.
        private Vector2 Min => new Vector2(-data.SafeGridSize.x, -data.SafeGridSize.y) * data.SafeCellSize * 0.5f;

        /// <summary>
        /// Snaps a position to the grid and clamps it inside the grid bounds.
        /// Snapping is relative to the grid corner, so it matches the drawn lines for any grid size.
        /// </summary>
        public Vector3 Snap(Vector3 position)
        {
            Vector2Int cells = data.SafeGridSize;
            float cell = data.SafeCellSize;
            Vector2 min = Min;

            float indexX = Mathf.Clamp(Mathf.Round((position.x - min.x) / cell), 0, cells.x);
            float indexY = Mathf.Clamp(Mathf.Round((position.y - min.y) / cell), 0, cells.y);

            return new Vector3(min.x + indexX * cell, min.y + indexY * cell, data.defaultZPosition);
        }

        public void Draw()
        {
            Vector2Int cells = data.SafeGridSize;
            float cell = data.SafeCellSize;
            Vector2 min = Min;
            Vector2 max = -min;
            float z = data.defaultZPosition;

            Handles.color = new Color(1, 1, 1, 0.5f);

            // Vertical lines (constant x)
            for (int x = 0; x <= cells.x; x++)
            {
                float posX = min.x + x * cell;
                Handles.DrawLine(new Vector3(posX, min.y, z), new Vector3(posX, max.y, z));
            }

            // Horizontal lines (constant y)
            for (int y = 0; y <= cells.y; y++)
            {
                float posY = min.y + y * cell;
                Handles.DrawLine(new Vector3(min.x, posY, z), new Vector3(max.x, posY, z));
            }
        }
    }

    /// <summary>
    /// Creates, finds and deletes the walls under the wall parent. Every change supports Undo.
    /// </summary>
    internal class WallBuilder
    {
        private readonly LevelMakerData data;

        public WallBuilder(LevelMakerData data)
        {
            this.data = data;
        }

        #region Create
        /// <summary>Creates a wall of the selected type between two grid points.</summary>
        public void CreateLineWall(Vector3 startPoint, Vector3 endPoint)
        {
            GameObject wall = InstantiateWall();
            SpriteRenderer sprite = wall.GetComponent<SpriteRenderer>();
            BoxCollider2D box = wall.GetComponent<BoxCollider2D>();

            Vector2 start = startPoint;
            Vector2 end = endPoint;
            Vector2 direction = (end - start).normalized;

            // Extend both ends by half the thickness so walls sharing a grid point form a clean corner.
            float halfThickness = sprite.size.y * 0.5f;
            start -= direction * halfThickness;
            end += direction * halfThickness;

            float length = Vector2.Distance(start, end);
            Vector2 center = (start + end) * 0.5f;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            // Difference between the sprite and the collider length in the prefab, to keep it on any wall size.
            float colliderDiff = sprite.size.x - box.size.x;

            // RecordObject is kept on purpose: besides Undo, it records the changes as prefab instance overrides.
            Undo.RecordObject(wall.transform, "Set Wall transform");
            wall.transform.SetPositionAndRotation(
                new Vector3(center.x, center.y, startPoint.z),
                Quaternion.AngleAxis(angle, Vector3.forward));

            Undo.RecordObject(sprite, "Set Wall sprite size");
            sprite.size = new Vector2(length, sprite.size.y);

            Undo.RecordObject(box, "Set Wall collider size");
            box.size = new Vector2(Mathf.Max(0f, length - colliderDiff), box.size.y);

            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
        }

        /// <summary>Creates a point wall (StickyWall) centered on a grid point. Its size comes from the prefab.</summary>
        public void CreatePointWall(Vector3 point)
        {
            GameObject wall = InstantiateWall();

            // Only the position changes, the rotation and scale of the prefab are kept.
            Undo.RecordObject(wall.transform, "Set Wall position");
            wall.transform.position = point;

            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
        }

        // Instantiates the selected prefab under the wall parent, in a fresh Undo group
        // so the collapse of the caller only merges the operations of this wall.
        private GameObject InstantiateWall()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName($"Create {data.selectedWallType}");

            GameObject wall = (GameObject)PrefabUtility.InstantiatePrefab(data.SelectedPrefab, data.wallParent);
            Undo.RegisterCreatedObjectUndo(wall, $"Create {data.selectedWallType}");

            return wall;
        }
        #endregion

        #region Delete
        public void TryDestroyWallAt(Vector3 worldPoint)
        {
            Transform wall = GetWallAt(worldPoint);

            if (wall != null)
                Undo.DestroyObjectImmediate(wall.gameObject);
        }

        public void DeleteAll()
        {
            Transform parent = data.wallParent;

            if (parent == null || parent.childCount == 0)
                return;

            bool confirmed = EditorUtility.DisplayDialog(
                "Delete all Walls",
                $"Delete {parent.childCount} object(s) under '{parent.name}'?\nThis can be undone.",
                "Delete",
                "Cancel");

            if (!confirmed)
                return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Deleted all Walls");

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Undo.DestroyObjectImmediate(parent.GetChild(i).gameObject);
            }

            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
        }
        #endregion

        // Returns the wall (direct child of the wall parent, of any type) under the point.
        // It doesn't use Physics2D queries, so it doesn't depend on layers or on physics being synced in edit mode.
        private Transform GetWallAt(Vector3 worldPoint)
        {
            Transform parent = data.wallParent;

            if (parent == null)
                return null;

            // Reverse order: the most recently created wall wins if two overlap.
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform wall = parent.GetChild(i);

                if (IsPointInsideWall(wall, worldPoint))
                    return wall;
            }

            return null;
        }

        // Geometric test against the collider of the wall. Supports BoxCollider2D (lines) and CircleCollider2D (StickyWall).
        private static bool IsPointInsideWall(Transform wall, Vector3 worldPoint)
        {
            BoxCollider2D box = wall.GetComponent<BoxCollider2D>();
            if (box != null)
            {
                Vector2 fromCenter = (Vector2)wall.InverseTransformPoint(worldPoint) - box.offset;
                Vector2 halfSize = box.size * 0.5f;

                if (Mathf.Abs(fromCenter.x) <= halfSize.x && Mathf.Abs(fromCenter.y) <= halfSize.y)
                    return true;
            }

            CircleCollider2D circle = wall.GetComponent<CircleCollider2D>();
            if (circle != null)
            {
                Vector3 scale = wall.lossyScale;
                float radius = circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));

                return Vector2.Distance(worldPoint, wall.TransformPoint(circle.offset)) <= radius;
            }

            return false;
        }
    }
}
