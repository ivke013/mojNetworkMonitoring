namespace Vortex.App.Help;

public static class HelpCatalog
{
    private static readonly Dictionary<string, HelpTopic> Topics = new(StringComparer.Ordinal)
    {
        ["Traka"] = Traka(),
        ["Dashboard"] = Dashboard(),
        ["Live"] = Live(),
        ["Applications"] = Applications(),
        ["Dns"] = Dns(),
        ["History"] = History(),
        ["Settings"] = Settings()
    };

    public static bool TryGet(string key, out HelpTopic topic) => Topics.TryGetValue(key, out topic!);

    private static HelpTopic Topic(string title, string about, string purpose, string shows, params HelpField[] fields) =>
        new()
        {
            Title = title,
            About = about,
            Purpose = purpose,
            Shows = shows,
            Fields = fields
        };

    private static HelpField Field(string name, string text) => new() { Name = name, Text = text };

    private static HelpTopic Traka() => Topic(
        "Traka komandi",
        "Traka iznad svake stranice i statusna linija na dnu prozora. Iste komande važe dok si na kontrolnoj tabli, vezama, aplikacijama, DNS-u, istoriji i podešavanjima.",
        "Ovde se praćenje pali i gasi, prikaz se zamrzava ili briše, bira se šta se vidi, i rezultat se snima u datoteku.",
        "Komande ne mere saobraćaj same. One upravljaju snimanjem. Statusna linija kaže da li snimanje radi, da li Windows ETW javlja događaje, i koga program trenutno prati.",
        Field("Pokreni", "Počinje praćenje. Program otvara ETW sesiju VORTEX-NetworkMonitor-Lite i svake sekunde čita TCP i UDP tabelu preko IP Helper-a. Bajte po programu, kratke veze i DNS vidi samo dok proces ima administratorska prava. Bez njih tabela i dalje može da pokaže veze koje u tom trenutku postoje, a broj bajtova ostaje crtica."),
        Field("Zaustavi", "Gasi ETW sesiju i prestaje da čita tabele. Otvorene veze koje nisu slušaoci dobijaju kraj u trenutku pritiska i razlog „Praćenje zaustavljeno“, pa ulaze u istoriju. To vreme nije trenutak TCP prekida."),
        Field("Pauziraj prikaz", "Zamrzava kontrolnu tablu, aktivne veze, aplikacije i DNS. Snimanje i upis u bazu se nastavljaju. Dok je prikaz pauziran, dugme piše „Nastavi prikaz“. Filter koji promeniš za vreme pauze primenjuje se kad prikaz nastavi."),
        Field("Obriši", "Briše veze, aplikacije i DNS iz trenutnog prikaza u memoriji. Baza istorije ostaje. Veze koje su bile otvorene u trenutku brisanja ne dobijaju red u istoriji."),
        Field("Izvezi", "Na stranici Istorija snima rezultat trenutne pretrage. Na ostalim stranicama snima veze koje su u tom trenutku u tabeli aktivnih veza. Možeš izabrati CSV ili JSON. U datoteci su metapodaci veze: proces, adrese, portovi, domeni i bajtovi. Nema sadržaja paketa, komandne linije, lozinki ni tokena."),
        Field("Prati sve", "Skida filter jednog procesa ili jedne datoteke i ponovo pokazuje sav saobraćaj. Statusna linija tada piše „Svi procesi“."),
        Field("Pretraga", "Polje pored komandi traži po imenu procesa, putanji, domenu, IP adresi i portu. Na Aktivnim vezama, Aplikacijama i DNS monitoru filtrira ono što je na ekranu. Na Istoriji pretražuje bazu, zajedno sa datumima Od i Do."),
        Field("Sakrij lokalne", "Krije veze čija je druga strana lokalna petlja (127.0.0.1 i ::1) ili lokalna mreža."),
        Field("Samo internet", "Ostaju samo veze čija je druga strana van ovog računara i van lokalne mreže. Adresa 100.64.0.0/10 ulazi ovde ako ne pripada podmreži povezanog adaptera."),
        Field("Prikaži slušaoce", "Podrazumevano su skriveni. Slušalac je TCP stanje „Sluša“ ili UDP vezivanje bez udaljene adrese: program čeka vezu, ali razgovor još nije počeo. Uključi ovo kad hoćeš da vidiš i te redove."),
        Field("Uvek na vrhu", "Prozor ostaje iznad ostalih prozora."),
        Field("Statusna linija", "Sa leva nadesno: da li praćenje radi, da li je ETW aktivan, koliko je ETW događaja izgubljeno, koliko je događaja odbijeno jer je red za obradu bio pun, koga program prati, i da li je prikaz pauziran. Izgubljeni događaji znače da bajtovi u tom periodu mogu biti približni. Tada broj bajtova dobija tildu."),
        Field("Žuta traka", "Pojavljuje se samo kad ETW ne može da radi ili kad jedan mrežni događaj nije mogao da se pročita. Tekst je razlog. Snimanje ostalih događaja se nastavlja kad je u pitanju jedan nečitljiv događaj."),
        Field("Crtica (—)", "Podatak nije izmeren ili ne postoji. Program ne upisuje nulu umesto nepoznatog broja."),
        Field("Tilda (~)", "Broj postoji, ali je približan jer je Windows odbacio deo ETW događaja dok je veza trajala."));

