# Crazy PanDog — Endless-Umbau und Layout-System

**Datum:** 2026-08-16
**Status:** Entwurf zur Freigabe
**Ziel:** Release-fähige Basis für den App Store

---

## Ausgangslage

Das Spiel läuft seit dem 16.08.2026 auf dem iPhone (Bundle `com.Strong-Maybe.Crazy-PanDog`,
Personal Team). Zwei Dinge stehen einem Release entgegen:

1. Die Spielszene ist die falsche. Gewollt ist eine **endlose Variante mit mehreren
   PanDogs**, aktive Build-Szene ist `GameWithEnd` mit Fortschrittsziel und Endbildschirm.
2. Das UI-Layout bricht auf realen Geräten. Text läuft aus Buttons und Boxen, der
   Endbildschirm dominiert das Bild, HUD-Elemente kleben an den Displaykanten, die Pfanne
   wird seitlich abgeschnitten.

Beide Probleme sind vollständig auf konkrete Ursachen zurückgeführt (siehe unten). Es gibt
keine unbekannten Größen mehr.

---

## Befunde

### Die Szenen divergieren kaum

`MultiPlayerJuggleController` liegt in `GameWithEnd`, `multiple sausage` und
`CameraZoomsOut` gleichermaßen vor und ist korrekt verdrahtet (`primaryPlayer` →
`PlayerController` auf `Player/Child`, im Editor verifiziert). **In `GameWithEnd` war die
Komponente jedoch deaktiviert** (`m_Enabled: 0`) — `Update()` lief nie. Das ist zusätzlich
zur zu hohen Schwelle ein eigenständiger Grund, warum dort nie ein Partner erschien, und
war aus der Szenen-YAML nicht zuverlässig ablesbar: `m_Enabled` steht dort *vor*
`m_Script`, weshalb eine naive Blocksuche den Wert eines Nachbarblocks liefert. Nur der
Editor gibt hier verlässlich Auskunft.

Die Szenen unterscheiden sich ansonsten fast ausschließlich in serialisierten Werten und
einer Handvoll Kunst-Objekte:

| | GameWithEnd | multiple sausage |
|---|---|---|
| `useFiniteEndMode` | 1 | **0 — bereits endlos** |
| `goalHeightMeters` | 800 | 1000 |
| `unlockPeakHeightMeters` | **350** | 100 |
| `heightStepPerPartnerMeters` | 0 | 300 |
| `partnerXOffset` | 1.2 | 3 |
| `partnerYOffset` | **-50 (fehlerhaft)** | — |

Nur in `GameWithEnd`: `musicmanager`, `Soundmanager`, `matchSFX`, `winSFX_ohneDrums`,
`Ufo`, `Square` (das Audio-System).
Nur in `multiple sausage`: `Background_Cookingboard`, `Background_Cookingboard_longer`,
`Background_Wall-deco_1/_4`, `Game-Background_Wall`, `Game-Background_Wall_side` ×2,
`Asset_animated_gas_6/_7` (die neuere Hintergrund-Kunst).

**Warum nie ein Partner-PanDog erscheint:** Die Schwelle von 350 entspricht bei
`goalHeightMeters: 800` einem Fortschritt von 44 %. Ein realer Run erreicht ~1 %.
`PlayerController` ist zudem auf einen Höhenbereich von wenigen Dutzend Einheiten getunt
(`apexHeightForFullScale: 40`, `spinBoostStartHeight: 8`). Die Schwelle liegt weit
außerhalb des vorgesehenen Spielraums.

### Warum das Layout bricht

| Ursache | Fundstelle | Symptom |
|---|---|---|
| `m_Match: 0` bei Referenz 1080×1920 | `Assets/UI Toolkit/PanelSettings.asset` | Skaliert nur nach Breite; auf 19.5:9-Geräten ist alles zu groß |
| 307 feste `px` gegen 73 relative Werte | `Assets/UI/CrazyPanDogUI.uss` | Kein System; Größen sind Einzelentscheidungen |
| Feste Breiten auf Text-Containern | dito | `0:04.20`, `OPTIONS`, `SCORES` laufen aus ihren Kästen |
| Keine Safe-Area-Behandlung | Gameplay-HUD | `1%` und `FLIPS` kleben am Rand, `FLIPS` wird beschnitten |
| `baseOrthoSize: 6` ohne Aspect-Bezug | `CameraHeightZoom` auf `Virtual Camera` | Kamera fixiert Höhe; je länger das Display, desto weniger Breite → Pfanne beschnitten |
| Harte Offset-Schatten | `CrazyPanDogUI.uss` | `1%` und `FLIPS` wirken schmutzig auf hellem Grund |

---

## Phase 0 — Szenen-Konsolidierung

**Entscheidung:** Die Endlos-Variante ersetzt `GameWithEnd` vollständig. `GameWithEnd`
bleibt Basis, weil es die neueste Szene ist und als einzige das Audio-System enthält.

1. **Endlos-Modus aktivieren und Balancing korrigieren**
   `useFiniteEndMode → 0`, `unlockPeakHeightMeters → 100`,
   `heightStepPerPartnerMeters → 300`, `partnerXOffset → 3`,
   `partnerYOffset → +50` (das negative Vorzeichen ist ein Fehler — Partner spawnen
   sonst unterhalb des Hauptspielers).
