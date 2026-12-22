# Otok — kontrole i oprema

Svaku novu funkciju razvijamo i testiramo istodobno na tipkovnici s mišem i na gamepadu. Provjeravamo i prikaz tipki nakon promjene uređaja.

## Dogovoreno ponašanje

- Ostaju sadašnje nišanjenje, fokus i ograničenja kuta. Bez vatrenog oružja nema nišanjenja.
- Ostaju skok unazad, kolut naprijed i trčanje. Zadržavamo lijevi Ctrl radi testiranja bez Windowsova upita za ljepljive tipke.
- Q ili RB/R1 koristi opremljeno oružje za blisku borbu, a bez njega šake. Nož se skuplja u svijetu. Bez vatrenog oružja LMB ili RT/R2 pokreće combo šakama kad nema aktivnog predmeta za bacanje ili postavljanje.
- U inventaru potvrđujemo razmaknicom ili klikom. Kartice biramo mišem ili LB/RB. Q i E rotiraju predmet.

## Predloženi redoslijed rada

### 1. Kretanje

- [ ] Dodati lijevi Shift kao drugu tipku uz lijevi Ctrl. Na gamepadu ostaje B/krug.
- [ ] Isprobati nastavak trčanja ako igrač tijekom koluta ponovno pritisne i drži tipku uz smjer naprijed. Provjeriti da otpuštanje zaustavlja trčanje i da jedan unos ne pokreće dva koluta.

### 2. Liječenje

- [x] Četiri predmeta ispod ljestava u Sandboxu. E ili Y/trokut za podizanje, Use za korištenje odabranog predmeta u inventaru.
- [x] F ili D-pad dolje bira najmanji dovoljan komplet, a ako nema dovoljnog, najjači dostupan. Nadogradnja za +10 maksimalnog i trenutnog HP-a koristi se samo iz inventara.
- [x] U izoliranoj Unity sceni provjereni su potrošnja, puno zdravlje, prazna zaliha, zadnji predmet, učitavanje i prikaz HP-a.
- [ ] Provjeriti tipke, gamepad i izgled zelenog bljeska u borbi.

### 3. Granate i zamke

- [ ] Uvesti zajednički utor za aktivni predmet. Predloženi raspored je 3 ili D-pad gore. Zadržati 1 i 2 za vatreno oružje te kotačić i D-pad lijevo/desno za promjenu oružja.
- [ ] Granata — odabir, prikaz putanje, bacanje na LMB ili RT/R2 i povratak na prethodno oružje nakon zadnje granate.
- [ ] Zamka — prikaz mjesta postavljanja, provjera podloge i postavljanje istom tipkom. Otkazivanje i nevaljana lokacija ne troše predmet.

### 4. Trgovina i dokumenti

- [ ] Prije kupnje i prodaje prikazati predmet, količinu i ukupnu cijenu. Potvrda izvršava transakciju jednom, odustajanje ne mijenja novac ni inventar.
- [ ] Files — povezati prikupljene dokumente s popisom, čitanjem i spremanjem napretka.

### 5. Mapa nakon plana razina

- [ ] Kad budu poznati prostori i veze među njima, definirati prikaz istraženih područja i položaja igrača. Predloženi pristup je M na tipkovnici i kartica Map na gamepadu, kako D-pad gore ne bi imao dvije funkcije.

### Završna dorada

- [ ] Omogućiti dodjeljivanje prečaca iz inventara. Prikazati aktivni predmet i preostalu količinu na HUD-u. Prečac bira predmet, a tipka za korištenje ga troši.
- [ ] Čestice, trzaje kamere i dodatne efekte ostaviti za završnu fazu.
