# Otok — borba s Minerom

Igrač mora po držanju tijela moći procijeniti hoće li Miner zamahnuti, potrčati ili se zaletjeti ramenom. Cilj je da precizno gađanje mijenja tijek borbe.

## Trenutačna pravila

| Situacija | Miner | Odgovor igrača |
|---|---|---|
| Potjera s pijukom | Trči do dometa udarca, usporava pri prilasku i staje pred preprekom ili rubom. | Drži razmak za pucanje ili pripremi izbjegavanje. |
| Bliska borba | Redom izvodi udar odozgo, vodoravni zamah i ubod. | Prati ruku s pijukom i promijeni udaljenost prije aktivnih kadrova. |
| Bacanje | S najviše 45 HP od 100, na udaljenosti 2,8–6 jedinica, ispruži slobodnu ruku prema meti i zategne pijuk iza leđa. | Promijeni položaj tijekom pripreme. Cilj je zaključan prije izbačaja na 0,67 s. |
| Nakon bacanja | Pijuk ostaje na tlu kao privremeni fizički predmet. Miner može napasti ramenom. Samo bacanje ne aktivira posljednji juriš. | Iskoristi oporavak za protunapad. |
| Gubitak lijeve ruke s pijukom | Ispušta pijuk i priprema posljednji juriš kada ima metu u dometu. | Prati spuštanje ramena. Sačuvaj prostor iza sebe ili pripremi kolut. |
| Juriš | Zaključava smjer na početku pripreme. Kontakt se mjeri uz tijelo. Nakon promašaja zaustavlja se na granici dometa ili pred provalijom. | Izbjegni putanju nakon što se smjer zaključa. |
| Završetak | Udar u zid je smrtonosan. Posljednji juriš završava smrću i nakon promašaja. Običan juriš bez pijuka ne mora biti smrtonosan. | Ne prilazi prije nego što završi nalet. |

### Početne vrijednosti za testiranje

Priprema traje 1,05 s. Juriš se pokreće do 3,25 jedinica vodoravno i 0,9 okomito. Brzina je 7 jedinica/s. Granica je 4,5 jedinica uz dodatno vremensko ograničenje ako zapne. Pri pogotku igrača Miner odmah pada unatrag. Završni juriš je smrtonosan za Minera. Provjera na fizičkom koraku dopušta odstupanje do jednog koraka.

## Pijuk

Vrijednosti vrijede za Minera s obje ruke. Vrijeme do novog napada broji se od početka animacije.

| Napad | Doseg | Šteta | Aktivno vrijeme u isječku | Do novog napada |
|---|---:|---:|---:|---:|
| Udar odozgo | 1,00 | 30 | 0,645–0,765 s | 1,71 s |
| Vodoravni zamah | 1,18 | 25 | 0,495–0,615 s | 1,45 s |
| Ubod | 1,38 | 18 | 0,395–0,515 s | 1,19 s |
| Bacanje | 2,8–6 | 22 | Od ispuštanja do prvog kontakta | 1,96 s |

Pijuk u letu provjerava putanju između fizičkih koraka. Udar u zid ili podlogu stvara iskre, gubitak zdravlja crvene čestice. Bacanje se isključuje uklanjanjem isječka Throw Clip iz profila Miner.

## Efekti pogodaka i kretanja

- Kaciga na prvom zaštićenom pogotku izbacuje 18 krhotina i 26 iskri. Krv prati zaseban događaj primljene štete.
- Odvajanje uda izbacuje krv i jantarne spore na spoju. Dok je Miner živ, posljednja vidljiva izraslina povremeno ispušta sporu. Smrt stvara završni oblak.
- Čizma pri dodiru s podlogom podiže 6–18 čestica prašine, ovisno o brzini. Bez tla nema prašine.
- U komponenti Enemy Part Rig na prefabu Miner vrijednosti Blood Intensity i Spore Intensity podešavaju količinu tih efekata na Mineru. Zadana vrijednost je 1. Nula isključuje pojedinu vrstu na liku.
- MinerParticles.cs određuje veličine, boje, brzine i životni vijek. MinerParticles.shader određuje oblike, rast lokvice i slijevanje niz pozadinu i zidove. Svaka scena dijeli do šest sustava s najviše 640 živih čestica po vrsti.
- MinerStains.cs čuva do 192 mrlje na površinama i 64 rane od metaka po sceni. Najstarija se oznaka zamjenjuje novom. Tragovi se ne spremaju na disk. Svaki izljev nasumično ostavlja najviše jednu veliku mrlju. Iz najnovije rane krv kapa 1,65 s.
- Do 48 komadića leti, odbija se i ostaje na površini do ponovne upotrebe mjesta ili izlaska iz scene. Ne sudjeluju u sudarima s likovima.
- Enemy Part Rig na Miner prefabu ima polja Impacts, Splashes i Impact Volume. Zvukovi udarca i mokrog kontakta koriste postojeće snimke Hit, MudSteps i WaterSteps na kanalu SFX. Težak udarac spušta visinu tona, a razmak od 60 ms sprječava dvostruki zvuk pri gubitku uda.
- Za krv na pozadini potrebna je Tilemap na sloju Background s pločicom na mjestu prskanja. Podovi i zidovi koriste sudare na slojevima Ground i Wall. Krv nastaje i kad igrač primi štetu od Minerova pijuka ili ramena.
- Kratki svijetli luk prati glavu pijuka tijekom aktivnog dijela zamaha. Prekid napada zaustavlja iscrtavanje.

Pregledi iz Unityja prikazuju [pogodak i mrlje](EnemyConcepts/MinerRig/MinerBlood.png), [uzorkovani zamah](EnemyConcepts/MinerRig/MinerSwing.png) i [prašinu](EnemyConcepts/MinerRig/MinerDust.png).

## Sljedeći zahvati po prioritetu

1. **Čitljiv napad.** Usporediti granice zona pogotka s oštricom u svim aktivnim kadrovima na ravnom i kosini. Testirati skok preko zamaha, izbjegavanje uboda i prekid bacanja prije ispuštanja.
2. **Odluka gdje pucati.** Kaciga štiti glavu dok ne pukne. Pogoci u nogu trebali bi prekinuti zalet pri gubitku stabilnosti. Igrač koji cilja ruku uklanja pijuk, ali izaziva zadnji nalet. Prvo testirati s pištoljem, zatim puškom.
3. **Prostor za protunapad.** Nakon teškog promašaja ostaviti dovoljno vremena za jedan precizan hitac ili udarac šakom. Mjeriti od zadnjeg aktivnog kadra do početka novog napada.
4. **Grupa.** Dok jedan Miner priprema juriš, drugi neka se zadrži izvan putanje. U uskom prolazu testirati najviše jednog napadača istovremeno prije podešavanja težine.

## Provjere u Sandboxu

- [ ] Igrač miruje, prilazi i mijenja stranu usred pripreme. Miner se ne okreće tijekom zaleta.
- [ ] Skok, kolut i potpuni promašaj na dugoj ravnoj podlozi. Nema beskonačnog trčanja.
- [ ] Kontakt ramenom nanosi štetu jednom, bez dodatnog pogotka nevidljivim pijukom.
- [ ] Zid, nizbrdica i kraj platforme. Nakon prekida provjeriti sudare s igračem.
- [ ] Gubitak ruke izvan dometa, prekid pripreme i smrt tijekom naleta.
- [ ] Dva Minera i igrač između njih. Provjeriti prolaz i mogućnost izbjegavanja.
