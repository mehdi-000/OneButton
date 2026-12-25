using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight EN/DE string table for all UI and tutorial text.
/// Defaults to the OS language on first run, remembers any switch made in
/// Options, and raises <see cref="Changed"/> so visible screens refresh live.
/// </summary>
public static class Loc
{
    public enum Lang { En = 0, De = 1 }

    const string PrefKey = "GameLanguage";

    static Lang? _current;
    public static event Action Changed;

    public static Lang Current
    {
        get
        {
            if (!_current.HasValue)
            {
                if (PlayerPrefs.HasKey(PrefKey))
                    _current = PlayerPrefs.GetInt(PrefKey, 0) == 1 ? Lang.De : Lang.En;
                else
                    _current = Application.systemLanguage == SystemLanguage.German ? Lang.De : Lang.En;
            }
            return _current.Value;
        }
    }

    public static bool IsGerman => Current == Lang.De;

    public static void Set(Lang lang)
    {
        if (_current.HasValue && _current.Value == lang) return;
        _current = lang;
        PlayerPrefs.SetInt(PrefKey, (int)lang);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void Toggle() => Set(Current == Lang.En ? Lang.De : Lang.En);

    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;
        if (Table.TryGetValue(key, out var pair))
            return Current == Lang.De ? pair.de : pair.en;
        return key;
    }

    public static string Format(string key, params object[] args) =>
        string.Format(Get(key), args);

