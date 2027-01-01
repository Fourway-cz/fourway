# Fourway
Fourway je moderní open-source aplikace pro vyhledávání spojů veřejné dopravy. Projekt vzniká v rámci projektových dnů na [Kyberně](https://kyberna.cz/) jako projekt 40 ve školním roce 2026/27.

## Struktura repozitáře

```
fourway/
├── web/                 # webová aplikace (Next.js)
├── backend/
│   ├── Fourway.Core/    # API
│   └── Fourway.Import/  # import jízdních řádů
└── compose.dev.yaml     # vývojové prostředí API, PostgreSQL a Redis
```

## Spuštění vývojového prostředí

Vývojové prostředí API, PostgreSQL a Redis spustíte z kořene repozitáře:

```sh
cp .env.local.example .env.local
cp .env.backend.local.example .env.backend.local
# Upravte .env.local: doplňte údaje SMTP serveru a vygenerujte sdílený API klíč
# (např. openssl rand -base64 32) do ApiKey__Value i FOURWAY_API_KEY.
# V .env.backend.local nastavte Golemio/PID token, pokud chcete načítat realtime vozidla.
docker compose -f compose.dev.yaml up --build
```

Web je dostupný na http://localhost:3000, API je dostupné na http://localhost:8080, PostgreSQL na portu `5432` a Redis na portu `6379`. Backend posílá potvrzovací e-maily přes SMTP server nastavený v kořenovém `.env.local`; tento soubor není verzován. Mailovací server v compose neběží.

### API klíč

Všechny API endpointy (pod `/v1`) i Swagger vyžadují hlavičku `X-Api-Key`.
Webový prohlížeč klíč nezná: požadavky na `/api/*` jdou přes serverovou
proxy v Next.js (`web/app/api/[...path]/route.ts`), která klíč přidá až při
přeposlání na backend. Veřejné endpointy tak zůstávají přístupné i
nepřihlášeným návštěvníkům webu, zatímco chráněné endpointy dál vyžadují
přihlašovací cookie.

Přímé volání backendu (např. curl, Swagger nebo budoucí mobilní aplikace) musí
hlavičku `X-Api-Key` posílat samo. Klíč v `.env.local` nebo v secret store
musí mít alespoň 32 znaků, jinak API nenastartuje.

### Realtime vozidla

Backend sdílí jeden PID GTFS-Realtime feed pro všechny klienty. Poskytovatel se
obnovuje zhruba každých 20 sekund, normalizovaný snapshot se ukládá do Redis a
klienti ho dostávají přes SSE:

```
GET /api/v1/realtime/vehicles/stream?boundingBox=north,west,south,east
```

Endpoint nevyžaduje Fourway přihlášení, ale přímé volání backendu stále potřebuje
`X-Api-Key`. Server bounding box rozšíří o 10 % jeho šířky a výšky na každou
stranu. První i aktualizované události se jmenují `snapshot`; `heartbeat`
události jen udržují spojení. Při výpadku PID se posílá poslední snapshot se
stavem `stale`.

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
Connection stringy jsou v Compose nastavené jako proměnné prostředí
`ConnectionStrings__DefaultConnection` a `ConnectionStrings__Redis`. Při běhu mimo
Docker je potřeba obě proměnné nastavit ručně; PID realtime navíc používá
`RealtimeData__Pid__AccessToken` a volitelný interval
`RealtimeData__Pid__PollingIntervalSeconds` (výchozí 20 sekund). Bez PID tokenu
API běží, ale realtime polling se nezapne.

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
V produkci se PostgreSQL a Redis connection stringy předávají pouze přes
proměnné prostředí `ConnectionStrings__DefaultConnection` a
`ConnectionStrings__Redis`, ideálně z tajného úložiště deploye. PID token patří
do `RealtimeData__Pid__AccessToken` pouze v backendové službě. V `appsettings.json`
nejsou žádné databázové credentials ani provider tokeny.

### Účty a přihlašování

Backend používá ASP.NET Core Identity s e-mailem a heslem. Nový účet se může
přihlásit až po potvrzení e-mailu. Ve vývojovém compose prostředí se používá SMTP
server nakonfigurovaný v `.env.local`; potvrzovací formulář změní stav účtu
až po výslovném odeslání, nikoli při pouhém otevření odkazu.

Webové přihlášení přes Google je volitelné a zapne se nastavením
`Auth__Google__ClientId` a `Auth__Google__ClientSecret`. Callback jde přes
webový origin a Next.js proxy:

- vývoj: `http://localhost:3000/api/v1/auth/google/callback`,
- produkce: `https://<web-origin>/api/v1/auth/google/callback`.

Přesně tyto adresy se registrují v Google Cloud Console jako Authorized redirect
URI. Google tokeny se neukládají a nepoužívají jako session Fourway; backend po
ověření vydá stejnou HttpOnly cookie jako při heslovém přihlášení. Účet se při
prvním Google přihlášení založí, pokud e-mail ještě nepatří jinému účtu.
Automatické sloučení s existujícím účtem podle e-mailu se nedělá. OAuth souhlas
žádá scope `openid`, `email` a `profile` (jméno se ukládá jako zobrazované
jméno poskytovatele).

Při zrušení nebo chybě OAuth toku backend přesměruje prohlížeč na frontendovou
cestu `/prihlaseni?error=<kód>`. Webová stránka `/prihlaseni` zatím v repozitáři
není a musí ji obsloužit frontend; kódy jsou `google_cancelled`,
`invalid_callback`, `google_error`, `provider_unavailable`, `account_exists`,
`email_unverified`, `locked_out`, `link_not_available`, `link_conflict`,
`email_mismatch` a `provider_already_linked`. Stejný seznam je popsán ve
Swaggeru u Google endpointů.

Explicitní propojení Google účtu s přihlášeným lokálním účtem začíná
požadavkem `POST /api/v1/auth/google/link` s CSRF hlavičkou. Endpoint vrací
`200` a JSON `{ "redirect_url": "<url>" }`; na vrácenou URL musí prohlížeč přejít
plnohodnotnou navigací (`window.location.assign`), nikoli přes `fetch`.

Pro přímé volání API (curl, Swagger, budoucí klienti) zůstává potřeba
`X-Api-Key`. Webový prohlížeč klíč nezná a Google callback proto nepoužívá
`api.fourway.cz` přímo, ale veřejnou cestu přes Next.js proxy.

Přihlašovací požadavek může obsahovat `remember_me: true`. V takovém případě
cookie přežije zavření prohlížeče, obnovuje se při aktivitě a vyprší po 30 dnech
nečinnosti nebo nejpozději 90 dní od přihlášení. Bez tohoto příznaku zůstává
cookie pouze pro aktuální relaci prohlížeče a její tiket platí nejvýše 8 hodin.
Stejná pravidla platí i pro Google přihlášení.

Webové API požadavky používají same-origin autentizační cookie a antiforgery
token. Klient token získává automaticky přes `web/lib/api.ts`; samotné
autorizované endpointy musí být vždy chráněné také na backendu. Existující
veřejné vyhledávací a health endpointy zůstávají anonymní. Technické helpers pro
stav uživatele, odhlášení a sestavení Google start URL jsou ve `web/lib/auth.ts`.

Pro produkční provoz nastavte minimálně:

- `ApiKey__Value` na stejný tajný klíč jako `FOURWAY_API_KEY` webového serveru,
- `Auth__PublicOrigin` na HTTPS origin webové aplikace,
- `Auth__PublicApiPrefix` na `/api` (výchozí hodnota),
- `Auth__Google__ClientId` a `Auth__Google__ClientSecret` z Google Cloud Console,
  pokud má být Google přihlášení dostupné,
- `Email__Smtp__Host`, `Email__Smtp__Port`, `Email__Smtp__FromAddress`,
  volitelně `Email__Smtp__Username` a `Email__Smtp__Password`, a
  `Email__Smtp__Security` na `StartTls` nebo `SslOnConnect`,
- `DataProtection__KeysPath` na persistentní, přístupově omezené úložiště
  klíčů Data Protection; v produkci tato cesta nesmí být dočasná. Produkce
  navíc vyžaduje `DataProtection__CertificatePath` k PFX certifikátu a
  `DataProtection__CertificatePassword` z tajného úložiště pro šifrování klíčů
  v úložišti,
- `ForwardedHeaders__KnownProxies__0` nebo
  `ForwardedHeaders__KnownNetworks__0` pro skutečné důvěryhodné proxy, pokud
  před aplikací stojí reverse proxy. Pozor: Next.js proxy aktuálně přeposílá
  klientskou hlavičku `X-Forwarded-For`, takže bez důvěryhodné reverzní proxy,
  která ji přepíše, lze obejít rate limit přihlašovacích endpointů.

SMTP heslo, Google client secret a ostatní tajemství předávejte přes secret
store/secret environment, nikoli v verzovaných konfiguračních souborech.

## Licence
Ještě uvidíme