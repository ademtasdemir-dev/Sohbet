<p align="center">
  <img src="docs/images/Banner.png" alt="Sohbet – Offline-Diktat für Windows 11" width="100%">
</p>

<h3 align="center">Sprechen statt tippen – blitzschnell, privat und 100 % offline.</h3>
<p align="center">
  Lokale KI-Spracherkennung für Windows 11: Tastenkombination drücken, sprechen,<br>
  und der Text erscheint direkt am Cursor – in Word, Outlook, Browser, Discord, WhatsApp und jeder anderen App.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-11-0078D4?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 11">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/100%25-Offline-22C55E?style=for-the-badge&logo=shield&logoColor=white" alt="100 % Offline">
  <a href="https://github.com/ademtasdemir-dev/Sohbet/releases/latest"><img src="https://img.shields.io/github/v/release/ademtasdemir-dev/Sohbet?style=for-the-badge&label=Latest%20Release&color=FF5A1F" alt="Latest Release"></a>
  <img src="https://img.shields.io/badge/Lizenz-MIT-1E90FF?style=for-the-badge" alt="MIT-Lizenz">
</p>

---

## ✨ Funktionen

- 🔒 **100 % offline und privat:** Die Spracherkennung läuft lokal über [whisper.cpp](https://github.com/ggerganov/whisper.cpp). Keine Cloud, kein Abo, keine API-Schlüssel, und deine Aufnahmen verlassen nie den PC.
- 🌍 **Mehrsprachig mit Auto-Erkennung:** Deutsch, Türkisch, Englisch und viele weitere Sprachen. Sohbet transkribiert **immer in der gesprochenen Sprache**, ohne ungefragte Übersetzung.
- ⌨️ **Globale Tastenkombination:** Standard `Strg + Umschalt + Leertaste`, frei belegbar. **Push-to-Talk** (gedrückt halten) oder **Start/Stopp**, Abbruch jederzeit mit `ESC`.
- 📋 **Einfügen direkt am Cursor:** Über Zwischenablage + `Strg+V` mit automatischer Wiederherstellung deiner vorherigen Zwischenablage, alternativ per direkter Tastatureingabe.
- 🎙️ **Anpassbares Aufnahme-Overlay:**
  - **Standard:** breites Banner mit Status-Text, Live-Schallwelle und Timer
  - **Kompakt (Mini-Kapsel):** kleines Status-Icon, Audio-Pegel und Timer, sonst nichts
  - **5 Positionen:** oben Mitte, oben links, oben rechts, unten links, unten rechts (immer oberhalb der Taskleiste)
  - **Deckkraft 30–100 %** per Schieberegler, inklusive Live-Vorschau
  - Stiehlt nie den Fokus und lässt Mausklicks durch
- 🧠 **Alle KI-Modelle auf jedem PC:** Von `tiny` (75 MB) bis `large-v3` (3 GB), jederzeit herunterladbar und wählbar. Sohbet erkennt deine Hardware und markiert das passende Modell als unverbindliche Empfehlung („Empfohlen für diesen PC“).
- ⚡ **GPU-Beschleunigung mit automatischem Fallback:** **CUDA** (NVIDIA) → **Vulkan** (NVIDIA, AMD, Intel) → **CPU**. Sohbet läuft auf jedem PC, auch ohne Grafikkarte.
- 🕘 **Durchsuchbarer Verlauf:** Alle Diktate mit Sprach-Tag (DE, EN, TR …), Wortanzahl und Kopier-Button. Wird nur lokal gespeichert und lässt sich abschalten.
- 🎨 **Modernes Windows-11-Design:** Fluent-Oberfläche in **Dunkel**, **Hell** oder **wie Windows**, im Sohbet-Look in Sky-Blue mit warmem Orange-Akzent.
- 🎮 **Gaming-freundlich:** Kaum CPU-Last im Hintergrund. Das Modell wird nach Inaktivität automatisch aus VRAM/RAM entladen.
- 🔄 **Automatische Updates:** Beim Start prüft Sohbet still im Hintergrund, ob eine neue Version vorliegt (offline ohne Fehlermeldung), und installiert sie auf Wunsch mit einem Klick.

---

## 📥 Installation (für Einsteiger)

1. Öffne die **[neueste Version unter Releases](https://github.com/ademtasdemir-dev/Sohbet/releases/latest)**.
2. Lade die Datei **`Sohbet-Setup-x.y.z.exe`** herunter (zum Beispiel `Sohbet-Setup-1.0.0.exe`).
3. **Doppelklick** auf die Datei und dem Installationsassistenten folgen. Fertig!

> 💡 **Hinweis:** Falls Windows SmartScreen „Der Computer wurde durch Windows geschützt“ anzeigt, klicke auf **„Weitere Informationen“** → **„Trotzdem ausführen“**. Das ist bei neuen, noch nicht signierten Open-Source-Programmen normal.

### Erster Start

Beim ersten Start öffnet Sohbet die Seite **„KI-Modelle“**. Wähle einmalig ein Sprachmodell und klicke auf **„Herunterladen“**. Das für deinen PC empfohlene Modell ist grün markiert. Danach arbeitet Sohbet **dauerhaft ohne Internet**.

| Modell | Größe | Geeignet für |
| :--- | ---: | :--- |
| `tiny` | 75 MB | Schnelltests, sehr schwache Hardware |
| `base` | 142 MB | ältere PCs, kurze Diktate |
| `small` | 466 MB | gute Balance auf PCs ohne starke GPU |
| `medium` | 1,5 GB | hohe Genauigkeit, ausgewogener Verbrauch |
| `large-v3-turbo (Q5)` | 574 MB | bestes Preis-Leistungs-Verhältnis (GPU oder starke CPU) |
| `large-v3-turbo` | 1,6 GB | beste Qualität bei hohem Tempo (GPU mit ≥ 10 GB VRAM) |
| `large-v3` | 3,0 GB | maximale Präzision, schwierige Akzente |

---

## 🗣️ So funktioniert's

1. Klicke in ein beliebiges Textfeld (E-Mail, Dokument, Chat, Browser …).
2. Halte **`Strg + Umschalt + Leertaste`** gedrückt und sprich.
3. Lass die Tasten los. Der Text wird lokal erkannt und direkt eingefügt. ✨

Du kannst auch direkt im Sohbet-Fenster unter **„Diktat“** diktieren: Der Text erscheint dann in der Live-Vorschau und lässt sich mit **„Text kopieren“** übernehmen.
Mit **Rechtsklick auf das Sohbet-Symbol** im Infobereich erreichst du Aufnahme, Moduswechsel, das letzte Diktat, **„Nach Updates suchen“** und „Beenden“.

---

## 🛠️ Fehlerbehebung

| Problem | Lösung |
| :--- | :--- |
| **Es erscheint kein Text** | Unter *Einstellungen → Mikrofon* auf **„Mikrofon testen“** klicken und prüfen, ob der Pegel ausschlägt. In Windows unter *Datenschutz & Sicherheit → Mikrofon* den Zugriff für Desktop-Apps erlauben. |
| **Text wird in einer App nicht eingefügt** | Die *Wiederherstellungs-Verzögerung* auf 300–400 ms erhöhen oder auf **„Direkte Tastatureingabe“** umstellen. Läuft die Ziel-App als Administrator, muss Sohbet ebenfalls mit Admin-Rechten laufen. |
| **Transkription ist langsam** | Unter *KI-Modelle* ein kleineres Modell wählen (z. B. `small` oder `large-v3-turbo (Q5)`) und prüfen, ob *GPU-Beschleunigung* aktiv ist. |
| **PC ohne Internet** | Eine `ggml-*.bin`-Datei auf einem anderen Gerät herunterladen und über *KI-Modelle → „.bin importieren“* einbinden. |

---

## 👩‍💻 Für Entwickler

Voraussetzungen: Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/) und für die Setup-EXE [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
# Tests ausführen
dotnet test tests\Sohbet.Tests\Sohbet.Tests.csproj -c Release

# Tests + Self-Contained-Build + Windows-Installer
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 -Version "1.0.0"
# → installer\Output\Sohbet-Setup-1.0.0.exe
```

**Release veröffentlichen:** Version in `src/Sohbet/Sohbet.csproj` anheben, committen und einen Tag `vX.Y.Z` pushen. GitHub Actions baut, testet und veröffentlicht `Sohbet-Setup-X.Y.Z.exe` automatisch als Release. Die Update-Funktion der App findet es anschließend von selbst.

<details>
<summary><b>Projektstruktur</b></summary>

```text
Sohbet/
├── src/Sohbet/
│   ├── App.xaml(.cs)                 # Start, Single-Instance, Tray, Update-Prüfung
│   ├── Assets/                       # app.ico, Logo, Status-Icons (Aufnahme / Pause / KI)
│   ├── Models/                       # Einstellungen, Modellkatalog, Verlaufseinträge
│   ├── Services/
│   │   ├── AudioRecorderService.cs   # Mikrofon (NAudio, 16 kHz Mono, RMS-Pegel)
│   │   ├── DictationCoordinator.cs   # Aufnahme → Transkription → Einfügen
│   │   ├── GlobalHotkeyService.cs    # Globaler Tastatur-Hook (Push-to-Talk / Toggle / ESC)
│   │   ├── HardwareProbeService.cs   # GPU/VRAM/RAM-Erkennung + Modell-Empfehlung
│   │   ├── HistoryService.cs         # Lokaler Diktat-Verlauf (history.json)
│   │   ├── ModelManagerService.cs    # Download / Import / Löschen der Modelle
│   │   ├── SettingsService.cs        # settings.json, Autostart
│   │   ├── TextInjectorService.cs    # Einfügen per Zwischenablage oder SendInput
│   │   ├── UpdateService.cs          # GitHub-Releases-Prüfung, Download & Start des Installers
│   │   └── WhisperTranscriptionService.cs # whisper.cpp (CUDA → Vulkan → CPU)
│   ├── Themes/                       # Fluent-Styles + Farbpaletten Dunkel / Hell
│   └── UI/                           # Hauptfenster, Overlay, Schallwelle, Tray, Dialoge
├── tests/Sohbet.Tests/               # xUnit-Tests
├── installer/                        # Inno-Setup-Skript + Build-Skript
├── branding/                         # Logo, Banner, UI-Assets
├── docs/                             # Architektur & README-Grafiken
└── .github/workflows/                # CI: Build, Tests, Release bei Tag v*
```

Laufzeitdaten (Einstellungen, Verlauf, Modelle) liegen ausschließlich unter `%LocalAppData%\Sohbet\`.
Für portable Nutzung oder Tests kann ein eigener Datenordner übergeben werden: `Sohbet.exe --data-dir="D:\SohbetDaten"`.

</details>

---

## 📄 Lizenz

MIT-Lizenz, siehe [LICENSE](LICENSE).
Verwendete Open-Source-Komponenten: [whisper.cpp](https://github.com/ggerganov/whisper.cpp) / [Whisper.net](https://github.com/sandrohanea/whisper.net) (MIT) und [NAudio](https://github.com/naudio/NAudio) (MIT).
Die Architektur-Hintergründe stehen in [docs/ANALYSE_UND_ARCHITEKTUR.md](docs/ANALYSE_UND_ARCHITEKTUR.md).