    private static HelpTopic Dashboard() => Topic(
        "Kontrolna tabla",
        "Jedan pregled mreže ovog računara: koliko podataka prolazi kroz adaptere, koliko je razgovora otvoreno i koji programi su najaktivniji otkako je praćenje uključeno.",
        "Služi da na prvi pogled vidiš da li mreža radi, kolika je trenutna brzina, i koji program vuče najviše, bez ulaska u svaku vezu.",
        "Četiri brojača, grafikon poslednjih 60 sekundi i lista od najviše 10 aplikacija. Brojači adaptera i bajtovi po aplikaciji su dva različita merenja i namerno se ne sabiraju u jedan zbir.",
        Field("Slanje", "Zbir okteta koje su poslali uključeni adapteri koji nisu lokalna petlja, od početka ovog praćenja. Crtica znači da još nema drugog uzorka, ili da se Windows brojač resetovao pa razlika nije pouzdana."),
        Field("Sada, ispod slanja", "Trenutna brzina slanja. To je razlika dva uzastopna čitanja brojača adaptera, izražena u bajtovima, kilobajtima ili megabajtima u sekundi."),
        Field("Prijem", "Zbir okteta koje su primili isti adapteri, od početka ovog praćenja. Ista pravila kao za slanje."),
        Field("Sada, ispod prijema", "Trenutna brzina prijema, izračunata na isti način kao brzina slanja."),
        Field("Aktivne veze", "Broj razgovora koji još traju. U broj ulaze TCP veze koje nisu u stanju slušanja i imaju udaljenu adresu, i UDP razgovori koji su imali saobraćaj u poslednjih 30 sekundi."),
        Field("Procesi na mreži", "Koliko različitih procesa drži te aktivne veze. Proces se prepoznaje po PID-u i vremenu pokretanja, da se isti PID kasnije dodeljen drugom programu ne pomeša. Jedan pregledač sa više procesa broji se kao više procesa."),
        Field("Protok adaptera", "Grafikon brzine. Plava linija je slanje, svetloplava je prijem. Svaka tačka je jedna sekunda, a grafikon drži poslednjih 60 sekundi. Izvor su brojači adaptera. U taj zbir ulaze i zaglavlja paketa i saobraćaj koji nije pripisan nijednom programu."),
        Field("10 najaktivnijih aplikacija", "Programi poređani po zbiru poslatih i primljenih bajtova koje je ETW pripisao od početka praćenja. Zatvorene veze ostaju u ovom zbiru, da program ne nestane sa liste čim razgovor završi. Dok ETW nije aktivan, lista nema bajtove, a grafikon i dalje crta adaptere."),
        Field("Slanje i prijem u listi", "Bajtovi te aplikacije, ne adaptera. Tilda znači da je zbir približan. Crtica znači da ETW još nije izmerio ništa za tu stavku."));

