# Fourway.Import – Synchronizační CLI nástroj (JDF + GTFS)

CLI nástroj určený k periodické synchronizaci jízdních řádů do PostgreSQL databáze. Podporuje dva zdroje:

- **JDF** – celostátní informační systém o jízdních řádech (CIS JŘ),
- **GTFS** – statický feed dopravce (výchozí DPMHK, lze zadat jiný soubor/URL).

Aplikace je navržena pro spouštění formou systémového Cron Jobu (např. v Dokploy), kde se spustí, stáhne nejnovější data, provede inkrementální změny a ukončí se.

---

## 1. Jak to funguje (Architektura a Pipeline)

Celý proces probíhá v následujících krocích:

```
[Cron Job] -> [1. Stažení JDF.zip / GTFS.zip]
                  |
             [2. Otevření archivu]
                  |
             [3. Načtení známých FileHash z DB do paměti (HashSet)]
                  |
             [4. Založení import_runs a iterace přes balíčky]
             /                          \
   (Hash v DB existuje)        (Hash v DB není - nový/změněný)
            |                                    |
   [Přeskočeno (0 ms)]          [Rozbalení a parsování balíčku]
                                                 |
                                [Normalizace linky, zastávek, spojů a kalendářů]
                                                 |
                                [Deduplikace zastávek, dopravců, linek a kalendářů]
                                                 |
                                [NpgsqlBinaryImporter: PostgreSQL COPY]
                                                 |
                                [Uložení hashe + source_entity_refs do import_batches]
```

Importér zůstává jedním spustitelným projektem. `Pipeline/ImportCoordinator` řídí zdroje a společný reset databáze, `Sources/Jdf` obsahuje JDF downloader a parser, `Sources/Gtfs` obsahuje GTFS downloader, ZIP/CSV parser, normalizaci a orchestrátor. `Sources/Common` sdílí stahování archivů. `Normalization` převádí zdrojové kódy na společné záznamy a `Persistence` obsluhuje SQL/Npgsql `COPY`. `Validation` ověřuje tvar a konzistenci balíčku před zápisem. Nový formát se přidá jako další adaptér v `Sources`, nikoli jako nový proces nebo nový projekt. Kanonické entity, EF konfigurace a migrace zůstávají ve `Fourway.Core`.

Každý běh je zaznamenán v `import_runs`; úspěšně zpracované balíčky mají záznam v `import_batches` a mapování zdrojových identifikátorů na kanonické dopravce, zastávky, linky a spoje v `source_entity_refs`. Starší `stop_source_refs` zůstává kvůli kompatibilitě zachováno.

Chyba některého balíčku znamená částečný/neúspěšný výsledek a nenulový exit code. Cron tak pozná selhání i tehdy, když importer dokončí zpracování ostatních balíčků.

Před prvním spuštěním po nasazení musí být aplikované databázové migrace (běžně je aplikuje start `Fourway.Core` API). Importér migrace automaticky nespouští.

---

## 2. Klíčové technické principy

### A. Rychlost a výkon: Proč Npgsql Binary `COPY` místo EF Core
JDF data pro celou ČR obsahují ~13 000 linek, stovky tisíc spojů a **3 až 8 milionů záznamů v `stop_times`**.
- **Problém EF Core:** EF Core Change Tracker by musel sledovat miliony objektů v paměti. To způsobuje vysokou spotřebu RAM (jednotky GB), zahlcení Garbage Collectoru a pomalé vkládání (parsování tisíců SQL `INSERT` příkazů trvá hodiny).
- **Řešení s `NpgsqlBinaryImporter`:** Využíváme nativní protokol PostgreSQL `COPY ... FROM STDIN (FORMAT BINARY)`. Data se streamují přímo ze socketu do tabulek rychlostí **150 000 – 500 000 řádků/s** bez nutnosti parsovat SQL text a bez alokací paměti.

