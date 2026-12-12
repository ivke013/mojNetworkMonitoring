# VORTEX Network Monitor Lite — plan implementacije

Status: plan pre implementacije. Kod se ne piše dok se ovaj dokument ne prihvati.

Cilj je lokalna dijagnostika mrežnog saobraćaja na sopstvenom Windows računaru: koje aplikacije komuniciraju, sa kojim adresama i domenima, kada, i koliko podataka je razmenjeno **od trenutka kada je praćenje uključeno**.

Aplikacija ne hvata sadržaj paketa, ne dešifruje TLS, ne čuva lozinke, tokene, URL putanje ni tekst poruka, i ne šalje ništa sa računara.

---

## 1. Zaključak izvodljivosti

Sve tražene stranice mogu da postoje. Nisu sve kolone podjednako pouzdane. Razlika je u tome šta Windows zaista javlja, a šta bi bilo nagađanje.

| Funkcija | Izvodljivost | Uslov | Šta korisnik sme da vidi |
| --- | --- | --- | --- |
| Lista TCP konekcija, IPv4 i IPv6, PID, adrese, portovi, TCP stanje | Puna | Bez administratorskih prava, ali samo anketiranjem | Tačno stanje u trenutku ankete. Kratke konekcije mogu da nedostaju. |
| Lista UDP krajnjih tačaka | Puna za bind, delimična za „konekciju“ | IP Helper nema udaljenu adresu za običan UDP bind | UDP razgovor (udaljena adresa i port) samo ako ga vidi ETW. |
| Kratkotrajne konekcije | Puna samo uz ETW | Administrator | Connect i disconnect događaji, čak i ako anketa ne stigne da vidi red. |
| Pravac (odlazna / dolazna) | Puna za TCP viđen od početka | ETW Connect = odlazna, Accept = dolazna | Ako je konekcija već postojala kad je praćenje krenulo: `Unknown`. |
| Bajte po konekciji i po aplikaciji | Delimična | ETW kernel NetworkTCPIP, administrator | Zbir veličina koje je ETW prijavio od starta praćenja. Ako ima izgubljenih događaja, broj je donja granica i mora biti označen. |
| Ukupan upload/download i trenutna brzina računara | Puna na nivou adaptera | `NetworkInterface` / IP Helper, bez admin prava | Okteti mrežnog adaptera. To nije isto što i zbir po aplikacijama. |
| Grafik u realnom vremenu | Puna | Isti brojači adaptera | Brzina adaptera, ne „samo internet“. |
| Top 10 aplikacija | Delimična | ETW zbir po procesu | Poredak po pripisanim bajtovima. Nije tačan dok se gube događaji. |
| DNS upiti kroz Windows resolver | Puna uz ETW | Provider `Microsoft-Windows-DNS-Client`, administrator | Ime, tip, status, odgovori, PID procesa koji je zvao resolver. |
| DNS preko DoH/DoT, raw DNS, sopstveni resolver u pregledaču | Nije izvodljivo ovim API-jem | — | Odsustvo upita ne znači da domen nije posećen. To se prikazuje kao ograničenje, ne kao prazna istorija. |
| Povezivanje domena i konekcije | Delimična, samo uz pravila pouzdanosti | Isti proces, IP iz odgovora, uski vremenski prozor, jedan kandidat | Pouzdano, dvosmisleno ili nepoznato. Dvosmisleno se ne pretvara u jedan domen. |
| Ime hosta reverznim DNS-om | Najbolji napor | `Dns.GetHostEntry`, asinhrono | Često ne postoji ili nije sajt koji je korisnik otvorio. Označava se kao PTR. |
| Putanja, verzija, izdavač | Delimična | Putanja dok proces živi; verzija iz fajla; izdavač samo ako postoji potpis | Ako fajl nije dostupan ili nije potpisan, polje ostaje prazno ili „nije potpisano“. Ne izmišlja se izdavač. |
| Istorija, pretraga, CSV, JSON, brisanje po roku | Puna | SQLite lokalno | Samo metapodaci koje smo stvarno skupili. |
| UI zahtevi (navigacija, boje, virtualizacija, sort, filter, boje redova, Always on Top) | Puna | WPF | Ne zavise od privilegija. |

**Primarni izvor događaja je ETW. IP Helper je dopuna za TCP stanje i za konekcije koje već postoje kad praćenje krene.** Anketa sama ne ispunjava zahtev da se kratke konekcije ne propuštaju.

**TCP EStats (`GetPerTcpConnectionEStats`) se ne koristi kao glavni izvor bajtova.** Traži administratora, važi samo za TCP, brojanje kreće tek kad se uključi na već otvorenoj konekciji, i ne vidi UDP (QUIC, DNS, pozivi, igre). ETW pokriva TCP i UDP jednim mehanizmom.

---

## 2. Šta aplikacija sme da tvrdi

Svako polje ima poreklo. Poreklo se čuva u modelu, ne samo u tekstu tabele.