    private static HelpTopic Live() => Topic(
        "Aktivne veze",
        "Tabela razgovora koje ovaj računar trenutno vodi, i veza koje su se upravo zatvorile. Jedan red je jedna veza: protokol, lokalna adresa i port, udaljena adresa i port.",
        "Služi da vidiš koji program razgovara sa kojom adresom, od kada, u kom smeru i koliko je bajtova razmenjeno od početka praćenja.",
        "TCP i UDP, IPv4 i IPv6. Kratke veze ulaze čim ETW javi connect, send ili receive, pa anketiranje tabele ne mora da ih uhvati. IP Helper dopunjava TCP stanje. Novi red je oko dve sekunde zelen. Zatvoreni red je oko dve sekunde crven, pa silazi sa tabele. Zatvorena veza ostaje u istoriji, osim ako si pre toga pritisnuo Obriši.",
        Field("Ikona", "Ikona datoteke procesa. Pojavljuje se kad je putanja poznata. Zaštićen proces može ostati bez ikone."),
        Field("Proces", "Ime procesa koji drži vezu. Crtica znači da ime nije pročitano."),
        Field("PID", "Broj procesa u ovom trenutku. Windows kasnije može dati isti broj drugom programu. Zato „Prati ovaj proces“ pamti i vreme pokretanja, ne samo PID."),
        Field("Putanja", "Puna putanja izvršne datoteke. Prazno polje znači da Windows nije dozvolio čitanje putanje. Komandna linija se ne čuva, jer u njoj često stoje tokeni."),
        Field("Lokalna IP", "Adresa ovog računara na toj vezi. Ako jedna strana ETW događaja odgovara lokalnoj adresi adaptera, ta strana je lokalna."),
        Field("Lokalni port", "Port na ovom računaru."),
        Field("Udaljena IP", "Adresa druge strane. Crtica znači da udaljena adresa nije poznata, što je uobičajeno kod slušaoca."),
        Field("Udaljeni port", "Port druge strane. Nula uz slušaoca znači da razgovor još nema drugu stranu."),
        Field("Ime hosta", "Domen koji sme da se prikaže uz tu vezu. Visoka pouzdanost traži jedan uspešan DNS odgovor tipa A ili AAAA, iz istog pokretanja procesa, koji sadrži baš tu IP adresu, stigao pre početka veze i unutar prozora povezivanja iz podešavanja. Više takvih domena daje tekst „više domena“ i program ne bira jedan. Oznaka (PTR) je obrnuti upit i ne dokazuje da je program posetio taj sajt. Crtica znači da ime nije povezano."),
        Field("Protokol", "TCP ili UDP, onako kako je Windows javio događaj ili red u tabeli. Ova kolona je posmatrana."),
        Field("Natuknica", "Uobičajeno ime usluge za taj broj porta, na primer 443 kao HTTPS, a UDP 443 kao HTTPS/QUIC. Uvek je pretpostavka. Nepoznat port ostaje prazan. Natuknica ne menja kolonu Protokol."),
        Field("Stanje", "TCP stanje iz Windows tabele. UDP nema ovo stanje, pa stoji crtica. Sluša: program čeka dolaznu vezu. Uspostavljeno: razgovor je otvoren. SYN poslat i SYN primljen: uspostavljanje je u toku. Čeka FIN 1, Čeka FIN 2, Čeka zatvaranje, Zatvara se, Poslednji ACK i Čeka vreme: veza se zatvara. Zatvoreno: ETW je javio prekid. Brisanje: Windows briše kontrolni blok veze."),
        Field("Smer", "Odlazni znači da je ovaj računar započeo vezu. Dolazni znači da je prihvatio vezu. Dodatak „(pretpostavka)“ znači da smer nije viđen u događaju nego izveden iz adresa. Nepoznato znači da je veza već postojala kad je praćenje počelo, pa pravi početak nije uhvaćen."),
        Field("Poslato", "Bajtovi koje je proces poslao na toj vezi od početka praćenja. Ako je veza starija od praćenja, raniji saobraćaj nije u broju. Ponovljena slanja se ne sabiraju. Crtica: nema ETW merenja. Tilda: broj je približan jer su događaji izgubljeni."),
        Field("Primljeno", "Bajtovi koje je proces primio na toj vezi, po istim pravilima kao Poslato."),
        Field("Početak", "Lokalno vreme kad je veza prvi put viđena. Dodatak „(prvi put viđeno)“ znači da je veza zatečena, pa to nije njen pravi početak."),
        Field("Kraj", "Lokalno vreme kraja. Crtica dok je veza otvorena. Kod prekida koji je ETW javio, vreme je vreme događaja. Kod nestanka iz tabele, vreme je vreme ankete i označeno je kao približno."),
        Field("Trajanje", "Od početka do kraja. Dok je veza otvorena, do trenutka poslednjeg osvežavanja tabele."),
        Field("Mreža", "Lokalna petlja je 127.0.0.0/8 i ::1. Lokalna mreža su link-local, privatne i jedinstvene lokalne adrese, ili adresa koja pada u podmrežu povezanog adaptera. Internet je sve ostalo sa poznatom udaljenom adresom. Crtica znači da udaljena adresa nije poznata, pa opseg nije određen."),
        Field("Nova", "Zelena pozadina oko dve sekunde. Red je tek ušao u tabelu."),
        Field("Zatvorena", "Crvena pozadina oko dve sekunde. Veza je završena i uskoro silazi sa ove tabele."),
        Field("Prati ovaj proces", "Ostaju samo veze tog PID-a i tog pokretanja. Dugme ne radi ako vreme pokretanja nije pročitano, jer bi se PID mogao pomešati. Pregledač ima više procesa: za sve njih otvori Aplikacije i izaberi „Prati ovu datoteku“. Statusna linija pokazuje koga pratiš. „Prati sve“ na traci vraća pun prikaz."));