Úryvek kódu pro streaming časů zastavení (`Persistence/PostgresBulkImporter.cs`):
```csharp
await using var stWriter = await conn.BeginBinaryImportAsync(
    """
    COPY stop_times (
        trip_id, stop_sequence, route_stop_id, stop_id, platform_code,
        arrival_time, departure_time, arrival_time_max, departure_time_max,
        stop_kind, request_stop, board_front, tariff_km, actual_km
    ) FROM STDIN (FORMAT BINARY);
    """, ct);

foreach (var st in stopTimesToInsert)
{
    await stWriter.StartRowAsync(ct);
    await stWriter.WriteAsync(st.TripId, NpgsqlDbType.Uuid, ct);
    await stWriter.WriteAsync(st.StopSequence, NpgsqlDbType.Integer, ct);
    await stWriter.WriteAsync(st.RouteStopId, NpgsqlDbType.Uuid, ct);
    await stWriter.WriteAsync(st.StopId, NpgsqlDbType.Uuid, ct);
    await stWriter.WriteAsync(st.PlatformCode, NpgsqlDbType.Varchar, ct);
    await stWriter.WriteAsync(st.ArrivalTime, NpgsqlDbType.Interval, ct);
    await stWriter.WriteAsync(st.DepartureTime, NpgsqlDbType.Interval, ct);
    await stWriter.WriteAsync(st.ArrivalTimeMax, NpgsqlDbType.Interval, ct);
    await stWriter.WriteAsync(st.DepartureTimeMax, NpgsqlDbType.Interval, ct);
    await stWriter.WriteAsync(st.StopKind, ct);
    await stWriter.WriteAsync(st.RequestStop, NpgsqlDbType.Boolean, ct);
    await stWriter.WriteAsync(st.BoardFront, NpgsqlDbType.Boolean, ct);
    await stWriter.WriteAsync(st.TariffKm, NpgsqlDbType.Integer, ct);
    await stWriter.WriteAsync(st.ActualKm, NpgsqlDbType.Integer, ct);
}
await stWriter.CompleteAsync(ct);
```

### B. Inkrementální import pomocí hashů
Abychom při každém spuštění cronu nemuseli rozbalovat a zpracovávat všech 13 000 souborů:
1. Při startu načteme existující hashe z tabulky `import_batches`:
   ```csharp
   await using var cmd = new NpgsqlCommand("SELECT file_hash FROM import_batches;", conn);
   // Uloženo do in-memory HashSet<string> (< 1 MB RAM)
   ```
2. Při procházení vnějšího archivu spočítáme SHA-256 komprimovaných bajtů vnitřního archivu. Pokud je hash v `HashSet` přítomen, archiv se **vůbec nerozbaluje ani nečte** a rovnou se přeskočí.
3. Denní cron tak namísto desítek minut zabere **jen 10–40 sekund** (zpracují se pouze linky, které se reálně změnily).

### C. Zpracování JDF syntaxe a kódování CP1250
JDF soubory používají specifický formát:
- Kódování **Windows-1250 (`CP1250`)**.
- Položky oddělené čárkou, každá hodnota v uvozovkách (`"..."`).
- Každý řádek je zakončený středníkem (`;`).
- Třída `JdfCsvReader` provádí rychlou tokenizaci streamu bez zbytečných mezilehlých alokací stringů.

### D. Deduplikace zastávek, dopravců a linek
- **Zastávky (`Stop`):** Databáze udržuje normalizované tvary (`municipality_normalized`, `locality_detail_normalized` atd.) spočítané funkcí `f_unaccent(lower(btrim(...)))` s unikátním indexem. Importér při prvním výskytu zastávku vloží pomocí `ON CONFLICT (...) DO UPDATE ... RETURNING id`, čímž získá kanonické `StopId` a uloží si ho do in-memory cache pro další výskyty. `StopResolver` navíc tolerantně porovnává `municipality_part` a `locality_detail` jako neuspořádanou dvojici a doplňuje chybějící souřadnice z GTFS.
- **Názvy zastávek DPMHK:** JDF balíčky DPMHK ukládají do `NazevObce` celý název zastávky (`"OD TESCO a ATRIUM"`). `Normalization/StopNameParser` je rozparsuje na trojici **obec / část obce / bližší určení** a zná části Hradce Králové i okolní obce. Stejný parser se používá i pro GTFS, takže se zastávky z obou zdrojů slučují.
- **Dopravci (`Agency`):** JDF se deduplikuje podle IČO, GTFS podle normalizovaného názvu. Pokud je GTFS importovaný první, doplní se při pozdějším JDF importu chybějící IČO, takže na pořadí zdrojů nezáleží.
- **Linky (`Route`):** Kanonická identita je `license_number + variant + valid_from`. Navíc se ukládá veřejné číslo linky (`routes.public_number`) a při překryvu platnosti se linka stejného dopravce se stejným veřejným číslem sloučí do existujícího řádku. JDF bere veřejné číslo z `LinExt.txt`, případně ho odvodí z názvu (`"MHD HRADEC KRÁLOVÉ linka: 9 ..."` → `9`); GTFS ho bere z `route_short_name`. Tím se `615009` z JDF a `9` z GTFS sloučí do jedné linky.
- **Kalendáře (`Service`):** Třída `CalendarService` analyzuje časové kódy (`Caskody.txt`) a pevné kódy (`1` = pracovní dny, `2` = neděle), vytvoří vzory a výjimky a spočítá deterministický `RuleHash`. Pokud identický kalendář v DB již existuje, použije se jeho ID.
- **Původ dat:** `source_entity_refs` ukládá mapování identifikátorů uvnitř jedné importní dávky. Je to základ pro další zdroje; pravidla slučování zůstávají explicitní a identifikátory zdrojů nejsou samy o sobě považovány za globální identitu entity.