| Poreklo | Značenje | Primer |
| --- | --- | --- |
| `Observed` | Windows je javio tu vrednost | TCP stanje `Established`, transport `TCP`, PID |
| `FirstSeen` | Prvi put smo videli red u anketi. To nije dokazani početak | Start vreme konekcije koja je već bila otvorena |
| `Inferred` | Pravilo, ne merenje | „HTTPS“ samo zato što je port 443 |
| `Approximate` | Mereno, ali ETW je u tom intervalu izgubio događaje | Bajte na toj konekciji |
| `Unavailable` | Podatak ne postoji | Prikaz `—`, nikad `0` i nikad prazan izmišljen naziv |

Pravila prikaza:

- Protokol u tabeli je transport: `TCP` ili `UDP`. To je utvrđeno.
- Pretpostavka po portu je posebna kolona **Port hint**, sa tooltipom da nije posmatrani protokol. Poznati portovi su mala fiksna tabela (443, 80, 53, 22, 3389, …). Nepoznat port ostaje prazan.
- `0` bajtova sme da se prikaže samo ako je tok praćen od početka i u tom intervalu nije bilo gubitka događaja. Inače je broj označen kao približan, ili stoji `—` ako izvor bajtova nije radio.
- Reverzni DNS i CDN ne smeju da postanu „domen koji je aplikacija kontaktirala“ bez pravila iz odeljka 8.
- Komandna linija se ne čuva. Često sadrži tokene. Nije ni u zahtevu.

---

## 3. Privilegije

| Režim | Ko sme da ga pokrene | Šta radi |
| --- | --- | --- |
| Puno praćenje | Proces sa `requireAdministrator` (UAC) | Kernel ETW, DNS ETW, pripisani bajti, kratke konekcije, pravac |
| Samo pregled tabele | Običan korisnik | IP Helper anketa, adapterski grafik, bez bajtova po aplikaciji, bez DNS-a, bez kratkih konekcija |

Microsoft traži administratora (ili, za neke sesije, grupu Performance Log Users) da bi se kernel provider uključio u realnom vremenu. Grupa Performance Log Users **nije dovoljna** za ovaj skup kernel događaja. Manifest zato traži administratora.

```xml
<requestedExecutionLevel level="requireAdministrator" uiAccess="false" />
```

Ako ETW ipak ne može da se uključi (druga kernel sesija, politika), aplikacija ostaje otvorena, statusna traka pokazuje razlog, i radi samo ono što IP Helper može. Ne prikazuje nule umesto bajtova.

Putanja tuđeg procesa traži `PROCESS_QUERY_LIMITED_INFORMATION`. To prolazi za većinu procesa bez `SeDebugPrivilege`. Za zaštićene procese (PPL) putanja ostaje `—`.

Potpis fajla čita se iz Authenticode sertifikata. Nema mrežne provere opoziva (bez `WinVerifyTrust` online), da aplikacija ne bi sama otvarala konekcije zbog sopstvenog prikaza.

---

## 4. Arhitektura

Četiri projekta. UI ne zove Win32. Snimanje ne zna za WPF.

```mermaid
flowchart LR
    subgraph ui [Vortex.App WPF]
        Views
        ViewModels
    end
    subgraph mon [Vortex.Monitoring]
        EtwSession
        IpHelperPoll
        Aggregator
        ProcessResolver
        DnsCorrelator
    end
    subgraph store [Vortex.Storage]
        Sqlite
        Export
        Retention
    end
    subgraph core [Vortex.Core]
        Models
        Rules
    end
    EtwSession --> Aggregator
    IpHelperPoll --> Aggregator
    Aggregator --> DnsCorrelator
    Aggregator --> ProcessResolver
    Aggregator --> Snapshot
    Snapshot --> ViewModels
    Aggregator --> Sqlite
    ViewModels --> Views
    core --- mon
    core --- store
    core --- ui
```

### Tok događaja

1. **ETW nit** samo pretvara događaj u malu strukturu i stavlja je u `Channel`. Ne dira UI, bazu ni DNS.
2. **Jedan agregator** čita kanal. On je jedini vlasnik rečnika aktivnih tokova. Tako se izbegava zaključavanje na svakom paketu.
3. **IP Helper tajmer** (oko 1 s) šalje snimak tabele u isti kanal. Agregator spaja stanje, ne pravi drugi izvor istine.
4. **UI tajmer** (4 puta u sekundi) uzima nepromenljiv snimak i na Dispatcher niti menja samo razlike u tabeli.
5. **Pauza prikaza** zaustavlja korak 4. Koraci 1–3 i upis u bazu rade i dalje.
6. **SQLite upis** je grupisan (najviše jednom u sekundi, ili na 100 zatvorenih tokova). Radi ga pozadinski pisac, ne UI.

`TraceEventSession.Source.Process()` je blokirajući. Zato živi na sopstvenoj niti. Zaustavljanje zove `session.Stop()` sa druge niti, zatim se nit završava.

### Ključ toka

TCP i UDP „konekcija“ u aplikaciji je tok:

`transport + lokalna adresa + lokalni port + udaljena adresa + udaljeni port + instanca procesa`

