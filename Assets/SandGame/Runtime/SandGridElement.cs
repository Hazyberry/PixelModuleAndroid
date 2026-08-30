using UnityEngine;
using PixelPhysics;

namespace SandGame
{
    /// <summary>
    /// Element poziomu zajmujący prostokąt komórek siatki. Pozycję bierze z własnego transformu,
    /// więc poziom układa się przeciąganiem obiektów w scenie — na tym oprze się przyszły edytor.
    /// Rozmiar podajemy w komórkach, nie w jednostkach: siatka jest tu jedyną miarą, która się liczy.
    /// </summary>
    [ExecuteAlways]
    public abstract class SandGridElement : MonoBehaviour
    {
        [SerializeField] protected PixelWorldBehaviour world;
        [SerializeField, Min(1)] private int widthCells = 24;
        [SerializeField, Min(1)] private int heightCells = 24;

        public PixelWorldBehaviour World => world;
        public int WidthCells => widthCells;
        public int HeightCells => heightCells;

        protected virtual void Reset()
        {
            world = FindFirstObjectByType<PixelWorldBehaviour>();
        }

        /// <summary>Prostokąt w komórkach siatki. Transform wyznacza środek, nie róg.</summary>
        public RectInt GetCellRect()
        {
            if (world == null) return new RectInt(0, 0, widthCells, heightCells);

            Vector2Int center = world.WorldToCell(transform.position);
            return new RectInt(
                center.x - widthCells / 2,
                center.y - heightCells / 2,
                widthCells,
                heightCells);
        }

        /// <summary>Rozmiar prostokąta w jednostkach świata — do rysowania i skalowania grafik.</summary>
        public Vector2 GetWorldSize()
        {
            float ppu = world != null ? Mathf.Max(world.PixelsPerUnit, 0.0001f) : 32f;
            return new Vector2(widthCells / ppu, heightCells / ppu);
        }

        protected abstract Color GizmoColor { get; }

        protected virtual void OnDrawGizmos()
        {
            Vector2 size = GetWorldSize();

            // Środek komórki-prostokąta bierzemy z siatki, żeby gizmo pokrywało się
            // dokładnie z tym, co faktycznie zostanie ostemplowane.
            Gizmos.color = GizmoColor;
            Gizmos.DrawWireCube(GetSnappedCenter(), new Vector3(size.x, size.y, 0f));
        }

        /// <summary>Środek prostokąta dociągnięty do siatki komórek.</summary>
        public Vector3 GetSnappedCenter()
        {
            if (world == null) return transform.position;

            RectInt r = GetCellRect();
            Vector3 min = world.CellToWorld(r.xMin, r.yMin);
            Vector3 max = world.CellToWorld(r.xMax - 1, r.yMax - 1);
            return (min + max) * 0.5f;
        }
    }
}