2. **Hintergrund-Kunst portieren** — die neun Objekte aus `multiple sausage` nach
   `GameWithEnd`.
3. **Prefabs extrahieren** — `Background_Stack.prefab` und `Audio_Stack.prefab`. Damit
   entstehen Varianten künftig durch Prefab-Wiederverwendung statt durch
   Szenen-Duplizierung; genau daran ist das Projekt bisher auseinandergelaufen.
4. **Aufräumen** — Szene nach `Assets/Scenes/Game.unity` umbenennen, Build Settings
   anpassen, übrige Szenen nach `Assets/Scenes/_Archive/`. Dateinamen ohne Leerzeichen
   und ohne Tippfehler (`more diffiicult`).

**Ergebnis:** Eine Spielszene. Endlos. Partner-PanDogs erscheinen ab 100 m.

---

## Phase 1 — Layout-System

Der Kern ist eine Trennung, die es bisher nicht gibt: **Design-Entscheidungen leben in
Tokens, Komponenten konsumieren sie.** Aktuell ist jede Größe eine Einzelfallentscheidung
in einer von 307 Stellen.

### 1. Kamera rechnet in Breite

Neu: `CameraAspectFitter.cs`. Statt fixer Ortho-Size eine garantierte sichtbare
Weltbreite:

```
orthoSize = max(minWorldHeight / 2, (minWorldWidth / 2) / aspect)
```

Damit ist die Pfanne auf jedem Seitenverhältnis vollständig sichtbar. Auf breiteren
Geräten entsteht mehr Raum oben und unten statt weniger an den Seiten. `CameraHeightZoom`
konsumiert das Ergebnis als Basiswert statt `baseOrthoSize` hart zu setzen.

### 2. PanelSettings ausbalancieren

`m_Match: 0` → `0.5`. Referenzauflösung bleibt 1080×1920.

### 3. Safe Area als Wurzel-Container

Neu: `SafeAreaController.cs`. Überträgt `Screen.safeArea` als Padding auf das
Root-Element des UIDocument. UI Toolkit bringt das nicht mit.

**Verifikation nur auf dem Gerät möglich** — der Editor liefert in der Game View das
volle Rechteck ohne Notch-Insets.

### 4. Design Tokens

Neu: `Assets/UI/tokens.uss`. Enthält:

- **Typo-Skala** — feste Anzahl benannter Stufen statt beliebiger px-Werte
- **Spacing-Skala** — 4er-Raster
- **Radien**
- **Farben** — die bestehende Gold/Dunkel-Palette, benannt
- **Ein** Schatten-Token, weicher als die aktuellen harten Offsets

### 5. Komponenten auf Tokens umstellen

`CrazyPanDogUI.uss` konsumiert ausschließlich Tokens. Feste Breiten auf Containern, die
Text enthalten, entfallen — Boxen wachsen mit ihrem Inhalt. Damit lösen sich die
Überläufe bei `TIME`, `OPTIONS` und `SCORES` strukturell und nicht pro Einzelfall.

### 6. Bildschirme nachziehen

- **Endbildschirm** — Panel darf nicht mehr ~80 % der Fläche belegen; `TIME`-Zeile
  vereinheitlichen (aktuell horizontale Zeile neben einem zentrierten Stapel)
- **Startbildschirm** — Titel, `Player`-Chip, `OPTIONS`/`SCORES` innerhalb ihrer Flächen
- **Gameplay-HUD** — `1%` und `FLIPS` mit Safe-Area-Abstand, Schatten-Token

---

## Verifikation

Über Unity MCP ist ein geschlossener Prüfkreis möglich und im Editor bereits erprobt:
Game-View-Auflösung per `execute_code` setzen, Screenshot per `manage_camera` ziehen,
bewerten, Werte anpassen, wiederholen. An Phase-0-Punkt 1 durchgespielt und bestätigt.

**Voraussetzung für Play-Mode-Tests:** `Application.runInBackground = true` setzen. Ohne
das tickt Unity den Play Mode nicht, solange das Editor-Fenster nicht im Vordergrund ist —
Änderungen greifen dann scheinbar nicht, weil schlicht kein Frame läuft (`Time.frameCount`
bleibt stehen). Das ist die häufigste Fehlerquelle beim ferngesteuerten Testen.

**Play-Mode-Änderungen sind flüchtig.** Was im Play Mode gesetzt wird, muss anschließend
im Edit Mode wiederholt und die Szene gespeichert werden.

**Gerätematrix** (als Game-View-Größen angelegt):

| Gerät | Auflösung | Prüft |
|---|---|---|
| iPhone SE | 750×1334 | kleines Display, 16:9 |
| iPhone 14 | 1170×2532 | 19.5:9, Notch |
| iPhone 15 Pro Max | 1290×2796 | langes Display |
| iPad | 1620×2160 | 4:3 |

**Nicht automatisiert prüfbar:**

- **Safe Area** — braucht Device Simulator oder Gerätebuild
- **Spielgefühl und Performance** — nur auf dem Gerät

---

## Nicht in diesem Spec

- Store-Assets, Icons, Screenshots, App-Store-Metadaten
- Leaderboard-Backend und Namensabfrage (`NamePrompt.jslib` ist unfertig)
- Audio-Balancing
- Neue Spielmechaniken

Diese gehören in eigene Zyklen nach Abschluss von Phase 0 und 1.
