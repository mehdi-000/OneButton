# Store-Material: Aufnahme und Schnitt

Erzeugt Preview-Videos, Screenshots und Kurzvideos aus echtem Gameplay. Ein Autopilot spielt das Spiel im Unity-Editor, der Unity Recorder nimmt auf.

**Voraussetzung:** Unity-Editor offen, MCP for Unity im Modus „HTTP Local“ (127.0.0.1:8080), `ffmpeg` und `magick` (ImageMagick) installiert.

1. **Aufnehmen:** `python3 tools/store/takes.py [name …]` spielt die Takes nacheinander ein (Liste in `takes.py`). Rohmaterial landet in `Captures/raw/` (gitignored). Ein Take läuft über `StoreCapture.Take(json)` in `Assets/Editor/StoreCapture.cs`; gespielt wird von `Assets/Scripts/Capture/CaptureAutopilot.cs` (nur im Editor).
2. **Endkarten:** `tools/store/endcards.sh`
3. **Videos schneiden:** `python3 tools/store/edit.py tools/store/cuts/<cut>.json` (vom Repo-Root aus). Ein Cut ist eine Liste von Ausschnitten (`ss`, `dur`, optional `speed`) plus Captions mit Zeitfenstern.
4. **Screenshots:** `tools/store/screenshots.sh`

Nach einem neuen Take stimmen die Zeitstempel in den Cuts und die Bildnummern in `screenshots.sh` nicht mehr. Dann die Momente auf einem Kontaktbogen neu suchen, zum Beispiel mit `ffmpeg -i Captures/raw/ios_run.mp4 -vf "fps=1,scale=96:-1,tile=25x2" -frames:v 1 sheet.png` (1 Bild pro Sekunde).

| Ausgabe | Format | Wofür |
|---|---|---|
| `preview_ios_{en,de}.mp4` | 886×1920, 30 fps, ≤30 s | App-Store-Preview (6,9″-Slot) |
| `screenshots_ios/{en,de}` | 1320×2868 | App Store, Apple skaliert für kleinere iPhones herunter |
| `screenshots_play/{en,de}` | 1080×1920 | Google Play |
| `feature_graphic_1024x500.png` | 1024×500 | Google Play (Pflicht) |
| `shorts/*.mp4` | 1080×1920 | TikTok, Reels, Shorts; Clip 1 auch als YouTube-Video für Google Play |
