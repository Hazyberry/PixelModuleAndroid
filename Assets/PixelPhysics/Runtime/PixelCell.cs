namespace PixelPhysics
{
    /// <summary>
    /// Pojedyncze ziarno. Trzyma własną prędkość, więc nie jest to czysty automat komórkowy —
    /// piksel realnie przyspiesza w locie i pokonuje po kilka komórek na krok symulacji.
    /// </summary>
    public struct PixelCell
    {
        public byte Material;
        public byte ColorSeed;   // stały per-piksel szum koloru, żeby stos nie był płaską plamą
        public byte Flags;
        public ushort Life;      // pozostałe kroki życia (gazy)
        public float VelocityX;
        public float VelocityY;

        public const byte FlagFreeFalling = 1 << 0;
        public const byte FlagPreferRight = 1 << 1;

        public bool FreeFalling
        {
            get => (Flags & FlagFreeFalling) != 0;
            set => Flags = value ? (byte)(Flags | FlagFreeFalling) : (byte)(Flags & ~FlagFreeFalling);
        }

        public bool PreferRight
        {
            get => (Flags & FlagPreferRight) != 0;
            set => Flags = value ? (byte)(Flags | FlagPreferRight) : (byte)(Flags & ~FlagPreferRight);
        }

        public bool IsEmpty => Material == 0;

        public static readonly PixelCell Empty = default;
    }

    /// <summary>Szybki, deterministyczny RNG. Symulacja odpala go setki tysięcy razy na sekundę.</summary>
    public struct XorShift32
    {
        private uint _state;

        public XorShift32(uint seed)
        {
            _state = seed == 0u ? 2463534242u : seed;
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        public int NextInt(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(NextUInt() % (uint)maxExclusive);

        public bool NextBool() => (NextUInt() & 1u) != 0u;

        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);
    }
}