    private static HelpTopic Applications() => Topic(
        "Aplikacije",
        "Isti program na jednom mestu. Grupa je puna putanja datoteke. Kad putanja nije poznata, grupa je ime procesa.",
        "Služi da vidiš koliko je jedan program ukupno poslao i primio, koje domene i adrese je koristio, i da pratiš sve njegove procese odjednom.",
        "Leva lista su grupe iz tekućeg praćenja. Desno je izabrana grupa: datoteka, potpis, bajtovi, domeni, adrese i do 300 ranije zatvorenih veza te putanje iz baze.",
        Field("Ime", "Ime procesa u grupi. Kod više procesa iste datoteke prikazuje se ime te datoteke."),
        Field("Putanja", "Puna putanja po kojoj su procesi spojeni. Crtica znači da je grupa spojena samo po imenu."),
        Field("Verzija", "Verzija iz datoteke. Čita se jednom, u pozadini. Crtica znači da datoteka nije pročitana."),
        Field("Izdavač", "Ime iz digitalnog potpisa datoteke, bez mrežne provere opoziva. „Nije potpisano“ stoji samo kad je datoteka pročitana i nema potpis. „Nedostupno“ znači da potpis nije mogao da se pročita."),
        Field("Slanje", "Zbir poslatih bajtova te grupe od početka praćenja, uključujući veze koje su u ovoj sesiji već zatvorene. Pravila crtice i tilde su ista kao u aktivnim vezama."),
        Field("Prijem", "Zbir primljenih bajtova te grupe, po istim pravilima."),
        Field("Poreklo bajtova", "Posmatrano: ETW je merio i nije bilo gubitka u tim vezama. Približno: deo događaja je izgubljen. Nedostupno: ETW nije dao broj. Prvi put viđeno i Pretpostavka ovde opisuju poreklo vremena ili smera kad se isti tekst pojavi uz druge podatke."),
        Field("Prati ovu datoteku", "Prikaz prelazi na svaki proces sa tom putanjom. To treba pregledačima, jer jedan PID nije ceo program. Statusna linija pokazuje ime. „Prati sve“ vraća sve procese."),
        Field("Domeni", "Imena koja su povezana sa vezama ove grupe. Ime bez dodatka je visoka pouzdanost. „(nejasno)“ znači više kandidata. „(niska pouzdanost)“ znači da se poklapanje nije sigurno, na primer jer početak veze nije poznat."),
        Field("Udaljene adrese", "Adrese sa kojima je grupa razgovarala u ovoj sesiji praćenja."),
        Field("Istorija veza", "Zatvorene veze te putanje iz lokalne baze, najviše 300, učitane u pozadini. Menjaju se kad izabereš drugu grupu."),
        Field("Završeno", "Lokalno vreme kad je ta stara veza zatvorena."),
        Field("Udaljena IP", "Adresa druge strane u trenutku zatvaranja."),
        Field("Port", "Udaljeni port te veze."),
        Field("Ime hosta", "Ime koje je bilo povezano kad je veza zatvorena. (PTR) i „više domena“ imaju isto značenje kao u aktivnim vezama."),
        Field("Protokol", "TCP ili UDP te zatvorene veze."));

