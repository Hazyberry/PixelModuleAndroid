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
        private readonly bool[] _renderDirty;   // chunki do przerysowania — zatrzask, kasuje go dopiero renderer
        private readonly int[] _materialCount;  // ile komórek ma dany materiał — utrzymywane na bieżąco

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
            _renderDirty = new bool[ChunksX * ChunksY];
            _materialCount = new int[PixelMaterials.Count];
            _materialCount[0] = _cells.Length;
            _rng = new XorShift32(seed);
        }

        // ---------------------------------------------------------------- dostęp

        public int Index(int x, int y) => y * Width + x;

        public bool InBounds(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

        public PixelCell GetCell(int x, int y) => InBounds(x, y) ? _cells[Index(x, y)] : PixelCell.Empty;

        public byte GetMaterial(int x, int y) => InBounds(x, y) ? _cells[Index(x, y)].Material : (byte)0;

        public bool IsEmpty(int x, int y) => InBounds(x, y) && _cells[Index(x, y)].Material == 0;

        /// <summary>
        /// Jedyne miejsce, w którym komórka zmienia materiał — stąd liczniki są zawsze aktualne.
        /// Relocate świadomie tędy nie idzie: zamienia dwie komórki miejscami, więc sumy się nie zmieniają.
        /// </summary>
        private void WriteCell(int index, PixelCell value)
        {
            byte was = _cells[index].Material;
            if (was != value.Material)
            {
                if (was < _materialCount.Length) _materialCount[was]--;
                if (value.Material < _materialCount.Length) _materialCount[value.Material]++;
            }

            _cells[index] = value;
        }

        public void SetCell(int x, int y, MaterialId material)
        {
            if (!InBounds(x, y)) return;

            PixelMaterialDef def = PixelMaterials.Get((byte)material);
            PixelCell c = default;
            c.Material = (byte)material;
            c.ColorSeed = (byte)_rng.NextInt(256);
            c.Life = def.Lifetime;

            WriteCell(Index(x, y), c);
            MarkDirty(x, y);
        }

        /// <summary>Ile komórek zajmuje dany materiał. Licznik jest utrzymywany na bieżąco, więc to O(1).</summary>
        public int CountMaterial(MaterialId material)
        {
            byte id = (byte)material;
            return id < _materialCount.Length ? _materialCount[id] : 0;
        }

        /// <summary>Ile komórek danego materiału leży w prostokącie. Skanuje tylko podany obszar.</summary>
        public int CountMaterialInRect(MaterialId material, int x0, int y0, int w, int h)
        {
            byte id = (byte)material;
            int n = 0;

            int xEnd = Mathf.Min(x0 + w, Width);
            int yEnd = Mathf.Min(y0 + h, Height);

            for (int y = Mathf.Max(y0, 0); y < yEnd; y++)
                for (int x = Mathf.Max(x0, 0); x < xEnd; x++)
                    if (_cells[y * Width + x].Material == id) n++;

            return n;
        }

        /// <summary>Kasuje z prostokąta komórki danego materiału. Zwraca, ile ich usunięto.</summary>
        public int RemoveMaterialInRect(MaterialId material, int x0, int y0, int w, int h)
        {
            byte id = (byte)material;
            int n = 0;

            int xEnd = Mathf.Min(x0 + w, Width);
            int yEnd = Mathf.Min(y0 + h, Height);

            for (int y = Mathf.Max(y0, 0); y < yEnd; y++)
            {
                for (int x = Mathf.Max(x0, 0); x < xEnd; x++)
                {
                    int i = y * Width + x;
                    if (_cells[i].Material != id) continue;

                    WriteCell(i, PixelCell.Empty);
                    MarkDirty(x, y);
                    n++;
                }
            }

            return n;
        }

        /// <summary>
        /// Wypełnia koło o zadanym promieniu. Materiał Empty działa jak gumka.
        /// Zwraca liczbę komórek, które faktycznie zmieniły materiał — na tym opiera się limit piasku
        /// w grze, bo malowanie w miejsce już zajęte tym samym materiałem nie ma kosztu.
        /// </summary>
        public int Paint(int centerX, int centerY, int radius, MaterialId material, float density = 1f)
        {
            return PaintUpTo(centerX, centerY, radius, material, int.MaxValue, density);
        }

        /// <summary>
        /// Wypełnia koło, ale postawi najwyżej <paramref name="budget"/> komórek. Zwraca, ile postawiło.
        /// </summary>
        public int PaintUpTo(int centerX, int centerY, int radius, MaterialId material, int budget, float density = 1f)
        {
            if (budget <= 0) return 0;
            if (radius < 1) radius = 1;

            int r2 = radius * radius;
            byte id = (byte)material;
            int placed = 0;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (placed >= budget) return placed;
                    if (dx * dx + dy * dy > r2) continue;
                    if (density < 1f && _rng.NextFloat() > density) continue;

                    int x = centerX + dx, y = centerY + dy;
                    if (!InBounds(x, y)) continue;
                    if (_cells[Index(x, y)].Material == id) continue;

                    SetCell(x, y, material);
                    placed++;
                }
            }

            return placed;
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
            Array.Clear(_materialCount, 0, _materialCount.Length);
            _materialCount[0] = _cells.Length;
            for (int i = 0; i < _activeNext.Length; i++) _activeNext[i] = true;
            for (int i = 0; i < _renderDirty.Length; i++) _renderDirty[i] = true;
        }

        // ---------------------------------------------------------------- chunki

        private void MarkChunk(int cx, int cy)
        {
            if (cx < 0 || cx >= ChunksX || cy < 0 || cy >= ChunksY) return;
            int i = cy * ChunksX + cx;
            _activeNext[i] = true;
            _renderDirty[i] = true;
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

        /// <summary>
        /// Czy chunk wymaga przerysowania. Flaga jest zatrzaskiem: podnosi ją każda zmiana,
        /// a zdejmuje wyłącznie renderer przez <see cref="ClearRedraw"/>. Odczytywanie zamiast tego
        /// flag symulacji gubiłoby zmiany, gdy na jedną klatkę przypada kilka kroków — chunk zdążyłby
        /// zasnąć, zanim renderer w ogóle na niego spojrzał, i piksele zostawałyby nieaktualne.
        /// </summary>
        public bool NeedsRedraw(int cx, int cy)
        {
            if (cx < 0 || cx >= ChunksX || cy < 0 || cy >= ChunksY) return false;
            return _renderDirty[cy * ChunksX + cx];
        }

        /// <summary>Zdejmuje flagę przerysowania — woła to renderer po odrysowaniu chunka.</summary>
        public void ClearRedraw(int cx, int cy)
        {
            if (cx < 0 || cx >= ChunksX || cy < 0 || cy >= ChunksY) return;
            _renderDirty[cy * ChunksX + cx] = false;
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

        private bool IsLiquidAt(int x, int y)
        {
            if (!InBounds(x, y)) return false;
            byte m = _cells[Index(x, y)].Material;
            return m != 0 && PixelMaterials.Get(m).Behaviour == MaterialBehaviour.Liquid;
        }

        /// <summary>
        /// Ziarno stykające się z cieczyą znika, oddając jej swój pęd jako bryzg.
        /// Sprawdzamy całe 4-sąsiedztwo, nie tylko komórkę pod spodem: inaczej ziarno leżące
        /// na lustrze wody albo dosunięte do niego z boku zostawałoby tam na zawsze.
        /// </summary>
        private bool TryDissolveInLiquid(int x, int y, int idx, PixelCell c)
        {
            int lx, ly;

            if (IsLiquidAt(x, y - 1)) { lx = x; ly = y - 1; }
            else if (IsLiquidAt(x - 1, y)) { lx = x - 1; ly = y; }
            else if (IsLiquidAt(x + 1, y)) { lx = x + 1; ly = y; }
            else if (IsLiquidAt(x, y + 1)) { lx = x; ly = y + 1; }
            else return false;

            WriteCell(idx, PixelCell.Empty);
            MarkDirty(x, y);

            Splash(lx, ly, Mathf.Abs(c.VelocityY));
            return true;
        }

        /// <summary>
        /// Wbija w ciecz pęd skierowany w górę. Podnosi się tylko to, co ma nad sobą wolne miejsce,
        /// bo ciecz nie wchodzi w ciecz o tej samej gęstości — więc bryzga sama powierzchnia.
        /// </summary>
        public void Splash(int x, int y, float impactSpeed, int radius = 2)
        {
            if (impactSpeed <= 0f) return;

            for (int dy = 0; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (!InBounds(nx, ny)) continue;

                    int i = Index(nx, ny);
                    byte m = _cells[i].Material;
                    if (m == 0) continue;

                    PixelMaterialDef d = PixelMaterials.Get(m);
                    if (d.Behaviour != MaterialBehaviour.Liquid || d.SplashStrength <= 0f) continue;

                    float falloff = 1f / (1f + dx * dx + dy * dy);
                    float up = impactSpeed * d.SplashStrength * falloff * (0.6f + 0.8f * _rng.NextFloat());

                    if (up > _cells[i].VelocityY)
                    {
                        _cells[i].VelocityY = up;
                        _cells[i].VelocityX = (_rng.NextFloat() - 0.5f) * up * 0.5f;
                        MarkDirty(nx, ny);
                    }
                }
            }
        }

        private void UpdatePowder(int x, int y, int idx, float dt)
        {
            PixelCell c = _cells[idx];
            PixelMaterialDef def = PixelMaterials.Get(c.Material);

            if (def.DissolvesInLiquid && TryDissolveInLiquid(x, y, idx, c)) return;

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

            // Dodatnia prędkość to bryzg po uderzeniu — kropla leci wtedy w górę, pod prąd skanu.
            // Chroni ją przed drugim ruchem w tym samym kroku ten sam _lastStep co gaz.
            int stepY = c.VelocityY > 0f ? 1 : -1;

            for (int s = 0; s < steps; s++)
            {
                int ny = cy + stepY;
                if (ny < 0 || ny >= Height) { blocked = true; break; }

                if (CanOccupy(def.Density, ny * Width + cx))
                {
                    Relocate(ref cur, ref cx, ref cy, cx, ny);
                    continue;
                }

                // W locie w górę nie ślizgamy się po skosie: kropla ma wyhamować i spaść z powrotem,
                // a nie rozlaźć się po suficie.
                if (stepY > 0) { blocked = true; break; }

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
                bool wasRising = c.VelocityY > 0f;
                c.VelocityY = 0f;

                // Kropla, która właśnie wyhamowała lot w górę, nie rozlewa się — ma spaść z powrotem.
                // Bez tego bryzg rozpłaszczałby się w powietrzu w poziomą kreskę.
                if (wasRising)
                {
                    _cells[cur] = c;
                    _lastStep[cur] = _step;
                    return;
                }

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
                    WriteCell(idx, PixelCell.Empty);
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
