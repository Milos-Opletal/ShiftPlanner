# ShiftPlanner – Plánování služeb lékařů v nemocnici

Školní projekt pro předmět PV (SPŠE Ječná, Praha 2).  
Desktopová aplikace v C# (.NET 8 Windows / WinForms) pro fyzicky paralelní generování a vyhledávání přípustných rozpisů 12hodinových denních a nočních služeb lékařů.

> Podrobnou technickou dokumentaci (architekturu, UML diagramy, konfiguraci, datové formáty a testy) najdete v [dokumentaci projektu](doc/DOCUMENTATION.md).

## Struktura projektu

- `src/ShiftPlanner/` – zdrojové kódy aplikace (`Models/`, `Rules/`, `Engine/`, `IO/`, `UI/`, `Program.cs`)
- `scenarios/` – připravené ukázkové scénáře v JSON (`VO1.json`, `VT2.json`, `VU3.json`, `O4V.json`, `R5X.json`)
- `test/ShiftPlanner.Tests/` – automatické xUnit testy (scénáře VO1–R5X, paralelní shoda, Pause/Resume/Timeout/Stop/Restart, JSON, CSV, e-mail)
- `doc/DOCUMENTATION.md` – kompletní dokumentace projektu (architektura, UML diagramy, konfigurace, testy, chybové stavy)
- `bin/run.bat` – spouštěcí skript bez nutnosti otevírat IDE

## Požadavky a spuštění bez IDE

- **Cílová platforma:** Windows 10/11 (x64) s nainstalovaným **.NET 8 Desktop Runtime** (`Microsoft.WindowsDesktop.App 8.0.x`).
- **Spuštění bez IDE:**
  1. Spusťte `bin\run.bat` (automaticky přeloží Release verzi, pokud ještě neexistuje, a spustí samostatné `ShiftPlanner.exe`), nebo
  2. Přeložte jednou příkazem `dotnet build ShiftPlanner.sln -c Release` a spusťte `src\ShiftPlanner\bin\Release\net8.0-windows\ShiftPlanner.exe`.
- **Spuštění testů:**
  ```powershell
  dotnet test ShiftPlanner.sln
  ```

## Základní funkce

1. **Univerzální konfigurace** – libovolný počet dnů, lékařů, atestací, individuální dostupnosti i preference pro každou směnu zvlášť, požadavky na počty a atestace pro denní i noční směny zvlášť a 8 typů pravidel.
2. **3 režimy výpočtu** – *Bez omezení*, *Omezení počtu řešení (Limit N)* a *Časový limit (Timeout)*.
3. **Skutečně paralelní výpočet** – rozdělení stavového stromu po prvním dni do `ConcurrentQueue` (nulová duplicita práce), nativní OS vlákna (`Thread`), `ManualResetEventSlim` pro pauzu s 0 % CPU a `CancellationTokenSource` pro čisté ukončení.
4. **Interaktivní ovládání za běhu** – *Spustit*, *Pozastavit*, *Pokračovat (Resume)*, *Restartovat*, *Ukončit výpočet*, živý přehled všech vláken a automatický záznam průběhu do logu (`logs/run_<čas>_pid<PID>.log`) odolný proti pádu OS.
5. **Něco navíc** – rozesílání osobního rozpisu směn každému lékaři na e-mail přes HTTPS API (**Brevo**), pre-flight diagnostika nesplnitelných zadání (`ProblemValidator`), hodnocení kvality rozpisu podle preferencí lékařů a rovnoměrnosti zátěže, ukládání/načítání konfigurací v JSON a export rozpisu do CSV pro lékaře.

## Licence

Projekt je vydán pod licencí [MIT](LICENSE).