Instanca procesa je `PID + vreme starta procesa`, ne PID sam. PID se ponavlja.

IPv4-mapirane IPv6 adrese (`::ffff:a.b.c.d`) se pre ključa pretvaraju u IPv4, da isti tok ne bude dva reda.

UDP bind bez udaljene adrese **nije** tok. Podrazumevano se ne prikazuje. Filter „Prikaži UDP osluškivanje“ ga uključuje, bez lažne udaljene adrese.

TCP `Listen` nije razgovor. Podrazumevano je skriven. Filter ga uključuje.

### Dva brojača saobraćaja, namerno

| Brojač | Izvor | Šta znači |
| --- | --- | --- |
| Adapter | `NetworkInterface` / `GetIfTable2` | Okteti koje je adapter poslao i primio. Uključuje zaglavlja, lokalnu mrežu i saobraćaj koji ETW nije pripisao. |
| Pripisano | Zbir ETW Send/Recv | Bajti koje je kernel prijavio po procesu, od starta praćenja. |

Dashboard prikazuje oba i ne sabira ih. Neće biti jednaki. To nije greška prikaza.

U zbir bajtova ulaze Send i Recv. Retransmit se broji odvojeno i **ne dodaje** se na upload, da se isti segment ne računa dvaput.

---

## 5. Struktura projekta

```
MojNetworkMonitoringProgram/
  IMPLEMENTATION_PLAN.md
  VORTEX.NetworkMonitor.Lite.sln
  src/
    Vortex.Core/
      Models/          ConnectionFlow, DnsQuery, ProcessImage, TrafficSnapshot
      Classification/  NetworkScope, PortHint, CorrelationConfidence
      Abstractions/    IMonitorService, IHistoryStore, IClock
    Vortex.Monitoring/
      Etw/             NetworkEtwSession, DnsEtwParser
      IpHelper/        TcpUdpTableReader, AdapterCounterReader
      Process/         ProcessImageResolver, IconCache
      Aggregation/     FlowAggregator, SnapshotPublisher
      Correlation/     DnsConnectionCorrelator
    Vortex.Storage/
      SqliteHistoryStore.cs
      HistoryExporter.cs
      RetentionService.cs
      Schema.sql
    Vortex.App/
      App.xaml
      app.manifest
      Views/
      ViewModels/
      Theme/
      Converters/
  tests/
    Vortex.Core.Tests/
    Vortex.Monitoring.Tests/
    Vortex.Storage.Tests/
```

`Vortex.Core` nema referencu na WPF, SQLite ni TraceEvent. Pravila (opseg mreže, pouzdanost korelacije, da li je broj približan) testiraju se bez Windows sesije i bez administratora.

Ciljni okvir: `net8.0-windows`, WPF, Windows 10 1809 ili noviji. Razvojna mašina je Windows 11 (build 22621). ETW polja se na toj verziji proveravaju u fazi 3 i fazi 5 pre nego što se UI veže za njih.

Podaci aplikacije:

`%LocalAppData%\VORTEX\NetworkMonitorLite\`

- `history.db`
- `app.log` (lokalni dnevnik grešaka, bez sadržaja paketa)
- keš ikona samo u memoriji

---

## 6. Biblioteke

| Paket | Projekat | Svrha |
| --- | --- | --- |
| SDK `net8.0-windows` | App | WPF |
| `CommunityToolkit.Mvvm` | App | `ObservableObject`, komande, messenger |
| `Microsoft.Extensions.Hosting` | App | DI i životni vek servisa |
| `Microsoft.Extensions.Logging` | App, Monitoring, Storage | Lokalni dnevnik |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | Monitoring | Kernel TCP/UDP i DNS provider |
| `Microsoft.Data.Sqlite` | Storage | Istorija. Verzija grane 8.x, u skladu sa .NET 8 |
| `LiveChartsCore.SkiaSharpView.WPF` | App | Grafik brzine |

Win32 koji nije pokriven tim paketima piše se kao mali P/Invoke sloj, bez Vanara:

- `GetExtendedTcpTable`, `GetExtendedUdpTable` (`iphlpapi.dll`)
- `GetAdaptersAddresses` za lokalne podmreže
- `QueryFullProcessImageName` (`kernel32.dll`)
- `SHGetFileInfo` za ikonu, jednom po putanji

Ne uvode se: paket za hvatanje paketa (SharpPcap, Npcap), WFP drajver, telemetrija, automatsko ažuriranje preko mreže.

CSV i JSON pišu se sa `StreamWriter` i `System.Text.Json`. Poseban CSV paket nije potreban.

Tema je sopstveni `ResourceDictionary` sa zadatim bojama. Veliki UI kit (WPF-UI, HandyControl) se ne uvodi: boje i navigacija su jednostavne, a kit donosi sopstveni izgled.

---

## 7. Funkcije, API, ograničenja, privilegije

### 7.1 Dashboard

| Prikaz | API | Ograničenje | Privilegija |
| --- | --- | --- | --- |
| Ukupan upload i download | `System.Net.NetworkInformation.NetworkInterface` (`GetIPStatistics`) ili `GetIfTable2` | Zbir uključenih adaptera osim loopback-a. Uključuje LAN i internet. Virtuelni adapter (VPN, Hyper-V) ulazi u zbir ako je uključen. | Nije potrebna |
| Trenutna brzina | Razlika okteta između dva čitanja, podeljena vremenom | Prvi uzorak nema brzinu. Prikazuje se `—` dok ne prođu dva uzorka. | Nije potrebna |
| Broj aktivnih konekcija | Agregator | Definicija: TCP redovi koji nisu `Listen` i imaju udaljenu adresu, plus UDP tokovi sa saobraćajem u poslednjih 30 s. Sama definicija stoji u tooltipu. | ETW za UDP tokove; TCP anketa i bez ETW |
| Broj procesa na mreži | Isti snimak, broj različitih instanci procesa | Proces koji samo sluša port ne ulazi dok filter slušanja nije uključen. | Isto |
| Grafik | Krug od 60 tačaka (podrazumevano 1 tačka u sekundi) brzine slanja i primanja adaptera | Grafik je adapter, ne „samo internet“. | Nije potrebna |
| Top 10 aplikacija | Zbir pripisanih ETW bajtova po putanji izvršnog fajla | Bez ETW lista je prazna, sa objašnjenjem. Više procesa istog fajla (Chrome) sabijaju se u jednu aplikaciju po punoj putanji. | Administrator |

### 7.2 Live Connections

| Kolona | API | Ograničenje | Privilegija |
| --- | --- | --- | --- |
| Process Icon | `SHGetFileInfo` na punoj putanji, keš | Nema putanje: podrazumevana ikona. Ekstrakcija nije na UI niti. | `QUERY_LIMITED_INFORMATION` za putanju |
| Process Name | IP Helper PID, zatim `Process` / Toolhelp / ETW ProcessStart | Ime iz ETW je pouzdanije ako je proces već umro. Ako ime nije stiglo: `—`. | Čitanje tuđeg procesa može da ne uspe |
| PID | `MIB_TCPROW_OWNER_PID` / ETW `ProcessId` u telu događaja | PID u ETW zaglavlju se ne koristi. Microsoft napominje da mrežni događaj može da prijavi druga nit. Koristi se PID iz podataka događaja. | IP Helper bez admin prava |
| Executable Path | `QueryFullProcessImageName`; za zatvoren proces putanja sačuvana uz ProcessStart | PPL i već nestali proces bez snimljenog starta: `—` | Ograničen upit; ne traži se debug privilegija |
| Local / Remote IP i port | IP Helper i ETW | UDP bez ETW često nema udaljeni par. | IP Helper bez admin; pun UDP par traži ETW |
| Hostname | Korelacija iz odeljka 8, inače PTR | PTR je označen. Bez pouzdane veze: `—`. | PTR je običan DNS upit ovog računara; korelacija traži DNS ETW |
| Protocol | Vrsta događaja ili tablice: TCP ili UDP | Nije aplikativni protokol. | — |
| Port hint | Lokalna tabela portova | Uvek `Inferred`. Kolona je vidljiva, ali nije „protokol“. | — |
| Connection State | `MIB_TCP_STATE` iz ankete | UDP nema stanje: `—`. Tok koji je ETW već zatvorio pre sledeće ankete: `Closed` samo ako je stigao Disconnect. Inače `Unknown`. | Anketa |
| Direction | ETW opcode Connect (12 / 28) odlazno, Accept (15 / 31) dolazno | Već otvoren TCP: `Unknown`. UDP: `Inferred` samo ako je prvi viđeni datagram Send ili Recv i tok je nov; inače `Unknown`. | Administrator |
| Bytes Sent / Received | ETW veličina na Send/Recv, IPv4 i IPv6 | Od starta praćenja. Gubitak događaja označava `Approximate`. Pre starta se ne procenjuje. | Administrator |
| Connection Start | Vreme ETW Connect/Accept | Ako prvi izvor nije ETW početak: vreme je `FirstSeen` i tooltip to kaže. | Administrator za pravo vreme |
| Connection End | ETW Disconnect, ili trenutak kad 5-torka nestane iz ankete | Nestanak iz ankete je `Approximate` (granica je interval ankete). | Disconnect traži ETW |
| Duration | Kraj minus početak | Računa se samo kad su oba vremena poznata i isto poreklo dozvoljava. Inače `—`. | — |
| Network Type | Pravila iz 7.7 nad udaljenom adresom i lokalnim podmrežama | VPN adresa u lokalnoj podmreži je LAN. Javna adresa preko VPN-a je Internet. | `GetAdaptersAddresses` bez admin prava |

Klasični kernel tipovi koje TraceEvent već mapira, i koje faza 3 mora da potvrdi na ovoj mašini:

| Događaj | IPv4 opcode | IPv6 opcode |
| --- | --- | --- |
| Send | 10 | 26 |
| Recv | 11 | 27 |
| Connect | 12 | 28 |
| Disconnect | 13 | 29 |
| Retransmit | 14 | 30 |
| Accept | 15 | 31 |

UDP Send/Recv imaju sopstvene događaje (`UdpIpSend`, `UdpIpRecv` i IPv6 par). Pretplata ide preko:

```csharp
session.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP
    | KernelTraceEventParser.Keywords.Process);