    private static HelpTopic Dns() => Topic(
        "DNS monitor",
        "Spisak imena koje je Windows DNS klijent razrešavao dok praćenje radi. Jedan red je jedan upit.",
        "Služi da vidiš koji proces je tražio koji domen, kog je tipa zapis bio, koju je adresu dobio i da li je upit uspeo. Ta imena program kasnije vezuje za redove u aktivnim vezama, po pravilima iz pomoći za kolonu Ime hosta.",
        "Događaji Microsoft-Windows-DNS-Client: 3006 je početak upita, 3008 je završetak. Prikaz drži poslednjih 2000 redova. Upiti preko DNS-a preko HTTPS-a, DNS-a preko TLS-a i alati koji sami šalju DNS paket ovde se ne pojavljuju, jer ne prolaze kroz Windows rezolver.",
        Field("Vreme", "Lokalno vreme događaja."),
        Field("Proces", "Proces čiji je PID u zaglavlju DNS događaja. Windows te događaje obično javlja u procesu koji je tražio ime. Ako ih na ovom sistemu javi kao svchost, u koloni će stajati svchost, a ne prozor koji je otvorio sajt."),
        Field("PID", "Broj tog procesa. Crtica znači da PID nije poznat ili nije mogao da se proveri."),
        Field("Domen", "Ime koje je traženo, onako kako ga je DNS klijent zapisao."),
        Field("Tip", "Vrsta DNS zapisa. A i AAAA su adrese i samo oni ulaze u povezivanje sa vezom. PTR je obrnuti upit. CNAME, MX, TXT, SRV, HTTPS i ostala standardna imena ostaju pod tim oznakama. Nepoznat broj piše se kao TIP i broj."),
        Field("Adrese", "IP adrese iz odgovora, razdvojene tačka-zarezom. Crtica znači da odgovor nema adresu."),
        Field("Status", "U toku: upit je počeo, a odgovor još nije stigao. Uspešno: status 0. Ime ne postoji: 9003. Nema zapisa: 9501. Isteklo vreme: 1460. Svaki drugi kod ostaje kao broj koji je Windows vratio."));

