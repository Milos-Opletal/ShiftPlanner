# ShiftPlanner – Dokumentace projektu

| Položka | Hodnota |
|---|---|
| **Název projektu** | ShiftPlanner – Plánování služeb lékařů v nemocnici |
| **Typ projektu** | Školní projekt (předmět Programové vybavení) |
| **Škola** | Střední průmyslová škola elektrotechnická, Praha 2, Ječná 30 |
| **Autor** | Miloš Opletal |
| **Kontakt** | GitHub: `Milos-Opletal` (`Milos-Opletal@users.noreply.github.com`) |
| **Datum vypracování** | 30. 12. 2026 |
| **Verze** | 1.0.0 |

---

## 1. Specifikace požadavků

### 1.1 Funkční požadavky
- **Univerzální model nemocnice:** definice libovolného počtu dnů, počátečního dne v týdnu, seznamu lékařů, jejich atestací, e-mailů, individuální dostupnosti a měkkých preferencí pro každou 12hodinovou směnu (denní / noční) zvlášť.
- **Konfigurovatelné požadavky směn:** pro každý den i směnu zvlášť lze nastavit požadovaný počet lékařů a minimální počet lékařů s danými atestacemi (zvlášť pro denní, noční nebo obě směny).
- **Systém pravidel:** 8 univerzálních pravidel s okamžitým prořezáváním během prohledávání:
  1. `MaxOneShiftPerDay` – maximálně 1 služba denně (všichni nebo konkrétní lékař).
  2. `NoDayAfterNight` – zákaz denní služby bezprostředně po noční.
  3. `NoConsecutiveNights` – zákaz dvou nočních služeb po sobě.
  4. `MaxConsecutiveWorkDays` – maximální počet pracovních dnů v řadě.
  5. `MaxShifts` – maximální počet služeb v zadaném rozmezí dnů (volitelně jen denní / noční).
  6. `MinShifts` – minimální počet služeb v zadaném rozmezí dnů (volitelně jen denní / noční).
  7. `MustWorkWithAny` – lékař smí sloužit pouze s alespoň jedním z povolených kolegů.
  8. `CannotWorkTogether` – dva lékaři nesmí sloužit společně (všechny dny / všední dny / víkendy).
- **Tři režimy běhu:**
  1. `Unlimited` (*Bez omezení*) – nalezení všech přípustných rozpisů.
  2. `Limit` (*Omezení počtu řešení*) – ukončení výpočtu po nalezení přesně `N` různých rozpisů.
  3. `Timeout` (*Časový limit*) – ukončení výpočtu po uplynutí `X` sekund.
- **Interaktivní ovládání za běhu:** výpočet se nespouští automaticky po startu aplikace; za běhu je kdykoli k dispozici *Spustit*, *Pozastavit*, *Pokračovat (Resume)*, *Restartovat*, *Ukončit výpočet* a průběžné sledování stavu výpočtu i všech pracovních vláken.
- **Odolné logování:** průběžný záznam událostí a periodických checkpointů každého vlákna do unikátního souboru na disku s vynuceným zápisem (`Flush(true)`), bezpečný při pádu OS i při souběžném spuštění více instancí aplikace.
- **Funkce navíc:**
  - Rozesílání osobního rozpisu směn každému lékaři na e-mail přes **Brevo HTTPS API** (každý lékař dostane pouze své směny a kolegy na téže směně).
  - Pre-flight diagnostika nesplnitelných zadání (`ProblemValidator`) s jasným vysvětlením rozporu ještě před spuštěním výpočtu.
  - Hodnocení kvality rozpisu podle preferencí lékařů a rovnoměrnosti zátěže (`Schedule.CalculateScore`).
  - Import/export celého zadání v JSON a export rozpisu do CSV pro lékaře.

### 1.2 Nefunkční požadavky
- **Skutečný fyzický paralelismus:** využití nativních OS vláken (`System.Threading.Thread`) přes více jader CPU bez duplicitní práce a bez uváznutí (deadlocku).
- **Spustitelnost na školním PC bez IDE:** cílový framework `.NET 8 Windows` (`net8.0-windows`), nulové externí knihovny v hlavní aplikaci.
- **Čitelnost a udržovatelnost:** přehledná struktura složek (`/src`, `/test`, `/doc`, `/bin`) a čistý, snadno vysvětlitelný kód.

---

## 2. Architektura aplikace

