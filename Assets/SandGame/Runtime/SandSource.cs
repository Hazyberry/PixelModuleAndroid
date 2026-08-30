using UnityEngine;
using PixelPhysics;

namespace SandGame
{
    /// <summary>
    /// Źródło piasku z policzonym zapasem. W odróżnieniu od <see cref="PixelEmitter"/> nie sypie
    /// z własnego Update — takt nadaje mu kontroler, żeby piasek nie leciał w fazie układania
    /// klocków ani po zakończeniu poziomu.
    /// </summary>
    [AddComponentMenu("Sand Game/Sand Source")]
    public sealed class SandSource : MonoBehaviour
    {
        [SerializeField] private PixelWorldBehaviour world;
        [SerializeField] private MaterialId material = MaterialId.Sand;

        [Tooltip("Zapas ziaren na cały poziom. To jest ograniczona ilość piasku.")]
        [SerializeField, Min(1)] private int sandBudget = 2500;

        [SerializeField, Min(1)] private int radius = 3;
        [SerializeField, Range(0.05f, 1f)] private float density = 0.6f;

        [Tooltip("Porcje na sekundę. Wyżej = grubsza struga.")]
        [SerializeField, Min(1f)] private float rate = 30f;

        private float _accumulator;

        /// <summary>Ile ziaren zostało do wysypania.</summary>
        public int Remaining { get; private set; }

        public int SandBudget => sandBudget;

        /// <summary>Ile ziaren faktycznie trafiło do siatki.</summary>
        public int Emitted => sandBudget - Remaining;

        public bool Exhausted => Remaining <= 0;

        private void Reset()
        {
            world = FindFirstObjectByType<PixelWorldBehaviour>();
        }

        public void ResetSource()
        {
            Remaining = sandBudget;
            _accumulator = 0f;
        }

        /// <summary>Jeden takt sypania. Zwraca liczbę ziaren postawionych w tym wywołaniu.</summary>
        public int Tick(float dt)
        {
            if (world == null || world.World == null || Remaining <= 0) return 0;

            _accumulator += dt * rate;

            // Limit porcji na wywołanie — po zatrzymaniu edytora albo zwiesie klatki
            // nie chcemy wysypać połowy zapasu w jednym momencie.
            int bursts = Mathf.Min(Mathf.FloorToInt(_accumulator), 8);
            if (bursts <= 0) return 0;

            _accumulator -= bursts;

            Vector2Int cell = world.WorldToCell(transform.position);
            int placed = 0;

            for (int i = 0; i < bursts && Remaining > 0; i++)
            {
                int n = world.World.PaintUpTo(cell.x, cell.y, radius, material, Remaining, density);
                Remaining -= n;
                placed += n;
            }

            return placed;
        }

        private void OnDrawGizmos()
        {
            float r = world != null ? radius / world.PixelsPerUnit : 0.2f;
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, Mathf.Max(r, 0.05f));

            // Kreska w dół pokazuje, gdzie poleci struga — bez niej trudno celować źródłem.
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.35f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.down * 2f);
        }
    }
}