```

`Process` keyword služi da se upamti ime, putanja i vreme starta pre nego što se PID ponovi. Ne služi za listanje svih procesa u UI.

### 7.3 DNS Monitor

Provider: `Microsoft-Windows-DNS-Client`  
GUID: `{1C95126E-7EEA-49A9-A3FE-A378B03DDB4D}`

Uključivanje u istoj ETW sesiji, nivo Informational. Operativni kanal Event Log-a se **ne uključuje**: on je podrazumevano ugašen, mali, i duplirao bi ETW. Čitamo provider uživo.

| Kolona | Odakle | Ograničenje |
| --- | --- | --- |
| Vreme | ETW timestamp događaja 3008, ili 3006 ako odgovor nikad ne stigne | 3006 je početak. 3008 je završetak i nosi status i odgovore. |
| Proces i PID | `ProcessId` zaglavlja na 3006 i 3008 | Microsoft dokumentuje da se 3006/3008 emituju u procesu koji je zvao resolver, ne u `svchost`. Faza 5 to proverava na buildu 22621. Ako PID nije klijent, polje ostaje `—` dok se ne nađe pouzdano polje. Ne pripisuje se `svchost` kao aplikacija koja je „htela“ domen. |
| Domen | `QueryName` | Tačno kako ga je resolver video. |
| Tip | `QueryType` broj, mapiran na IANA ime gde postoji (A=1, NS=2, CNAME=5, PTR=12, MX=15, TXT=16, AAAA=28, SRV=33, HTTPS=65) | Nepoznat broj se prikazuje kao `TYPE n`. |
| IP adrese | `QueryResults` na 3008 | Samo adrese iz odgovora. CNAME se čuva kao ime, ne kao izmišljena adresa. |
| Status | `QueryStatus` | 0 uspeh, 9003 ime ne postoji, 9501 nema zapisa tog tipa, 1460 istek. Ostali kodovi se prikazuju kao broj i poznato ime ako ga imamo. |

Privilegija: administrator, jer se provider uključuje u realnoj sesiji.

Šta ovaj provider **ne vidi**:

- DNS over HTTPS u Chrome-u, Firefox-u i sličnim klijentima koji ne zovu Windows resolver
- DNS over TLS
- `nslookup` i alati koji šalju sopstveni DNS paket
- saobraćaj ka DNS serveru viđen kao UDP/53 jeste konekcija, ali telo upita se ne čita

Keš Windows resolvera može da završi upit bez novog mrežnog paketa. Ako 3008 ima rezultate, korelacija i dalje važi.

### 7.4 Applications

Grupisanje je po punoj putanji izvršnog fajla. Ako putanja nije poznata, grupa je ime + oznaka „putanja nepoznata“, i ne spaja se sa istoimenim fajlom sa druge putanje.

Klik otvara detalj:

| Podatak | Izvor | Ako nedostaje |
| --- | --- | --- |
| Putanja | Resolver procesa | `—` |
| Verzija | `FileVersionInfo` na toj putanji | `—` ako fajl ne može da se pročita |
| Izdavač | Subjekat iz potpisa fajla (`X509Certificate.CreateFromSignedFile` ili čitanje sertifikata bez mreže) | „Nije potpisano“ samo kad je fajl pročitan i potpisa nema. „Nedostupno“ kad fajl nije pročitan. |
| Domeni | Samo korelacije čija pouzdanost nije `None` | Prazna lista. Dvosmisleni domeni su označeni. |
| IP adrese | Udaljene adrese tokova te aplikacije | Prazna lista ako ih nema |
| Upload / download | Suma pripisanih bajtova | `—` ili približan zbir, ista pravila kao u tabeli |
| Istorija konekcija | Memorija za aktivne, SQLite za zatvorene | — |

**Praćenje jednog procesa** je filter hvatanja, ne samo prikaza. Ključ je instanca (PID + start), ne ime. Kad proces izađe, praćenje te instance staje i ekran to kaže.

Poznato ograničenje, iskazano u UI: pregledači imaju više procesa. Jedan PID ne vidi ostale procese istog Chrome-a. U istoj fazi postoji drugi, eksplicitni režim **ista izvršna datoteka** (svi PID-ovi sa tom punom putanjom). Podrazumevani režim ostaje jedan proces, kako je traženo.

### 7.5 History

Baza je lokalni SQLite fajl. Nema servera.

Čuva se, za zatvoren tok i za DNS upit:

- vremena i njihovo poreklo
- proces: ime, PID, start procesa, putanja, verzija, izdavač ako je već pročitan
- adrese, portovi, transport, TCP stanje na kraju, pravac, opseg mreže
- bajte, da li su približni, broj izgubljenih ETW događaja u životu tog toka
- domen i pouzdanost veze, ako veza postoji
- DNS: ime, tip, status, lista adresa, PID

Ne čuva se: payload, TLS ključevi, URL, komandna linija, sadržaj prozora, korisnička lozinka, token.

Pretraga:

- ime procesa, domen, IP: `LIKE` uz indeks, ili tačno poklapanje za IP
- opseg datuma po vremenu početka ili vremenu kraja (korisnik bira)

Export CSV i JSON izvozi **trenutni filtrirani upit**, ne uvek celu bazu. Isti skup kolona. Polja sa zarezom i navodnicima se izbegavaju po CSV pravilima.

Brisanje: podešavanje u danima (podrazumevano 30, raspon 1–365, plus „ne briši“). Servis jednom na sat briše redove starije od roka i ne radi `VACUUM` svaki put. `VACUUM` je retka ručna ili nedeljna radnja, jer zaključava fajl.

### 7.6 Toolbar

| Komanda | Ponašanje |
| --- | --- |
| Start Monitoring | Otvori ETW sesiju i anketu. Ako ETW ne krene, anketa sme da radi, uz stalni status. |
| Stop Monitoring | `Stop()` sesije, poslednji snimak aktivnih tokova se zatvara kao prekinut praćenjem, ne kao viđen Disconnect. |
| Pause Display | UI se ne osvežava. Podaci se i dalje skupljaju. |
| Clear | Briše prikaz i memorijske aktivne redove. **Ne briše** SQLite. Za bazu postoji posebna komanda u Settings. |
| Export | Na History izvozi filter. Na ostalim stranicama izvozi trenutni snimak. |
| Search | Tekst preko imena procesa, putanje, IP, porta, domena. |
| Filter | Stanje, transport, opseg, proces. |
| Hide Local Connections | Skida Loopback i LAN. |
| Show Internet Only | Ostaju samo tokovi klasifikovani kao Internet. |
| Always On Top | `Window.Topmost`. |

Filteri alatne trake ne menjaju ono što se snima, osim režima „prati samo ovaj proces“.

### 7.7 Klasifikacija Network Type

Redom, prvo poklapanje:

1. `Loopback` — `127.0.0.0/8`, `::1`
2. `LAN` — link-local (`169.254.0.0/16`, `fe80::/10`), privatne mreže (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`), multicast, broadcast, ili adresa u podmreži aktivnog adaptera
3. `Internet` — sve ostale unicast adrese, uključujući `100.64.0.0/10` (CGNAT). To nije lokalna mreža ovog računara.

