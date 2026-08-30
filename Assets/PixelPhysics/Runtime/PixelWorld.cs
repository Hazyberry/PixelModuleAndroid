using System;
using UnityEngine;

namespace PixelPhysics
{
    /// <summary>
    /// Siatka pikseli wraz z solverem. Nie jest to czysty automat komórkowy: każde ziarno
    /// niesie własną prędkość, więc realnie przyspiesza podczas spadania i w jednym kroku
    /// symulacji pokonuje po kilka komórek, zderzając się z tym, co napotka po drodze.
    ///
    /// Wydajność opiera się na chunkach z flagą aktywności — obszary, w których nic się nie
    /// zmieniło (osiadły stos piasku), są całkowicie pomijane.
    /// </summary>
    public sealed class PixelWorld
    {
        public const int ChunkSize = 32;
        private const int ChunkShift = 5;   // log2(ChunkSize)
        private const int ChunkMask = ChunkSize - 1;

        public readonly int Width;
        public readonly int Height;
        public readonly int ChunksX;
        public readonly int ChunksY;

        private readonly PixelCell[] _cells;
        private readonly uint[] _lastStep;      // znacznik kroku — chroni przed dwukrotnym ruchem tej samej komórki
        private bool[] _activeNow;              // chunki do przeliczenia w tym kroku
        private bool[] _activeNext;             // chunki dotknięte zmianą, do przeliczenia w następnym

        private XorShift32 _rng;
        private uint _step;
        private bool _scanRight;

        /// <summary>Przyspieszenie w komórkach/s². Wartość ujemna = w dół.</summary>
        public float Gravity = -320f;

        /// <summary>Ograniczenie prędkości spadania w komórkach/s. Chroni przed przeskakiwaniem cienkich ścian.</summary>
        public float MaxFallSpeed = 300f;

        public PixelWorld(int width, int height, uint seed = 12345u)
        {
            Width = Mathf.Max(1, width);
            Height = Mathf.Max(1, height);
            ChunksX = (Width + ChunkSize - 1) >> ChunkShift;
            ChunksY = (Height + ChunkSize - 1) >> ChunkShift;

            _cells = new PixelCell[Width * Height];
            _lastStep = new uint[Width * Height];
            _activeNow = new bool[ChunksX * ChunksY];
            _activeNext = new bool[ChunksX * ChunksY];
            _rng = new XorShift32(seed);
        }

        // ---------------------------------------------------------------- dostęp

        public int Index(int x, int y) => y * Width + x;

