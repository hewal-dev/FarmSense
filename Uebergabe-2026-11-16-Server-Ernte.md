# Übergabe: FarmSense – Ernte auf dem Dedicated Server landet auf dem Boden

**Erstellt:** 16.11.2026 (Session „7DTD Server + Panel")
**Nächste Session soll:** Ursache belegen, Fix bauen, im echten Multiplayer testen.

## Ziel

FarmSense soll auch auf dem Dedicated Server die Ernte **ins Inventar** des erntenden Spielers
legen – wie im Solo-Spiel. Aktuell fällt die Ernte dort **auf den Boden** (Item liegt als
Weltobjekt da, muss aufgesammelt werden).

## Symptom (Hewal, 16.11.2026)

- Solo/lokal (Host) funktioniert die E-Ernte einwandfrei.
- Auf dem eigenen Dedicated Server (Welt „Fadocuhi Mountains", Save „Hewal solo sledge") werden
  die Kulturen beim Ernten **nicht eingesammelt, sondern auf den Boden geworfen**.

## Umgebung (verbindlich)

- **Regeln und Arbeitsordner stehen in `/home/hewal/Hermes/7d2d-v3-mods/AGENTS.md`** – vor allem
  Abschnitt „Arbeitsbereich": Mod-Quellen `<Workspace>/FarmSense/`, Doku `<Workspace>/FarmSense.md`,
  Live-Testziel `/home/hewal/7 Days/0 einzelne mods/FarmSense/`.
- Quelle: `/home/hewal/Hermes/7d2d-v3-mods/FarmSense/` (`src/` 10 C#-Dateien, `Config/`, `build.sh`,
  `sync.sh`, `PROTOKOLL.md`, `tools/`). Bauen/Sync: `./build.sh && ./sync.sh --yes`.
- Spiel: 7DTD **V 3.4.0 b10** (Steam AppID 251570), Mod als C#-DLL mit Harmony, EAC aus.
- Live-Testordner = `/home/hewal/7 Days/0 einzelne mods/FarmSense/` (dort liegen `FarmSense.dll`,
  `ModInfo.xml` 1.0.3, `Config/`).
- Dedicated Server: `/home/hewal/7dtd-server` (Unit `7dtd-server`, Port 26900, Telnet 8081).
  `7dtd-server/Mods` ist ein **Symlink auf `/home/hewal/7 Days/0 einzelne mods`** – der Server lädt
  also genau den Live-Testordner. Server-Log: `/home/hewal/7dtd-server/server.log`.
- Client-Logs (Proton): `/home/hewal/.local/share/Steam/steamapps/compatdata/251570/pfx/drive_c/users/steamuser/AppData/Roaming/7DaysToDie/logs/`
- Serversteuerung: `~/.local/bin/7dtd-server-ctl start xeruga | stop | status` oder die App „7DTD Server".
  Nach jedem DLL-Sync **Server neu starten** (Mods werden nur beim Start geladen).

## Befund aus der letzten Session (Codeanalyse, noch nicht im Spiel verifiziert)

Ablauf beim Ernten auf dem Dedicated Server:

1. Das Aktivierungskommando wird serverseitig ausgeführt; `HarvestLogic.Activate()` sieht
   `IsConnected && !IsServer` = false und ruft direkt `HarvestNow(world, pos, bv, player)` auf
   (`src/HarvestLogic.cs:49–70`).
2. In `HarvestNow` steht `EntityPlayerLocal local = player as EntityPlayerLocal;`
   (`src/HarvestLogic.cs:93`). Auf dem Dedicated Server ist `player` ein **entfernter**
   `EntityPlayer` → `local == null`.
3. Damit liefert `GetHeldActionData(local)` nichts (`:314`), `GameUtils.collectHarvestedItem`
   wird in `Grant()` übersprungen, `ok = false` (`:292–302`).
4. Der Ausweichpfad ruft `Deliver(one, null, entity, cfg)` (`:307`). In `Deliver` fehlen UI **und**
   `local.bag`, deshalb greift die letzte Stufe:
   `GameManager.Instance.ItemDropServer(st, player.position, …)` (`:356–359`) → **Item liegt auf dem Boden.**
   Genau das beobachtete Symptom.

Der dafür gedachte Netzwerkweg (`NetPackageFarmSenseHarvest`, `src/NetPackageFarmSenseHarvest.cs`)
wird in diesem Ablauf **gar nicht** benutzt, weil der Server den Befehl selbst ausführt.

**Belege dazu:**
- Client-Log `output_log_client__2026-11-16__17-58-29.txt`: FarmSense 17:58:39 geladen,
  17:59:34 „Connecting to server Hewal und Bianca…" – und **0** Zeilen „Ernte-Anfrage an Server
  gesendet" (dieser Log-Text steht in `HarvestLogic.cs:65`).
- Server-Log 20:07:55: Mod geladen, „131 Pflanzenblöcke erkannt", „Harmony-Patches registriert";
  seither keine Ernte-Zeile (der Server wurde nach dem Test neu gestartet).

## Erste Schritte für die neue Session

1. `AGENTS.md`, `FarmSense.md`, `FarmSense/PROTOKOLL.md` (besonders §4ae zur Erntemenge) lesen.
2. **Ursache hart belegen:** in `Deliver()` bzw. am Zweig `ok == false` eine Diagnosezeile
   einbauen (welcher Zweig greift, `local == null`? ja/nein), `LogDebug=true`, bauen, syncen,
   Server starten, Welt betreten, eine reife Pflanze ernten, `server.log` prüfen.
3. **Gegenprobe Vanilla:** Ernten per Schlagen muss unverändert funktionieren (eigener Pfad).
4. **Fix recherchieren (nicht raten):** Wie vergibt der Server in v3.4.0 b10 einem *entfernten*
   Spieler Items, die sauber im Inventar landen? Kandidaten im Decompile von `EntityPlayer` /
   `Inventory` / `NetPackage*` (z. B. Inventar-Add plus passendes Sync-Paket an den Besitzer).
   Belegstellen wie im PROTOKOLL üblich mit Methode/IL zitieren.
5. Fix einbauen, dabei Vanilla-Mengen unangetastet lassen (Harvest-Faktor 0, Destroy-Faktor 1).
6. **Echter MP-Test:** Hewal hostet den Dedicated Server, tritt selbst bei, Bianca joint,
   beide ernten je eine Kultur → Items im Inventar, nichts auf dem Boden.
7. Doku: `PROTOKOLL.md` + `FarmSense.md` fortschreiben, Version auf 1.0.4 erhöhen.

## Regeln und Fallstricke

- Solo/Host taugt **nicht** als Beweis: dort ist der Spieler `EntityPlayerLocal`, deshalb ging es.
- Keine `0Harmony.dll` in den Mod-Ordner (`build.sh`/`sync.sh` schließen sie aktiv aus).
- Nur FarmSense anfassen – im Live-Ordner liegen 11 weitere Mods.
- Nach `Config.xml`- oder XUi-Änderungen ist ein Neustart des Servers nötig.
- Keine erfundenen Belege: Wenn ein Vanilla-Weg nicht im Decompile gefunden wird, das offen sagen
  und den Ausweichweg (Inventar-Add + Sync) sauber begründen.