Ako udaljena adresa ne postoji (slušanje): `—`, ne `LAN`.

### 7.8 Izgubljeni događaji

Dva brojača, oba vidljiva u statusnoj traci:

1. **ETW** — `EventsLost` na sesiji. Kernel je odbacio događaje jer bafer ili potrošač nisu stigli.
2. **Red aplikacije** — ako je kanal pun, broji se odbacivanje u aplikaciji. To nije isto što i ETW gubitak.

Svaki tok koji je bio aktivan dok je brojač rastao dobija `Approximate` na bajtovima. Status ne sme da bude samo u log fajlu.

Bafer sesije se podiže (polazno 64 MB) da bi gubitak bio redak. Ako se i dalje gubi, status predlaže da se prati jedan proces, ne da se tiho nastavi.

---

## 8. Povezivanje DNS-a i konekcije

Veza se pravi samo ovim redom. Prvi ispunjen nivo postaje pouzdanost.

**High** — sve tačke važe:

- DNS 3008, status uspeha
- tip A ili AAAA
- lista rezultata sadrži udaljenu IP adresu toka
- ista instanca procesa
- DNS vreme je pre početka toka, unutar 120 sekundi
- tačno jedan domen zadovoljava uslove

**Ambiguous** — isto, ali dva ili više domena. UI prikazuje „više domena“ i listu. Ne bira prvi.

**Low** — ista IP adresa i isti proces, ali početak toka nije poznat ili je prozor proširen. Hostname kolona ostaje `—`. Domen se vidi u detalju sa oznakom niske pouzdanosti.

**None** — samo poklapanje IP adrese (CDN, deljena adresa) ili samo PTR. Ne ulazi u „kontaktirane domene“ kao činjenica. PTR sme u hostname kolonu uz sufiks `(PTR)`.

Prozor od 120 s je podešavanje. Podrazumevano se ne širi samo da bi tabela bila punija.

---

## 9. Memorija i UI nit