Aplikace je rozdělena do logických vrstev s oddělením doménového modelu, pravidel, paralelního výpočetního jádra, vstupně-výstupních operací a uživatelského rozhraní:

- **`Models/`** – datové struktury (`Doctor`, `Certification`, `DayShifts`, `ShiftRequirement`, `DayRequirement`, `Schedule`, `ShiftType`, `ShiftAvailability`, `Weekday`).
- **`Rules/`** – abstraktní třída `Rule` a 8 konkrétních pravidel (návrhový vzor **Strategy**).
- **`Engine/`** – paralelní solver `Generator` (návrhové vzory **Producer-Consumer / Work Queue** a **Facade**), konfigurace `GeneratorConfig`, snapshoty stavu `EngineStatus`/`WorkerStatus` a předběžný validátor `ProblemValidator`.
- **`IO/`** – `ConfigSerializer` (JSON), `ScheduleFormatter` (tabulka + CSV), `RunLogger` (logování na disk), `AppSettings` (lokální `settings.json`) a `EmailSender` (Brevo HTTPS API).
- **`scenarios/`** – připravené ukázkové scénáře uložené v souborech JSON (`VO1.json`, `VT2.json`, `VU3.json`, `O4V.json`, `R5X.json`).
- **`UI/`** – jednoduché nativní WinForms rozhraní `MainForm` v češtině bez externích závislostí.

### 2.1 Přehledové schéma komponent

```mermaid
flowchart LR
    User["Uživatel"] --> UI["UI (MainForm / WinForms)"]
    UI --> Gen["Engine (Generator + ProblemValidator)"]
    UI --> IO_Cfg["IO (ConfigSerializer / AppSettings)"]
    UI --> IO_Out["IO (ScheduleFormatter / EmailSender)"]
    Gen --> Rules["Rules (8 pravidel / Strategy)"]
    Gen --> Models["Models (Doctor, Schedule, Requirements)"]
    Gen --> Log["IO (RunLogger -> logs/*.log)"]
    IO_Out --> Brevo["Brevo HTTPS API (port 443)"]
    IO_Out --> Csv["Export rozpisu (.csv)"]
    IO_Cfg --> Json["Konfigurace (.json / settings.json)"]
```

### 2.2 Strukturální diagram tříd (UML Class Diagram)

```mermaid
classDiagram
    class MainForm {
        -Generator _generator
        -AppSettings _settings
        -Timer _statusTimer
    }

    class Generator {
        +string ProblemName
        +int DayCount
        +Weekday StartWeekday
        +HashSet~Doctor~ Doctors
        +List~DayRequirement~ DayRequirements
        +List~Rule~ Rules
        +GeneratorConfig Config
        +Start() ValidationResult
        +Pause() void
        +Resume() void
        +Restart() ValidationResult
        +Stop() void
        +GetStatus() EngineStatus
        +GetBestSolution() Schedule
    }

    class ProblemValidator {
        +Validate(Generator) ValidationResult
    }

    class Rule {
        <<abstract>>
        +CheckPartial(Schedule, int, int) bool
        +CheckComplete(Schedule) bool
    }

    class Doctor {
        +int Id
        +string Name
        +string Email
        +List~DayShifts~ Availability
        +HashSet~Certification~ Certifications
        +IsAvailable(int, int) bool
        +IsPreferred(int, int) bool
    }

    class Schedule {
        +int DayCount
        +List~Doctor~[][] Assignments
        +double Score
        +Clone() Schedule
        +CalculateScore(allDoctors) double
    }

    class RunLogger {
        +string LogFilePath
        +Log(eventType, message, workerId, flushToDisk) void
    }

    class ConfigSerializer {
        +SaveToFile(Generator, string) void
        +LoadFromFile(string) Generator
    }

    class EmailSender {
        +SendSchedulesAsync(Schedule, doctors, settings) Task~EmailSendSummary~
        +BuildDoctorEmailBody(Schedule, Doctor) string
    }

    class AppSettings {
        +string SenderEmail
        +string EmailApiKey
        +Load() AppSettings
        +Save() void
    }

    MainForm --> Generator
    MainForm --> ConfigSerializer
    MainForm --> EmailSender
    MainForm --> AppSettings
    Generator --> ProblemValidator
    Generator --> Rule
    Generator --> Doctor
    Generator --> Schedule
    Generator --> RunLogger
    EmailSender --> AppSettings
```

### 2.3 Paralelismus a volba synchronizačních primitiv

