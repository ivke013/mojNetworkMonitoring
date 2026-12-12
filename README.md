# VORTEX — mrežni monitor (Lite)

Lokalna Windows desktop aplikacija za dijagnostiku mrežnog saobraćaja **na sopstvenom računaru**: koje aplikacije razgovaraju sa internetom i lokalnom mrežom, sa kojim domenima i IP adresama, kada, i koliko podataka su razmenile **od trenutka kada je praćenje uključeno**.

Repozitorijum: [https://github.com/ivke013/mojNetworkMonitoring](https://github.com/ivke013/mojNetworkMonitoring)

---

## Šta program jeste, a šta nije

**Jeste**

- Pregled aktivnih TCP i UDP veza (IPv4 i IPv6)
- Pripisivanje saobraćaja procesu (PID, putanja, verzija, izdavač kada postoje)
- DNS upiti koje Windows DNS klijent zaista vidi
- Istorija zatvorenih veza u lokalnoj SQLite bazi
- Izvoz u CSV ili JSON
- Srpski interfejs i ugrađena pomoć na svakoj stranici

**Nije**

- Nije paketni sniffer i ne dešifruje TLS
- Ne čuva sadržaj paketa, URL putanje, komandne linije, lozinke ni tokene
- Ne šalje telemetriju i ne koristi spoljni server
- Ne vidi DNS preko HTTPS-a (DoH), DNS preko TLS-a (DoT), ni alate koji šalju sopstvene DNS pakete
- Ne vidi pokušaj koji firewall odbije pre nego što veza nastane

---

## Zahtevi

| Stavka | Vrednost |
| --- | --- |
| OS | Windows 10 (1809+) ili Windows 11 |
| .NET | SDK **8.0** (WPF / Windows Desktop) |
| Prava | **Administrator** za puno praćenje (ETW, bajtovi po aplikaciji, DNS, kratke veze) |
| Jezik UI | Srpski (latinica) |

Bez administratorskih prava program može da pokaže trenutnu tabelu veza (IP Helper) i brojače adaptera, ali bajtovi po aplikaciji, kratke veze i DNS ostaju nedostupni. Umesto nule tada stoji crtica (`—`).

---

## Brzi start

### 1. Kloniranje

```powershell
git clone https://github.com/ivke013/mojNetworkMonitoring.git
cd mojNetworkMonitoring
```

### 2. Build

```powershell
dotnet restore VORTEX.NetworkMonitor.Lite.sln
dotnet build VORTEX.NetworkMonitor.Lite.sln -c Release
```

### 3. Testovi (opciono)

```powershell
dotnet test tests/Vortex.Core.Tests/Vortex.Core.Tests.csproj
dotnet test tests/Vortex.Storage.Tests/Vortex.Storage.Tests.csproj
```

### 4. Pokretanje

Debug:

```powershell
dotnet run --project src/Vortex.App/Vortex.App.csproj
```

Ili pokreni exe:

```text
src\Vortex.App\bin\Release\net8.0-windows10.0.17763.0\VORTEX.NetworkMonitor.Lite.exe
```

Windows će tražiti UAC. Prihvati da bi ETW snimanje radilo.

---

## Prvo korišćenje — korak po korak

1. Pokreni program i prihvati administratorska prava.
2. Pritisni **Pokreni** na traci.
3. Statusna linija na dnu treba da kaže **Praćenje** i **ETW aktivan**.
4. Otvori **Aktivne veze**.
5. Uključi **Samo internet** ako te zanimaju samo adrese van lokalne mreže.
6. U polje pretrage ukucaj IP, domen ili ime procesa.
7. Kad veza nestane sa aktivne tabele, potraži je u **Istorija** (datumi + **Traži**).
8. Na svakoj stranici dugme **Pomoć** otvara detaljno objašnjenje modula i kolona. Isto objašnjenje izlazi i kao tooltip na zaglavlju kolone.

---

## Traka komandi

| Dugme / opcija | Šta radi |
| --- | --- |
| **Pokreni** | Otvara ETW sesiju `VORTEX-NetworkMonitor-Lite` i počinje anketiranje TCP/UDP tabele |
| **Zaustavi** | Gasi ETW. Otvorene veze (osim slušaoca) zatvaraju se sa razlogom „Praćenje zaustavljeno“ i ulaze u istoriju |
| **Pauziraj prikaz** | Zamrzava ekran; snimanje i baza se nastavljaju. Dugme zatim postaje **Nastavi prikaz** |
| **Obriši** | Briše samo prikaz u memoriji. Baza istorije ostaje. Aktivne veze u trenutku brisanja ne dobijaju red u istoriji |
| **Izvezi** | Na Istoriji: filtrirani rezultat. Drugde: trenutni redovi aktivnih veza. CSV ili JSON |
| **Prati sve** | Skida filter jednog procesa / datoteke |
| **Pretraga** | Proces, putanja, domen, IP, port. Na Istoriji radi zajedno sa datumima |
| **Sakrij lokalne** | Krije loopback i LAN |
| **Samo internet** | Ostaju samo veze van lokalne mreže |
| **Prikaži slušaoce** | Podrazumevano skriveni TCP Listen i UDP bind-ovi |
| **Uvek na vrhu** | Prozor iznad ostalih |
| **Pomoć** | Objašnjenje trake i statusne linije |

**Statusna linija:** da li praćenje radi, da li je ETW aktivan, izgubljeni ETW događaji, odbijeni događaji u redu, koga program prati, da li je prikaz pauziran.

**Crtica (`—`)** = podatak nije izmeren.  
**Tilda (`~`)** = broj postoji, ali je približan jer su ETW događaji gubljeni.

---

## Stranice (moduli)

### Kontrolna tabla

Pregled na prvi pogled.

- **Slanje / Prijem** — okteti povezanih adaptera (bez lokalne petlje). To **nije** zbir bajtova po aplikaciji.
- **Sada …** — trenutna brzina (delta uzastopnih uzoraka).
- **Aktivne veze** — TCP koji nisu slušaoci + UDP sa saobraćajem u poslednjih 30 s.
- **Procesi na mreži** — broj različitih (PID + vreme pokretanja).
- **Protok adaptera** — grafikon poslednjih 60 sekundi.
- **10 najaktivnijih aplikacija** — po ETW bajtovima od početka praćenja.

### Aktivne veze

Glavna tabela „ko priča sa kim“.

| Kolona | Značenje |
| --- | --- |
| Proces / PID / Putanja | Ko drži vezu |
| Lokalna / udaljena IP i port | Krajevi veze |
| Ime hosta | Domen samo ako ga pravila pouzdano vežu; `(PTR)` je obrnuti DNS; `više domena` = ne bira se jedan |
| Protokol | TCP ili UDP (posmatrano) |
| Natuknica | Pretpostavka po portu (npr. 443 → HTTPS). Nije dokazani protokol |
| Stanje | TCP stanje; UDP ima crticu |
| Smer | Odlazni / Dolazni / Nepoznato; `(pretpostavka)` = izvedeno |
| Poslato / Primljeno | Od početka praćenja; `~` ako su događaji gubljeni |
| Početak / Kraj / Trajanje | Vremena (lokalno) |
| Mreža | Lokalna petlja / Lokalna mreža / Internet |

Zeleni red ≈ nova veza (~2 s). Crveni red ≈ zatvorena (~2 s), pa nestaje sa tabele.

**Prati ovaj proces** = jedan PID + vreme pokretanja. Za pregledače sa više procesa: **Aplikacije → Prati ovu datoteku**.

### Aplikacije

Grupisanje po putanji (ili po imenu ako putanja nije poznata): verzija, izdavač, zbir bajtova, domeni, IP adrese, istorija te datoteke iz baze.

### DNS monitor

Upiti Windows DNS klijenta (ETW događaji 3006 / 3008).

- Vidi: vreme, proces, PID, domen, tip (A, AAAA, PTR…), adrese, status
- Ne vidi: DoH, DoT, `nslookup`/sopstveni DNS paket

### Istorija

Zatvorene veze u lokalnoj bazi. Filter: **Od / Do** + tekst sa trake + **Traži**. Izvoz filtriranog skupa.

Razlog kraja: **Prekid**, **Nestalo**, **Praćenje zaustavljeno**.

### Podešavanja

| Opcija | Podrazumevano | Opis |
| --- | --- | --- |
| Čuvanje istorije (dana) | 30 | 1–365; 0 = zauvek (čekboks) |
| Prozor povezivanja (s) | 120 | Koliko unazad DNS odgovor sme da objasni vezu (5–600) |
| Obrnuti DNS | uključeno | PTR za internet adrese; ne prepisuje forward DNS |

**Obriši istoriju** briše bazu, ne aktivni prikaz.

---

## Tipični scenariji

### „Ko je pokušao da pristupi IP adresi / serveru van mog računara?“

1. **Aktivne veze** → uključi **Samo internet**.
2. U pretragu stavi IP ili domen.
3. Gledaj kolone **Proces**, **Udaljena IP**, **Ime hosta**.
4. Ako veza više nije aktivna → **Istorija** sa istim tekstom i datumom.

### „Šta radi jedan pregledač?“

1. **Aplikacije** → izaberi Chrome/Edge.
2. **Prati ovu datoteku** (svi procesi te putanje).
3. Ili na aktivnim vezama **Prati ovaj proces** za jedan PID.

### „Koji domeni su traženi?“

Otvori **DNS monitor** dok praćenje radi. Ako pregledač koristi DoH, upit ovde **neće** stajati.

---

## Gde se čuvaju podaci

Sve ostaje lokalno:

```text
%LocalAppData%\VORTEX\NetworkMonitorLite\
  history.db    # SQLite (WAL)
  app.log       # greške UI niti
```

Program ne šalje ove podatke nikuda.

---

## Arhitektura rešenja

```text
VORTEX.NetworkMonitor.Lite.sln
├── src/Vortex.Core          # modeli, opseg mreže, DNS korelacja, formatiranje
├── src/Vortex.Monitoring    # IP Helper, ETW (TraceEvent), agregator veza
├── src/Vortex.Storage       # SQLite, izvoz CSV/JSON
├── src/Vortex.App           # WPF + MVVM, pomoć, srpski UI
└── tests/                   # pravila i skladište
```

**Tehnologije:** C# / .NET 8, WPF, CommunityToolkit.Mvvm, Microsoft.Diagnostics.Tracing.TraceEvent, Microsoft.Data.Sqlite, Microsoft.Extensions.Hosting.

**Tok podataka**

1. ETW nit samo stavlja događaje u ograničen kanal (ne dira UI).
2. Jedan agregator vodi stanje veza, DNS i aplikacija.
3. UI se osvežava ~4 puta u sekundi, sa virtuelizovanom tabelom.
4. Zatvorene veze idu u SQLite pisac u pozadini.

**Izvori**

| Izvor | Bez admina | Sa adminom |
| --- | --- | --- |
| IP Helper (`GetExtendedTcpTable` / `GetExtendedUdpTable`) | da | da (TCP stanje) |
| Kernel ETW NetworkTCPIP + Process | ne | da |
| Microsoft-Windows-DNS-Client | ne | da |
| Brojači adaptera | da | da |

---

## Važna pravila (pouzdanost podataka)

- **Protokol** u tabeli = TCP/UDP. **Natuknica** je uvek pretpostavka po portu.
- Bajte važe **od starta praćenja**, ne od početka života veze ako je veza starija.
- Adapter okteti ≠ zbir po aplikacijama (zaglavlja, nepripisani saobraćaj, gubitak događaja).
- Domen se prikazuje kao posećen tek kad postoji **jedan** uspešan A/AAAA odgovor istog pokretanja procesa, sa tom IP, unutar prozora povezivanja. Više kandidata → „više domena“ / nejasno — program **ne bira**.
- Retransmit se ne sabira u bajtove.
- Komandna linija se **nikad** ne čuva.

Više tehničkih detalja o fazama i API ograničenjima: [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md).

---

## NuGet napomena

U korenu postoji `nuget.config` koji koristi samo nuget.org. To zaobilazi eventualne lokalne DevExpress offline izvore koji na mašini ne postoje.

---

## Ograničenja (iskreno)

- Jedna ETW sesija po imenu: drugi primerak programa može da preuzme sesiju.
- Zaštićeni procesi (PPL) mogu ostati bez putanje / ikone.
- DNS PID na nekim sistemima može biti `svchost` umesto klijenta — tada UI pokazuje ono što Windows javi.
- Grafikon je WPF polilinija (bez LiveCharts), zbog kompatibilnosti sa .NET 8 WPF.
- Nema drajvera i nema raw packet capture.

---

## Licenca / privatnost

Podaci ostaju na računaru korisnika. Aplikacija je namenjena **sopstvenoj** dijagnostici, ne prisluškivanju tuđeg saobraćaja.