- Agregator ne čuva pakete. Čuva jedan objekat po toku i tekuće zbirove.
- Aktivnih tokova najviše 20.000. Preko toga ispadaju najstariji zatvoreni, a brojač odbacivanja raste.
- DNS keš najviše 50.000 upita u memoriji. Stariji idu u bazu ako je istorija uključena, zatim ispadaju iz memorije.
- UI lista je virtuelizovana: `DataGrid` sa `EnableRowVirtualization="True"`, `EnableColumnVirtualization="True"`, `VirtualizingPanel.IsVirtualizing="True"`, `VirtualizationMode="Recycling"`.
- Osvežavanje ne radi `ItemsSource = nova lista` na svakom tick-u. Postojeći redovi se ažuriraju, novi se dodaju, nestali se skidaju.
- Novi red je zelen 2 sekunde. Red koji prelazi u zatvoren je crven 2 sekunde, zatim odlazi iz aktivne tabele u istoriju.
- Sortiranje je nad snimkom, po bilo kojoj koloni. Smer pamti ViewModel.
- Ikonice, verzije i potpisi idu kroz ograničen keš (jedan zadatak po putanji).

Cilj potrošnje: reda veličine desetina megabajta za stanje, ne stotine megabajta po satu. Istorija raste na disku, ne u RAM-u.

---

## 10. SQLite skica

WAL režim. Strani ključevi uključeni.

- `process_image` — putanja (jedinstvena), ime, verzija, izdavač, vreme poslednjeg viđenja
- `flow` — ključ toka, id procesa, vremena, porekla vremena, bajte, fleg približnosti, pravac, transport, stanje, opseg, port hint
- `dns_query` — vreme, PID, start procesa, ime, tip, status, rezultati kao tekst
- `flow_domain` — id toka, id upita, pouzdanost
- `setting` — rok čuvanja, prozor korelacije, veličina bafera

Indeksi: `flow(process_name)`, `flow(remote_ip)`, `flow(ended_at)`, `dns_query(query_name)`, `dns_query(queried_at)`.

Ime procesa na `flow` je kopija u trenutku zatvaranja, da pretraga ne zavisi od toga da li putanju još imamo.

---

## 11. Korisnički interfejs

Leva traka, širina oko 220 px, pozadina `#101C32`, beli tekst. Aktivna stavka koristi `#2563EB`.

Radna površina `#F5F7FA`. Kartice i tabele su bele, blaga senka, bez drugog okvira u boji.

Stavke: Dashboard, Live Connections, Applications, DNS Monitor, History, Settings.

Tipografija: Segoe UI. Brojevi u tabelama desno, poravnati, tabularne cifre gde WPF to dozvoljava.

Statusna traka: stanje praćenja, izgubljeni ETW događaji, odbacivanja reda, da li je prikaz pauziran.

Prazna stanja su rečenice, ne prazan ekran: „Praćenje nije pokrenuto“, „ETW nije dostupan, prikazana je samo anketa“, „Nema DNS upita kroz Windows resolver“.

---

## 12. Faze

Svaka faza se završava proverom. Sledeća ne kreće dok provera te faze ne prođe. Posle faze 1 nema „velikog praska“ sa svim ekranima odjednom.

### Faza 0 — ovaj plan

Dokument i dogovor oko odluka iz odeljka 14. Nema koda.

### Faza 1 — školjka

Solution, četiri projekta, manifest, tema, navigacija, prazne stranice, DI, lokalni log.

Provera: aplikacija se pokreće, UAC se pojavljuje, svih šest stranica se otvara, UI nit nije blokirana praznim servisom.

### Faza 2 — anketa IP Helper-a

TCP i UDP, IPv4 i IPv6, PID, ime, putanja, ikona, stanje, opseg mreže. Bajte, pravac i hostname su `—`. Start je `FirstSeen`.

Provera: tabela se virtuelizuje na više hiljada redova, sortiranje radi, pauza zaustavlja crtanje a anketa i dalje radi, loopback filter radi. Kratka konekcija sme da nedostaje. To se u ovoj fazi ne „popravlja“ kraćim tajmerom ispod 500 ms.

### Faza 3 — ETW tokovi i bajte

Spike na ovoj mašini: ispis jednog Connect, Accept, Send, Recv, Disconnect za IPv4 i IPv6, i UDP Send/Recv. Tek posle spiska stvarnih polja vezuje se agregator.

Zatim: sesija, kanal, spajanje sa anketom, pravac, pravi početak i kraj, kratki tokovi, bajte, `EventsLost`, oznaka `Approximate`.

Provera: konekcija kraća od 200 ms se pojavi. Bajte rastu tokom preuzimanja i ne uključuju disk. Zaustavljanje sesije ne ostavlja kernel logger (provera da `StopOnDispose` i `logman` ne vide našu sesiju). Bez administratora korisnik vidi razlog, a anketa iz faze 2 i dalje radi.

### Faza 4 — Dashboard

Adapterski zbir i brzina, grafik, broj tokova i procesa, top 10 po pripisanim bajtovima.

Provera: brzina prati preuzimanje na adapteru. Top 10 ostaje prazan sa objašnjenjem ako ETW ne radi. Dva brojača se ne prikazuju kao jedan.

### Faza 5 — DNS i korelacija

Spike: jedan 3008, PID, ime, tip, status, rezultati. Poređenje PID-a sa procesom koji je zvao `getaddrinfo` (npr. `ping` ili PowerShell `Resolve-DnsName`), ne sa pregledačem koji koristi DoH.