| Primitivum | Účel a důvod volby |
|---|---|
| `ConcurrentQueue<WorkItem>` | Před startem vláken metoda `CreateDayZeroWorkItems()` vytvoří všechny přípustné kombinace 1. dne (denní + noční směna). Každý `WorkItem` představuje disjunktní podstrom, takže žádná dvě vlákna nikdy nepočítají stejný rozpis dvakrát. |
| `ManualResetEventSlim` | Implementace `Pause()` (`Reset()`) a `Resume()` (`Set()`). Pozastavená vlákna čekají blokovaně bez zatížení CPU (0 % CPU). |
| `CancellationTokenSource` | Čisté a rychlé zastavení všech vláken při `Stop()`, `Restart()`, dosažení `LIMIT N` nebo vypršení `TIMEOUT X` (`CancelAfter`). |
| `Interlocked` | Bez-zámkové (lock-free) atomické inkrementování počtu prohledaných uzlů (`_totalNodesExplored`, `worker.NodesExplored`) a dokončených úloh. |
| `lock` | Pouze při uložení nalezeného platného řešení (ochrana `_storedSolutions`, `_bestSchedule` a přesného limitu `N`), při změnách životního cyklu a při zápisu do log souboru. |

---

## 3. Běh aplikace (behaviorální diagramy)

### 3.1 Stavový automat výpočetního jádra (`EngineState`)

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Running : Start() [validace OK]
    Idle --> Idle : Start() [validace selhala]
    Running --> Paused : Pause()
    Paused --> Running : Resume()
    Running --> Completed : Fronta prázdná / Limit N / Timeout X
    Running --> Stopped : Stop()
    Paused --> Stopped : Stop()
    Running --> Faulted : Neošetřená výjimka ve vlákně
    Completed --> Running : Start() / Restart()
    Stopped --> Running : Start() / Restart()
    Faulted --> Running : Restart()
```

### 3.2 Sekvenční diagram paralelního výpočtu, pauzy a rozeslání e-mailů

```mermaid
sequenceDiagram
    participant U as Uživatel (MainForm)
    participant G as Generator (Coordinator)
    participant Q as ConcurrentQueue
    participant W as Worker vlákna (1..K)
    participant L as RunLogger (Disk)
    participant E as EmailSender (Brevo API)

    U->>G: Start()
    G->>G: ProblemValidator.Validate()
    G->>Q: Naplnit WorkItems (kombinace 1. dne)
    G->>L: Log("START", flushToDisk: true)
    G->>W: Spustit vlákna Thread

    loop Dokud není fronta prázdná nebo zrušeno
        W->>Q: TryDequeue(out item)
        W->>W: Rekurzivní backtracking + CheckPartialRules()
        W->>G: RecordSolution() [lock]
        W->>L: Log("CHECKPOINT", flushToDisk: true) každých 250 000 uzlů
    end

    U->>G: Pause()
    G->>G: _pauseGate.Reset()
    W->>W: _pauseGate.Wait(token) [0% CPU]

    U->>G: Resume()
    G->>G: _pauseGate.Set()
    W->>W: Pokračování v prohledávání

    W->>G: Poslední vlákno skončí (Interlocked.Decrement == 0)
    G->>L: Log("COMPLETE", flushToDisk: true)

    U->>E: Odeslat rozpis e-mailem (volitelné)
    E-->>U: Souhrn odeslaných / přeskočených e-mailů
```

---

## 4. Rozhraní, závislosti a prostředí

### 4.1 Aplikace (`src/ShiftPlanner`)
- **Jazyk a platforma:** C# 12, `.NET 8.0` (`net8.0-windows`, WinForms).
- **Externí knihovny třetích stran:** **žádné** (pouze standardní knihovna .NET BCL a `System.Windows.Forms`).
- **Externí služby:** volitelné rozesílání e-mailů přes HTTPS (`POST`, port 443) na API služby **Brevo** (`https://api.brevo.com/v3/smtp/email`). Konfigurace (`SenderEmail`, `EmailApiKey`) se ukládá lokálně do `settings.json` vedle `.exe` (soubor je v `.gitignore`, aby nedošlo k úniku API klíče do Gitu).
- **Databáze:** aplikace nevyužívá databázi.

### 4.2 Testovací projekt (`test/ShiftPlanner.Tests`)
- `Microsoft.NET.Test.Sdk` (`17.11.1`)
- `xunit` (`2.9.2`)
- `xunit.runner.visualstudio` (`2.8.2`)

---

## 5. Konfigurace a datové formáty (import / export)

