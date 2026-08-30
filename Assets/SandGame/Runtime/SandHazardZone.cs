using UnityEngine;
using PixelPhysics;

namespace SandGame
{
    /// <summary>
    /// Zielony kwadrat, do którego piasek wpaść nie może. Świadomie NIE jest materiałem siatki —
    /// gdyby nim był, zatrzymywałby piasek zamiast go wpuszczać. To pusty obszar pilnowany co klatkę,
    /// a pod siatką leży sam kolorowy prostokąt.
    /// </summary>
    [AddComponentMenu("Sand Game/Sand Hazard Zone")]
    public sealed class SandHazardZone : SandGridElement
    {
        [SerializeField] private Color zoneColor = new Color(0.25f, 0.85f, 0.35f, 1f);
        [Tooltip("Rysuje kwadrat pod siatką. Wyłącz, jeśli chcesz podłożyć własną grafikę.")]
        [SerializeField] private bool drawZone = true;
        [SerializeField] private int sortingOrder = -1;

        private SpriteRenderer _view;
        private Sprite _sprite;
        private Texture2D _texture;
        private Material _material;
        private bool _viewDirty = true;

        public Color ZoneColor => zoneColor;

        /// <summary>Ile ziaren wpadło do strefy przez cały poziom.</summary>
        public int TotalLeaked { get; private set; }

        private void OnEnable() => _viewDirty = true;

        private void OnDisable() => DestroyView();

        private void OnDestroy() => DestroyView();

        // Grafika powstaje wylacznie w Update. Unity zabrania tworzenia obiektow w OnValidate
        // i w trakcie Awake, a tam wlasnie trafialoby SyncView wolane wprost z tych metod.
        private void Update()
        {
            if (_viewDirty || _view == null) SyncView();
        }

        private void OnValidate() => _viewDirty = true;

        /// <summary>
        /// Zabiera ze strefy piasek, który do niej wpadł, i zwraca jego ilość. Ziarna kasujemy,
        /// żeby jedno wpadnięcie liczyło się raz — inaczej ta sama garść naliczałaby stratę co klatkę.
        /// </summary>
        public int CollectLeakedSand(MaterialId material)
        {
            if (world == null || world.World == null) return 0;

            RectInt r = GetCellRect();
            int leaked = world.World.RemoveMaterialInRect(material, r.xMin, r.yMin, r.width, r.height);
            TotalLeaked += leaked;
            return leaked;
        }

        public void ResetCounters() => TotalLeaked = 0;

        // ---------------------------------------------------------------- grafika

        private void SyncView()
        {
            _viewDirty = false;

            if (!drawZone || world == null)
            {
                DestroyView();
                return;
            }

            EnsureView();

            _view.color = zoneColor;
            _view.sortingOrder = sortingOrder;

            Vector2 size = GetWorldSize();
            _view.transform.position = GetSnappedCenter();
            _view.transform.rotation = Quaternion.identity;
            _view.transform.localScale = new Vector3(size.x, size.y, 1f);
        }

        private void EnsureView()
        {
            if (_view != null) return;

            // Obiekt pomocniczy trzymamy poza sceną zapisaną na dysku: ma powstawać na nowo
            // przy każdym wejściu w tryb gry i nie zaśmiecać hierarchii poziomu.
            var go = new GameObject("HazardZoneView")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            go.transform.SetParent(transform, false);

            _texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            _texture.SetPixel(0, 0, Color.white);
            _texture.Apply();

            // pixelsPerUnit = 1 przy teksturze 1x1 daje sprite'a o boku dokładnie jednej jednostki,
            // więc localScale jest wprost rozmiarem strefy w jednostkach świata.
            _sprite = Sprite.Create(_texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            _sprite.hideFlags = HideFlags.DontSave;

            _view = go.AddComponent<SpriteRenderer>();
            _view.sprite = _sprite;

            // Bez tego kwadrat idzie przez oswietlenie 2D i wychodzi czarny zamiast zielonego.
            _material = PixelSpriteMaterials.CreateUnlit("HazardZoneUnlit");
            if (_material != null) _view.sharedMaterial = _material;
        }

        private void DestroyView()
        {
            if (_view != null) Discard(_view.gameObject);
            Discard(_sprite);
            Discard(_texture);
            Discard(_material);

            _view = null;
            _sprite = null;
            _texture = null;
            _material = null;
        }

        private static void Discard(Object obj)
        {
            if (obj == null) return;

            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        protected override Color GizmoColor => zoneColor;
    }
}
