using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PixelPhysics
{
    /// <summary>
    /// Malowanie materiału myszą lub dotykiem. Projekt korzysta z nowego Input System
    /// (Active Input Handling = Input System Package), dlatego stare API Input jest tu
    /// wyłącznie awaryjną ścieżką dla projektów ustawionych inaczej.
    /// </summary>
    [RequireComponent(typeof(PixelWorldBehaviour))]
    [AddComponentMenu("Pixel Physics/Pixel Brush")]
    public sealed class PixelBrush : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private MaterialId material = MaterialId.Sand;
        [SerializeField, Range(1, 64)] private int radius = 6;
        [Tooltip("Gęstość wypełnienia pędzla. Poniżej 1 sypie rzadziej, co daje naturalniejszą strugę.")]
        [SerializeField, Range(0.05f, 1f)] private float density = 0.6f;
        [Tooltip("Interpolacja między klatkami — bez niej szybki ruch zostawia przerywany ślad.")]
        [SerializeField] private bool interpolateStroke = true;

        private PixelWorldBehaviour _world;
        private Vector3? _lastPaintPoint;

        public MaterialId Material
        {
            get => material;
            set => material = value;
        }

        public int Radius
        {
            get => radius;
            set => radius = Mathf.Clamp(value, 1, 64);
        }

        private void Awake()
        {
            _world = GetComponent<PixelWorldBehaviour>();
            if (targetCamera == null) targetCamera = Camera.main;
        }

        private void Update()
        {
            if (_world == null || targetCamera == null) return;

            HandleHotkeys();

            if (!TryGetPointer(out Vector2 screenPos, out bool primary, out bool secondary))
            {
                _lastPaintPoint = null;
                return;
            }

            if (!primary && !secondary)
            {
                _lastPaintPoint = null;
                return;
            }

            Vector3 world = targetCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 0f));
            world.z = _world.transform.position.z;

            MaterialId toPaint = secondary ? MaterialId.Empty : material;
            float toDensity = secondary ? 1f : density;   // gumka zawsze czyści na full

            if (interpolateStroke && _lastPaintPoint.HasValue)
            {
                PaintLine(_lastPaintPoint.Value, world, toPaint, toDensity);
            }
            else
            {
                _world.PaintAtWorld(world, radius, toPaint, toDensity);
            }

            _lastPaintPoint = world;
        }

        private void PaintLine(Vector3 from, Vector3 to, MaterialId id, float dens)
        {
            float unitsPerCell = 1f / _world.PixelsPerUnit;
            float distance = Vector3.Distance(from, to);

            // Krok równy połowie promienia pędzla — ślad wychodzi ciągły, bez zbędnych powtórzeń.
            float stepLength = Mathf.Max(unitsPerCell, radius * 0.5f * unitsPerCell);
            int steps = Mathf.Clamp(Mathf.CeilToInt(distance / stepLength), 1, 256);

            for (int i = 1; i <= steps; i++)
            {
                _world.PaintAtWorld(Vector3.Lerp(from, to, i / (float)steps), radius, id, dens);
            }
        }

        private void HandleHotkeys()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) material = MaterialId.Sand;
                if (kb.digit2Key.wasPressedThisFrame) material = MaterialId.Water;
                if (kb.digit3Key.wasPressedThisFrame) material = MaterialId.Stone;
                if (kb.digit4Key.wasPressedThisFrame) material = MaterialId.Gravel;
                if (kb.digit5Key.wasPressedThisFrame) material = MaterialId.Smoke;
                if (kb.cKey.wasPressedThisFrame) _world.World?.Clear();
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (!Mathf.Approximately(scroll, 0f)) Radius = radius + (scroll > 0f ? 1 : -1);
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Alpha1)) material = MaterialId.Sand;
            if (Input.GetKeyDown(KeyCode.Alpha2)) material = MaterialId.Water;
            if (Input.GetKeyDown(KeyCode.Alpha3)) material = MaterialId.Stone;
            if (Input.GetKeyDown(KeyCode.Alpha4)) material = MaterialId.Gravel;
            if (Input.GetKeyDown(KeyCode.Alpha5)) material = MaterialId.Smoke;
            if (Input.GetKeyDown(KeyCode.C)) _world.World?.Clear();

            float scroll = Input.mouseScrollDelta.y;
            if (!Mathf.Approximately(scroll, 0f)) Radius = radius + (scroll > 0f ? 1 : -1);
#endif
        }

        private bool TryGetPointer(out Vector2 position, out bool primary, out bool secondary)
        {
            position = default;
            primary = false;
            secondary = false;

#if ENABLE_INPUT_SYSTEM
            // Dotyk ma pierwszeństwo — na urządzeniu mobilnym Mouse.current bywa symulowany przez dotyk.
            Touchscreen touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                position = touch.primaryTouch.position.ReadValue();
                primary = true;
                return true;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                position = mouse.position.ReadValue();
                primary = mouse.leftButton.isPressed;
                secondary = mouse.rightButton.isPressed;
                return true;
            }

            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            position = Input.mousePosition;
            primary = Input.GetMouseButton(0);
            secondary = Input.GetMouseButton(1);
            return true;
#else
            return false;
#endif
        }
    }
}