    private static HelpTopic History() => Topic(
        "Istorija",
        "Zatvorene veze sačuvane na ovom računaru, u datoteci history.db u folderu %LocalAppData%\\VORTEX\\NetworkMonitorLite. Podaci ne odlaze na server.",
        "Služi da kasnije nađeš ko je razgovarao sa kojom adresom ili domenom, u kom danu, i da taj rezultat snimiš u CSV ili JSON.",
        "Samo veze koje su se zatvorile dok je praćenje radilo. Slušaoci se ne upisuju. Obriši na traci ne dira ovu bazu. Obriši istoriju u podešavanjima briše bazu. Podrazumevano se pri pokretanju brišu zapisi stariji od podešenog broja dana.",
        Field("Od", "Prvi kalendarski dan pretrage, po lokalnom vremenu. Podrazumevano je sedam dana unazad."),
        Field("Do", "Poslednji kalendarski dan pretrage, uključujući taj dan do ponoći."),
        Field("Traži", "Pokreće pretragu. Tekst uzima iz polja pretrage na traci. Traži se ime procesa, putanja, udaljena adresa, domen i ime hosta. Prazan tekst vraća sve u izabranom datumu, najviše 2000 redova, najnovije prvo."),
        Field("Završeno", "Lokalno vreme kraja veze."),
        Field("Proces", "Ime procesa u trenutku zatvaranja."),
        Field("PID", "PID u trenutku zatvaranja. Isti broj kasnije može pripadati drugom programu."),
        Field("Protokol", "TCP ili UDP."),
        Field("Udaljena IP", "Adresa druge strane."),
        Field("Port", "Udaljeni port."),
        Field("Ime hosta", "Ime povezano u trenutku zatvaranja. (PTR) je obrnuti DNS. „više domena“ znači da je bilo više kandidata."),
        Field("Domeni", "Sva imena koja su bila povezana sa vezom, razdvojena tačka-zarezom. Crtica znači da nema nijednog."),
        Field("Opseg", "Lokalna petlja, lokalna mreža ili internet, po istim pravilima kao kolona Mreža u aktivnim vezama."),
        Field("Razlog kraja", "Prekid: ETW je javio TCP prekid. Nestalo: veza više nije bila u tabeli, ili UDP nije imao saobraćaj 30 sekundi. Praćenje zaustavljeno: pritisnuto je Zaustavi, pa je kraj vreme tog pritiska. Crtica znači da razlog nije zapamćen."),
        Field("Broj na desnoj strani", "Koliko je zatvorenih veza vraćeno za trenutni datum i tekst. Oblik reči prati broj: jedna veza, dve veze, pet veza."));

    private static HelpTopic Settings() => Topic(
        "Podešavanja",
        "Pravila koja važe na ovom računaru: koliko dugo ostaje istorija, koliko unazad sme DNS odgovor da objasni vezu, i da li se za imena hostova radi obrnuti upit.",
        "Služi da podesiš pamćenje i strogoću povezivanja domena sa vezom. Ništa odavde se ne šalje van računara.",
        "Vrednosti se čuvaju u istoj lokalnoj bazi kao istorija. Sačuvaj ih odmah primenjuje na tekuće praćenje. Program i dalje ne čuva sadržaj paketa, komandne linije, lozinke ni tokene, i ne šalje telemetriju.",
        Field("Čuvanje istorije (dana)", "Koliko dana zatvorena veza i DNS upit ostaju u bazi. Dozvoljeno je od 1 do 365. Stariji redovi se brišu kad se program pokrene. Baza se tom prilikom ne sabija."),
        Field("Čuvaj istoriju dok je ne obrišem", "Isključuje rok. Broj dana se tada ne koristi. Brisanje radi samo dugme Obriši istoriju."),
        Field("Prozor povezivanja (sekunde)", "Koliko pre početka veze sme da bude DNS odgovor da bi se domen vezao za tu vezu. Dozvoljeno je od 5 do 600. Podrazumevano je 120. Dozvoljeno je i dve sekunde odstupanja sata. Promena važi za naredna povezivanja."),
        Field("Traži obrnuti DNS za imena hostova", "Za internet adrese program pita ime preko PTR upita. Najviše 32 upita ide odjednom, a čeka se do 1,5 sekunde. Ako imena nema, to se pamti da se ne pita iznova. PTR dobija oznaku (PTR) i ne prepisuje domen koji je već dobijen iz običnog A ili AAAA odgovora."),
        Field("Sačuvaj", "Upisuje rok, prozor povezivanja i prekidač obrnutog DNS-a u bazu i odmah ih predaje praćenju."),
        Field("Obriši istoriju", "Briše zatvorene veze i DNS upite iz baze. Aktivne veze na ekranu ostaju. Ova radnja se ne može vratiti iz programa."));
}