    static readonly Dictionary<string, (string en, string de)> Table = new()
    {
        // Start screen
        ["prompt_hold_mobile"] = ("HOLD TO SPIN", "HALTEN ZUM DREHEN"),
        ["prompt_hold_desktop"] = ("HOLD SPACE TO SPIN", "LEERTASTE HALTEN"),
        ["tutorial_hint"] = (
            "STICK THE LANDING!\n<size=62%><color=#8A5CC0>PERFECT = ×2 POINTS</color></size>",
            "LANDE AUF DEM PO!\n<size=62%><color=#8A5CC0>PERFEKT = ×2 PUNKTE</color></size>"),
        ["btn_options"] = ("OPTIONS", "OPTIONEN"),
        ["btn_scores"] = ("SCORES", "REKORDE"),

        // Options & Language
        ["options_title"] = ("OPTIONS", "OPTIONEN"),
        ["options_sound"] = ("SOUND", "TON"),
        ["options_sound_off"] = ("OFF", "AUS"),
        ["options_language"] = ("LANGUAGE", "SPRACHE"),
        ["options_lang_value"] = ("ENGLISH", "DEUTSCH"),
        ["options_made_by"] = ("MADE BY", "GEMACHT VON"),
        ["options_tutorial"] = ("TUTORIAL", "TUTORIAL"),
        ["options_back"] = ("BACK", "ZURÜCK"),

        // Player card
        ["player_title"] = ("PLAYER", "SPIELER"),
        ["player_best"] = ("BEST", "BESTE"),
        ["player_rank"] = ("RANK", "RANG"),
        ["player_runs"] = ("RUNS", "LÄUFE"),
        ["player_done"] = ("DONE", "FERTIG"),

        // Leaderboard
        ["scores_title"] = ("SCORES", "REKORDE"),
        ["scores_empty"] = (
            "No scores yet.\nLand on your butt and get on the board!",
            "Noch keine Rekorde.\nLande auf dem Po und hol dir den ersten!"),
        ["share_score"] = ("{0} points in Crazy PanDog. Beat that.", "{0} Punkte in Crazy PanDog. Mach das mal nach."),

        // Pause
        ["pause_resume"] = ("TAP TO RESUME", "TIPPEN ZUM WEITERSPIELEN"),

        // HUD & Callouts
        ["hud_flips"] = ("FLIPS", "SALTOS"),
        ["hud_max"] = ("MAX", "MAX"),
        ["hud_combo"] = ("COMBO", "KOMBO"),
        ["callout_perfect_x2"] = ("PERFECT ×2", "PERFEKT ×2"),
        ["callout_close_call"] = ("PHEW! CLOSE!", "PUH! KNAPP!"),
        ["callout_hot_pan"] = ("HOT PAN! ×{0}", "HEISSE PFANNE! ×{0}"),
        ["callout_ouch"] = ("OUCH!", "AUTSCH!"),
        ["callout_ouch_angle"] = ("OUCH!\n{0}°", "AUTSCH!\n{0}°"),
        ["challenger_1"] = ("NEW\nCHALLENGER!", "NEUER\nHUND!"),
        ["challenger_2"] = ("ANOTHER\nONE!", "NOCH\nEINER!"),
        ["challenger_3"] = ("DOG\nSTORM!", "HUNDE-\nSTURM!"),
        ["challenger_joins"] = ("JOINS THE PAN", "SPRINGT MIT"),
        ["milestone_dogs_2"] = ("DOUBLE DOG!\nSCORE ×2", "DOPPELHUND!\nPUNKTE ×2"),
        ["milestone_dogs_3"] = ("TRIPLE DOG!\nSCORE ×3", "DREI HUNDE!\nPUNKTE ×3"),
        ["milestone_dogs_more"] = ("DOG STORM!\nSCORE ×{0}", "HUNDESTURM!\nPUNKTE ×{0}"),
        ["dog_blue"] = ("BLUE DOG", "BLAUER HUND"),
        ["dog_purple"] = ("PURPLE DOG", "LILA HUND"),
        ["dog_pink"] = ("PINK DOG", "PINKER HUND"),

        // Game Over
        ["go_score"] = ("SCORE", "PUNKTE"),
        ["go_score_new_best"] = ("SCORE · NEW BEST!", "PUNKTE · NEUER REKORD!"),
        ["go_new_best"] = ("NEW BEST!", "NEUER REKORD!"),
        ["go_progress"] = ("PROGRESS", "FORTSCHRITT"),
        ["go_time"] = ("TIME", "ZEIT"),
        ["go_max_height"] = ("MAX HEIGHT", "MAX. HÖHE"),
        ["go_your_rank"] = ("YOUR RANK", "DEIN RANG"),
        ["go_total_flips"] = ("TOTAL FLIPS", "SALTOS GESAMT"),
        ["go_perfect"] = ("PERFECT", "PERFEKT"),
        ["go_try_again"] = ("TRY AGAIN", "NOCHMAL"),
        ["go_you_angle"] = ("YOU {0}°", "DU {0}°"),
        ["go_butt_first"] = ("BUTT FIRST", "PO ZUERST"),
        ["go_tip_few_spins"] = ("Hold longer to spin, let go before landing!", "Länger halten zum Drehen, vor der Landung loslassen!"),
        ["go_tip_angle"] = ("Let go a tiny bit earlier to land butt first!", "Einen Tick früher loslassen, um auf dem Po zu landen!"),

        // End credits
        ["end_family"] = ("You made it back to your family!", "Du hast es zurück zu deiner Familie geschafft!"),
        ["end_thanks"] = ("Thank you to all our playtesters", "Danke an alle unsere Playtester"),

        // Skins & Milestones
        ["skin_classic"] = ("CLASSIC", "KLASSISCH"),
        ["skin_hat"] = ("HAT", "HUT"),
        ["skin_bowtie"] = ("BOW TIE", "FLIEGE"),
        ["skin_clown"] = ("CLOWN", "CLOWN"),
        ["skin_shorts"] = ("SHORTS", "SHORTS"),
        ["skin_overalls"] = ("OVERALLS", "LATZHOSE"),

        ["unlock_hat"] = ("Land a 5× flip", "Lande einen 5× Salto"),
        ["unlock_bowtie"] = ("3 Perfects in one run", "3 Perfekte in einem Lauf"),
        ["unlock_clown"] = ("Reach 150 m height", "Erreiche 150 m Höhe"),
        ["unlock_shorts"] = ("Unlock a second dog", "Schalte den 2. Hund frei"),
        ["unlock_overalls"] = ("Land 100 total flips", "Lande 100 Saltos insgesamt"),
        ["unlock_kicker"] = ("NEW SKIN!", "NEUER SKIN!"),
        ["go_next_skin"] = ("Next skin · {0}: {1} ({2}/{3})", "Nächster Skin · {0}: {1} ({2}/{3})"),

        // Guides (Gull)
        ["guide_gull"] = ("GULL", "MÖWE"),
        ["guide_paused"] = ("PAUSED", "PAUSE"),
        ["guide_slowmo"] = ("SLOW MOTION", "ZEITLUPE"),
        ["guide_let_go"] = ("LET GO!", "LOSLASSEN!"),
        ["guide_j1_hold"] = ("Hold the screen to spin the dog.", "Halte den Bildschirm, um den Hund zu drehen."),
        ["guide_j2_hold"] = ("This time hold <b>longer</b>. More spins, higher jump!", "Diesmal <b>länger</b> halten. Mehr Saltos, höherer Sprung!"),
        ["guide_j1_keep"] = ("Keep holding…", "Weiter halten…"),
        ["guide_j2_keep"] = ("Keep holding… count the spins!", "Weiter halten… zähl die Saltos!"),
        ["guide_keep_spin"] = ("Hold to keep spinning.", "Halten zum Weiterdrehen."),
        ["guide_j1_release"] = ("One spin! Now <b>let go</b> to land butt first.", "Ein Salto! Jetzt <b>loslassen</b> für die Po-Landung."),
        ["guide_j2_release"] = ("Three spins! <b>Let go</b>.", "Drei Saltos! <b>Loslassen</b>."),
        ["guide_j1_landed"] = ("Butt first means bounce. Nice!", "Po zuerst gibt Schwung. Stark!"),
        ["guide_j2_landed"] = ("See? 3 spins = way higher. And a <b>perfect</b> landing scores ×2.", "Siehst du? 3 Saltos = viel höher. Und eine <b>perfekte</b> Landung zählt ×2."),
        ["guide_pack_1"] = ("A second dog! Hold: your thumb spins <b>both</b> at once. Try it!", "Ein zweiter Hund! Halten dreht <b>beide</b> gleichzeitig. Probier's!"),
        ["guide_pack_2"] = ("Land <b>both</b> butt first. If one crashes, the run is over. Every dog <b>doubles</b> your points! Tap to go.", "Lande <b>beide</b> auf dem Po. Stürzt einer ab, ist Schluss. Jeder Hund <b>verdoppelt</b> deine Punkte! Tippen zum Start."),
        ["guide_pack_go"] = ("Hold to spin them together. Go!", "Halte, um beide zusammen zu drehen. Los!"),
    };
}
