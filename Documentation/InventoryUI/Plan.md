# Otok · Inventory UI
## Plan izrade
1. Drveni stol ispod svih elemenata. Prostor za aktovku računa se prema najvećoj razini.
2. Fiksni vrh, ponavljajuća sredina i pomično dno. Ista širina, 8 stupaca i 6, 7, 8 ili 10 redova. Kopče i ručka ostaju u prirodnoj veličini.
3. Zasebna polja, okvir višepoljnog predmeta, valjano i blokirano premještanje, oznaka opremljenog predmeta. Ikone predmeta dolaze iz igre.
4. Map, Items, Key Items, Files, Options. Odvojene ikone, fokus, odabir, pritisak i onemogućeno stanje. Prozor akcija otvara se prema slobodnoj strani unutar aktovke.
5. Bilježnica s pomičnom spajalicom, kategorijom, ilustracijom, opisom i brojčanim podacima. Iznad nje srce, traka zdravlja i EKG u zasebnim slojevima.
6. Donja traka s promjenjivim uputama za tipkovnicu, miš i kontroler. Sav tekst u igri je na engleskom. Koristiti Noto Serif Bold za naslove i Regular za opise.
7. IngameUIManager i MainMenuManager imaju izravnu referencu na Assets/Settings/UI/InventoryTheme.asset. InventoryMenuUI i StationMenuUI preuzimaju temu od IngameUIManagera. InventoryMenuUI.Presentation.cs slaže dijelove kofera, bilježnicu i upute. EKG i srce koriste Time.unscaledDeltaTime.

## Pregledi iz Unityja
Items.png, Starter.png, Map.png, KeyItems.png, Files.png i Options.png prikazuju stvarne kartice iz izdvojene scene s testnim predmetima. Player prefab trenutačno koristi useMaximumCaseSizeForLayoutTesting. Starter prikazuje stanje s isključenom postavkom na privremenoj kopiji. Map i Files imaju samo prazan prikaz.

## Slaganje u Unityju
Korijen je Assets/Graphics/Sprites/UI/Inventory. Za kofer koristiti gornje sidro i širinu 704 px. Top je visok 80 px. Row ponoviti jednom po redu (80 px), zatim dodati Bottom visine 120 px. Mrežu postaviti 32 px od lijevog i 80 px od gornjeg ruba. Korak je 80 px bez razmaka. Ukupne visine su 680, 760, 840 i 1000 px. Izračunati zajedničko mjerilo prema najvećoj visini i dostupnom prostoru između traka.

Za okvire odabira, gumbe i Actions koristiti Image.Type.Sliced. Health/Fill koristi Image.Type.Filled, Horizontal, Left. Health/Pulse je zasebna slika. Tekst i oznake kontrola dodaju se zasebno. Preview.png i Stages.png prikazuju sastavljene PNG elemente izvan Play Modea.
