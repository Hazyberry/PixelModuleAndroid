using UnityEngine;

namespace PixelPhysics
{
    /// <summary>
    /// Spina symulację ze sceną: tworzy świat, napędza go stałym krokiem czasowym
    /// i przelicza współrzędne świata na komórki siatki.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    [AddComponentMenu("Pixel Physics/Pixel World")]
    public sealed class PixelWorldBehaviour : MonoBehaviour
    {
        [Header("Siatka")]
        [SerializeField, Min(8)] private int width = 256;
        [SerializeField, Min(8)] private int height = 256;
        [Tooltip("Ile pikseli siatki przypada na jednostkę świata. Wyższa wartość = drobniejsze ziarno.")]
        [SerializeField, Min(1f)] private float pixelsPerUnit = 32f;
        [SerializeField] private uint seed = 12345u;
        [Tooltip("Rysuje siatkę bez oświetlenia 2D — kolory materiałów trafiają na ekran 1:1. " +
                 "Wyłącz tylko wtedy, gdy świat ma reagować na Light2D.")]
        [SerializeField] private bool unlitRendering = true;

        [Header("Symulacja")]
        [Tooltip("Kroki symulacji na sekundę. Niezależne od klatkażu.")]
        [SerializeField, Range(10, 240)] private int simulationRate = 60;
        [Tooltip("Górny limit kroków na klatkę — chroni przed spiralą śmierci przy zadławieniu.")]
        [SerializeField, Range(1, 8)] private int maxStepsPerFrame = 4;
        [SerializeField] private float gravity = -320f;
        [SerializeField] private float maxFallSpeed = 300f;

        [Header("Start")]
        [Tooltip("Kamienna rama wokół siatki — zatrzymuje materiał na krawędziach.")]
        [SerializeField] private bool borderWalls = false;
        [SerializeField, Min(1)] private int borderThickness = 2;

        private PixelWorld _world;
        private PixelWorldRenderer _renderer;
        private float _accumulator;

        public PixelWorld World => _world;
        public int Width => width;
        public int Height => height;
        public float PixelsPerUnit => pixelsPerUnit;

        private void Awake()
        {
            _world = new PixelWorld(width, height, seed)
            {
                Gravity = gravity,
                MaxFallSpeed = maxFallSpeed,
            };

            if (borderWalls) BuildBorder();

            _renderer = new PixelWorldRenderer(_world, GetComponent<SpriteRenderer>(), pixelsPerUnit, unlitRendering);
        }

        private void BuildBorder()
        {
            int t = Mathf.Min(borderThickness, Mathf.Min(width, height) / 2);
            _world.FillRect(0, 0, width, t, MaterialId.Stone);
            _world.FillRect(0, 0, t, height, MaterialId.Stone);
            _world.FillRect(width - t, 0, t, height, MaterialId.Stone);
        }

        private void Update()
        {
            if (_world == null) return;

            // Stały krok symulacji: zachowanie piasku nie zależy od tego, ile klatek wyrabia urządzenie.
            float dt = 1f / simulationRate;
            _accumulator += Time.deltaTime;

            int steps = 0;
            while (_accumulator >= dt && steps < maxStepsPerFrame)
            {
                _world.Gravity = gravity;
                _world.MaxFallSpeed = maxFallSpeed;
                _world.Step(dt);
                _accumulator -= dt;
                steps++;
            }

            // Zaległości porzucamy zamiast je nadrabiać — inaczej zadławienie się pogłębia.
            if (steps == maxStepsPerFrame) _accumulator = 0f;

            // Odświeżamy zawsze, także w klatce bez kroku: pędzel mógł coś domalować.
            _renderer.Refresh();
        }

        private void OnDestroy()
        {
            _renderer?.Dispose();
            _renderer = null;
            _world = null;
        }

        // ---------------------------------------------------------------- współrzędne

        /// <summary>Punkt świata → indeks komórki. Może zwrócić wartości spoza siatki.</summary>
        public Vector2Int WorldToCell(Vector3 worldPos)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            return new Vector2Int(
                Mathf.FloorToInt(local.x * pixelsPerUnit),
                Mathf.FloorToInt(local.y * pixelsPerUnit));
        }

        /// <summary>Środek komórki w przestrzeni świata.</summary>
        public Vector3 CellToWorld(int x, int y)
        {
            return transform.TransformPoint(new Vector3((x + 0.5f) / pixelsPerUnit, (y + 0.5f) / pixelsPerUnit, 0f));
        }

        public void PaintAtWorld(Vector3 worldPos, int radius, MaterialId material, float density = 1f)
        {
            if (_world == null) return;
            Vector2Int c = WorldToCell(worldPos);
            _world.Paint(c.x, c.y, radius, material, density);
        }

        public bool ContainsWorldPoint(Vector3 worldPos)
        {
            Vector2Int c = WorldToCell(worldPos);
            return _world != null && _world.InBounds(c.x, c.y);
        }

        private void OnValidate()
        {
            width = Mathf.Max(8, width);
            height = Mathf.Max(8, height);
            pixelsPerUnit = Mathf.Max(1f, pixelsPerUnit);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Vector3 size = new Vector3(width / pixelsPerUnit, height / pixelsPerUnit, 0f);
            Gizmos.DrawWireCube(size * 0.5f, size);
        }
    }
}
