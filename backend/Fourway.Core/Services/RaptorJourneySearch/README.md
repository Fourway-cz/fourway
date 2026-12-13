# RAPTOR vyhledávání spojení

Tato složka obsahuje vyhledávání spojení algoritmem RAPTOR. Soubory jsou
rozdělené podle odpovědnosti, aby se v nich dalo orientovat. Kód je záměrně
psaný jednoduše, bez poolů a složitých konstrukcí.

```text
RaptorJourneySearch/
  RaptorJourneySearchService.cs  veřejná služba a cache provozních dnů
  IRaptorDataSource.cs           rozhraní pro načtení dat
  EfRaptorDataSource.cs          načítání dat z databáze přes EF Core
  RaptorServiceOptions.cs        nastavení služby
  RaptorDayData.cs               jeden připravený provozní den
  RaptorDayLookup.cs             překlad indexů zpět na doménové objekty
  README.md

  Algorithm/
    Raptor.cs                    samotný algoritmus RAPTOR
    RaptorOptions.cs             nastavení algoritmu
    RaptorState.cs               pracovní pole jednoho hledání
    RaptorLabel.cs               uzel nalezené cesty
    RaptorJourney.cs             výsledná cesta
    RaptorLeg.cs                 jeden úsek cesty
    RaptorLegType.cs             druh úseku (jízda / chůze)
    RaptorRoute.cs               trasa
    RaptorTrip.cs                spoj
    Timetable.cs                 hotový jízdní řád
    TimetableBuilder.cs          stavba jízdního řádu ze spojů
    TimetablePattern.cs          vzor zastávek jedné trasy
    Footpath.cs                  pěší spojení mezi zastávkami

  Mapping/
    IJourneyLookup.cs            rozhraní pro překlad indexů na objekty
    JourneyMapper.cs             převod výsledku na doménové Journey
```

## Tok jednoho hledání

1. `RaptorJourneySearchService.SearchAsync` zjistí provozní den z času odjezdu.
2. Pro daný den se jednou sestaví `RaptorDayData`. Výsledek se cachuje, protože
   sestavení je dražší než samotné hledání.
3. `BuildDayAsync` načte zastávky, přestupy a spoje pro den `D`, `D - 1` a `D + 1`.
   Spoje z předchozího dne se posunou o `-86400 s`, spoje z následujícího dne
   o `+86400 s`. Díky tomu fungují i noční spoje přes půlnoc.
4. `TimetableBuilder` seskupí spoje se stejným vzorem zastávek. Každou skupinu
   rozdělí na trasy, které se vzájemně nepředjíždějí, a připraví indexy
   `RoutesAtStop`.
5. `Raptor.SearchNext` opakovaně volá `Raptor.Search` a vybírá několik
   nedominovaných spojení.
6. `JourneyMapper` převede interní výsledek (indexy zastávek, sekundy) na
   doménové `Journey` s absolutními `DateTime`.

## Jak funguje RAPTOR

RAPTOR je kolový algoritmus. V každém kole se rozšíří nejlepší známé časy
příjezdu o jednu jízdu vozidlem:

- `Best[stop]` je nejlepší příjezd do zastávky.
- `Tau[stop]` je nejlepší příjezd z předchozího kola; právě ten se používá
  pro nástup, takže se v jednom kole nenastoupí dvakrát.
- `RoutesAtStop` říká, které trasy a na jaké pozici lze v zastávce použít.
- Pro každou trasu se najde první spoj, který stihneme (`EarliestTrip`).
  Následně se projede celá trasa a u každé zastávky, kde lze vystoupit, se
  zkusí zlepšit příjezd.
- Pěší přesuny se uvolňují zvlášť přes tranzitivní uzávěr `_walk`.

Výsledkem jednoho `Search` je pro každý počet jízd nejlepší možný příjezd.
`RaptorLabel` tvoří strom předchůdců, ze kterého se cesta rekonstruuje přesně
podle toho, ve kterém kole které zlepšení vzniklo.

## Jak funguje výběr více spojení (`SearchNext`)

Jedno hledání vrátí jen nejlepší příjezd pro jednotlivé počty jízd. Pro seznam
„další spoje“ je potřeba hledat opakovaně:

1. Nejdřív se najdou spojení od zadaného času.
2. Kandidáti se vloží do seznamu `kept`. Kandidát, který je v odjezdu i příjezdu
   horší nebo stejný jako už uložený, se zahodí (`Dominates`, `SameQuality`).
3. Nové hledání začne až za odjezdem nejdřívějšího nalezeného spojení.
4. Pokud už máme dost spojení, která nemůže nic pozdějšího vytlačit, hledání
   skončí. Jinak se posuneme dál v čase.
5. Výsledek se seřadí podle odjezdu a vrátí se nejvýše `count` položek.

Tím se dostane chování podobné seznamu odjezdů: nejen nejrychlejší spoj, ale
i rozumné pozdější alternativy.

## Cache a životnost

`RaptorJourneySearchService` i `EfRaptorDataSource` jsou singletony. Data se
needitují, takže je bezpečné je držet mezi requesty. Po novém importu jízdních
řádů lze zavolat `RaptorJourneySearchService.Invalidate()` a cache zahodit.

`EfRaptorDataSource` si navíc 15 minut drží seznam zastávek, protože ten se
mění jen při importu.

## Známé omezení

`JourneyMapper` převádí do doménového `Journey` jen jízdy vozidlem. Pěší
přestupy jsou v datech zatím prázdné. Až se `GetTransfersAsync` začne
naplňovat, bude potřeba dořešit, jak pěší úsek reprezentovat v doménovém
modelu (`Journey` v současnosti vyžaduje, aby na sebe úseky navazovaly
stejnou zastávkou).