        public bool InBounds(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

        public PixelCell GetCell(int x, int y) => InBounds(x, y) ? _cells[Index(x, y)] : PixelCell.Empty;

        public byte GetMaterial(int x, int y) => InBounds(x, y) ? _cells[Index(x, y)].Material : (byte)0;

        public bool IsEmpty(int x, int y) => InBounds(x, y) && _cells[Index(x, y)].Material == 0;

        public void SetCell(int x, int y, MaterialId material)
        {
            if (!InBounds(x, y)) return;

            PixelMaterialDef def = PixelMaterials.Get((byte)material);
            PixelCell c = default;
            c.Material = (byte)material;
            c.ColorSeed = (byte)_rng.NextInt(256);
            c.Life = def.Lifetime;

            _cells[Index(x, y)] = c;
            MarkDirty(x, y);
        }

        /// <summary>Wypełnia koło o zadanym promieniu. Materiał Empty działa jak gumka.</summary>
        public void Paint(int centerX, int centerY, int radius, MaterialId material, float density = 1f)
        {
            if (radius < 1) radius = 1;
            int r2 = radius * radius;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy > r2) continue;
                    if (density < 1f && _rng.NextFloat() > density) continue;
                    SetCell(centerX + dx, centerY + dy, material);
                }
            }
        }

        public void FillRect(int x0, int y0, int w, int h, MaterialId material)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++)
                    SetCell(x, y, material);
        }

        public void Clear()
        {
            Array.Clear(_cells, 0, _cells.Length);
            for (int i = 0; i < _activeNext.Length; i++) _activeNext[i] = true;
        }

        // ---------------------------------------------------------------- chunki

        private void MarkChunk(int cx, int cy)
        {
            if (cx < 0 || cx >= ChunksX || cy < 0 || cy >= ChunksY) return;
            _activeNext[cy * ChunksX + cx] = true;
        }

        /// <summary>
        /// Budzi chunk komórki, a przy zmianie na jego krawędzi także sąsiadów — inaczej
        /// osiadłe ziarno tuż za granicą chunka nie zauważyłoby, że straciło podparcie.
        /// </summary>
        private void MarkDirty(int x, int y)
        {
            int cx = x >> ChunkShift;
            int cy = y >> ChunkShift;
            MarkChunk(cx, cy);

            int lx = x & ChunkMask;
            int ly = y & ChunkMask;
            int nx = lx == 0 ? cx - 1 : (lx == ChunkMask ? cx + 1 : cx);
            int ny = ly == 0 ? cy - 1 : (ly == ChunkMask ? cy + 1 : cy);

            if (nx != cx) MarkChunk(nx, cy);
            if (ny != cy) MarkChunk(cx, ny);
            if (nx != cx && ny != cy) MarkChunk(nx, ny);
        }

        /// <summary>Czy chunk wymaga przerysowania — brany pod uwagę zarówno krok bieżący, jak i zmiany właśnie naniesione.</summary>
        public bool NeedsRedraw(int cx, int cy)
        {
            if (cx < 0 || cx >= ChunksX || cy < 0 || cy >= ChunksY) return false;
            int i = cy * ChunksX + cx;
            return _activeNow[i] || _activeNext[i];
        }

        public int ActiveChunkCount()
        {
            int n = 0;
            for (int i = 0; i < _activeNow.Length; i++) if (_activeNow[i]) n++;
            return n;
        }

        // ---------------------------------------------------------------- symulacja

        public void Step(float dt)
        {
            _step++;

            bool[] tmp = _activeNow;
            _activeNow = _activeNext;
            _activeNext = tmp;
            Array.Clear(_activeNext, 0, _activeNext.Length);

            for (int y = 0; y < Height; y++)
            {
                int chunkRow = (y >> ChunkShift) * ChunksX;

                for (int i = 0; i < Width; i++)
                {
                    // Kierunek skanowania zmienia się co krok, inaczej piasek dryfowałby w jedną stronę.
                    int x = _scanRight ? i : Width - 1 - i;

                    if (!_activeNow[chunkRow + (x >> ChunkShift)]) continue;

                    int idx = y * Width + x;
                    if (_lastStep[idx] == _step) continue;

                    byte m = _cells[idx].Material;
                    if (m == 0) continue;

                    switch (PixelMaterials.Get(m).Behaviour)
                    {
                        case MaterialBehaviour.Powder: UpdatePowder(x, y, idx, dt); break;
                        case MaterialBehaviour.Liquid: UpdateLiquid(x, y, idx, dt); break;
                        case MaterialBehaviour.Gas:    UpdateGas(x, y, idx, dt);    break;
                    }
                }
            }

            _scanRight = !_scanRight;
        }

        /// <summary>Czy materiał o zadanej gęstości może wejść w komórkę docelową (pustą lub rzadszą ciecz/gaz).</summary>
        private bool CanOccupy(float density, int targetIndex)
        {
            byte m = _cells[targetIndex].Material;
            if (m == 0) return true;

            PixelMaterialDef d = PixelMaterials.Get(m);
            if (d.Behaviour != MaterialBehaviour.Liquid && d.Behaviour != MaterialBehaviour.Gas) return false;
            return d.Density < density;
        }

        /// <summary>Gaz przeciska się przez pustkę i ciecze — stąd bąbelki dymu wynurzające się z wody.</summary>
        private bool CanOccupyGas(int targetIndex)
        {
            byte m = _cells[targetIndex].Material;
            if (m == 0) return true;
            return PixelMaterials.Get(m).Behaviour == MaterialBehaviour.Liquid;
        }

        /// <summary>
        /// Przenosi bieżącą komórkę na (nx, ny). Zawartość celu ląduje w miejscu opuszczonym,
        /// dzięki czemu piasek tonący w wodzie wypycha ją do góry zamiast ją kasować.
        /// </summary>
        private void Relocate(ref int cur, ref int cx, ref int cy, int nx, int ny)
        {
            int target = ny * Width + nx;

            _cells[cur] = _cells[target];
            if (_cells[cur].Material != 0) _lastStep[cur] = _step; // wypchnięty materiał nie rusza się drugi raz w tym kroku

            MarkDirty(cx, cy);
            MarkDirty(nx, ny);

            cur = target;
            cx = nx;
            cy = ny;
        }

        private void UpdatePowder(int x, int y, int idx, float dt)
        {
            PixelCell c = _cells[idx];
            PixelMaterialDef def = PixelMaterials.Get(c.Material);

            c.VelocityY += Gravity * dt;
            if (c.VelocityY < -MaxFallSpeed) c.VelocityY = -MaxFallSpeed;

            int steps = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(c.VelocityY) * dt));
            int cur = idx, cx = x, cy = y;
            bool settled = false;

            for (int s = 0; s < steps; s++)
            {
                int ny = cy - 1;
                if (ny < 0) { settled = true; break; }

                if (CanOccupy(def.Density, ny * Width + cx))
                {
                    Relocate(ref cur, ref cx, ref cy, cx, ny);
                    c.FreeFalling = true;
                    continue;
                }

                // Podparte od dołu — próba ześlizgu po skosie. Losowa kolejność stron
                // sprawia, że stos rozkłada się symetrycznie zamiast pochylać w jedną stronę.
                int dir = _rng.NextBool() ? 1 : -1;
                bool slid = false;

                for (int t = 0; t < 2; t++)
                {
                    int nx = cx + dir;
                    if (nx >= 0 && nx < Width)
                    {
                        // Bok też musi być wolny, inaczej ziarno przeciekłoby przez róg ściany po przekątnej.
                        if (CanOccupy(def.Density, ny * Width + nx) && CanOccupy(def.Density, cy * Width + nx))
                        {
                            Relocate(ref cur, ref cx, ref cy, nx, ny);
                            slid = true;
                            break;
                        }
                    }
                    dir = -dir;
                }

                if (!slid) { settled = true; break; }

                c.VelocityY *= def.SlideRetention;
                c.FreeFalling = true;
            }

            if (settled)
            {
                c.VelocityY = 0f;
                c.VelocityX = 0f;
                c.FreeFalling = false;
            }

            _cells[cur] = c;
            _lastStep[cur] = _step;

            // Uwaga: chunka budzi wyłącznie Relocate, przy faktycznym ruchu. Gdyby budzić go tutaj
            // bezwarunkowo, osiadły stos co krok wskrzeszałby sam siebie i nigdy by nie zasnął.
        }

        private void UpdateLiquid(int x, int y, int idx, float dt)
        {
            PixelCell c = _cells[idx];
            PixelMaterialDef def = PixelMaterials.Get(c.Material);

            c.VelocityY += Gravity * dt;
            if (c.VelocityY < -MaxFallSpeed) c.VelocityY = -MaxFallSpeed;

            int steps = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(c.VelocityY) * dt));
            int cur = idx, cx = x, cy = y;
            bool blocked = false;

            for (int s = 0; s < steps; s++)
            {
                int ny = cy - 1;
                if (ny < 0) { blocked = true; break; }

                if (CanOccupy(def.Density, ny * Width + cx))
                {
                    Relocate(ref cur, ref cx, ref cy, cx, ny);
                    continue;
                }

                int dir = _rng.NextBool() ? 1 : -1;
                bool slid = false;

                for (int t = 0; t < 2; t++)
                {
                    int nx = cx + dir;
                    if (nx >= 0 && nx < Width &&
                        CanOccupy(def.Density, ny * Width + nx) &&
                        CanOccupy(def.Density, cy * Width + nx))
                    {
                        Relocate(ref cur, ref cx, ref cy, nx, ny);
                        slid = true;
                        break;
                    }
                    dir = -dir;
                }

                if (!slid) { blocked = true; break; }
            }

            if (blocked)
            {
                c.VelocityY = 0f;

                // Rozlewanie w poziomie. Ciecz pamięta obrany kierunek, więc płynie
                // konsekwentnie zamiast drgać w miejscu.
                int dir = c.PreferRight ? 1 : -1;

                for (int t = 0; t < 2; t++)
                {
                    bool movedAny = false;

                    for (int s = 0; s < def.Dispersion; s++)
                    {
                        int nx = cx + dir;
                        if (nx < 0 || nx >= Width) break;
                        if (!CanOccupy(def.Density, cy * Width + nx)) break;

                        Relocate(ref cur, ref cx, ref cy, nx, cy);
                        movedAny = true;

                        // Po drodze otworzyła się droga w dół — priorytet ma opadanie.
                        if (cy > 0 && CanOccupy(def.Density, (cy - 1) * Width + cx)) break;
                    }

                    if (movedAny) break;

                    dir = -dir;
                    c.PreferRight = dir > 0;
                }
            }

            _cells[cur] = c;
            _lastStep[cur] = _step;
        }

        private void UpdateGas(int x, int y, int idx, float dt)
        {
            PixelCell c = _cells[idx];
            PixelMaterialDef def = PixelMaterials.Get(c.Material);

            if (def.Lifetime > 0)
            {
                if (c.Life == 0)
                {
                    _cells[idx] = PixelCell.Empty;
                    MarkDirty(x, y);
                    return;
                }
                c.Life--;
            }

            int cur = idx, cx = x, cy = y;
            int ny = cy + 1;

            if (ny < Height && CanOccupyGas(ny * Width + cx))
            {
                Relocate(ref cur, ref cx, ref cy, cx, ny);
            }
            else
            {
                int dir = _rng.NextBool() ? 1 : -1;
                bool moved = false;

                for (int t = 0; t < 2 && !moved; t++)
                {
                    int nx = cx + dir;
                    if (nx >= 0 && nx < Width)
                    {
                        if (ny < Height && CanOccupyGas(ny * Width + nx))
                        {
                            Relocate(ref cur, ref cx, ref cy, nx, ny);
                            moved = true;
                        }
                        else if (CanOccupyGas(cy * Width + nx))
                        {
                            Relocate(ref cur, ref cx, ref cy, nx, cy);
                            moved = true;
                        }
                    }
                    dir = -dir;
                }
            }

            _cells[cur] = c;
            _lastStep[cur] = _step;

            // Gaz budzimy zawsze — nawet szczelnie zamknięty musi odliczać czas życia i w końcu zniknąć.
            MarkDirty(cx, cy);
        }
    }
}