### 5.1 Parametry běhu (`GeneratorConfig`)

| Parametr | Datový typ | Přípustné hodnoty | Význam |
|---|---|---|---|
| `Mode` | `RunMode` | `Unlimited`, `Limit`, `Timeout` | Režim ukončení výpočtu |
| `SolutionLimit` | `long` | `>= 1` | Cílový počet řešení v režimu `Limit` |
| `TimeoutSeconds` | `double` | `> 0` | Maximální doba běhu v sekundách v režimu `Timeout` |
| `WorkerCount` | `int` | `1..64` | Maximální počet paralelních vláken |
| `MaxStoredSolutions` | `int` | `>= 1` (výchozí `1000`) | Limit rozpisů držených v paměti (prevence OOM u milionů řešení) |

### 5.2 Formát JSON pro import / export zadání (`ConfigSerializer`)

- **Povinné položky:** `ProblemName`, `DayCount`, `StartWeekday`, `Doctors`, `DayRequirements`, `Rules`.
- **Nepovinné položky:** `Config` (výchozí hodnoty), `Certifications` (prázdný seznam), `Doctors[].Email` (prázdný řetězec).
- `Doctors[].Availability`: pole dvojic `[denni, nocni]` s hodnotami `"Unavailable"`, `"Available"` nebo `"Preferred"`.
- `Rules[].Type`: `"MaxOneShiftPerDay"`, `"NoDayAfterNight"`, `"NoConsecutiveNights"`, `"MaxConsecutiveWorkDays"`, `"MaxShifts"`, `"MinShifts"`, `"MustWorkWithAny"`, `"CannotWorkTogether"`.

Ukázka minimálního JSON souboru:
```json
{
  "ProblemName": "VO1 - Jednoduché plánování",
  "DayCount": 2,
  "StartWeekday": "Monday",
  "Config": { "Mode": "Unlimited", "WorkerCount": 4 },
  "Certifications": [],
  "Doctors": [
    {
      "Id": 0,
      "Name": "Adam",
      "Email": "adam@nemocnice.cz",
      "CertificationIds": [],
      "Availability": [["Available", "Preferred"], ["Available", "Available"]]
    }
  ],
  "DayRequirements": [
    {
      "DayShift": { "TotalDoctors": 1, "RequiredCertifications": {} },
      "NightShift": { "TotalDoctors": 1, "RequiredCertifications": {} }
    }
  ],
  "Rules": [
    { "Type": "MaxOneShiftPerDay" }
  ]
}
```

### 5.3 Formát CSV pro export rozpisu (`ScheduleFormatter.ExportCsv`)
- Kódování UTF-8, oddělovač středník `;` (přímé otevření v českém Excelu).
- Hlavička: `Den;DenVTydnu;DenniSluzba;NocniSluzba`.
- Příklad řádku: `1;Pondělí;Adam, Gabriela;Barbora, David`.

### 5.4 Formát log souboru (`RunLogger`)
- Ukládá se do `logs/run_<yyyyMMdd_HHmmss_fff>_pid<PID>.log` (unikátní název pro každou instanci i spuštění).
- Struktura řádku: `<UTC čas> | PID=<pid> | TID=<tid> | <Coordinator/Worker-N> | <UDÁLOST> | <zpráva>`.

---

## 6. Instalace, spuštění a návod k použití

Stručný návod je uveden také v [README.md](../README.md).

1. **Požadavek:** Windows 10/11 (x64) s `.NET 8 Desktop Runtime`.
2. **Spuštění bez IDE:** spusťte `bin\run.bat` nebo přeložený `src\ShiftPlanner\bin\Release\net8.0-windows\ShiftPlanner.exe`.
3. **Základní postup v aplikaci:**
   - Na záložce **Nastavení & Spuštění** klikněte na **Nový scénář** nebo **Načíst...** (výchozí složka `scenarios/` obsahuje `VO1.json`–`R5X.json`). Zde lze také uložit Brevo odesílací e-mail a API klíč.
   - Na záložkách **Atestace & Lékaři**, **Požadavky směn** a **Pravidla** upravte libovolná omezení, atestace, dostupnosti i preference.
   - Nastavte režim a max. počet vláken a klikněte na **Spustit**.
   - Během výpočtu lze kdykoli používat **Pozastavit**, **Pokračovat (Resume)**, **Restartovat** a **Ukončit výpočet**.
   - Na záložce **Výsledky** prohlédněte nalezené rozpisy, zobrazte nejlepší rozpis podle skóre, exportujte jej do CSV nebo jej rozpošlete lékařům e-mailem.