Zatim stranica DNS Monitor i pravila iz odeljka 8.

Provera: poznat domen iz procesa koji koristi Windows resolver dobija High i pojavi se uz sledeću konekciju na tu IP adresu. Dva domena na istu IP adresu ostaju Ambiguous. DoH pregledač se u planu testa očekuje kao rupa, ne kao bag koji se krpi nagađanjem.

### Faza 6 — Applications

Grupisanje, verzija, izdavač, liste domena i adresa, istorija te aplikacije, režim jednog procesa i režim iste datoteke.

Provera: nepotpisan fajl kaže „nije potpisano“. Nepoznata putanja ne dobija tuđeg izdavača. Praćenje jednog PID-a ignoriše ostale.

### Faza 7 — History

Šema, grupni upis zatvorenih tokova i DNS-a, pretraga, datum, CSV, JSON, rok brisanja, posebno brisanje baze.

Provera: pretraga po imenu, domenu i IP adresi; export sadrži samo filter; posle roka redova nema; u fajlu baze nema komandne linije ni payload polja (provera šeme).

### Faza 8 — alatna traka i stanja redova

Sve komande iz 7.6, zelena i crvena oznaka, sortiranje svih kolona, Always on Top, sakrivanje lokalnog i samo internet.

Provera: Clear ne prazni bazu. Pause ne pravi rupu u istoriji. Crveni red je onaj za koji je stigao kraj, ne bilo koji refresh.

### Faza 9 — očvršćavanje

Limit memorije, ponovljena upotreba PID-a, prepun kanal, gašenje prozora usred sesije, drugi ETW potrošač već drži kernel logger, prazna i grešna stanja.

Provera: ručna lista iz odeljka 13. Automatski testovi i dalje ne traže administratora.

---

## 13. Testovi

Automatski, bez ETW sesije:

- klasifikacija adresa (loopback, LAN, CGNAT kao Internet, IPv6 ULA, mapirani IPv4)
- pouzdanost korelacije, uključujući dva domena i istek prozora
- port hint je uvek inferred; nepoznat port nema hint
- bajt 0 nije dozvoljen kad je izvor nedostupan
- CSV escaping
- SQL rok brisanja na privremenoj bazi

Ručno, jednom po fazi, na ovom računaru, uz elevation:

- kratak TCP spoj
- UDP (DNS ka resolveru, ili jedan UDP alat)
- IPv6 ako mreža ima IPv6
- preuzimanje datoteke: adapterska brzina raste, pripisani bajti rastu, nisu jednaki
- `Resolve-DnsName` ulazi u DNS monitor; DoH u pregledaču ne mora
- Stop ostavlja sistem bez naše ETW sesije
- gašenje aplikacije usred praćenja ne ostavlja sesiju (`StopOnDispose`)

---

## 14. Odluke ugrađene u plan

Ovo važi ako se ne kaže drugačije pre faze 1:

1. Puno praćenje traži administratora. Bez njega radi samo anketa i adapterski grafik.
2. Kolona Protocol je TCP/UDP. Posebna kolona je Port hint.
3. Bajte važe od starta praćenja i mogu biti približni.
4. Dashboard ne spaja oktete adaptera i ETW zbir.
5. UDP i TCP slušanje su podrazumevano skriveni.
6. Clear ne briše istoriju.
7. Rok istorije je 30 dana.
8. Jedan proces znači jedna instanca. Druga komanda prati istu izvršnu datoteku.
9. Nema drajvera, nema hvatanja paketa, nema EStats kao glavnog izvora.

---

## 15. Rizici

| Rizik | Posledica | Odgovor |
| --- | --- | --- |
| ETW gubi događaje na jakom saobraćaju | Bajte su manji od stvarnih | Oznaka, status, veći bafer, režim jednog procesa |
| Druga alatka drži kernel sesiju | ETW ne krene | Poruka, rad na anketi |
| DoH | DNS stranica ne vidi deo pregledača | Iskazano ograničenje, bez parsiranja TLS-a |
| PID u DNS događaju nije klijent na nekoj zakrpi Windowsa | Pogrešna aplikacija uz domen | Spike u fazi 5; ako provera padne, PID se ne prikazuje |
| Više procesa pregledača | Jedan PID deluje „prazno“ | Režim iste datoteke, tekst u UI |
| CDN | Više domena, ista IP | Ambiguous, bez izbora pobednika |
| Putanja nedostupna | Nema verzije ni izdavača | `—` / nedostupno |
| Često osvežavanje tabele | Skok skrola, CPU | Razlike umesto nove kolekcije, 4 Hz, virtualizacija |

---

## 16. Van opsega Lite verzije

- tuđi računari, agent, servis koji radi kad je korisnik odjavljen
- blokiranje konekcija, firewall pravila
- geolokacija IP adresa (tražila bi mrežu ili ugrađenu bazu koja zastareva)
- dekodiranje HTTP, QUIC, DNS tela
- obaveštenja na telefon, nalog, licenca preko servera
- snimanje punog paketa u fajl
