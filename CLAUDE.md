# PixelModuleAndroid

Gra logiczna typu *falling sand* na Androida, zbudowana na własnym module fizyki pikseli.

Repozytorium ma dwie warstwy i warto ich nie mieszać:

- `Assets/PixelPhysics/` — **moduł**: siatka, solver, renderer, kamera. Nic tu nie wie o grze.
- `Assets/SandGame/` — **gra**: poziomy, życia, limit piasku, strefy. Konsument modułu.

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
    PixelWorldCameraFit.cs  kamera ortograficzna dopasowana do siatki przy dowolnych proporcjach
    PixelSpriteMaterials.cs materiał bez oświetlenia — wspólny dla siatki i grafik gry
  Editor/
    PixelPhysicsMenu.cs     GameObject -> 2D Object -> Pixel Physics World
  Samples/
    Scenes/
      PixelPhysicsSandbox.unity   scena testowa: świat 192x416, ramka, emiter piasku i wody
    Prefabs/                      (pusty — miejsce na prefab gotowego świata)
```

Scena sandbox: świat 192x416 przy `pixelsPerUnit` 32 (6x13 jednostek), `borderWalls` włączone,
dwa `PixelEmitter` u góry (piasek i woda), `PixelBrush` na obiekcie świata z podpiętą kamerą.

## Warstwa gry

```
Assets/SandGame/
  Runtime/
    SandGridElement.cs      baza elementów zajmujących prostokąt komórek (pozycja z transformu)
    SandBlock.cs            klocek wstemplowany w siatkę jako kamień — stąd kolizja z piaskiem
    SandHazardZone.cs       zielony kwadrat: wykrywa piasek i rysuje się pod siatką
    SandSource.cs           źródło piasku z policzonym zapasem
    SandGameController.cs   budowa mapy + pętla poziomu (stan, życia, wygrana/przegrana)
    SandGameHud.cs          tymczasowy podgląd na OnGUI — do wyrzucenia przy prawdziwym UI
  Scenes/
    Level01.unity           poziom testowy