### E. GTFS statický feed
- Podporované soubory: `agency.txt`, `routes.txt`, `stops.txt`, `trips.txt`, `stop_times.txt`, `calendar.txt`, `calendar_dates.txt` a volitelně `feed_info.txt`.
- Z jednoho feedu se vytvoří jeden normalizovaný balíček na linku, takže se dají aplikovat stejná pravidla deduplikace a inkrementálního importu jako u JDF.
- Importují se pouze statická data; realtime (`vehicle_positions`, `trip_updates`) se záměrně nezpracovává.
- Výchozí URL je `https://opendata.dpmhk.cz/gtfs/gtfs.zip`, ale lze použít `--gtfs-file` nebo `--gtfs-url`.

---

## 3. Použití z příkazové řádky (CLI)

```bash
# Výchozí běh: JDF + GTFS (DPMHK), stahování ze sítě
Fourway.Import --connection-string "Host=localhost;Database=fourway;Username=fourway;Password=secret"

# Jen JDF, lokální archiv (přeskočí stahování ze sítě)
Fourway.Import --sources jdf --file /cesta/k/JDF.zip --connection-string "..."

# Jen GTFS, lokální archiv
Fourway.Import --sources gtfs --gtfs-file /cesta/k/gtfs.zip --connection-string "..."

# GTFS z jiné URL
Fourway.Import --sources gtfs --gtfs-url https://example.com/gtfs.zip --connection-string "..."

# Oba zdroje najednou, JDF i GTFS z lokálních archivů
Fourway.Import --sources jdf,gtfs --file /cesta/k/JDF.zip --gtfs-file /cesta/k/gtfs.zip --connection-string "..."

# Testovací režim (dry-run): zkontroluje a zparsuje archiv bez zápisu do DB
Fourway.Import --sources gtfs --gtfs-file /cesta/k/gtfs.zip --dry-run

# Vyprázdnit databázi před importem (pozor: nevratné)
Fourway.Import --reset --connection-string "..."

# Nápověda
Fourway.Import --help
```

### Přepínače
| Přepínač | Význam |
|---|---|
| `--sources jdf,gtfs` | Aktivní zdroje. Výchozí je `jdf,gtfs`. |
| `--file <cesta>` | Lokální JDF archiv (`JDF.zip`). |
| `--url <url>` | URL pro stažení JDF archivu. |
| `--gtfs-file <cesta>` | Lokální GTFS archiv (`gtfs.zip`). |
| `--gtfs-url <url>` | URL pro stažení GTFS archivu. |
| `--dry-run` | Archiv pouze zparsuje a zvaliduje, do DB nezapisuje. |
| `--reset` | Před importem vyprázdní databázi. |
| `--connection-string <cs>` | Připojení k PostgreSQL. |

### Konfigurace přes proměnné prostředí
Místo parametru `--connection-string` lze nastavit standardní proměnnou prostředí:
```bash
export ConnectionStrings__DefaultConnection="Host=postgres;Database=fourway;Username=fourway;Password=secret"
```

---

## 4. Nasazení v Dokploy (Cron Job)

Dokploy umožňuje spouštět Docker kontejnery jako naplánované úlohy:

### 1. Vytvoření služby v Dokploy
1. V Dokploy vytvořte novou aplikaci nebo vyberte **Docker / Cron Job**.
2. Nastavte cestu k Dockerfile: `backend/Fourway.Import/Dockerfile`.
3. Nastavte Cron Schedule (např. každou noc ve 2:00 ráno):
   ```
   0 2 * * *
   ```

### 2. Nastavení Environment Variables v Dokploy
V záložce Environment přidejte:
```env
ConnectionStrings__DefaultConnection=Host=dokploy-postgres;Database=fourway;Username=postgres;Password=your_db_password
```

### 3. Průběh v kontejneru
- Dokploy ve 2:00 spustí kontejner.
- Kontejner stáhne `https://portal.cisjr.cz/pub/JDF/JDF.zip` a `https://opendata.dpmhk.cz/gtfs/gtfs.zip` do dočasného adresáře.
- Projde balíčky JDF (jednotky tisíc ZIPů) i linky GTFS, porovná hashe s tabulkou `import_batches`.
- Změněné a nové linky zapíše přímo přes PostgreSQL binary protocol do databáze.
- Smaže dočasné ZIP soubory.
- Při bezchybném běhu skončí návratovým kódem `0`; při chybách balíčků nebo fatální chybě vrátí nenulový kód. Výsledek běhu je také uložen v `import_runs`.

### 4. Volba zdrojů
Výchozí hodnota je `jdf,gtfs`. Pokud v daném nasazení nechcete GTFS importovat, spusťte kontejner s `--sources jdf`. Naopak pro pouze GTFS použijte `--sources gtfs`.
