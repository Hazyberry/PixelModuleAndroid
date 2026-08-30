# PixelModuleAndroid

Moduł fizyki pikseli typu *falling sand* dla Unity, docelowo na Androida.

## Konfiguracja projektu

Wartości odczytane z `ProjectSettings/` i `Packages/manifest.json` — trzymaj się ich przy pisaniu kodu:

| Element | Wartość | Konsekwencja |
|---|---|---|
| Unity | `6000.3.12f1` | dostępne `FindFirstObjectByType`, `Awaitable` itd. |
| Render pipeline | URP `17.3.0`, szablon 2D | `SpriteRenderer` działa bez dodatkowego materiału |
| Active Input Handling | `1` = **wyłącznie nowy Input System** (`com.unity.inputsystem` 1.19.0) | stare API `Input.GetMouseButton()` **rzuca wyjątkiem** — zawsze `UnityEngine.InputSystem` |
| Color space | Linear | tekstury tworzone jako sRGB (domyślne `linear: false`) |
| Burst / Collections / Mathematics | **brak w manifeście** | symulacja na zwykłych tablicach C#, bez `NativeArray` i `[BurstCompile]` |

Nie dodawaj pakietów bez pytania — Burst byłby naturalnym krokiem optymalizacyjnym, ale to decyzja właściciela projektu.

## Czego dotyczy moduł

Cel ustalony z użytkownikiem: **cząstki-piksele z własną fizyką, zachowujące się jak ziarenka piasku, z kolizjami.**

Kluczowa decyzja projektowa: to **nie jest** czysty automat komórkowy. Każda komórka (`PixelCell`) niesie własną prędkość, więc realnie przyspiesza w locie i w jednym kroku symulacji pokonuje kilka komórek, zderzając się z tym, co napotka. Dzięki temu piasek spada z rozpędem zamiast pełzać po jednej komórce na klatkę.

## Architektura

```
Assets/PixelPhysics/
  Runtime/
    PixelMaterials.cs       definicje materiałów: zachowanie, kolor, gęstość, dyspersja
    PixelCell.cs            struktura ziarna (materiał, prędkość, flagi) + XorShift32
    PixelWorld.cs           siatka + solver — RDZEŃ MODUŁU
    PixelWorldRenderer.cs   siatka -> Texture2D (Point filter) -> SpriteRenderer
    PixelWorldBehaviour.cs  spięcie ze sceną, stały krok czasowy, konwersja współrzędnych
    PixelBrush.cs           malowanie myszą i dotykiem
    PixelEmitter.cs         ciągła struga materiału
  Editor/
    PixelPhysicsMenu.cs     GameObject -> 2D Object -> Pixel Physics World
```

Brak plików `.asmdef` — wszystko kompiluje się do `Assembly-CSharp`. To celowe: dzięki temu `ENABLE_INPUT_SYSTEM` działa bez ręcznego dopinania referencji do assembly. Jeśli kiedyś dojdzie asmdef, trzeba dodać referencję do `Unity.InputSystem` i `versionDefines`.

## Zasady, na których stoi solver

Zmiany w `PixelWorld.cs` łatwo psują jedną z nich — sprawdź, zanim coś ruszysz:

1. **Chunki zasypiają.** `MarkDirty` woła wyłącznie `Relocate`, przy faktycznym ruchu. Bezwarunkowe budzenie chunka na końcu aktualizacji sprawia, że osiadły stos wskrzesza się co krok i optymalizacja przestaje istnieć. Wyjątek: gaz budzi się zawsze, bo musi odliczać czas życia nawet w szczelnym zamknięciu.
2. **Skan zmienia kierunek co krok** (`_scanRight`). Inaczej piasek systematycznie dryfuje w jedną stronę.
3. **`_lastStep` blokuje podwójny ruch.** Komórka przesunięta w danym kroku nie może zostać przetworzona ponownie, gdy skan do niej dojdzie.
4. **Ruch po skosie wymaga wolnego boku.** Bez tego warunku ziarno przecieka przez róg ściany po przekątnej.
5. **`Relocate` zamienia zawartość, nie kasuje jej.** Dzięki temu piasek tonący w wodzie wypycha ją w górę.
6. **Iteracja od dołu do góry.** Powder i liquid opadają, więc cel ruchu jest już przetworzony; gaz idzie pod prąd, ale chroni go `_lastStep`.

## Środowisko pracy

Moduł powstał w sesji Claude Code **w chmurze**, bez dostępu do Edytora Unity — kod nie został skompilowany ani uruchomiony. Jeśli czytasz to lokalnie: sprawdź konsolę Unity i przetestuj scenę, zanim uznasz moduł za działający.

Projekt Unity leży u użytkownika w `HazyGD/pixelmoduleandroid`.

## Stan i dalsze kroki

Zrobione: materiały, solver (piasek, żwir, kamień, woda, dym), renderer, komponenty sceny, pędzel, emiter, menu Edytora.

Niezrobione, w kolejności sensownej do podjęcia:
- weryfikacja kompilacji i zachowania w Play Mode
- kolizje ze światem Unity (stemplowanie `Collider2D` / sprite'ów do siatki jako `Stone`)
- reakcja zwrotna: `Rigidbody2D` odczytujące siatkę
- ogień i materiały palne (`MaterialBehaviour` ma miejsce na kolejne klasy zachowań)
- optymalizacja pod Androida: Burst + Jobs na chunkach, ewentualnie compute shader
