Otok | Noge | Player.prefab
PNG sadrži 7 zasebnih spriteova. Legs.png je njihov zajednički prikaz. Pivots.csv vrijedi za zasebne PNG datoteke bez automatskog rezanja rubova. Unity Custom Pivot koristi normalizirane koordinate od donjeg lijevog kuta. Za provjeru poza korišteno je 1000 px po jedinici u lokalnom prostoru kostiju, uz skalu spritea 1. Uzmi u obzir postojeće rotacije i skale prije zamjene.
Near = lijeva. ThighNear na thigh_l, ShinNear na calf_l, BootNear na foot_01_l. Duljine do koljena i gležnja 349 i 375 px.
Far = desna. ThighFar na thigh_r, ShinFar na calf_r, BootFar na foot_01_r. Duljine 353 i 361 px.
Pelvis je centriran na hip. Zadržati samo jedan vidljiv remen. Redoslijed odostraga: BootFar, ThighFar, ShinFar, BootNear, ThighNear, ShinNear, Pelvis. Obje cipele gledaju udesno. Ne zrcaliti samo jednu. Zadržati foot_02_l/r i IK_Effector_ToeL/R za IK stopala.
Izvor: korisnikova desna cipela uz produženi gležanj, AI crtež hlača prema referenci. Provjerene tri statične poze izvan Unityja. Nisu promijenjeni prefab, IK ni animacije.
