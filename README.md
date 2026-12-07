# Fourway
Fourway je moderní open-source aplikace pro vyhledávání spojů veřejné dopravy. Projekt vzniká v rámci projektových dnů na [Kyberně](https://kyberna.cz/) jako projekt 40 ve školním roce 2026/27.

## Struktura repozitáře

```
fourway/
├── web/                 # webová aplikace (Next.js)
├── backend/
│   ├── Fourway.Core/    # API
│   └── Fourway.Import/  # import jízdních řádů
└── compose.dev.yaml     # vývojové prostředí API a PostgreSQL
```

## Webová aplikace

Web používá Next.js, React a npm. Příkazy spouštějte ve složce `web`:

```sh
cd web
npm ci
npm run dev
```

Vývojový server poběží na http://localhost:3000. Další příkazy:

```sh
npm run lint
npm run build
npm run start
```

`npm run start` spouštějte po vytvoření produkčního buildu příkazem `npm run build`.

## API a databáze

Vývojové prostředí API a PostgreSQL spustíte z kořene repozitáře:

```sh
docker compose -f compose.dev.yaml up --build
```

API je dostupné na http://localhost:8080 a PostgreSQL na portu `5432`. Web a API se spouštějí samostatně; pro souběžný vývoj nechte Docker Compose běžet a spusťte web v dalším terminálu příkazy výše.

Backend používá PostgreSQL s rozšířením PostGIS přes EF Core. Migrace se aplikují automaticky při startu API.

Databáze vyžaduje:

- rozšíření `postgis` – geografické body zastávek (`geography(Point, 4326)`) a GiST index,
- rozšíření `unaccent` a pomocnou funkci `f_unaccent(text)` – normalizace názvů
  zastávek pro deduplikaci. Funkci vytváří migrace, protože `unaccent` není
  `IMMUTABLE` a nelze ho použít přímo v generovaných sloupcích.

V dev prostředí tyto požadavky splňuje image `postgis/postgis:18-3.7-alpine`.
Model PostGIS používá `NetTopologySuite`, souřadnice se ukládají jako
`Point(longitude, latitude)` v SRID 4326.

### Dev prostředí
Connection string je nastavený v `compose.dev.yaml` jako proměnná prostředí
`ConnectionStrings__DefaultConnection`. Při běhu mimo Docker je potřeba stejnou
proměnnou nastavit ručně, například:

```
dotnet run --project backend/Fourway.Core
```

### Migrace
Migrace se generují do `backend/Fourway.Core/Infrastructure/Database/Migrations`:

```
dotnet ef migrations add NazevMigrace \
  --project backend/Fourway.Core \
  --output-dir Infrastructure/Database/Migrations
```

### Produkce
V produkci se connection string předává pouze přes proměnnou prostředí
`ConnectionStrings__DefaultConnection`, ideálně z tajného úložiště deploye.
V `appsettings.json` nejsou žádné databázové credentials.

## Licence
Ještě uvidíme