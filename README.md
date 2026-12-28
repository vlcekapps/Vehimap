# Vehimap

Vehimap je aplikace pro přehlednou evidenci vozidel. Pomáhá hlídat technickou kontrolu, zelenou kartu, servis, doklady, tankování, náklady, připomínky a další důležité věci kolem auta, autobusu, motorky nebo jiného vozidla.

Aplikace vzniká i s důrazem na přístupnost pro handicapované uživatele. Dá se ovládat klávesnicí a průběžně ji testujeme se čtečkami obrazovky, zejména s NVDA na Windows.

## Obsah

- [English version](README.en-US.md)
- [Pro koho je Vehimap](#pro-koho-je-vehimap)
- [Systémové požadavky](#systémové-požadavky)
- [Instalace](#instalace)
- [Rychlý start](#rychlý-start)
- [Jazyk a jednotky](#jazyk-a-jednotky)
- [Nejdůležitější funkce](#nejdůležitější-funkce)
- [Data a soukromí](#data-a-soukromí)
- [Licence](#licence)
- [Podpora a zpětná vazba](#podpora-a-zpětná-vazba)
- [Dokumentace pro vývojáře](#dokumentace-pro-vývojáře)

## Pro Koho Je Vehimap

Vehimap se hodí, pokud chcete mít na jednom místě:

- seznam vlastních vozidel,
- termíny technické kontroly a pojištění,
- servisní historii a plán údržby,
- doklady a přílohy,
- tankování, spotřebu a náklady,
- připomínky a audit chybějících nebo podezřelých údajů.

Data jsou uložená lokálně ve vašem počítači. Vehimap není cloudová služba a bez vašeho rozhodnutí nikam neposílá evidenci vozidel.

## Systémové Požadavky

Vydané desktopové balíčky jsou `self-contained`: obsahují potřebný .NET runtime. Běžný uživatel proto neinstaluje .NET SDK, .NET Runtime, Avalonia ani PowerShell.

### Windows

- Windows 10 22H2 x64 nebo Windows 11 x64
- běžný uživatelský účet; administrátorská práva nejsou pro výchozí per-user instalaci potřeba
- Windows je hlavní podporovaná a přístupnostně ověřovaná platforma

### macOS

- macOS 14 Sonoma nebo novější
- balíček `osx-arm64` pro Apple Silicon, například M1 až M4, nebo `osx-x64` pro Intel Mac
- žádná samostatná instalace .NET není potřeba

macOS balíčky zatím procházejí sestavením a strukturálním smoke testem, ale čekají na plné nativní ověření, Apple podpis a notarizaci. Do té doby je považujte za testovací balíčky; macOS může jejich první spuštění vyžadovat ručně povolit v nastavení Soukromí a zabezpečení.

### Linux

- 64bitový x86 systém (`linux-x64`), `glibc` 2.17 nebo novější
- grafická relace X11 nebo XWayland; nativní Wayland backend zatím není podporovanou cestou Vehimapu
- Ubuntu 25.x, Fedora 43 a Debian 13 jsou v Avalonia 12 Tier 1; starší podporované řady jsou Tier 2 a Arch Linux je Tier 3

Na Ubuntu nebo Debianu nainstalujte desktopové knihovny:

```bash
sudo apt update
sudo apt install libx11-6 libice6 libsm6 libfontconfig1 xdg-utils
```

Na Fedoře:

```bash
sudo dnf install libX11 libICE libSM fontconfig xdg-utils
```

Na Arch Linuxu:

```bash
sudo pacman -S --needed libx11 libice libsm fontconfig xdg-utils
```

Na čistě Wayland instalaci může být navíc potřeba XWayland: balíček `xwayland` na Ubuntu/Debianu, `xorg-x11-server-Xwayland` na Fedoře nebo `xorg-xwayland` na Archu. Minimální instalace distribuce musí také obsahovat běžné nativní závislosti .NET, zejména ICU, OpenSSL, `libstdc++`, zlib, Kerberos, certifikáty a časová data. Běžné plné desktopové instalace je zpravidla už obsahují.

Aktuální platformní úrovně a nativní knihovny vycházejí z [oficiální dokumentace Avalonia Supported Platforms](https://docs.avaloniaui.net/docs/supported-platforms). Požadavky minimálních linuxových instalací na ICU, OpenSSL a další základní knihovny udržuje [.NET Linux installation documentation](https://learn.microsoft.com/dotnet/core/install/linux).

### Android

- Android 12 (API 31) nebo novější
- telefon nebo tablet s ARM64; lokální vývojový APK obsahuje také x86-64 knihovny pro emulátor
- žádná samostatná instalace .NET ani Avalonie není potřeba

Android je nyní experimentální lokální nightly pro vývoj a testování. Nabízí zatím pouze čtení seznamu a detailu vozidel ve vlastní datové sadě aplikace; veřejný podepsaný Android balíček ještě nevydáváme.

## Instalace

### Windows

1. Otevřete stránku [Releases](https://github.com/vlcekapps/Vehimap/releases).
2. Stáhněte instalační soubor `win-x64-setup.exe`.
3. Spusťte instalátor a dokončete instalaci.
4. Vehimap otevřete ze Start menu nebo ze zástupce na ploše.

### macOS

1. Stáhněte ZIP pro `osx-arm64` nebo `osx-x64` podle procesoru.
2. Rozbalte `Vehimap.app` a přesuňte jej do složky Aplikace.
3. Pokud Gatekeeper testovací balíček zablokuje, povolte jeho spuštění v nastavení Soukromí a zabezpečení.

### Linux

1. Nainstalujte výše uvedené systémové knihovny a stáhněte archiv `linux-x64.tar.gz`.
2. Archiv rozbalte, otevřete jeho složku a spusťte soubor `Vehimap`.
3. Pokud archiv nezachoval spustitelný příznak, použijte `chmod +x Vehimap` a poté `./Vehimap`.

### Android

Android APK se v této fázi instaluje pouze lokálně přes vývojářské nástroje a USB ladění. Běžní uživatelé mají počkat na první veřejně podepsané mobilní vydání; podrobný postup pro vývojáře je v [dotnet/docs/DEVELOPMENT.md](dotnet/docs/DEVELOPMENT.md).

Pro běžné používání vybírejte stabilní vydání. Nightly verze jsou určené pro odvážnější testery a mohou obsahovat rozpracované změny.

Každou noc ve 02:17 UTC je naplánované sestavení nové verze nightly. Po úspěšném vydání ji nabídne kontrola aktualizací v aplikaci Vehimap Nightly.

## Rychlý Start

1. Po spuštění zvolte `Vozidlo` -> `Přidat vozidlo`.
2. Vyplňte název, kategorii, SPZ a další údaje, které chcete evidovat.
3. Doplněním příští technické kontroly a konce zelené karty získáte základní hlídání termínů.
4. V kartách vozidla postupně přidávejte historii, tankování, doklady, připomínky a údržbu.
5. V přehledech používejte dashboard, audit dat a chytrého poradce, které upozorní na důležité nebo chybějící informace.
6. Pravidelně používejte zálohu dat, zejména před většími změnami nebo aktualizacemi.

Na dashboardu se klávesa `F2` vztahuje k vozidlu na vybraném řádku seznamu termínů, nákladů nebo auditu. V levém seznamu vozidel upravíte pomocí `F2` přímo vozidlo vybrané vlevo. Po zavření editoru se vrátíte do původního seznamu.

Pokud při otevření související položky brání jejímu zobrazení filtr, Vehimap jej uvolní a oznámí to ve stavové zprávě. Když už položka neexistuje, neotevře místo ní jiný záznam.

Před odstraněním vozidla nebo záznamu si v potvrzení zkontrolujte také značku, model a SPZ. U celého vozidla se do přehledu zahrnují i uzavřené závady. Klávesou `Esc` odstranění zrušíte. Pokud se po úspěšném odstranění objeví upozornění na úklid příloh, některé soubory mohly zůstat na disku. Odstranění záznamu neopakujte.

Při úpravách zavřete přímo editor: `Ctrl+S` změny uloží, `Esc` je zahodí. Pokus zavřít okno pod editorem rozpracované změny nezruší.

V nabídce `Aplikace` -> `Zkontrolovat aktualizace` můžete kontrolu během čekání zrušit klávesou `Esc`. Jakmile se zobrazí výsledek, fokus přejde na `Kopírovat detaily`. Samotná kontrola nespustí instalaci. Klávesou `Esc` výsledek zavřete.

## Jazyk A Jednotky

Vehimap 2.0 nabízí češtinu a angličtinu. Jazyk vyberete v nastavení aplikace; po uložení aplikaci restartujte, aby se změna projevila všude. Volba `Podle systému` použije češtinu pro český systém, jinak angličtinu.

Nezávisle na jazyku si zvolíte kilometry nebo míle, litry nebo americké či britské galony, oddělovače čísel a měnu. Již nastavené jednotky, oddělovače a měna se při změně jazyka nemění. Vzdálenosti a objemy se pro zobrazení přepočítávají; změna měny pouze změní označení částek, nikoli jejich hodnotu podle kurzu. Názvy vozidel, poznámky a další vlastní texty se nepřekládají.

## Nejdůležitější Funkce

### Evidence Vozidel

Vehimap umí vést více vozidel najednou. U každého vozidla eviduje základní údaje, stav, poznámky, termíny, historii a související záznamy.

### Připomínky A Termíny

Aplikace hlídá důležité termíny, například technickou kontrolu, zelenou kartu, připomínky a servisní údržbu. Termíny lze zobrazit v přehledech a exportovat do kalendáře.

V desktopové nightly 2.0 na kartě **Připomínky** vyberte opakovanou připomínku. Na tlačítku **Posunout na** uvidíte příští datum. Stisknutí tlačítka nebo **Ctrl+Shift+N** posune termín o jedno období a změnu hned uloží. Pokud potřebujete jiné datum, zvolte **Upravit**.

### Doklady A Přílohy

K vozidlu můžete připojit doklady a soubory. Vehimap podporuje externí cesty i spravované přílohy uložené přímo v datové složce aplikace.

V desktopové verzi 2.0 vyberte místní soubor. Vymazáním externí cesty a uložením dokladu soubor jen odpojíte. Při odstranění dokladu se po potvrzení odstraní také jeho spravovaná kopie, pokud ji nepoužívá jiný doklad. Jedna nová spravovaná kopie může mít nejvýše 256 MiB.

**Spravovaná kopie** je součástí záloh a balíčku vozidla. Pokud upravujete jen údaje dokladu, nechte pole pro nový zdroj prázdné. Při výměně souboru zkontrolujte obě cesty v potvrzení. Klávesou `Esc` se vrátíte k rozpracovanému dokladu bez uložení.

**Externí cesta** ukládá jen odkaz. Vyberte existující soubor mimo složku spravovaných příloh. Při přechodu ze spravované kopie se po potvrzení a uložení původní kopie odstraní, pokud ji nepoužívá jiný doklad. Pokud Vehimap oznámí, že během ukládání ztratil přístup k novému souboru, ponechal původní kopii na disku. Před zálohováním zkontrolujte odkaz v dokladu.

Běžné dokumenty a obrázky, například PDF, JPG nebo PNG, lze otevřít přímo. Pro ostatní typy použijte **Otevřít složku**. Pokud starší doklad odkazuje na síťové umístění, zkopírujte soubor do počítače a v dokladu vyberte místní kopii.

### Servis A Údržba

K dispozici je plán údržby, servisní historie a servisní knížka. Užitečné je to pro běžný provoz, veterány i firemní nebo pracovní vozidla.

V desktopové nightly 2.0 otevřete **Vozidlo -> Balíček pro vozidlo**, pokud chcete najednou přidat servisní plány, doklady a připomínky. Pro samotné plány zvolte v Údržbě **Doporučené**. V seznamu mezerníkem zaškrtněte nebo odškrtněte položku. **Ctrl+S** uloží celý výběr. Pokud se některá položka opakuje, přejmenujte ji nebo ji odškrtněte a uložte výběr znovu. Pro přenos vozidla do jiného počítače použijte místo šablon export vozidla.

V desktopové nightly 2.0 můžete servis zapsat i zpětně. Do dokončení úkonu patří datum a stav tachometru **v den servisu**, i když jste od té doby tankovali. Tyto údaje nesmějí být nižší než při posledním provedení téhož úkonu. Chybný výchozí údaj opravte v plánu údržby. Pokud zápis selže, okno zůstane otevřené a cena i poznámka se zachovají.

Desktopová nightly 2.0 navíc nabízí **Vozidlo -> Zaznamenat neplánovanou opravu**, dostupné také tlačítkem v Historii. Zapište již provedenou opravu, datum a případně tachometr, cenu a poznámku. Záznam se objeví v historii, nákladech i servisní knížce, bez zakládání pravidelného servisního plánu. Dosud neopravené závady tato akce nesleduje.

Pro závady čekající na servis má desktopová nightly 2.0 samostatné **Vozidlo -> Závady a plánované opravy**, dostupné také z detailu vozidla. Zadejte závadu, datum zjištění a případně termín opravy. Audit upozorní zvolený počet dní před termínem (výchozí hodnota je 7) i po jeho uplynutí, bez systémových oznámení. Termín můžete přesunout, zaznamenat provedení opravy nebo důvod, proč opravit nelze. Dokončenou opravu lze propojit s již existující historií místo druhého zápisu stejné ceny. Pravidelná údržba zůstává oddělená.

Při volbě **Oprava provedena** můžete ze seznamu vybrat již zapsanou práci. Zkontrolujte datum, tachometr, cenu a v náhledu také poznámku. Nabízí se jen dosud nepropojené záznamy téhož vozidla od data zjištění závady. Skutečné datum a popis práce můžete později opravit v Historii. Datum nesmí předcházet zjištění závady.

### Tankování A Náklady

Vehimap eviduje tankování, místo tankování, detail paliva, cenu a tachometr. Umí dopočítat spotřebu, cenu za litr a upozornit na podezřelé záznamy.

### Audit Dat A Chytrý Poradce

Audit dat hledá chybějící nebo podezřelé údaje. Chytrý poradce z existujících dat sestaví doporučení, čemu se věnovat jako první.

### Zálohování A Obnova

V desktopové Nightly 2.0 otevřete při chybě načtení **Soubor -> Podrobnosti chyby načtení dat**. Zprávu včetně cesty můžete zkopírovat pomocí `Ctrl+A` a `Ctrl+C`. Klávesou `Esc` okno zavřete.

Pokud se za běhu odpojí disk s vozidly, Vehimap úpravy pozastaví. Připojte původní disk, zkontrolujte cestu a zvolte **Soubor -> Načíst data znovu** (`F5`). Kvůli dočasné nedostupnosti disku neobnovujte zálohu. Pokud se zobrazí pokyn k restartu po obnově, řiďte se jím.

Data lze exportovat do zálohy a později obnovit. Novější verze Vehimapu používají lokální databázi a starší data umí při přechodu bezpečně převést.

Pokud Nightly po obnově žádá o restart, **nespouštějte obnovu znovu**. Při nedostatku místa nejdřív uvolněte místo mimo datovou složku Vehimapu. Tu ponechte celou beze změn. Po restartu ověřte vozidla a přílohy dokladů. Text hlášení včetně cest lze zkopírovat pomocí Ctrl+A a Ctrl+C.

V desktopové nightly 2.0 při ukládání ponechte navrženou příponu souboru. Pokud se cílový soubor během exportu změní, vyberte jiný název. Při sdílení přehledu nákladů nebo servisní knížky se u příloh uvádí jen název souboru, ne cesta v počítači. Před odesláním přesto zkontrolujte názvy a vlastní poznámky.

V desktopové nightly 2.0 se při běžné obnově zobrazí další potvrzení, pokud v záloze chybí spravované přílohy. Výchozí volba **Zrušit** ponechá dosavadní data i soubory na místě. Pokud zvolíte **Obnovit neúplnou zálohu**, chybějící soubory se nedoplní z původních dat. Dotčené doklady najdete na kartě Audit a původní soubory v `data/import-backups/`.

Pro vlastní zálohy používejte vlastní názvy. Názvy `Vehimap_auto_` s datem a časem ve složce `auto-backups` jsou vyhrazené pro automatické zálohy. Při chybějících přílohách může počet souborů dočasně překročit nastavený limit.

Pokud Nightly ohlásí, že záloha vznikla, ale její čas a cestu se nepodařilo uložit, soubor najdete na cestě uvedené ve zprávě. Starší zálohy zůstávají na místě. V nastavení pak může být stále uvedena předchozí záloha.

Pokud se v desktopové nightly 2.0 při startu zobrazí nabídka **Soubor -> Nouzová obnova ze zálohy**, databázi nelze přečíst. Vyberte poslední úplnou zálohu `.vehimapbak` včetně spravovaných příloh. Před potvrzením zkontrolujte soubor zálohy a cílovou složku. Obnova nahradí celou datovou sadu, nesloučí změny. Původní soubory najdete po úspěšné obnově v `data/import-backups/`. Pokud obnova selže, ponechte celou datovou složku beze změn a restartujte Vehimap.

Nightly 2.0 při importu kontroluje bezpečnou velikost záloh a balíčků vozidel. Příliš velký či nebezpečný archiv odmítne s vysvětlením. Původní zálohu v takovém případě ponechte; přehled omezení najdete v [dokumentaci bezpečnosti importu](dotnet/docs/IMPORT-SAFETY.md).

Pokud se Vehimap během importu vozidla nečekaně ukončí, znovu ho spusťte a zkontrolujte seznam vozidel. Balíček importujte znovu jen tehdy, když přidané vozidlo chybí. Pokud se kontrola dat nezdaří, ponechte celou datovou složku beze změny.

### Přístupnost

Když je Vehimap Nightly na počítači skrytý na liště, spusťte ho znovu stejným zástupcem. Vrátíte se do běžící aplikace. Pokud máte otevřený editor nebo potvrzovací dialog, dostanete se přímo do něj.

Vehimap je navržený jako keyboard-first aplikace. Důležité obrazovky mají klávesové ovládání, popsané prvky pro čtečky obrazovky a samostatné dialogy pro editaci záznamů.

Pro Vehimap 2.0 vzniká také ACR-ready evidenční draft pro budoucí zákaznické posouzení přístupnosti. Nejde zatím o formální prohlášení o shodě; to bude možné až po dokončení ručních testů s asistivními technologiemi.

## Data A Soukromí

Vehimap ukládá data lokálně do datové složky vybraného instalačního kanálu. Aplikace nepoužívá cloudovou synchronizaci a evidence vozidel zůstává na vašem zařízení.

Při přechodu ze starší verze se původní data automaticky zálohují a převedou do nové datové sady. Původní soubory se po ověřené migraci odloží do migrační zálohy, aby běžná práce pokračovala už nad novým formátem.

## Licence

Vehimap je svobodný software pod licencí `GPL-3.0-or-later`.

Copyright: Pavel Vlček

Součástí vydání jsou také informace o použitých knihovnách v souboru `THIRD-PARTY-NOTICES.md`.

## Podpora A Zpětná Vazba

Chyby, návrhy a připomínky můžete hlásit přes [GitHub Issues](https://github.com/vlcekapps/Vehimap/issues).

Pokud chcete autorovi poděkovat, v aplikaci je položka `Poděkovat autorovi`, která otevře stránku s dobrovolnou podporou.

## Dokumentace Pro Vývojáře

Tento soubor je určený běžným uživatelům. Technické informace pro vývoj, build, testy, migraci dat, přístupnost a lokalizaci jsou v samostatné dokumentaci:

- [Vývojářské README](dotnet/README.md)
- [Požadavky na vývojové prostředí](dotnet/docs/DEVELOPMENT.md)
- [Jak přispívat](CONTRIBUTING.md)
- [Migrační plán](dotnet/docs/MIGRATION.md)
- [Přístupnost](dotnet/docs/ACCESSIBILITY.md)
- [Lokalizace](dotnet/docs/I18N.md)
- [Release proces](RELEASE.md)
