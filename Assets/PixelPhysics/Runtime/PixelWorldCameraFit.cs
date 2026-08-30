using UnityEngine;

namespace PixelPhysics
{
    /// <summary>
    /// Dopasowuje kamerę ortograficzną do siatki pikseli przy dowolnych proporcjach ekranu.
    /// Przeliczenie idzie z bieżącego <see cref="Screen"/>, więc obrót telefonu, podział ekranu
    /// czy zmiana rozdzielczości Game view są obsłużone bez konfiguracji.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Pixel Physics/Pixel World Camera Fit")]
    public sealed class PixelWorldCameraFit : MonoBehaviour
    {
        public enum FitMode
        {
            /// <summary>Cała siatka mieści się w kadrze; przy niepasujących proporcjach zostają pasy tła.</summary>
            Contain,

            /// <summary>Siatka wypełnia kadr bez pasów; nadmiar wychodzi poza ekran.</summary>
            Cover,
        }

        [SerializeField] private PixelWorldBehaviour world;
        [SerializeField] private FitMode mode = FitMode.Contain;
        [Tooltip("Zapas wokół siatki jako ułamek jej rozmiaru. 0 = kadr przylega do krawędzi.")]
        [SerializeField, Range(0f, 0.5f)] private float margin = 0.02f;

        private Camera _camera;
        private int _lastScreenWidth;
        private int _lastScreenHeight;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            Apply();
        }

        private void Reset()
        {
            world = FindFirstObjectByType<PixelWorldBehaviour>();
            Apply();
        }

        private void Update()
        {
            // Przeliczamy tylko przy realnej zmianie kadru — na telefonie to obrót ekranu,
            // w Edytorze zmiana rozmiaru Game view.
            if (Screen.width == _lastScreenWidth && Screen.height == _lastScreenHeight) return;
            Apply();
        }

        /// <summary>Ustawia kamerę tak, by objęła siatkę zgodnie z wybranym trybem.</summary>
        public void Apply()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            if (_camera == null || world == null) return;

            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;

            float ppu = Mathf.Max(world.PixelsPerUnit, 0.0001f);
            float worldW = world.Width / ppu;
            float worldH = world.Height / ppu;

            // Screen.width/height bywa zerowe w pierwszej klatce i przy przeładowaniu domeny.
            float aspect = _lastScreenHeight > 0
                ? (float)_lastScreenWidth / _lastScreenHeight
                : Mathf.Max(_camera.aspect, 0.0001f);

            _camera.orthographic = true;
            _camera.orthographicSize = ComputeSize(aspect);

            // Siatka rośnie od transform.position świata w prawo i w górę, więc jej środek
            // leży o pół rozmiaru dalej — kamerę stawiamy dokładnie tam.
            Vector3 center = world.transform.TransformPoint(new Vector3(worldW * 0.5f, worldH * 0.5f, 0f));
            transform.position = new Vector3(center.x, center.y, transform.position.z);
        }

        /// <summary>
        /// Połowa wysokości kadru w jednostkach świata, jakiej wymaga zadana proporcja ekranu
        /// (szerokość/wysokość). Wydzielone z <see cref="Apply"/>, żeby dało się sprawdzić
        /// dopasowanie dla proporcji innych niż aktualne okno.
        /// </summary>
        public float ComputeSize(float aspect)
        {
            if (world == null) return _camera != null ? _camera.orthographicSize : 1f;

            aspect = Mathf.Max(aspect, 0.0001f);
            float ppu = Mathf.Max(world.PixelsPerUnit, 0.0001f);

            // orthographicSize to POŁOWA wysokości kadru w jednostkach świata.
            float sizeForHeight = world.Height / ppu * 0.5f;
            float sizeForWidth = world.Width / ppu * 0.5f / aspect;

            float size = mode == FitMode.Contain
                ? Mathf.Max(sizeForHeight, sizeForWidth)
                : Mathf.Min(sizeForHeight, sizeForWidth);

            return size * (1f + margin);
        }

        private void OnValidate()
        {
            Apply();
        }
    }
}