```

### Zasady rozgrywki

Poziom przechodzi przez cztery stany: `Building` (gracz układa swoje pomoce) → `Running`
(piasek leci, gracz nie ingeruje) → `Won` albo `Lost`.

- **Piasek ma limit.** `SandSource.sandBudget` to zapas na cały poziom. Odliczamy komórki
  faktycznie postawione w siatce, nie wywołania malowania — stąd `PixelWorld.PaintUpTo`.
- **Woda leży na dnie i nie jest spawnowana.** Warstwę o grubości `waterDepth` stawia kontroler
  przy budowie mapy.
- **Piasek znika w wodzie.** Ziarno stykające się z cieczą kasuje się i oddaje jej swój pęd
  jako bryzg. Woda to więc bezpieczny odpływ na piasek — przeciwieństwo zielonej strefy.
- **Zielony kwadrat zabiera życia.** Piasek, który do niego wpadnie, jest zabierany i liczony.
  Życie schodzi za *zdarzenie*, nie za ziarno: po stracie jest okno `lifeLossCooldown`, w którym
  strefa nie zabiera kolejnego. Bez tego jedna struga zjadłaby wszystkie życia w ułamku sekundy.
- **Wygrana** = zapas wyczerpany i piasek się uspokoił (zniknął w wodzie albo leży bez ruchu
  przez `settleTime`), przy życiu większym od zera. **Przegrana** = życia spadły do zera.

### Decyzje, które łatwo cofnąć przez pomyłkę

- **Zielona strefa nie jest materiałem siatki.** Gdyby nim była, zatrzymywałaby piasek zamiast go
  wpuszczać, a cała zasada poziomu przestałaby działać. To pusty obszar pilnowany co klatkę,
  z kolorowym prostokątem narysowanym *pod* siatką.
- **Klocek jest materiałem siatki.** Kolizja z piaskiem bierze się stąd, że klocek *jest*
  komórkami kamienia — solver nie musi o nim nic wiedzieć.
- **`borderWalls` w `PixelWorldBehaviour` musi być wyłączone w scenach gry.** Ściany stawia
  `SandGameController`, żeby cała mapa powstawała w jednym miejscu — to będzie punkt zaczepienia
  dla edytora poziomów.
- **Elementy poziomu biorą pozycję z transformu**, a rozmiar podają w komórkach. Poziom układa się
  przeciąganiem obiektów w scenie i na tym oprze się edytor.

## Ekran i proporcje

Siatka ma proporcję 192:416 = 9:19,5 — tyle, ile dzisiejszy telefon trzymany pionowo. Oba wymiary
są wielokrotnością `ChunkSize` (32), więc żaden chunk nie jest przycięty.

Kadrowaniem zajmuje się `PixelWorldCameraFit` na kamerze. Liczy `orthographicSize` z bieżącego
`Screen.width/height`, więc obrót telefonu, podział ekranu i zmiana rozmiaru Game view działają bez
konfiguracji; przeliczenie odpala się tylko przy realnej zmianie rozmiaru kadru. Tryby:

- `Contain` (domyślny) — cała siatka mieści się w kadrze, przy niepasujących proporcjach zostają
  pasy tła. Nic nigdy nie jest przycięte.
- `Cover` — siatka wypełnia kadr bez pasów, nadmiar wychodzi poza ekran.

Zmierzone wypełnienie ekranu w trybie `Contain`: 98% szerokości i 96% wysokości na 9:20,
98%/98% na 19,5:9, 80%/98% na starszym 9:16. `PlayerSettings` ustawione na sam portret.

## Oświetlenie

`PixelWorldBehaviour.unlitRendering` (domyślnie włączone) każe rendererowi podmienić materiał
sprite'a na `Universal Render Pipeline/2D/Sprite-Unlit-Default`. Domyślny `Sprite-Lit-Default`
przepuszczał siatkę przez światła 2D, więc kolory materiałów nie trafiały na ekran 1:1, a bez lampy
obejmującej całą siatkę część pikseli w ogóle gasła. Siatka niesie własne kolory — nie ma czego
oświetlać, a pominięcie przebiegów świateł to czysty zysk na Androidzie.

Wyłącz `unlitRendering` tylko wtedy, gdy świat ma realnie reagować na `Light2D`. Tekstura powstaje
jako sRGB (`linear: false`), więc w Linear color space kolory i tak wychodzą 1:1.

Brak plików `.asmdef` — wszystko kompiluje się do `Assembly-CSharp`. To celowe: dzięki temu `ENABLE_INPUT_SYSTEM` działa bez ręcznego dopinania referencji do assembly. Jeśli kiedyś dojdzie asmdef, trzeba dodać referencję do `Unity.InputSystem` i `versionDefines`.

## Zasady, na których stoi solver

Zmiany w `PixelWorld.cs` łatwo psują jedną z nich — sprawdź, zanim coś ruszysz:

1. **Chunki zasypiają.** `MarkDirty` woła wyłącznie `Relocate`, przy faktycznym ruchu. Bezwarunkowe budzenie chunka na końcu aktualizacji sprawia, że osiadły stos wskrzesza się co krok i optymalizacja przestaje istnieć. Wyjątek: gaz budzi się zawsze, bo musi odliczać czas życia nawet w szczelnym zamknięciu.
2. **Skan zmienia kierunek co krok** (`_scanRight`). Inaczej piasek systematycznie dryfuje w jedną stronę.
3. **`_lastStep` blokuje podwójny ruch.** Komórka przesunięta w danym kroku nie może zostać przetworzona ponownie, gdy skan do niej dojdzie.
4. **Ruch po skosie wymaga wolnego boku.** Bez tego warunku ziarno przecieka przez róg ściany po przekątnej.
5. **`Relocate` zamienia zawartość, nie kasuje jej.** Dzięki temu piasek tonący w wodzie wypycha ją
   w górę. Uwaga: piasek ma `DissolvesInLiquid = true`, więc realnie nie tonie — znika przy zetknięciu.
   Tonięcie wraca po wyłączeniu tej flagi i wtedy zależy właśnie od `Relocate`.
6. **Flaga przerysowania jest zatrzaskiem.** `NeedsRedraw` czyta osobną tablicę `_renderDirty`,
   którą zdejmuje wyłącznie renderer przez `ClearRedraw`. Czytanie zamiast tego flag symulacji
   (`_activeNow`/`_activeNext`) gubi zmiany, gdy na jedną klatkę przypada kilka kroków: chunk zdąży
   zasnąć, zanim renderer na niego spojrzy, i piksele zostają nieaktualne na stałe.
7. **Iteracja od dołu do góry.** Powder i liquid opadają, więc cel ruchu jest już przetworzony; gaz
   idzie pod prąd, ale chroni go `_lastStep`. Ciecz z dodatnią prędkością (bryzg) też leci pod prąd
   i opiera się na tej samej ochronie.
8. **Liczniki materiałów utrzymuje `WriteCell`.** To jedyne miejsce zmieniające materiał komórki.
   `Relocate` świadomie tędy nie idzie — zamienia dwie komórki miejscami, więc sumy się nie zmieniają.
   Zapis wprost do `_cells[...]` z podmianą materiału rozjedzie `CountMaterial`.
9. **Kropla w locie w górę nie ślizga się po skosie ani nie rozlewa.** Ma wyhamować i spaść z powrotem;
   bez tego bryzg rozpłaszczałby się w powietrzu w poziomą kreskę.

## Środowisko pracy

Moduł powstał w sesji Claude Code w chmurze, ale został **zweryfikowany lokalnie w Edytorze Unity**
przez most MCP (`unity-mcp`): `Unity_RunCommand` kompiluje i wykonuje skrypty C# w Edytorze, więc
solver da się testować headless, bez wchodzenia w Play Mode.

Pułapka przy testach przez MCP: gdy okno Unity nie ma fokusu, a `Application.runInBackground` jest
`false` (domyślnie), pętla gry stoi — `Time.frameCount` nie rośnie i wygląda to na martwe emitery.
Przed pomiarem w Play Mode ustaw `Application.runInBackground = true`.

Projekt Unity leży u użytkownika w `HazyGD/pixelmoduleandroid`.

## Stan i dalsze kroki

Zrobione: materiały, solver (piasek, żwir, kamień, woda, dym), renderer, komponenty sceny, pędzel,
emiter, menu Edytora, scena sandbox.

Zweryfikowane w Edytorze (2026-08-30): kompilacja bez błędów i ostrzeżeń; zachowanie masy piasku,
wody i kamienia; stożek o poprawnym kącie usypu; woda poziomuje się płasko (rozrzut 1 px) i nic nie
wisi nad pustką; piasek tonie w wodzie wypychając ją w górę; dym wznosi się i wygasa po czasie
życia; chunki zasypiają (0 aktywnych po osiadnięciu); tekstura zgodna ze światem co do piksela;
Play Mode ~650 FPS przy 256x256 i ~390 FPS przy 192x416. Solver: ~99 us/krok w ruchu, ~54 us/krok
po osiadnięciu przy 256x256 (budżet 60 Hz to 16 667 us).

Po przejściu na render unlit: 25 688 komórek sprawdzonych piksel po pikselu przy renderze 1:1,
100% kolorów zgodnych z definicją materiału co do bitu, zero komórek renderowanych na czarno.

Warstwa gry, zweryfikowana w Play Mode: piasek znika w wodzie z zachowaniem objętości wody co do
ziarna; bryzg wyrzuca krople 30 komórek ponad lustro; ziarno położone na powierzchni też się
rozpuszcza; bez wody piasek nie znika; liczniki materiałów zgodne ze skanem całej siatki.
Pełny przebieg poziomu: z klockiem — wygrana z 3 życiami i zerowym przeciekiem; bez klocka —
przegrana po 252 ziarnach, piasek przestaje lecieć po przegranej; `Restart` czyści mapę
i przywraca życia oraz zapas.

Naprawione przy okazji: zielony kwadrat renderował się na czarno, bo `SpriteRenderer` dostawał
domyślny `Sprite-Lit-Default`. Podmiana materiału trafiła do wspólnego `PixelSpriteMaterials`.

Naprawione przy tej okazji: renderer gubił zmiany, gdy na klatkę przypadały co najmniej 4 kroki
symulacji (domyślny `maxStepsPerFrame`) — zostawały trwałe nieaktualne piksele. Patrz zasada 6.

Niezrobione, w kolejności sensownej do podjęcia:
- edytor poziomów w Unity: stałe elementy mapy + pula pomocy dla gracza
- układanie klocków przez gracza w fazie `Building` (dotyk, snap do siatki, pula sztuk)
- przechodzenie do kolejnego poziomu po wygranej
- prawdziwy UI zamiast `SandGameHud`
- kolizje ze światem Unity (stemplowanie `Collider2D` / sprite'ów do siatki jako `Stone`)
- reakcja zwrotna: `Rigidbody2D` odczytujące siatkę
- ogień i materiały palne (`MaterialBehaviour` ma miejsce na kolejne klasy zachowań)
- optymalizacja pod Androida: Burst + Jobs na chunkach, ewentualnie compute shader
- pomiar na fizycznym urządzeniu — dotąd wszystko mierzone na desktopie w Edytorze
