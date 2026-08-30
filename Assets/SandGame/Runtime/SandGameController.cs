using System;
using UnityEngine;
using PixelPhysics;

namespace SandGame
{
    /// <summary>
    /// Pętla rozgrywki jednego poziomu: buduje mapę, wypuszcza piasek, pilnuje stref i liczy życia.
    /// Trzyma cały stan poziomu w jednym miejscu, żeby edytor poziomów miał później co zapisywać.
    /// </summary>
    [AddComponentMenu("Sand Game/Sand Game Controller")]
    public sealed class SandGameController : MonoBehaviour
    {
        public enum GameState
        {
            /// <summary>Mapa zbudowana, piasek stoi. Gracz układa swoje pomoce.</summary>
            Building = 0,

            /// <summary>Piasek leci, gracz już nie ingeruje.</summary>
            Running = 1,

            Won = 2,
            Lost = 3,
        }

        [Header("Świat")]
        [SerializeField] private PixelWorldBehaviour world;

        [Header("Mapa")]
        [Tooltip("Grubość kamiennych ścian i podłogi w komórkach.")]
        [SerializeField, Min(0)] private int wallThickness = 3;

        [Tooltip("Grubość warstwy wody na dnie mapy, w komórkach. Woda nie jest spawnowana w trakcie gry.")]
        [SerializeField, Min(0)] private int waterDepth = 10;

        [Header("Zasady")]
        [SerializeField, Min(1)] private int lives = 3;

        [Tooltip("Ile sekund po stracie życia strefa nie zabiera kolejnego. Bez tego jedna struga " +
                 "zjadłaby wszystkie życia w ułamku sekundy.")]
        [SerializeField, Min(0f)] private float lifeLossCooldown = 1f;

        [Tooltip("Ile sekund piasek musi stać nieruchomo po wyczerpaniu zapasu, żeby uznać poziom za zaliczony.")]
        [SerializeField, Min(0.1f)] private float settleTime = 1.5f;

        [Header("Automatyka")]
        [Tooltip("Startuje poziom od razu, bez fazy układania klocków. Wygodne przy testach.")]
        [SerializeField] private bool autoPlay;

        private SandSource[] _sources;
        private SandHazardZone[] _hazards;
        private SandBlock[] _blocks;

        private float _lifeLossTimer;
        private float _settleTimer;
        private int _lastSandCount = -1;

        public GameState State { get; private set; } = GameState.Building;
        public int Lives { get; private set; }
        public int SandRemaining { get; private set; }
        public int SandBudget { get; private set; }

        /// <summary>Ile ziaren wpadło do stref przez cały poziom — także te, za które nie poszło życie.</summary>
        public int LeakedGrains { get; private set; }

        public event Action<GameState> StateChanged;
        public event Action<int> LifeLost;

        private void Awake()
        {
            if (world == null) world = FindFirstObjectByType<PixelWorldBehaviour>();

            _sources = FindObjectsByType<SandSource>(FindObjectsSortMode.None);
            _hazards = FindObjectsByType<SandHazardZone>(FindObjectsSortMode.None);
            _blocks = FindObjectsByType<SandBlock>(FindObjectsSortMode.None);
        }

        private void Start()
        {
            BuildLevel();
            if (autoPlay) Play();
        }

        // ---------------------------------------------------------------- sterowanie

        /// <summary>Stawia mapę od zera i wraca do fazy układania.</summary>
        public void BuildLevel()
        {
            if (world == null || world.World == null) return;

            PixelWorld w = world.World;
            w.Clear();

            BuildWalls(w);
            BuildWater(w);

            foreach (SandBlock block in _blocks)
            {
                if (block != null && block.isActiveAndEnabled) block.Stamp();
            }

            SandBudget = 0;
            foreach (SandSource source in _sources)
            {
                if (source == null) continue;
                source.ResetSource();
                SandBudget += source.SandBudget;
            }

            foreach (SandHazardZone hazard in _hazards)
            {
                if (hazard != null) hazard.ResetCounters();
            }

            Lives = lives;
            SandRemaining = SandBudget;
            LeakedGrains = 0;
            _lifeLossTimer = 0f;
            _settleTimer = 0f;
            _lastSandCount = -1;

            SetState(GameState.Building);
        }

        /// <summary>Kończy układanie i puszcza piasek. Od tego momentu poziom rozgrywa się sam.</summary>
        public void Play()
        {
            if (State != GameState.Building) return;
            SetState(GameState.Running);
        }

        public void Restart() => BuildLevel();

        // ---------------------------------------------------------------- budowa mapy

        private void BuildWalls(PixelWorld w)
        {
            if (wallThickness <= 0) return;

            int t = Mathf.Min(wallThickness, Mathf.Min(w.Width, w.Height) / 2);
            w.FillRect(0, 0, w.Width, t, MaterialId.Stone);          // podłoga
            w.FillRect(0, 0, t, w.Height, MaterialId.Stone);         // lewa
            w.FillRect(w.Width - t, 0, t, w.Height, MaterialId.Stone); // prawa
        }

        private void BuildWater(PixelWorld w)
        {
            if (waterDepth <= 0) return;

            int t = Mathf.Min(wallThickness, Mathf.Min(w.Width, w.Height) / 2);
            int inner = w.Width - 2 * t;
            if (inner <= 0) return;

            w.FillRect(t, t, inner, waterDepth, MaterialId.Water);
        }

        // ---------------------------------------------------------------- pętla

        private void Update()
        {
            if (State != GameState.Running || world == null || world.World == null) return;

            float dt = Time.deltaTime;

            TickSources(dt);
            TickHazards(dt);
            CheckOutcome(dt);
        }

        private void TickSources(float dt)
        {
            int remaining = 0;

            foreach (SandSource source in _sources)
            {
                if (source == null) continue;
                source.Tick(dt);
                remaining += source.Remaining;
            }

            SandRemaining = remaining;
        }

        private void TickHazards(float dt)
        {
            if (_lifeLossTimer > 0f) _lifeLossTimer -= dt;

            int leaked = 0;
            foreach (SandHazardZone hazard in _hazards)
            {
                if (hazard != null && hazard.isActiveAndEnabled) leaked += hazard.CollectLeakedSand(MaterialId.Sand);
            }

            if (leaked <= 0) return;

            LeakedGrains += leaked;

            // Życie schodzi za zdarzenie, nie za ziarno: nieprzerwana struga kosztuje jedno życie
            // na okno cooldownu, a pojedyncze przeciekające ziarno — dokładnie jedno.
            if (_lifeLossTimer > 0f) return;

            _lifeLossTimer = lifeLossCooldown;
            Lives--;
            LifeLost?.Invoke(Lives);

            if (Lives <= 0)
            {
                Lives = 0;
                SetState(GameState.Lost);
            }
        }

        private void CheckOutcome(float dt)
        {
            if (State != GameState.Running) return;
            if (SandRemaining > 0) return;

            int sand = world.World.CountMaterial(MaterialId.Sand);

            // Cały piasek rozpuścił się w wodzie — nie ma na co czekać.
            if (sand == 0)
            {
                SetState(GameState.Won);
                return;
            }

            // Reszta leży nieruchomo dość długo, żeby uznać, że już nigdzie nie spadnie.
            if (sand == _lastSandCount)
            {
                _settleTimer += dt;
                if (_settleTimer >= settleTime) SetState(GameState.Won);
                return;
            }

            _lastSandCount = sand;
            _settleTimer = 0f;
        }

        private void SetState(GameState next)
        {
            if (State == next) return;

            State = next;
            StateChanged?.Invoke(next);
        }
    }
}