---

## 7. Chybové stavy a jejich řešení

| Chybový stav | Příčina | Chování aplikace a řešení |
|---|---|---|
| Nesplnitelné zadání (např. R5X) | Nedostatek dostupných lékařů, chybějící atestace nebo rozpor `MinShifts > MaxShifts`. | `ProblemValidator` výpočet nespustí a vypíše konkrétní dny/pravidla, která způsobují rozpor. |
| Neplatný / poškozený JSON | Chybná syntaxe nebo neznámý typ pravidla při načítání souboru. | `ConfigSerializer` vyhodí výjimku, UI zobrazí chybovou hlášku a zachová předchozí konfiguraci. |
| Pokus o spuštění za běhu | Kliknutí na `Spustit`, když výpočet již běží nebo je pozastaven. | `Generator.Start()` vyhodí `InvalidOperationException`, UI uživatele upozorní. |
| Chyba při odesílání e-mailu | Chybějící/neplatný Brevo API klíč, neověřený odesílatel nebo výpadek sítě. | `EmailSender` zachytí chybu pro jednotlivého příjemce a vypíše přesný HTTP stavový kód i detail v souhrnu; aplikace nespadne. |
| Výjimka ve worker vlákně | Neočekávaná chyba při výpočtu. | Stav se přepne na `Faulted`, chyba se ihned zapíše do logu s `Flush(true)` a ostatní vlákna doběhnou bezpečně. |
| Náhlý pád / restart OS | Výpadek napájení uprostřed dlouhého výpočtu. | Log soubor na disku obsahuje události `START`, `DISPATCH`, `PAUSE`/`RESUME` a `CHECKPOINT` každého vlákna pro zpětnou analýzu. |

---

## 8. Ověření, testování a validace

Automatická testovací sada v `test/ShiftPlanner.Tests/SchedulerTests.cs` (spouštěná přes `dotnet test ShiftPlanner.sln`) ověřuje 10 scénářů:

| Test | Ověřovaný požadavek | Výsledek |
|---|---|---|
| `VO1_FindsExactFourDistinctSolutions` | Kompletnost a správnost na VO1 (4 řešení) | PASS |
| `VT2_MultiThreadMatchesSingleThreadWithZeroDuplicates` | Shoda 1 vlákna vs. 8 vláken na VT2 (`4 066 278` řešení, nulová duplicita) | PASS |
| `VU3_LimitModeStopsAtExactTenSolutions` | Režim `LIMIT 10`, atestace, `MustWorkWithAny`, `CannotWorkTogether`, `NoConsecutiveNights` | PASS |
| `O4V_FourWeekScenarioFindsValidSchedule` | 28 dnů, 10 lékařů, rozdílné víkendy, 8 pravidel, `LIMIT 1` | PASS |
| `R5X_PreFlightValidatorDetectsImpossibleFriday` | Okamžitá detekce nesplnitelného pátku bez zbytečného výpočtu | PASS |
| `PauseResumeAndTimeout_WorkCleanly` | Pozastavení, obnovení, vypršení `TIMEOUT` a zápis log souboru | PASS |
| `StopAndRestart_CleanlyResetAndComplete` | Okamžité ukončení a čistý restart od začátku | PASS |
| `JsonSerializer_RoundTripPreservesRulesAndPreferences` | Uložení a zpětné načtení JSON včetně preferencí na směny | PASS |
| `ScheduleFormatter_GeneratesTableAndCsv` | Čitelná tabulka pro lékaře a CSV export | PASS |
| `EmailSender_BuildsPersonalDoctorEmailAndRoundTripsEmailInJson` | Sestavení osobního e-mailu lékaře a uložení e-mailu v JSON | PASS |

Všechny požadavky ze zadání, pokynů, hodnocení i dokumentačních pravidel byly ověřeny a splněny.

---

## 9. Právní a licenční aspekty

Aplikace je vyvinuta autorem (Miloš Opletal) jako školní projekt a je šířena pod svobodnou licencí **MIT** (viz soubor [LICENSE](../LICENSE)). Veškerý zdrojový kód aplikace v `/src` je vlastní dílo autora bez cizího přejatého kódu; testovací projekt v `/test` využívá veřejné balíčky NuGet (`xUnit`, `Microsoft.NET.Test.Sdk`) v souladu s jejich licencemi (Apache-2.0 / MIT).
