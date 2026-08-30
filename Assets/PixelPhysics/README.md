# Pixel Physics

Fizyka pikseli typu *falling sand* dla Unity 6 / URP 2D. Bez zewnętrznych zależności.

## Szybki start

1. `GameObject → 2D Object → Pixel Physics World`. Powstaje obiekt z `SpriteRenderer`,
   `PixelWorldBehaviour` i `PixelBrush`.
2. Ustaw kamerę tak, by obejmowała siatkę. Przy domyślnych `256 × 256` i `Pixels Per Unit = 32`
   świat ma 8 × 8 jednostek, a jego lewy dolny róg leży dokładnie w `transform.position`
   (pivot sprite'a jest w rogu, nie na środku).
3. Play. Lewy przycisk myszy sypie piasek, prawy działa jak gumka.

Sterowanie pędzlem: klawisze `1`–`5` zmieniają materiał (piasek, woda, kamień, żwir, dym),
kółko myszy zmienia promień, `C` czyści siatkę. Na Androidzie działa dotyk.

## Parametry

**PixelWorldBehaviour**

| Pole | Znaczenie |
|---|---|
| `Width` / `Height` | rozmiar siatki w komórkach. Czytane przy `Awake` — zmiana wymaga restartu Play Mode |
| `Pixels Per Unit` | ile komórek przypada na jednostkę świata; wyżej = drobniejsze ziarno |
| `Simulation Rate` | kroków symulacji na sekundę, niezależnie od klatkażu |
| `Max Steps Per Frame` | limit nadrabiania zaległości; chroni przed spiralą śmierci |
| `Gravity` | przyspieszenie w komórkach/s², ujemne = w dół |
| `Max Fall Speed` | limit prędkości; zbyt wysoki pozwala ziarnom przeskakiwać cienkie ściany |
| `Border Walls` | kamienna rama wokół siatki |

**Materiały** definiuje `PixelMaterials.cs`. Żeby dodać własny: dopisz wartość do `MaterialId`
i wpis do tablicy `Defs` — kolejność musi się zgadzać, bo indeksem jest wartość enuma.

Sterowanie zachowaniem sypkiego materiału: `SlideRetention` mówi, ile prędkości pionowej
zostaje po ześlizgu po skosie. Niższa wartość daje stromszy, bardziej „kamienisty" stos —
stąd różnica między piaskiem (`0.45`) a żwirem (`0.15`).

## API

```csharp
var world = GetComponent<PixelWorldBehaviour>();

world.PaintAtWorld(transform.position, radius: 8, MaterialId.Sand, density: 0.6f);
world.World.SetCell(x, y, MaterialId.Stone);
world.World.FillRect(0, 0, 64, 4, MaterialId.Stone);
world.World.Clear();

Vector2Int cell = world.WorldToCell(somePoint);
Vector3 point  = world.CellToWorld(cell.x, cell.y);
byte material  = world.World.GetMaterial(cell.x, cell.y);
```

## Wydajność

Siatka dzieli się na chunki 32 × 32. Chunk, w którym nic się nie ruszyło, jest w całości
pomijany — zarówno przez solver, jak i przy przerysowywaniu tekstury. Osiadły stos piasku
kosztuje więc niemal zero.

Punkt odniesienia: `256 × 256` to 65 tys. komórek i przy typowym obciążeniu działa płynnie
na jednym wątku. Przy `512 × 512` i dużej liczbie ruchomego materiału warto sięgnąć po Burst
i Jobs — moduł celowo nie zakłada tych pakietów, żeby wchodził do projektu bez zależności.

Symulacja jest deterministyczna dla zadanego `seed`, o ile kroki mają stały `dt` — a mają,
bo `PixelWorldBehaviour` używa akumulatora ze stałym krokiem.
