using UnityEngine;

namespace PixelPhysics
{
    /// <summary>Ciągła struga materiału z punktu — sypiąca się klepsydra, wyciek wody, komin dymu.</summary>
    [AddComponentMenu("Pixel Physics/Pixel Emitter")]
    public sealed class PixelEmitter : MonoBehaviour
    {
        [SerializeField] private PixelWorldBehaviour world;
        [SerializeField] private MaterialId material = MaterialId.Sand;
        [SerializeField, Min(1)] private int radius = 3;
        [SerializeField, Range(0.05f, 1f)] private float density = 0.5f;
        [Tooltip("Emisje na sekundę. Zbyt wysoka wartość zaleje siatkę szybciej, niż zdąży opaść.")]
        [SerializeField, Min(1f)] private float rate = 30f;
        [SerializeField] private bool emitting = true;

        private float _accumulator;

        public bool Emitting
        {
            get => emitting;
            set => emitting = value;
        }

        private void Reset()
        {
            world = FindFirstObjectByType<PixelWorldBehaviour>();
        }

        private void Update()
        {
            if (!emitting || world == null) return;

            _accumulator += Time.deltaTime * rate;

            // Limit na klatkę — po powrocie z pauzy nie chcemy wysypać setek porcji naraz.
            int bursts = Mathf.Min(Mathf.FloorToInt(_accumulator), 8);
            if (bursts <= 0) return;

            _accumulator -= bursts;

            for (int i = 0; i < bursts; i++)
            {
                world.PaintAtWorld(transform.position, radius, material, density);
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = emitting ? new Color(1f, 0.8f, 0.2f, 0.8f) : new Color(0.5f, 0.5f, 0.5f, 0.5f);
            float r = world != null ? radius / world.PixelsPerUnit : 0.2f;
            Gizmos.DrawWireSphere(transform.position, Mathf.Max(r, 0.05f));
        }
    }
}
