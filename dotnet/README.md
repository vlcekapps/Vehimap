# Vehimap Developer README

## Připomínky a navigace před betou

Příkazy na kartě i v samostatném okně používají stejná pravidla dostupnosti. Profil `Test-DotnetWindowsUi.ps1 -Profile Cards` ověřuje šest přímých vstupů do editorů a bezpečné zrušení mazání vozidla v obou zobrazeních. Posun opakované připomínky používá pro popisek i zápis stejný výpočet. Pokud se uložené datum mezitím změnilo oproti zobrazenému řádku, nelze ho z tohoto řádku posunout znovu.

Po úspěšném zápisu vrací `EditCommitResult` případné varování zvlášť. Chyba obnovení přehledu není důvodem k opakování zápisu. V takové situaci se po přidání vozidla nenabízí další zápis z balíčku.

Připomínka vyžaduje celé datum. Zápis měsíce a roku není první den měsíce. Starší neúplné připomínky lze v seznamu dohledat a opravit, úložiště se automaticky nemění. Kontrola nemění podporu měsíční přesnosti u dokladů ani starších termínů vozidla. Nula v poli „Upozornit dní předem“ znamená den termínu.

Na pracovních kartách i v jejich oknech jde Shift+Tab o jeden ovládací prvek zpět. Živé testy vždy vyžadují izolovanou aplikaci, viz [vývojové prostředí](docs/DEVELOPMENT.md). Před jejich spuštěním ukončete vlastní Vehimap.

## Balíček pro vozidlo a doporučené šablony

Nabídka po založení vozidla, menu Vozidlo, detail a doporučení v Údržbě sdílejí dialog. Kontrolují se jen zaškrtnuté položky. Celý výběr projde kontrolou před prvním zásahem do dat. Při kolizi nebo selhání zápisu se nic nepřidá. Po úspěšném zápisu se chyba následného obnovení přehledu hlásí jako varování, ne jako výzva k novému zápisu.

Kontrola úložiště zahrnuje testy `Starter_bundle_`. S běžícím Appiem spusťte `pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Bundle`. Oba scénáře vyžadují izolovanou kopii aplikace, volnou klávesnici a schránku. [Ruční ověření](docs/ACCESSIBILITY.md#vehicle-bundle-and-recommended-templates).

## Dokončení údržby před betou

Dokončení z Údržby i Dashboardu používá společný životní cyklus dialogových editorů. Plán a volitelný záznam historie se ukládají jedním zápisem. Selhání zápisu ponechá formulář otevřený, chyba při následné aktualizaci přehledů už nevyvolá nový zápis. Při opravě výchozích údajů použijte editor plánu.

Testy `Maintenance_completion_` jsou součástí kontroly SQLite. S běžícím Appiem spusťte `pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Maintenance`. Oba scénáře vyžadují izolovanou kopii aplikace, volnou klávesnici a schránku. [Ruční ověření přístupnosti](docs/ACCESSIBILITY.md#maintenance-completion).

## Přílohy dokladů před betou

Režim přílohy určuje hodnota výčtu, ne překlad popisku. Náhrada spravované kopie vyžaduje potvrzení v editoru dokladu a následnou kontrolu zdroje. Původní soubor lze uvolnit až po úspěšném zápisu, pokud už není odkazovaný. Nový externí odkaz nesmí směřovat do stromu `attachments`, který při obnově nahrazuje záloha. Úprava ostatních údajů nemění starší odkazy.

Pro živé ověření na izolované kopii lokální Windows nightly použijte s běžícím Appiem `pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Documents`. Test zahrnuje neplatnou cestu, uložení, návrat přes Esc, potvrzení po Ctrl+S i kontrolu skutečného obsahu obou souborů.

## Spuštění a běh na pozadí před betou

Kontrola aktualizací je od začátku modální. Přerušení dotazu na server a zrušení stahování jsou různé stavy: po prvním lze hned kontrolu opakovat, při druhém se čeká na dokončení úklidu. Test `Dialogs` očekává po dokončení kontroly fokus na kopírování podrobností, nikoli na instalaci. [Postup pro čtečky a ověření rozepsaného formuláře](docs/ACCESSIBILITY.md#update-checks-and-unsaved-forms).

Desktop při prvním pokusu určí datovou složku pro celou relaci. Po načtení SQLite už opakované načtení neprochází migrací ani inicializací nové databáze. Nedostupná data zastaví úpravy a automatické obnovování přehledů; další pokus vyvolá uživatel. Pro kontrolu použijte `Test-DotnetStorageNightlyGate.ps1` a profil `Recovery` v `Test-DotnetWindowsUi.ps1`. Podrobnosti: [obnova a opětovné načtení](docs/RESTORE-RECOVERY.md#reload-without-initialization).

Automatické spuštění je samostatné pro každý kanál. Zástupce ve Windows, položka XDG v Linuxu a LaunchAgent v macOS patří konkrétnímu spouštěcímu příkazu. Původní společný název se ověřuje podle cíle včetně argumentů. Změna nesouvisejícího nastavení není požadavkem na změnu systému. Při chybě zápisu nastavení se aplikace pokusí obnovit původní stav automatického spuštění.

První kontrola termínů používá již načtená data. Časovač, probuzení systému a uložení změn nesmějí spustit souběžné kontroly. Oznámení se eviduje podle místního dne a posledního obsahu teprve po předání systému nebo zobrazení náhradního okna. Nejde o potvrzení přečtení uživatelem.

Regresní scénáře a ruční zkoušky před betou: [audit desktopu](docs/PRE-BETA-AUDIT.md#desktop-startup-and-background-work).

## Exporty před betou

Dialogy pro soubory patří aktivnímu oknu. Při ukládání se kontroluje skutečná přípona, nikoli jen filtr dialogu. HTML, TSV, ICS, zálohy a balíčky vozidel používají dočasný soubor vedle cíle. Zápis do existujícího souboru jen pro čtení nebo přes odkaz je odmítnut. Kontrola změny velikosti a času zápisu omezuje kolize při souběžném exportu, nenahrazuje ale zámek souboru.

Regrese `ExportFileSafetyTests` jsou součástí `Test-DotnetStorageNightlyGate.ps1`. Testy servisní knížky ověřují pohyb mezi sekcemi ve skutečném okně Avalonie bez obrazovky. Co před betou ještě ověřit na Windows, popisuje [audit před betou](docs/PRE-BETA-AUDIT.md).

## Navigace a úpravy před betou

Při otevření závady z auditu se při zobrazení okna znovu ověřuje vozidlo a ID závady. Záznam provedené práce se propojuje podle ID, ne podle přeloženého popisku. Uložený plánovaný termín se nepřepisuje skutečným datem. Popis opravy vychází z historie a při opravě historie se obě strany vazby uloží společně.

Profil `pwsh -NoProfile -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile PendingRepairs` používá izolovanou aplikaci a testuje cesty z menu i detailu vozidla. Na rozdíl od profilu `Repairs` jde o závady čekající na opravu, ne o přímé zapsání neplánované opravy do historie.

Potvrzení odstranění identifikuje vozidlo názvem, značkou, modelem a SPZ. Počet závad zahrnuje i uzavřené. Před zápisem se znovu kontroluje vlastník záznamu, náhledy šablon zachovávají ID vozidla a dokončení údržby ověřuje i původní plán.

Zápisy nastavení a evidence nesmějí současně ukládat tutéž datovou sadu. Při chybě nastavení se vracejí jen jeho hodnoty. Úklid spravovaných příloh následuje až po zápisu; SQLite při něm porovnává uložené odkazy pod zámkem. Při konfliktu se soubory neodstraňují. Regrese pokrývá také `Test-DotnetStorageNightlyGate.ps1`.

Přechod na konkrétní položku ověřuje druh evidence, ID vozidla a ID záznamu. Vyhledávání se vyčistí jen tehdy, když skrývá cíl. Přímý přechod sám o sobě neukládá změnu filtrů vozidel. Běžné obnovení seznamu bez konkrétního cíle může dál vybrat první dostupný řádek.

Na dashboardu rozhoduje naposledy použitý seznam, ne pořadí vybraných položek v ostatních seznamech. Regresní test `DashboardNavigationTests.cs` ověřuje skutečné klávesové události v Avalonia Headless. Ruční kontrola se čtečkou je v [checklistu přístupnosti](docs/ACCESSIBILITY.md).

## Zálohy před betou

Při běžné obnově odlišujeme chybu před nahrazením dat, nedokončený návrat k původním datům a úspěšný zápis, po kterém zbývá úklid nebo nové načtení. V nejednoznačném stavu se staré přehledy skryjí a zápis zůstane zablokovaný do úspěšného načtení. Obnovu neopakujte jen kvůli hlášení o úklidu. [Postup ověření obnovy a volného místa](docs/RESTORE-RECOVERY.md#volume-capacity) zahrnuje i návrat k původním přílohám bez další kopie.

Obnova z nabídky Soubor i z akcí na liště kontroluje přílohy téže načtené zálohy a před výměnou porovná původně načtená data se současnou databází. U neúplné zálohy je třeba další výslovný souhlas. Nouzová obnova takovou zálohu nepřijme. Po úspěšném zápisu případné selhání diagnostiky není důvod k opakování obnovy.

Automatická záloha používá čas s přesností na zlomky sekundy. Do limitu vstupují jen soubory s přesným starým nebo novým automatickým názvem. Při neúplné záloze se promazání odloží. Podrobnosti, omezení a scénáře ověření jsou v [pravidlech obnovy](docs/RESTORE-RECOVERY.md).

## Termíny a upozornění před betou

U aktivního plánu bez vypočitatelného data se nájezd kontroluje podle posledního servisu, intervalu a nejvyššího použitelného stavu tachometru z historie nebo tankování. Blížící se servis se zobrazí od nastavené vzdálenosti včetně. Dosažený limit znamená servis nyní, překročený limit patří také do filtru „Jen po termínu“. Chybějící údaj není překročený limit.

Plány s datem se vyhodnocují na časové ose, plány pouze s nájezdem v auditu. Export ICS obsahuje jen skutečné budoucí nebo dnešní termíny. Upozornění vychází z údajů zadaných do aplikace, ne z živého odečtu tachometru. Ověření a omezení jsou v [auditu před betou](docs/PRE-BETA-AUDIT.md).

## Řazení, náklady a dokončení údržby

Řazení v evidencích používá původní hodnoty, nikoli texty s jednotkami. Plány údržby s intervalem podle vzdálenosti se řadí odděleně od čistě časových. U dokladů rozhoduje konec platnosti, případně začátek. Při neúplných údajích zůstávají dostupné součty evidovaných nákladů a naměřená vzdálenost, ne zavádějící cena za jednotku vzdálenosti celé flotily.

Živý test `dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Maintenance` používá izolovanou kopii Windows nightly a Appium. Kontroluje samostatné okno údržby, přístupné názvy s jednotkami, průchod formulářem se zápisem do historie i bez něj a návrat po Escape. Podrobnosti viz [audit před betou](docs/PRE-BETA-AUDIT.md).

## Doklady a potvrzení odstranění před betou

Čtení cest k přílohám sdílí `RecordAttachmentPolicy`. Neplatný odkaz nesmí přerušit sestavení auditu ani vyhledávání. Při zápisu a importu zůstává povinná přísná kontrola spravovaných cest. Pravidla pro místní soubory a limity popisuje [IMPORT-SAFETY.md](docs/IMPORT-SAFETY.md).

Mazání záznamů vyžaduje souhlas pro stejnou datovou sadu, vozidlo a vybranou položku. Testy `EntryDelete` zahrnují i samostatné okno Doklady. Profil `Test-DotnetWindowsUi.ps1 -Profile Repairs` ověřuje mimo jiné zrušení odstranění v historii na kartě a v samostatném okně.

## Ověření aktualizací před betou

Kontrola z hlavního okna a z lišty sdílí jeden běžící požadavek. Manifest má limit 64 KiB a kontrola čeká nejvýše 25 sekund i na tělo odpovědi. U vydání z GitHubu se před otevřením odkazu kontroluje úložiště, tag a u balíčku také název podle verze, kanálu a platformy. Při změně názvů v balení upravte společně generátor, kontrolu a testy nad soubory v `update/`. Dříve vydaní klienti musí mít dál dostupný podporovaný název.

Automatická instalace ve Windows ověřuje velikost (nejvýše 512 MiB) a SHA-256. Po zrušení se instalátor nespustí ani v případě, že stahování mezitím skončilo. Starší archivní cesta používá omezené rozbalování podle [IMPORT-SAFETY.md](docs/IMPORT-SAFETY.md). Do rozpracovaných dat se kvůli aktualizaci nezasahuje.

Živý profil `pwsh -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Dialogs` otevře Nastavení, O programu a kontrolu aktualizací na izolované kopii aplikace. Publikovaná aplikace přitom může kontaktovat server. Test ověří fokus a návrat přes Esc, nestahuje balíček ani nespouští instalaci. Postup pro skutečné čtečky je v [ručním protokolu](docs/accessibility/manual-test-protocol.md#desktop-contrast-and-scaling).

## Kontrast a malé pracovní plochy

Hlavní okno při nedostatku místa umožní svislý posun. Na úzké ploše jsou vozidla nad kartami; široký obsah evidence lze posunout i vodorovně. Při změně rozložení se ovládací prvky nevytvářejí znovu. Klávesou F10 lze přejít z karty do menu a druhým stiskem se vrátit. V okně akcí na liště se posouvají zprávy i akce, nikoli tlačítko Zavřít.

Sedm editorů, Nastavení a dokončení údržby používají `DialogLayout`. Pod šířkou 620 logických bodů se skupiny polí řadí do jednoho sloupce. Tlačítka Uložit a Zrušit jsou mimo posuvnou část. Pro delší stavové hlášení se přidá zastávka klávesy Tab, na které funguje Page Down. V Nastavení je Zálohovat ihned u voleb zálohování; `Ctrl+B` i `Ctrl+S` při chybě vrátí fokus na první neplatnou volbu. Automatické zaměření seznamu po startu má přednost jen do chvíle, než získá fokus některý prvek okna.

Testy v `DesktopFormLayoutTests.cs` kontrolují změny velikosti až na 340 × 200 bodů, zachování hodnot a fokusu, čtení delších zpráv a validaci. Tyto rozměry simulují malou pracovní plochu, nikoli systémové zvětšení textu.

Barvy vlastních ploch, obrysů, chyb a průhlednost pomocného textu patří do `App.DesktopColors.cs`. Ve vysokém kontrastu aplikace používá vlastní černobílou variantu těchto prvků, nikoli kopii celé uživatelské palety Windows. Testy `DesktopContrastAndLayoutTests.cs` simulují zmenšenou plochu a změny barev bez přepínání nastavení počítače. Před betou ještě proveďte [ruční ověření měřítka a kontrastu](docs/accessibility/manual-test-protocol.md#desktop-contrast-and-scaling).

Na lokální nightly se zavřeným Vehimapem a spuštěným Appiem lze zvlášť ověřit start, klávesu F10, vynechání menu v pořadí Tab, dostupnost karet a okno akcí na liště: `pwsh -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Shell`. Hlavní nabídka zůstává mimo posouvaný obsah, aby šla použít i po automatickém přesunu na seznam vozidel.

Profil `pwsh -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Settings` používá izolované kopie aplikace a systémovou schránku. Kontroluje navigaci od jazyka k dalším polím, návrat na chybné pole po potvrzení tlačítkem i zkratkou, přenos volby do Dashboardu a vytvoření zálohy.

## Bezpečné potvrzování a návrat do editoru

V potvrzení obnovy, odstranění vozidla a zahození změn je první volbou **Zrušit** nebo **Pokračovat v úpravách**. Tab přejde na text jen pro čtení, další Tab na potvrzení. Escape dialog zruší. Zdroj i cíl obnovy jsou součástí textu, nikoli jen nápovědy. Při chybě zápisu se editor nemá zavřít ani ztratit rozpracované hodnoty.

Testy `ConfirmationDialogTests.cs` a `EditorSaveLifecycleTests.cs` ověřují dialogy přes Avalonia Headless. Pro živé ověření Windows spusťte s Appiem a zavřeným Vehimapem `pwsh -File dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Recovery` a poté profil `VehicleWrite`. Používejte pouze testovací kopie; profil zápisu používá schránku. Ruční poslech je popsán v [protokolu přístupnosti](docs/accessibility/manual-test-protocol.md#destructive-actions-and-failed-writes).

## Nedostatek místa při obnově

Pokud se obnova nedokončí, ukončete Vehimap, uvolněte místo **na stejném disku mimo datovou složku Vehimapu** a aplikaci znovu spusťte. Ponechte celou datovou složku včetně příloh, souborů SQLite, `.restore-journal.json`, `import-backups` a pracovních složek. Při návratu k původnímu stavu potřebuje aplikace místo i na další kopii původních příloh. Před opakováním obnovy zkontrolujte vozidla a otevřete některou známou přílohu. Pokud se data stále nenačtou, nemažte záznam obnovy ani databázi.

Při **nouzové obnově** nečitelné databáze se originály přesouvají, nekopírují. Pokud v archivu chybí příloha a původní stav je stále ověřitelný, lze vybrat jinou, úplnou zálohu. Pokud se původní databáze změnila, je zamčená nebo obnova čeká na dokončení, nabídka nouzové obnovy se skryje. Ponechte soubory na místě a restartujte Vehimap. Při návratu k poškozenému originálu se může znovu zobrazit původní chyba načtení.

Ruční ověření **Vehimap Windows restore capacity** v GitHub Actions používá vlastní malý svazek NTFS na jednorázovém runneru. Kontroluje běžnou i nouzovou obnovu, zachování původních souborů a nový pokus po uvolnění místa. Nevydává aplikaci. Podrobnosti: [obnova a opakování po chybě](docs/RESTORE-RECOVERY.md#volume-capacity).

## Termíny a test větší flotily

Pro přehledy termínů, upozornění a rychlé akce používejte `ITimelineService.BuildFleetDeadlines`. Úplná časová osa `BuildVehicleTimeline` obsahuje i tankování a historii, kde pole `Status` může obsahovat cenu, nikoli upozornění. Výpočet termínů čte tachometry i z těchto záznamů, ale nezahrnuje je mezi termíny.

Z kořene repozitáře spusťte `pwsh -NoProfile -File dotnet/build/Test-DotnetLargeFleet.ps1 -Vehicles 500` (5 až 2 000 vozidel). Test v dočasné složce vytvoří syntetickou databázi, ověří úpravy, export, import, obnovu a výběr vozidel v modelu hlavního okna. Uživatelská data ani instalátor nepotřebuje. Výsledky ukládá do `dotnet/artifacts/fleet/`. Časy a paměť jsou orientační, test selže při chybě dat nebo operace, ne kvůli rychlosti počítače. Malý scénář je i v běžné sadě a v kontrole úložiště.

## Konflikt při ukládání

Pokud se obsah databáze změnil od načtení, Vehimap změny nesloučí ani nepřepíše. Uživatel si může z otevřeného editoru opsat nebo zkopírovat rozpracované údaje. Před zavřením editoru ověřte, že je ve správné datové složce původní `vehimap.db`. Potom použijte **Soubor → Načíst data znovu** (`F5`) a úpravu zopakujte nad aktuálními daty. Chybějící databázi nejdřív dohledávejte, nezkoušejte zakládat novou.

Pro změny existujících dat vycházejte z výsledku `LoadAsync` nebo jeho `Copy()`. Kopie pro návrat po chybě zachovává výchozí stav. Nově sestavená sada bez něj nemá přepsat neprázdnou databázi. Výslovně potvrzená obnova zálohy je samostatná operace. Podrobnosti a omezení uvádí [předbeta audit](docs/PRE-BETA-AUDIT.md).

## Spolehlivost editorů před betou

Sedm dialogových editorů má regresní test s pozastaveným zápisem. Při chybě nebo přerušení zápisu připomínky test kontroluje také opakování, návrat fokusu a úspěšný druhý pokus. Testy používají Avalonia Headless bez Appia, nikoli uživatelskou databázi. Viz [postup spuštění](docs/DEVELOPMENT.md#headless-editor-tests) a [předbeta audit](docs/PRE-BETA-AUDIT.md).

Při výměně spravované přílohy musí vzniknout samostatná kopie. Původní soubor lze uklidit až po potvrzení databázového zápisu a ověření ostatních odkazů. Neodstraňovat rekurzivně složku vozidla. Testy těchto pravidel spouští i `Test-DotnetStorageNightlyGate.ps1`.

## Nouzová obnova před betou

Po neúspěšném startu nad nečitelnou nebo nekompatibilní databází se může v nabídce Soubor objevit **Nouzová obnova ze zálohy**. Nezpřístupní běžné editory nad prázdnými daty. Potvrzení ukazuje zdroj a cílovou složku, výchozí fokus je na Zrušit. Aplikace ověří úplnost spravovaných příloh a obsah nové databáze, znovu zkontroluje původní soubory a přesune je do `data/import-backups/<id>/`. Nejde o opravu poškozených řádků ani automatické přepsání databáze. [Postup a omezení](docs/RESTORE-RECOVERY.md).

## Mezní hodnoty v přehledech

`AnalysisMath` vrací pro nevyčíslitelný součet, podíl či převod `null`. Nezaměňovat za nulu a při dalším sčítání nevynechávat nedostupné mezisoučty. Přehledy i exporty použijí lokalizovaný text. Součet vzdáleností je `long`, jednotlivé tachometry zůstávají beze změny. Viz [předbeta audit](docs/PRE-BETA-AUDIT.md) a `AnalysisBoundaryTests`. Výpočty nemění uložené částky ani jednotky.

## Bezpečnost Importu Před Betou

Zálohy SQLite i balíčky vozidel používají kontrolovaný ZIP import s limity velikosti/počtu souborů a striktními cestami; staré textové zálohy mají vlastní limit. Export ověří stejnou politiku před přepsáním cílového archivu. Čísla, kompatibilita ZIP64 a zbývající rizika jsou v [IMPORT-SAFETY.md](docs/IMPORT-SAFETY.md).

`IVehiclePackageService.ImportVehicleAsync` potvrzuje SQLite transakci pod zámkem úložiště. Shell až potom převezme výsledek; druhý zápis se nesmí přidávat. Běžné zrušení uklidí nové soubory. Při ukončení procesu během kopírování spravovaných příloh umožní `.package-import.json` při dalším načtení oddělit nedokončené kopie od potvrzeného importu. Výsledek `RecoveryPending` znamená, že se vozidlo uložilo, ale úklid vyžaduje nové načtení dat. Testy ukončení procesu nenahrazují ověření při výpadku napájení nebo zaplnění disku.

## Závady A Plánované Opravy

Desktopová nightly 2.0 má vlastní modalní přehled `Vozidlo -> Závady a plánované opravy` a vstup z detailu. Editory nejsou inline. Bez termínu závada čeká na naplánování; blížící se a uplynulé termíny se promítají do auditu/dashboardu, nikoli do systémových notifikací. Akce jsou dostupné i před termínem. `Nelze opravit` vyžaduje důvod a zůstává jako nevyřešená závada v auditu, ale bez starého upozornění na termín. Uzavřené záznamy jsou v této první verzi pouze pro čtení.

`VehicleRepairService` odděluje jednorázovou závadu od `MaintenancePlan`. Přesuny zachovávají původní/nové datum, čas a důvod. Dokončení a jeden nový `VehicleHistoryEntry` se ukládají stejnou SQLite transakcí; alternativně lze propojit existující záznam stejného vozidla. Propojenou historii nelze smazat, její údaje lze nadále upravovat. Odhad ceny se neeviduje; do nákladů vstupuje pouze cena v historii. Stejnou cenu znovu nezadávejte do dokladu/faktury.

První zápis do starší SQLite vytvoří konzistentní kopii v `schema-backups/before-repairs-<id>.db` a transakčně přidá tabulku `vehicle_repairs` a marker `2.0-repairs`. Čtení starého schématu nic nemění. Nové schéma není určeno pro downgrade do starší aplikace. Backup zůstává SQLite; export balíčku vozidla používá verzi 2 a import stále přijímá verzi 1. Při kolizi ID se přemapují i vazby oprav na historii. Mobilní UI pro tuto novou evidenci zatím nevzniká, sdílená storage ji zachovává.

Regrese: `VehicleRepairTests`, `RepairWorkspaceTests`, `SqliteRepairTests`; živé dialogy z menu/detailu: `pwsh ./dotnet/build/Test-DotnetWindowsUi.ps1 -Profile PendingRepairs`. `Ctrl+S` ukládá, `Esc` ruší, `Shift+Tab` cyklí na Zrušit jen z prvního pole daného režimu. Překlady, data, chybné datum, dvojité dokončení, chyba zápisu a vazby v balíčcích jsou pod testy.

Ověření 9. 9. 2026: celé řešení prošlo (822 unit, 79 compatibility, 33 UI configuration; 71 opt-in UI testů mimo tento běh). Samostatně prošel živý profil PendingRepairs 2/2 bez přeskočení, storage gate 67 + 3 testy, license gate a win-x64 nightly readiness. Lokální build je `2.0.0-nightly.local.20260909211256`. Podrobnosti a hranice ověření: [evidence dialogů oprav](docs/accessibility-evidence/2026-09-09-pending-repairs.md). Ruční NVDA/Narrator a spuštění instalátoru nejsou tímto záznamem potvrzené.

## Neplánované Opravy

Desktopová nightly má vstup `Vozidlo -> Zaznamenat neplánovanou opravu` a tlačítko `Neplánovaná oprava` v Historii (na kartě i v samostatném okně). Zapisuje již provedený úkon, nikoli závadu čekající na opravu. Dialog využívá stejnou validaci, jednotky, číselné formátování a lifecycle jako Historie; první fokus je na datu, `Shift+Tab` odtud vede na Zrušit, `Esc` ruší a `Ctrl+S` ukládá. Po zavření se fokus vrací na tlačítko Neplánovaná oprava, i když historie zatím nemá žádné položky. Uložený záznam zůstává vybraný v Historii. Návratový focus editorů se po zavření doručuje přes workspace mechanismus také do karet hlavního okna.

Vzniká pouze jeden `VehicleHistoryEntry`, který již používají náklady a servisní knížka. Existující servisní plány ani jejich datum provedení se nemění. Pozdější úprava/odstranění probíhá v Historii; nevzniká zvláštní trvalá kategorie oprav ani nový datový formát. Případnou fakturu lze vést v Dokladech, ale stejnou cenu nezadávejte podruhé: nynější náklady sčítají ceny historie i dokladů. Nový dialog neukládá překlad jako uživatelský popis.

Při zadávání opravy se podle režimu mění i viditelné popisky, názvy polí a akcí pro čtečku, nápověda, upozornění na rozpracované změny a validační i chybové zprávy. Běžné přidávání a úprava v Historii mají vlastní názvy.

Testy: `UnplannedRepairEditingTests.cs` ověřuje skutečné popisky dialogu a názvy pro čtečky v češtině i angličtině, km/mi, cenu, SQLite restart, bezezměnné plány, validaci, zrušení a opakování po chybě zápisu. Živá Appium regrese `Unplanned_repair_dialog_saves_once_and_restores_focus_when_appium_is_available` kontroluje názvy polí i obou tlačítek při vstupu přes menu, kartu a samostatné okno Historie.

Samostatně ji lze spustit přes `pwsh ./dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Repairs` z kořene repozitáře. Brána vyžaduje všechny tři živé scénáře bez přeskočení a po testu kontroluje, že nezůstal běžet Vehimap.

## Přesné Termíny Vozidla

Editor podporuje den, měsíc a rok u poslední/příští TK i platnosti zelené karty od/do. České zadávání přijímá `3.7.2027` i `03.07.2027`, anglické `7/3/2027`, v obou jazycích lze zadat `2027-07-03`. Neexistující dny včetně nepřestupného 29. února se neuloží a fokus zůstane na chybném poli. Zadané přesné termíny používají stejný den v přehledech, oznámeních a ICS exportu.

Staré hodnoty `07/2027` zůstávají s měsíční přesností; aplikace si den nevymýšlí. Audit doporučí doplnění pouze u vyplněných hodnot v tomto starém formátu, ne u prázdných polí nebo úplných dat. Do doplnění dne zůstává původní výpočet konce měsíce, který může upozornit pozdě. EN UI používá `Vehicle insurance`; názvy datových polí a uživatelské texty se nemění. Kontrakt a testy jsou v [I18N.md](docs/I18N.md#vehicle-inspection-and-insurance-dates).

Tento dokument je určený pro vývojáře, testování, release přípravu a technické plánování. Uživatelský úvod k aplikaci je v kořenovém [README.md](../README.md).

Požadované nástroje, instalační příkazy pro Windows/macOS/Linux, volitelné Appium a release nástroje i Android prerequisites jsou v [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md). Základní prostředí lze ověřit bez IDE příkazem `pwsh ./build/Test-DotnetDeveloperEnvironment.ps1` ze složky `dotnet`; Android nástroje přepínačem `-IncludeAndroidTools`.

## Vehimap .NET rewrite

Obnova záloh nyní používá `.restore-journal.json` a bezpečnostní kopii v `data/import-backups/<id>/`. Po přerušení procesu se nejprve sjednotí databáze a přílohy, teprve potom aplikace načte data. Pokud zotavení selže, zachovejte celou datovou složku včetně žurnálu a bezpečnostní kopie; jednotlivé soubory nemažte. `.storage.lock` je běžný podpůrný soubor, nikoli závada nebo legacy data. Podrobný postup, testy a zbývající omezení obsahuje [RESTORE-RECOVERY.md](docs/RESTORE-RECOVERY.md).

Předbeta kontrola kódu, storage, aktualizací a testů je zaznamenána v [PRE-BETA-AUDIT.md](docs/PRE-BETA-AUDIT.md). Obsahuje opravy i zbývající rizika; zelené unit testy samy o sobě neznamenají schválení bety. Rozšířené živé ověření editorů spouští `pwsh ./dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Editors` z kořene repozitáře. Bez Appia jsou příslušné testy nově výslovně přeskočené.

Živé lokální ověření Windows UI spouští z kořene repozitáře `pwsh ./dotnet/build/Test-DotnetWindowsUi.ps1 -Profile Core`. Vyžaduje běžící Appium server a ukončené instance Vehimapu; pracuje výhradně s dočasnou kopií aplikace a syntetickými daty. Postup a přesné limity jsou ve [vývojářské příručce](docs/DEVELOPMENT.md#strict-local-verification) a [protokolu obnovení Appia](docs/accessibility-evidence/2026-09-09-appium-recovery.md).

Tato slozka obsahuje novou C# codebase pro multiplatformni desktopovy Vehimap.

## EN/CS Lokalizační Základ

Současný desktopový rozsah má dokončený EN/CS základ, nikoli pouze pilotní překlad. `LocalizationCompletionTests` kontroluje všechny položky každého sestaveného jazykového katalogu, platnost formátovacích šablon, jazykové fallbacky a zákaz hardcoded textů napříč XAML. Stávající projekční a storage testy dál ověřují, že jazyk, jednotky, měna a oddělovače nemění uživatelská data. Desktop publish vyžaduje i českou resource assembly.

Volba `Podle systému` se nezmění následkem ručního přepnutí jazyka; obecné `cs` používá český katalog. Pravidla i dokončovací checkpoint jsou v [docs/I18N.md](docs/I18N.md). Nové UI dodává oba překlady ve stejném commitu. Tento checkpoint nenahrazuje živé accessibility ověření; lokální UI sada bez dostupného Appium serveru není důkazem funkčnosti se čtečkou.

## Licence

Vehimap je free software pod licenci `GPL-3.0-or-later`.
Copyright (C) 2026 Pavel Vlček.

Desktop publish a release balicky musi obsahovat `LICENSE`, `COPYING`, `COPYRIGHT-NOTICE.txt`, `THIRD-PARTY-NOTICES.md` a slozku `LICENSES/`. Technicky to hlida `dotnet/build/Test-DotnetLicenseCompliance.ps1` a release packaging gate.

Aktualni zamer:

- desktop používá Avalonia 12.2.2; knihovny stáhne `dotnet restore`. Android/Mobile zůstává na 12.0.4 do samostatného testu s TalkBackem. Stav a limity ověření upgradu jsou v [přehledu přístupnosti](docs/ACCESSIBILITY.md#desktop-framework-review-2026-12-20).

- brat `.NET + Avalonia` jako primarni desktopovou vetev Vehimapu
- drzet C# Avalonia jako jedinou aktivni aplikaci; AHK runtime, knihovny a testy jsou po dokoncenem retirementu odstranene
- pouzivat od rady 2.0 primarne SQLite databazi `data/vehimap.db`
- zachovat legacy kompatibilitu dat jako jednorazovou migraci/import bez navratu AHK-only runtime, knihoven nebo testu
- cist legacy `TSV`, `INI`, starsi `.vehimapbak` a `data/attachments` pres `Vehimap.Storage.Legacy` jen pro migraci z 1.0.2 a import starsich zaloh; po uspesne migraci zive TSV/INI soubory z `data/` odlozit mimo runtime koren
- release priorita je nejdrive stabilni Windows desktop pres Inno Setup instalator, potom Android, nasledne macOS a nakonec Linux
- Android má samostatný `net10.0-android` host a sdílený `Vehimap.Mobile` shell se čtyřmi cíli `Domů`, `Vozidla`, `Upozornění`, `Více`; centrum vozidla už otevírá samostatné read-only seznamy a detaily historie, tankování, dokladů a připomínek. Systémové Zpět nejprve prochází mobilní navigací přes Avalonia `TopLevel.BackRequested` a teprve z kořenového `Domů` opustí aplikaci. Nejde o desktopový RID ani o veřejný mobilní release. Mobilní informační architektura a zákaz inline editorů jsou závazně popsány v [docs/MOBILE.md](docs/MOBILE.md)
- Mobilní i desktopové produktové plochy používají stručný text orientovaný na obsah a stav; návody k samozřejmému ovládání standardních prvků patří do budoucí uživatelské příručky, ne do trvale viditelného UI ani opakovaně čteného accessibility `HelpText`.
- rada 2.0 zustava po zavedeni SQLite v delsi nightly stabilizaci; beta/stable se neplanuji, dokud storage gate a testerska vlna nebudou bez blockeru
- EN/CS lokalizace pokrývá současný desktopový shell, workspace, editory, generované stavy a validace, aktualizace, notifikace, přílohy, SQLite diagnostiku a reporty/exporty. Podrobný soupis dokončených oblastí a pravidla pro další vývoj jsou v [docs/I18N.md](docs/I18N.md); překlad nového UI se už neodkládá na samostatný pilot.
- preference jazyka, oddelovacu cisel, jednotek vzdalenosti/objemu a meny se ukladaji do nastaveni datove sady; internim ulozistem zustavaji invariantni hodnoty, UI a exporty je formatuji podle preferenci
- pred Androidem zustava povinna i18n/unit/currency conformance brana: penize, tachometry, vzdalenosti, servisni intervaly, objemy paliva a spotreba v milich na galon se v uzivatelsky viditelnych vystupech formatuji pres sdilene sluzby nebo `.resx`; pevne jednotkove a menove literaly v produkcnim UI/projekcich/reportech hlida staticky test
- i18n conformance brana uz kontroluje konkretni string literaly, ne cele radky kodu; servisni knizka, dashboard a TSV/HTML exporty nakladu proto musi lokalizovat zname legacy hodnoty a stavove texty stejne jako viditelne jednotky a menu
- i18n conformance brana ma novy prurezovy EN profil nad ceskymi legacy daty; testuje hlavni projekce od seznamu/detailu vozidel pres evidence, dashboard, audit, naklady, servisni knizku, hledani, analyzu tankovani az po Chytreho poradce, aby pred Androidem nezustavaly ceske systemove texty v anglickem UI
- accessibility prace smeruje k ACR-ready evidenci pro Vehimap 2.0; draft podklady pro VPAT 2.5Rev INT, WCAG2ICT/2.2 AA matrix, remediation backlog a manualni testovaci protokol jsou v `docs/accessibility/`, ale zatim nejde o formalni prohlaseni o shode
- hlavni projekce a tiskovy HTML prehled uz nerozpoznavaji ceske stavove aliasy vlastnimi UI stringy, ale pres EN/CS resource hodnoty a legacy konstanty

## Struktura

- `src/Vehimap.Domain` - ciste domenove modely
- `src/Vehimap.Application` - use cases a interni rozhrani
- `src/Vehimap.Application/Resources` - anglicke a ceske `.resx` texty pro postupne lokalizovanou UI vrstvu
- `src/Vehimap.Storage.Legacy` - kompatibilita a migrace soucasnych AHK/1.0.2 dat
- `src/Vehimap.Storage.Sqlite` - primarni runtime storage Vehimapu 2.0
- `src/Vehimap.Platform` - platform-specific adaptery
- `src/Vehimap.Desktop` - Avalonia desktop shell
- `src/Vehimap.Updater` - separatni helper pro update
- `tests/*` - unit, compat a UI testy

## Lokalizace

Pravidla lokalizace jsou v `docs/I18N.md`. Strucne:

- anglictina je fallback v `Strings.resx`
- cestina je v `Strings.cs-CZ.resx`
- nove UI texty v lokalizovanych pilotnich castech patri do obou resource souboru
- i18n testy hlidaji nejen shodu EN/CS klicu, ale i neprazdne hodnoty, shodne formatovaci placeholdery a doslovne odkazy na neexistujici resource klice
- pocetni vety pouzivaji `IAppPluralizationService`: resource rodina ma varianty `.One`, `.Few` a `.Other`, anglictina vybira jednotne/mnozne cislo a cestina spravny tvar pro `1`, `2-4` a ostatni pocty; brana pokryva hlavni evidence, audit, poradce, terminove prehledy, analyzu tankovani, naklady, detail vozidla vcetne pripominek/priloh/servisnich planu, casovou osu, startovaci balicek, servisni knizku, export kalendare, tiskovy report, health diagnostiku, tray tooltip, zalohy/obnovu, balicky vozidel, automaticke zalohy, potvrzeni mazani a titulky oznameni. Vety s vice pocty skladaji samostatne pluralizovane fragmenty a primy `LF/Format` nad migrovanou univerzalni sablonou blokuje test.
- shodne EN/CS hodnoty obsahujici slova musi byt ve statickem testu vyslovne proverene; tim se odhali omylem zkopirovany, ale neprelozeny text, zatimco ciste formatovaci sablony mohou zustat shodne
- anglicky resource katalog nesmi obsahovat ceskou diakritiku; vyjimku maji jen zdokumentovana dvojjazycna parserova nebo vyhledavaci data
- pristupne nazvy v pilotnich castech, vcetne seznamu a scrollovanych oblasti, patri take do resource souboru
- commit messages zustavaji vzdy anglicky
- prekladatele mohou pro upravy `.resx` pouzit Local ResX Editor: https://apps.microsoft.com/detail/9pkht426fq1k
- jazyk se v prvni fazi plne projevi po restartu aplikace
- shell pred kazdym prepocitem projekci znovu aplikuje jazyk z datove sady, aby programove skladane texty detailu vozidla a souhrnu nemichaly cestinu s anglictinou po startu, update nebo reloadu
- plna data v editorech, seznamech, casove ose, analyzach, hledani, nakladovych obdobich, servisni knizce, update dialogu a HTML exportu pouzivaji sdilenou culture-aware sluzbu; ceske UI zobrazuje napriklad `30.04.2026`, anglicke `4/30/2026`, ale ulozena hodnota zustava kanonicka a zmena jazyka ji nemigruje
- velikosti souboru v kontrole aktualizace, platformni update zprave a prubehu stahovani pouzivaji `IAppFileSizeFormatService`; `KB/MB/GB` se tak pocitaji na jednom miste a cislo respektuje zvolene oddelovace, stejne jako ostatni uzivatelske hodnoty
- Windows/Linux autostart popis je lokalizovany pres `.resx` a tray tooltip nepripojuje k nazvu kanalu pevny anglicky text
- staticke texty v editorech a workspace kartach historie, tankovani, planu udrzby, pripominek a dokladu jsou pilotne lokalizovane vcetne pristupnych nazvu; runtime souhrny, detailove panely, vysledky hledani a screen-reader popisky polozek techto evidenci uz take pouzivaji `.resx`; stejne tak projekcni souhrny seznamu vozidel, detailu vozidla, stavu vozidla, platnosti dokladu a dostupnosti priloh; runtime statusy, validace, persist hlasky, dialogy vyberu souboru a vysledky akci nad prilohami jsou lokalizovane pro hlavni evidencni editory a mazani vozidla; lokalizovane jsou i workspace `Detail vozidla`, `Globalni hledani`, `Casova osa`, `Blizici se terminy`, `Propadle terminy`, `Chytry poradce`, `Audit dat`, `Naklady`, `Dashboard`, servisni knizka vcetne generovaneho HTML exportu, tiskovy HTML prehled vozidel, rucni ICS export vcetne nazvu udalosti a popisu v kalendari, kratke akcni workspace statusy dashboardu/udrzby/detailu vozidla, dialog dokonceni udrzby, potvrzovaci dialog, dialog kontroly datove sady 2.0, dialog kontroly/stahovani aktualizaci i platformni update hlasky, kratke desktopove notifikacni okno, titulky/help/zavirani samostatnych workspace oken, automaticke zalohy, filtrovane souhrny auditu/poradce, a11y text-edit live-region, pristupne okno `Akce na liste`, kopirovaci statusy a runtime rezim v dialogu `O programu`, domain i18n pass analyzy tankovani, auditu dat, Chytreho poradce, casove osy, globalniho hledani, terminovych prehledu/dashboard timeline, rychlych akci, app-shell workflow statusu a nakladoveho workflow; zbyvajici dynamicke workflow statusy a domenove zpravy techto evidenci prijdou v dalsich passech
- zname legacy hodnoty vyberovych poli se neprepisuji v databazi, ale zobrazuji se lokalizovane pres `.resx`; pokryte jsou kategorie vozidel, stav/pohon/profil vozidla, typ paliva, typ dokladu a opakovani pripominek v seznamu/detailu vozidla, editorech, balicku pro vozidlo, tankovani, dokladech, pripominkach, casove ose, globalnim hledani a exportech nakladu; sdilena display sluzba a startovaci balicek rozpoznavaji stare EN/CS hodnoty pres resource hodnoty a aliasy, ne pres duplicitni ceske mapy v aplikacnim kodu
- kompatibilni aliasy patri na hranice legacy/resource vrstev: opakovani pripominek pouziva pojmenovane legacy konstanty, editorove zname hodnoty berou ulozene tokeny z `LegacyKnownValues` a stare zkratky pres EN/CS resource aliasy, a rezimy priloh dokladu se rozpoznavaji pres EN/CS resource hodnoty, ne pres nove hardcoded UI texty v desktop logice
- `KnownValueOptions` ani aplikacni display sluzba nesmi mit vlastni anglicke nebo ceske aliasy; kratke kategorie, ASCII varianty a starsi slovni tvary opakovani jsou soucasti obou resource katalogu a nezname uzivatelske hodnoty zustavaji nedotcene
- legacy normalizatory odkazuji na pojmenovane `LegacyKnownValues` konstanty misto vraceni novych ceskych literalu, takze kompatibilni storage tokeny zustavaji centralizovane na jednom miste
- startovaci balicek pouziva pojmenovane legacy tokeny i pro automaticky generovane pripominky; volne ceske radky v aplikacni logice nejsou povolene mimo dokumentovany katalog/sablony
- vychozi mena je sdilena konstanta `DefaultCurrency` a symboly men patri pouze do `AppCurrencyFormatService`; UI, reporty a exporty maji pouzivat formatovaci sluzbu, ne vlastni pevne popisky
- parser cisel a castek smi rozpoznavat kompatibilni markery jako `Kc`/`Kč` a `CZK`, ale jen jako vstupni boundary tokeny; viditelne castky se vzdy formatuji pres sdilenou sluzbu
- Chytry poradce pouziva pro rozpoznani stavu terminu stejne EN/CS resource hodnoty jako timeline; nema vlastni cesko-anglicky slovnik stavovych textu
- ulozene volby filtru, razeni, nakladovych obdobi a navigacnich cilu nepouzivaji viditelny EN/CS text jako ridici hodnotu; nove preference ukladaji stabilni klice jako `all`, `future`, `green_cards`, `cost`, `vehicle` nebo `custom` a stare ceske/anglicke labely slouzi jen jako resource-backed kompatibilni aliasy
- sdileny `LocalizedResourceValueMatcher` rozpoznava aktualni, anglicke i ceske resource hodnoty na kompatibilitnich hranicich; prehledy, rychle akce, globalni hledani, Chytry poradce a known-value mapovani proto nemaji vlastni jazykove konstanty
- uzivatelske chybove statusy nesmi vypisovat `ex.Message`; `UserFacingExceptionMessageService` prevadi systemove chyby na bezpecne EN/CS kategorie, zatimco presne parserove detaily zustavaji jen na interni diagnosticke hranici
- bezne shell, update a backup texty popisuji vydani Vehimapu, dopad akce a rezim ulozeni dat bez historickych pojmu `.NET vetev`, `desktopova vetev`, `puvodni AHK verze`, `publikovany desktopovy build` nebo smisenych `portable data`; framework a storage nazvy zustavaji jen v explicitni diagnostice a migracnich detailech
- audit, globalni hledani a Chytry poradce predavaji navigacni cile pres stabilni entity kindy `vehicle`, `history`, `fuel`, `record`, `maintenance`, `reminder` a `costs`; stare ceske nazvy entit jsou jen kompatibilni vstupni aliasy, ne nove runtime tokeny
- editor vozidla uz pouziva `.resx` i pro titulky dialogu, uvodni statusy a validacni chyby, nejen pro popisky poli
- dialog `Balicek pro vozidlo` / `Doporucene servisni sablony` uz pouziva `.resx` pro titulky, napovedu, ovladaci prvky, souhrny, pristupne popisky polozek, katalogove nazvy, kategorie, podkategorie, poznamky, profil vozidla a stavove hlasky; kontrola duplicit rozpoznava stare ceske i nove anglicke nazvy sablon, aby zmena jazyka nenabizela uz pridane ukony znovu
- globalni napoveda rozbalovacich seznamu, pending-edit lock/confirmation hlasky vcetne popisu cilove akce a GitHub feedback issue sablona uz take pouzivaji EN/CS `.resx`
- app-level okraje jako installer locale seed statusy, potvrzeni obnovy zalohy, kratke native tray menu, close-action texty samostatnych evidencnich oken, platformni vysledky kontroly aktualizaci, validacni chyby update manifestu a parserove chyby legacy TSV/attachment sekci uz take pouzivaji EN/CS `.resx`; startup background/tray/notifikacni texty se sestavuji az po nacteni jazyka z datove sady, aby se po update nemichala cestina s anglictinou
- platformni diagnostika pro otevreni souboru/slozky a vytvoreni autostartu uz take pouziva live EN/CS localizer; servisni knizka pri vyberu relevantnich dokladu rozpoznava ceska i anglicka servisni klicova slova z resource seznamu, ne z hardcoded UI textu v aplikacni sluzbe
- SQLite 2.0 migracni hlasky, cleanup zbylych legacy TSV/INI souboru, health check detaily a text kopirovany z dialogu `Kontrola datove sady 2.0` uz take pouzivaji EN/CS `.resx`
- storage-level chyby balicku vozidel, obalove chyby nacitani legacy TSV/INI a parser/obalove chyby starsich textovych `.vehimapbak` zaloh uz take pouzivaji EN/CS `.resx`; konkretni detail radku legacy TSV/attachment sekce zustava pripojeny kvuli diagnostice a ridi se aktivnim jazykem
- bezparametrove runtime sluzby nesmi pouzivat cestinu jako nouzovy jazyk UI; pokud nedostanou explicitni localizer, pouziji aktualni UI kulturu pres `ResourceAppLocalizer()`. Explicitni ceske localizery zustavaji jen u kompatibilnich aliasu a dvojjazycnych katalogu.
- stejne pravidlo plati pro formatovaci fallbacky: bez explicitniho settings snapshotu se jednotky, oddelovace a mena odvozuji z `AppLocaleDefaultsService.GetCurrentCultureDefaults()`, ne z pevneho ceskeho profilu `km/l/CZK`
- kratke live statusy pro kopirovani diagnostiky nebo update detailu jsou uzivatelske hlasky: pri chybe zustavaji obecne a lokalizovane, bez primeho propsani technicke vyjimky
- kratke statusy automatickeho ukladani filtru, razeni a dalsich preferenci se ridi stejnym pravidlem: uzivatel vidi lokalizovanou hlasku, technicky detail patri jen do diagnostiky nebo logu
- kratke statusy pro ulozeni volby dashboardu pri startu se ridi stejnym pravidlem a po selhani vraci prepinac na skutecne ulozenou hodnotu
- kratke statusy akci nad prilohami dokladu se pri chybe take drzi lokalizovane uzivatelske hlasky; konkretni cesta se ukazuje jen pri uspesne akci nebo dostupnostnim stavu
- kilometry/litry zustavaji invariantni storage zaklad; uzivatelske jednotky pro mile, US galony a imperialni galony patri do formatovaci vrstvy
- vzdalenostni nastaveni jako upozorneni na udrzbu se v UI zadavaji ve zvolene jednotce, ale do datove sady se ukladaji normalizovane kilometry
- jednotkove citlive popisky, vyhledavaci napovedy a stavove texty nesmi bez konkretni hodnoty tvrdit pevne `km` nebo `litry`; nastaveni, balicek pro vozidlo, nakladove hledani/stavy a obecne prazdne texty tankovani uz pouzivaji dynamickou jednotku nebo neutralni formulaci
- tachometry v historii/tankovani/casove ose/servisni knizce, servisni intervaly, dokonceni udrzby, stavove texty planu udrzby a objem tankovani se v UI zobrazuji a zadavaji ve zvolenych jednotkach, zatimco SQLite zustava v kanonickych km/l
- objem tankovani v litrech podporuje presnost na setiny podle realnych stojanu; ulozene hodnoty typu `3`, `3,1` a `3,12` se znovu otevrou bez zbytecnych nul a vypocty spotreby/ceny pouzivaji decimal hodnoty
- zmena oddelovacu cisel jen znovu vykresli viditelne hodnoty; nejednoznacne kombinace, kde je oddelovac tisicu stejny jako desetinni oddelovac, nastaveni odmitne
- mena ma prvni podporovanou volbu v nastaveni (`CZK`, `USD`, `EUR`, `GBP`) a spolecnou formatovaci sluzbu; zmena meny meni zobrazeni a exportni popisky, ale bez kurzove politiky neprepocitava ani neprepisuje historicke castky
- globalni hledani formatuje viditelne tachometry, servisni intervaly a mnozstvi paliva podle zvolenych jednotek; servisni knizka stejne formatuje tachometry a servisni vzdalenosti, zatimco vyhledavaci index dal bere v uvahu i invariantni ulozene hodnoty
- dashboardove naklady, srovnani obdobi, casova osa a analyza tankovani uz zvolene jednotky pouzivaji i pro odvozene hodnoty: cena za vzdalenost se zobrazi za km nebo mili, palivo v litrech/galonech, pri kombinaci mile + galony se spotreba zobrazi jako `mpg` a upozorneni analyzy tankovani na klesajici tachometr pouziva aktivni jednotku vzdalenosti
- i18n/unit/currency guard odmita nove pevne literaly `km`, `mi`, `l`, `US gal`, `imp gal`, `Kč`, `CZK`, `USD`, `EUR` a `GBP` v produkcnim UI/projekcnim kodu mimo storage defaulty, parser hranice a sdilene formatovaci sluzby
- navrhovane nazvy kalendarovych a nakladovych exportu se lokalizuji pres `.resx`; fallback nazvy spravovanych priloh zustavaji invariantni anglicke ASCII tokeny, protoze jsou soucasti ulozene relativni cesty, ne UI label
- projekcni viewmodely a XAML bindingy pro jednotkove citlive hodnoty pouzivaji neutralni nazvy jako `FuelAmount`, `PricePerVolume` a `CostPerDistance`, aby UI nezamykalo kanonicke litry/kilometry do uzivatelskeho textu
- nákladové projekce v XAML používají `CostPerDistance`; kanonické výpočtové modely mohou dál počítat cenu za km, ale uživatelské UI ji zobrazuje podle zvolené vzdálenostní jednotky
- resource klíče pro jednotkově citlivé texty používají neutrální názvy typu `CostPerDistanceUnavailable`, `PricePerVolumeUnavailable` a `FuelAmountInvalid`; pevné `km/liter` názvy zůstávají jen u kanonických modelů nebo kompatibilních aliasů
- aplikační projekční helpery na hraně UI používají neutrální názvy jako `FormatFuelVolume`, aby časová osa a globální hledání nezamykaly viditelné výstupy na litry, když uživatel používá galony
- interní sort helpery používají jednotkově neutrální názvy pro palivové množství, takže guard už nepotřebuje výjimku pro řazení podle objemu paliva
- editor tankovani ma jednotkove neutralni pole a accessibility id `FuelEditorVolumeBox`; do kanonickych litru se hodnota prevadi az pri ulozeni
- editor planu udrzby ma jednotkove neutralni pole a accessibility id `MaintenanceEditorIntervalDistanceBox`; do kanonickych kilometru se interval prevadi az pri ulozeni
- vstupni hodnoty v editorove workflow vrstve pouzivaji neutralni nazvy jako `volumeText` a `intervalDistanceText`; kanonicke `liters`/`intervalKm` promenne vznikaji az po validaci a prevodu
- nastaveni upozorneni na udrzbu podle vzdalenosti ma jednotkove neutralni pole a accessibility id `MaintenanceReminderDistanceBox`; do snapshotu nastaveni se uklada kanonicka hodnota v kilometrech
- startovaci balicek pro vozidlo pouziva pro servisni interval zvolenou jednotku a accessibility id `BundleMaintenanceIntervalDistanceBox`; vystupni sablona zustava kanonicky v kilometrech
- i18n guardy uz hlidaji pilotni hlavni shell/menu oblasti proti navratu novych hardcoded ceskych UI textu
- i18n conformance gate navic overuje anglicke UI nad ceskymi legacy daty: systemove/known hodnoty se zobrazuji pres EN/CS `.resx`, ale uzivatelsky zadane nazvy, modely, poznamky a dalsi volny text zustavaji beze zmeny
- pred Androidem musi zustat zelena prurezova i18n brana nad stejnou datovou sadou pro EN/CS, vcetne jednotek, meny, legacy known values a hlavni desktopove projekce
- diagnostika, kalendarove exporty a servisni HTML reporty pouzivaji v cestine prirozene popisky jako `Běhové prostředí` a `Podrobnosti`, ne prevzate technicke texty typu `Runtime`/`Detail`
- produkcni C# zdroje maji staticky guard proti ceskym UI literalum mimo `.resx`; povolene vyjimky jsou jen legacy tokeny, kompatibilni aliasy, parser/search klicova slova a sablonova data
- viditelne ulozene volby pouzivaji stabilni interni klice a EN/CS resource aliasy jen pro nacteni starsich nightly preferenci; editorove ComboBoxy pro zname hodnoty ukladaji `Value` a nikdy viditelny `Label`
- viditelne volby razeni v evidencich, terminovych prehledech, auditu a globalnim hledani uz pouzivaji `.resx` labely nad stabilnimi internimi klici; stare ceske i anglicke labely zustavaji kompatibilni jako ulozene preference
- docasny TextBox UIA fallback pouziva pro vybrane znaky EN/CS pluralizaci a Unicode textove prvky; emoji nebo znak s kombinovanou diakritikou se ve screen-reader oznameni pocita jako jeden znak a zkraceny kontext ho nesmi rozpulit
- lokalizacni hranice zahrnuje i systemove file pickery a diagnostiku `O programu`: kredit autora a viditelny typ souboru iCalendar pochazeji z EN/CS resources, zatimco URL, pripona `ics` a pattern `*.ics` zustavaji invariantni technicke hodnoty

## Aktualni stav

Tato vetev uz neni jen scaffold. Aktualne umi:

- postavit celou solution pres `dotnet build`
- spustit unit a kompatibilitni testy pres `dotnet test`
- vygenerovat desktopovy release build pres `dotnet publish`
- pouzivat korenovy `vehimap-logo.png` jako sdileny vizualni asset v desktopovem dialogu `O programu` a Android launcheru; Windows executable, tray a zastupci pouzivaji samostatnou platformni ikonu `favicon.ico`
- primarne cist a zapisovat datovou sadu 2.0 v SQLite `data/vehimap.db`
- pri prvnim startu nad daty 1.0.2 automaticky vytvorit predmigracni kopii v `data/migration-backups/<cas>`, nacist legacy `TSV/INI`, zapsat data do SQLite v jedne transakcni storage ceste a po overenem nacteni `vehimap.db` presunout zive TSV/INI do `data/migration-backups/<cas>/removed-from-data-root/`
- ulozit cestu k predmigracni kopii do nastaveni datove sady a otevrit ji z menu `Soubor`, pokud tato slozka existuje
- pri startu s uz existujicim `vehimap.db` uklidit pripadne zbytky TSV/INI po prvni SQLite nightly bez opakovaneho importu; `data/attachments` zustava aktivni slozka spravovanych priloh
- overit SQLite 2.0 storage cestu nad anonymizovanym legacy fixture balickem prikazem `dotnet\build\Test-DotnetStorageNightlyGate.ps1 -RuntimeIdentifier win-x64`
- hlidat SQLite-only runtime zapis stejnou storage nightly branou: po migraci bezny save meni `vehimap.db`, nevytvari zive `TSV/INI` soubory a source guard blokuje navrat legacy backup/storage konstrukci do desktop runtime vrstev
- zkontrolovat zdravi datove sady 2.0 rucne z menu `Soubor -> Zkontrolovat datovou sadu 2.0`; kontrola overi `vehimap.db`, `PRAGMA quick_check`, schema, zapisovatelnost datove slozky, aktivni `attachments` a pripadne zbytky legacy `TSV/INI`, pricemz poskozenou databazi sama nemaze ani neopravuje
- importovat starsi textove `.vehimapbak` zalohy pres legacy parser a obnovit je uz do SQLite runtime storage
- exportovat nove `.vehimapbak` zalohy jako SQLite backup s `vehimap.db` a referenced spravovanymi prilohami
- exportovat a importovat jedno vozidlo jako `*.vehimapvehicle` balicek vcetne historie, tankovani, dokladu, pripominek, udrzby a relevantnich spravovanych priloh
- pri importu starsich `.vehimapbak`, novych SQLite zaloh i `*.vehimapvehicle` balicku prijimat jen bezpecne relativni cesty spravovanych priloh pod `attachments/...`; `..`, absolutni, drive a UNC cesty se odmitaji a kazde rozliseni cesty se overuje proti cilovemu rootu
- pri poskozenem legacy `TSV` nebo `INI` souboru ukazat konkretni nazev souboru, plnou cestu a parser detail v chybovem stavu shellu
- pri nedostupnem nebo poskozenem `.vehimapbak` souboru ukazat cestu k zaloze a parser/I/O detail ve stavovem textu misto neobslouzene vyjimky v shellu; u starsich textovych zaloh se ramcova importni hlaska i parserove chyby lokalizuji podle aktivniho jazyka
- pri zruseni nebo selhani app-level akci z menu/tray, jako jsou nastaveni, export/import zalohy, O programu a kontrola aktualizaci, zapsat citelnou stavovou hlasku misto neobslouzene vyjimky
- otevrit stranku `Podekovat autorovi` z menu `Aplikace`, dialogu `O programu` i pristupneho tray okna pres stejny externi launcher jako release poznamky nebo update odkazy
- otevrit predvyplneny GitHub issue `Nahlasit zpetnou vazbu` z menu `Aplikace` i pristupneho tray okna; sablona doplni verzi, kanal, platformu a zakladni pocty, ale zamerne neobsahuje datovou slozku ani nazvy vozidel
- pri exportu `.vehimapbak` hlasit pocet zahrnutych spravovanych priloh a pocet chybejicich spravovanych priloh, ktere byly bezpecne preskoceny stejne jako v AHK vetvi
- skladat sdilene C# use-cases pro audit, nakladove souhrny, cenu za kilometr, casovou osu vozidla a ICS export
- otevrit pristupnou `Servisni knizku` vybraneho vozidla z menu `Vozidlo` nebo detailu vozidla; sklada historii, servisni plany a servisni doklady ze soucasnych dat bez migrace, umi prejit na souvisejici evidenci a exportovat HTML pro tisk nebo archivaci
- otevrit offline `Chytry poradce` z menu `Prehledy`, karty shellu nebo samostatneho okna; pravidla jsou deterministicka, nepouzivaji AI ani externi API a skladaji doporuceni z auditu, terminu, udrzby, tankovaci analyzy, dokladovych priloh a zakladnich nakladovych signalu
- zobrazit v Avalonia shellu seznam vozidel, detail vybraneho vozidla, historii, tankovani, doklady, pripominky, plan udrzby, auditni frontu, naklady a casovou osu z realnych dat po legacy migraci nebo primo ze SQLite
- v detailu vozidla zobrazit stav, stitky, posledni historicke zaznamy, posledni znamy tachometr a samostatne stavove souhrny historie, tankovani, pripominek, dokladu a udrzby stejne jako rychla kontrolni plocha v AHK verzi
- prejit z detailu vozidla pres pristupny blok `Souvisejici evidence` rovnou do historie, tankovani, pripominek, udrzby, dokladu, casove osy, servisni knizky nebo nakladu vybraneho vozidla
- vytvaret a upravovat vozidla v samostatnem modalnim `Editoru vozidla`; detail vozidla zustava cteci pracovni plocha a dialog ma vlastni fokus, `Esc`/`Zrusit`, live status, `Shift+Tab` z prvniho pole na `Zrusit` a jinak standardni tab order s navratem fokusu na misto, odkud byl otevreny
- vytvaret a upravovat historii, tankovani, pripominky, servisni plany a doklady v samostatnych modalnich editorech; workspace karty a samostatna workspace okna zustavaji prehledy se seznamem, detailem a akcemi, bez inline formularu maticich kontext `Novy` vs. `Upravit`, a vsechny editory sdileji stejne `Ctrl+S`/`Esc`/focus chovani
- vyhledavat napric vozidly, historii, tankovanim, doklady, pripominkami a planem udrzby v nove karte `Hledani`, vcetne stitku, stavu, servisniho profilu, timeline statusu a identity vozidla u souvisejicich evidenci
- zobrazit flotilovy `Prehled terminu` a `Propadle terminy` nad stejnymi daty jako AHK verze a z obou pohledu skocit na spravne vozidlo nebo evidenci
- v `Blizicich se terminech` volitelne zobrazit i vozidla bez zelene karty a datove nedostatky z auditu; volby se ukladaji do nastaveni datove sady
- v terminovych prehledech pouzit `Obnovit` nebo `Ctrl+R`; refresh zachova vyber a fokus vrati na seznam, pokud je v nem polozka
- radit terminove prehledy `Blizici se terminy` a `Propadle terminy` pres pristupne ovladace `Radit` a `Sestupne`; posledni sloupec i smer razeni se ukladaji do nastaveni datove sady
- radit `Audit` a `Globalni hledani` pres pristupne ovladace `Radit` a `Sestupne`; posledni sloupec i smer razeni se ukladaji do nastaveni datove sady, hledany text zustava jen docasny
- vyexportovat budouci terminy do `.ics` primo z nove C# vetve vcetne foldingu dlouhych iCalendar radku pro delsi popisy
- hlasit uspech, zruseni i selhani exportu `.ics` ve stavovem textu casove osy i hlavniho shellu, aby menu a tray akce neskoncily neobslouzenou vyjimkou
- otevrit z casove osy souvisejici historii, doklad, pripominku nebo servisni plan primo na odpovidajici karte shellu; `Obnovit` nebo `Ctrl+R` prepocita casovou osu bez ztraty vyberu a vrati fokus na seznam
- pouzit prvni dashboard nad auditem, naklady a nejblizsimi terminy napric vozidly
- v dashboardu pouzit `Obnovit` nebo `Ctrl+R`; refresh prepocita auditni vyrez, naklady i nejblizsi terminy a zachova aktualni vyber
- v dashboardu pouzit horni akce `Hledat`, `Souhrn nakladu`, `Blizici se`, `Propadle`, `Zobrazit vozidlo`, `Historie vozidla`, `Naklady vozidla`, `Dokoncit servis` a `Upravit vozidlo`; stejne akce maji zkratky `Ctrl+F`, `Ctrl+T`, `Ctrl+Shift+T`, `Ctrl+O`, `Ctrl+P`, `Ctrl+H`, `Ctrl+L` a `Ctrl+U` / `F2`
- v dashboardu prepnout `Zobrazovat dashboard pri startu`; zmena se uklada do stejneho nastaveni datove sady jako dialog `Nastaveni`
- pouzit plny auditni workspace se samostatnym hledanim, tlacitky `Vymazat` a `Obnovit`, zkratkami `Ctrl+F`, `Ctrl+R`, `Ctrl+O`, `Ctrl+P`, `Ctrl+U` / `F2` a oddelenym dashboardovym top vyrezem
- pouzit workspace `Chytry poradce` se souhrnem doporuceni, filtry podle priority, kategorie, vozidla a textu, zkratkami `Ctrl+F`, `Ctrl+R`, `Enter` / `Ctrl+O` a navigaci na souvisejici vozidlo nebo evidenci bez rucniho hledani
- pouzit nakladovy workspace s volbou predvolby obdobi nebo vlastniho datumoveho rozsahu, rychlym hledanim vozidel, tlacitky `Vymazat` a `Obnovit` a zkratkami `Ctrl+F` pro hledani, `Ctrl+R` pro obnovu prehledu, `Ctrl+P` pro precteni rozpadu nakladu, `Ctrl+O` nebo `Enter` pro otevreni vozidla a `Ctrl+U` / `F2` pro upravu vozidla
- ovladat shell vice klavesnici: `F5` pro znovunacteni, `Ctrl+E` pro export kalendare, `Ctrl+D` pro dashboard, `Ctrl+T` pro blizici se terminy, `Ctrl+Shift+T` pro propadle terminy, kontextove `Ctrl+F` pro hledani v aktivni pracovni plose, `Ctrl+Shift+F` pro globalni hledani a `Enter` pro otevreni vybranych polozek v casove ose, auditu, nakladech, dashboardu i ve vysledcich hledani
- primo vytvaret, upravovat a mazat `pripominky` pres samostatny dialogovy editor
- primo vytvaret, upravovat a mazat `doklady` pres samostatny dialogovy editor, vcetne volby `Spravovana kopie` vs `Externi cesta` a importu souboru do spravovanych priloh
- v editorech dokladu a pripominek pouzivat AHK-kompatibilni rozbalovaci hodnoty pro typ dokladu a opakovani pripominky
- v dialogu `Balicek pro vozidlo` pouzivat stejne rozbalovaci hodnoty a normalizaci pro typ dokladu a opakovani pripominky jako v beznych editorech
- u dokladu otevrit prilozeny soubor, otevrit jeho slozku a zkopirovat vyresenou cestu pres `Ctrl+Shift+C` nebo tlacitko `Kopirovat cestu`; uspech i chyba techto akci se propisuje do stavoveho textu dokladu i hlavniho shellu
- primo vytvaret, upravovat a mazat `historii` pres samostatny dialogovy editor
- primo vytvaret, upravovat a mazat `tankovani` pres samostatny dialogovy editor
- v editoru tankovani pouzivat AHK-kompatibilni rozbalovaci hodnoty pro typ paliva
- v editoru tankovani evidovat i detail paliva, napr. Natural 95/98 nebo komercni produkt, a misto tankovani; nove zapisy jdou do `# Vehimap fuel v2`, zatimco `fuel v1` se stale nacita jako kompatibilni legacy format
- v karte i samostatnem okne `Tankovani` zobrazit pristupnou analyzu bez zmeny datoveho formatu: spotrebu mezi plnymi nadrzemi, prumernou cenu za litr, souhrny podle mista/paliva a opatrna upozorneni na neciselne hodnoty, klesajici tachometr nebo vyrazne odchylky
- pri ukladani evidencnich editoru validovat a normalizovat datumy, tachometr, litry, castky, intervaly udrzby, terminy pripominek a platnost dokladu podle legacy AHK pravidel s navratem fokusu na chybne pole
- v editorech chranit standardni textovou navigaci sipkami, Home/End, Backspace/Delete a beznymi Ctrl zkratkami, rozbalit ComboBox sipkou nahoru/dolu bez nutnosti `Alt+Down`, oznamovat kurzorovy kontext pres docasny TextBox live-region fallback a po ulozeni nebo zruseni editace vozidla vratit fokus na prvni logickou akci detailu `Upravit vozidlo`
- pri selhani zapisu evidencnich editoru ponechat rozpracovany editor otevreny, zapsat chybu do stavoveho textu editoru i shellu a vratit fokus na smysluplny prvek
- pri selhani zapisu vratit session dataset na snapshot pred zmenou a mazat managed prilohy nebo slozku priloh vozidla az po uspesnem persistu
- posunout opakovanou připomínku o jedno období tlačítkem `Posunout na <datum>` nebo zkratkou `Ctrl+Shift+N` v Připomínkách; změna se hned uloží
- primo vytvaret, upravovat a mazat `plan udrzby` pres samostatny dialogovy editor
- v editoru `planu udrzby` vybrat beznou servisni sablonu, ktera predvyplni nazev ukonu, intervaly a poznamku
- v editoru `planu udrzby` pouzit rucni sablonu `Pravidelny servis` pro jeden souhrnny ukon zahrnujici motorovy olej, olejovy filtr a bezne filtry
- v editoru `planu udrzby` vybirat rozsirene rucni sablony clenene podle oblasti `Motor`, `Podvozek`, `Vyfukove potrubi` a `Elektronika`
- doplnit chybejici doporucene servisni sablony v `Planu udrzby` tlacitkem `Doporucene` nebo zkratkou `Ctrl+Shift+N`; dialog pouziva stejny katalog jako balicek pro vozidlo, ale prida jen servisni plany
- oznacit vybrany servisni plan jako splneny tlacitkem `Splneno` nebo zkratkou `Ctrl+L`; akce otevre potvrzovaci dialog s datem, tachometrem a volitelnym zapisem stejne udalosti do historie vozidla
- primo vytvaret, upravovat a mazat `vozidla`, vcetne stitku, stavu vozidla, zakladniho servisniho profilu, AHK-kompatibilni normalizace stitku, kategorie, SPZ, terminu TK/ZK a rozbalovacich hodnot servisniho profilu, potvrzeni kaskadoveho odstraneni evidenci a uklidu spravovanych priloh
- otevrit `Naklady a souhrny` primo z vybraneho vozidla, zobrazit rozpad palivo / historie / doklady a exportovat souhrn TSV, detail TSV i HTML sestavu vcetne stavove hlasky pro uspech, zruseni, selhani ulozeni i selhani otevreni HTML vystupu
- ulozit `Tiskovy prehled` vozidel jako HTML soubor pres standardni exportni dialog a po ulozeni ho otevrit pro tisk nebo archivaci
- otevrit `Historii`, `Tankovani`, `Připominky`, `Údrzbu` i `Doklady` v samostatnych desktopovych oknech nad stejnou editační logikou jako hlavni shell
- otevrit `Detail vozidla`, `Audit` a `Dashboard` i v samostatnych desktopovych oknech nad stejnym viewmodelem jako hlavni shell
- sdilet lifecycle samostatnych workspace oken: prvni fokus po otevreni i potvrzeni zavreni rozpracovaneho editoru jde pres jeden helper
- drzet nazvy samostatnych workspace oken ve workspace viewmodelech misto verejnych root aliasu v `MainWindowViewModel`
- drzet action-state podminky evidencnich editoru, dokladovych priloh a exportu nakladu jako interni soucast prikazu a workspace vrstvy misto verejneho root API shellu
- sdilet i samotne otevirani workspace oken z hlavniho shellu: potvrzeni rozpracovane editace, prepnuti karty, modalni okno a navrat fokusu maji jeden helper
- drzet stav `Casove osy` a `Globalniho hledani` primo v jejich workspace viewmodelech misto duplicitnich root proxy vlastnosti v `MainWindowViewModel`
- drzet nactene kolekce polozek `Casove osy` a vysledku `Globalniho hledani` primo v jejich workspace viewmodelech misto verejnych root vlastnosti
- drzet stav terminovych prehledu `Blizici se terminy` a `Propadle terminy` primo v jejich workspace viewmodelech misto duplicitnich root proxy vlastnosti v `MainWindowViewModel`
- drzet nactene kolekce polozek terminovych prehledu `Blizici se terminy` a `Propadle terminy` primo v jejich workspace viewmodelech misto verejnych root vlastnosti
- drzet dashboardove souhrny auditu, nakladu a nejblizsich terminu ve sdilenych workspace stavech auditu, nakladu a dashboardu misto root proxy vlastnosti
- drzet plny auditni seznam v `AuditWorkspace`, dashboardovy auditni vyrez a nejblizsi terminy v `DashboardWorkspace` a flotilovy seznam nakladu v `CostWorkspace` misto verejnych root kolekci
- drzet volby nakladoveho obdobi, terminovych filtru, sablon udrzby a rezimu dokladovych priloh primo v odpovidajicich workspace viewmodelech misto root proxy vlastnosti
- drzet stav exportu nakladoveho prehledu primo v `CostWorkspace`, zatimco root `MainWindowViewModel` zustava jen orchestratorem exportnich prikazu
- drzet souhrnne texty evidenci `Historie`, `Tankovani`, `Pripominky`, `Udrzba` a `Doklady` primo v jejich workspace viewmodelech misto root proxy vlastnosti
- drzet nactene kolekce zaznamu evidenci `Historie`, `Tankovani`, `Pripominky`, `Udrzba` a `Doklady` primo v jejich workspace viewmodelech misto verejnych root vlastnosti
- drzet vyber polozky, detailni text a stav editoru `Historie`, `Tankovani`, `Pripominky`, `Udrzba` a `Doklady` primo v jejich workspace viewmodelech misto verejnych root aliasu
- drzet souhrnne texty detailu vozidla primo ve `VehicleDetailWorkspace`, zatimco root je jen prepocitava pri zmene vyberu vozidla
- drzet formularove hodnoty editoru vozidla primo ve `VehicleDetailWorkspace`, zatimco root zustava zodpovedny za prikazy, validaci a ulozeni
- drzet rezim editace vozidla, viditelnost detailu a nadpis detailniho panelu primo ve `VehicleDetailWorkspace`, zatimco root jen synchronizuje shellove prikazy
- drzet keyboard-first a11y i v hlavnim shellu, vcetne vlastni focusovatelne listy karet, explicitniho tab stopu hlavniho seznamu vozidel a konzistentniho focusu pro ctecky obrazovky
- vymazat filtry hlavniho seznamu vozidel tlacitkem `Vymazat filtry`; obnovi cely seznam, zapise stavovou hlasku a vrati fokus do hledani vozidel
- zamknout hlavni seznam vozidel, jeho filtry, prepinani pracovnich karet a otevirani jinych workspace oken po dobu aktivni editace, aby se nedalo omylem odejit z rozpracovane prace pred ulozenim nebo zrusenim editoru
- pouzivat stejne workspace zkratky v kartach i samostatnych oknech: `Ctrl+F` pro hledani, `Ctrl+R` pro obnovu prehledovych vysledku, `Ctrl+O` pro vozidlo/vysledek a `Ctrl+P` pro otevreni resene polozky v casove ose, hledani i terminovych prehledech; v nakladech `Ctrl+P` presune fokus na rozpad vybraneho vozidla a v hlavnim shellu maji kontextove zkratky prednost pred globalnim otevrenim vozidla nebo dokladu
- filtrovat evidencni seznamy `Historie`, `Tankovani`, `Pripominky`, `Plan udrzby` a `Doklady` vlastnim rychlym hledanim; tlacitko `Vymazat` filtr smaze, vrati fokus do hledani, filtr zachova vyber podle ID a pri prazdnem vysledku vypne akce nad vybranou polozkou
- radit evidencni seznamy `Historie`, `Tankovani`, `Pripominky`, `Plan udrzby` a `Doklady` pres pristupne ovladace `Radit` a `Sestupne`; posledni sloupec i smer razeni se ukladaji do nastaveni datove sady
- mazat rychle hledani stejnym tlacitkem `Vymazat` i v prehledovych workspacech `Casova osa`, `Globalni hledani`, `Audit`, `Naklady`, `Blizici se terminy` a `Propadle terminy`; po smazani se fokus vrati do prislusneho hledani
- pouzivat kontextove editacni zkratky v evidencnich workspacech: `Ctrl+N` pro novou polozku a `Ctrl+U` nebo `F2` pro upravu vybrane polozky oteviraji samostatny editorovy dialog; `Ctrl+S` uklada az v dialogu a v dokladech `Ctrl+O` / `Ctrl+Shift+O` oteviraji prilohu nebo slozku z prehledu
- přidat, upravit nebo odstranit položku přímo na kartách Detail, Historie, Tankování, Připomínky, Údržba a Doklady; tlačítko `V okně` zůstává k dispozici
- chranit editory evidenci vlastnim svislym scrollem a prehledy `Dashboard` a `Naklady` celostrankovym scrollem, aby vetsi systemove pismo nebo mensi viewport neschovaly spodni obsah
- otevrit modalni `Nastaveni`, `O programu` a `Zkontrolovat aktualizace` primo z desktop shellu
- ridit dostupnost `Minimalizovat na listu` z viewmodelu podle podpory tray a v nastaveni zneaktivnit intervalova pole, pokud nejsou zapnute pravidelne automaticke zalohy
- ovladat `Nastaveni` klavesnici: `Ctrl+S` ulozi, `Ctrl+B` ulozi a vytvori zalohu ihned, `Esc` zavre dialog bez ulozeni
- ovladat app-level dialogy a akce konzistentne klavesnici: `O programu` ukazuje bezny souhrn aplikace, autora `by Vlcek apps` a verzi vcetne kanalu, technickou diagnostiku schovava pod `Zobrazit diagnosticka data`, ma `Ctrl+O` pro release poznamky, `Ctrl+K` pro podekovani autorovi, `Ctrl+Shift+C` pro zkopirovani diagnostiky, pristupny stav vysledku kopirovani a `Esc` pro zavreni; `Nahlasit zpetnou vazbu` otevre bezpecne predvyplneny GitHub issue a potvrzovaci dialogy, kontrola aktualizaci, upozorneni i tray akce maji `Esc` pro bezpecne zavreni bez nove akce
- otevrit pristupne `Akce Vehimapu na liste` z menu `Aplikace` nebo zkratkou `Ctrl+Shift+Y`, aby screen-reader-first cesta nezacinala v nativnim kontextovem menu oznamovaci oblasti, ktere nemusi pri otevreni spolehlive ohlasit fokus
- spustit stejnou instalaci znovu bez vytvoreni druhe instance: stable, beta a nightly maji oddeleny single-instance zamek a opakovane spusteni stejneho kanalu obnovi bezici hlavni okno z listy
- ukoncit aplikaci z menu `Soubor` pres polozku `Konec` i z menu `Aplikace`, aby F10 tok odpovidal klasickemu desktopovemu rozvrzeni i AHK parite
- generovat a testovat autostart zaznamy pro Linux `.desktop` a macOS LaunchAgent vcetne bezpecneho escapovani cest, argumentu a XML znaku
- otevirat soubory a slozky pres oddelene vetve multiplatformniho launcheru; slozky jdou na Windows pres `explorer.exe`, na macOS pres `open` a na Linuxu pres `xdg-open`
- spustit okamzitou automatickou zalohu a otevrit slozku `data/auto-backups` primo z menu `Soubor` i z pristupneho tray okna; tyto datove akce se vypinaji pri rozpracovane editaci stejne jako export/import zalohy
- pouzivat `Rychle akce` pro nejblizsi TK, zelenou kartu, vlastni pripominku, servisni udrzbu a doklady i pro filtrovanou kontrolu techto terminu v prehledech; `Zkontrolovat ZK` otevira i vozidla bez vyplnene zelene karty a menu polozky bez aktualniho cile jsou neaktivni
- otevrit z pristupneho tray akcniho okna hlavni okno, dashboard, blizici se terminy, propadle terminy, nejblizsi TK/ZK/pripominku/servis/doklad, filtrovanou kontrolu techto oblasti, tiskovy prehled, export/import zalohy, okamzitou automatickou zalohu, slozku automatickych zaloh, export kalendare, znovunacteni dat, nastaveni, O programu, kontrolu aktualizaci nebo ukoncit aplikaci; nativni tray menu zustava jen kratka pohodlna nabidka `Zobrazit Vehimap`, `Otevrit dashboard`, `Ukoncit Vehimap`, zatimco pristupna cesta vede pres `Aplikace -> Akce na liste` nebo `Ctrl+Shift+Y`
- v background snapshotu pro tray tooltip a oznameni uprednostnit akutni terminy pred obecnym auditem dat, aby propadle nebo blizici se TK/ZK/pripominky/servis/doklady nezapadly za mene nalehavym datovym nedostatkem
- testovat desktopova oznameni bez vazby na OS runneru: Windows vetev pouziva balonkove oznameni a ne-Windows vetev pristupne inline okno
- pamatovat posledni desktopove oznameni v nastaveni datove sady po dnech, aby se stejny akutni termin neoznamoval opakovane pri kazde background kontrole; zmena reminder nastaveni a obnoveni zalohy historii resetuji
- po probuzeni Windows zachytit systemovy resume signal a po stejne kratke prodleve jako AHK znovu spustit background kontrolu terminu, tooltipu a automatickych zaloh; na ostatnich platformach zatim zustava bezpecny no-op fallback
- hlidat desktop UI zdroje proti typickym mojibake znakum, aby se poskozena UTF-8 diakritika nevratila do pristupnych nazvu ani textu pro ctecky obrazovky
- vest `dotnet/docs/ACCESSIBILITY.md` jako Avalonia accessibility checklist s jasnym stavem `accessibility-oriented / pre-conformance`, dokumentovanymi keyboard/focus vyjimkami a odkazy na oficialni Avalonia pravidla
- ukladat rucni screen-reader dukazy do `dotnet/docs/accessibility-evidence/`, aby pozdejsi ACR/VPAT audit nebyl rekonstruovan az z pameti
- staticky hlidat, ze interaktivni Avalonia prvky vcetne `MenuItem` a kartovych `RadioButton` maji stabilni `AutomationId` a lidske pristupne jmeno a ze nove rucni `KeyDown` handlery nevzniknou bez vedome dokumentovane vyjimky
- staticky hlidat, ze vsechny nadpisy s `AutomationProperties.HeadingLevel` maji stabilni `AutomationId` a pristupne jmeno, nejen hlavni nadpisy samostatnych oken
- staticky hlidat, ze dulezite informacni `TextBlock` prvky s `AutomationId` maji explicitni `AutomationProperties.Name`, hlavne u diagnostiky a podpory
- staticky hlidat, ze kopirovatelne `SelectableTextBlock` hodnoty s `AutomationId` vystavuji popisek i aktualni hodnotu pres `*AccessibleName` binding
- staticky hlidat, ze podminene vypnuta nastaveni pres `AutomationProperties.HelpText` vysvetluji, ktera volba je znovu aktivuje
- staticky hlidat live regiony u stavovych, chybovych a prubehovych textu, jeden hlavni nadpis kazdeho samostatneho okna/dialogu a `AccessibilityView=Control` u landmarku podle oficialniho Avalonia accessibility modelu
- udrzovat ACR-ready evidence draft v `docs/accessibility/`; formalni VPAT/ACR lze tvrdit az po dokonceni manualni validace s NVDA/Narratorem, keyboard-only, forced colors a skalovanim
- staticky hlidat, ze menu zkratky viditelne pres `InputGesture` jsou vystavene i jako `AutomationProperties.AcceleratorKey` a ze progress bary maji citelny nazev, ID i napovedu
- staticky hlidat, ze seznamove polozky s `AccessibleLabel` maji `AutomationProperties.ItemType` a ze `AutomationProperties.ItemStatus` pouzivaji jen skutecne stavove, prioritni nebo dostupnostni vlastnosti
- staticky hlidat, ze runtime povinna editorova pole vystavuji `AutomationProperties.IsRequiredForForm` a volitelna pole se za povinna nevydavaji
- staticky hlidat, ze pole s `PlaceholderText` maji stejnou instrukci i v `AutomationProperties.HelpText`, protoze placeholder je vizualni napoveda a ctecka se na nej nemuze spolehlive spolehnout
- staticky hlidat, ze destruktivni nebo datove nahrazujici akce maji `AutomationProperties.HelpText` s jasnym dopadem akce, nejen kratky popisek tlacitka
- drzet globalni `AutomationProperties.HelpText` pro `ComboBox`, aby rozbalovaci seznamy konzistentne hlasily ovladani sipkami a vyber hodnoty
- registrovat sdilenou keyboard guard vrstvu na top-level oknech s vlastnimi zkratkami, aby `TextBox` kurzorove klavesy a `ComboBox` otevreni sipkami nebyly zavisle na nahodnem `e.Source` z control templatu
- drzet docasny `TextBox` live-region fallback pro NVDA, ktery pri kurzorove navigaci oznamuje nazev pole, pozici kurzoru a okolni znak do doby, nez bude nativni Avalonia UIA textova podpora pro nase scenare dostatecna
- vystavovat souhrnne, stavove a detailni texty v hlavnim shellu i workspacech pres explicitni pristupne nazvy a stabilni `AutomationId`, aby je mohly cist screen readery a kontrolovat UI testy
- cist a zapisovat podporovane reminder volby do nastaveni datove sady a respektovat `show_dashboard_on_launch`
- reportovat stejnou verzi jako root `src/VERSION`, vcetne file version pro desktop buildy
- kontrolovat `update/latest.ini` kompatibilne s AHK vetvi a na Windows pripravit automatickou instalaci pres Inno Setup installer; `Vehimap.Updater` zustava fallback pro starsi archivni/portable balicky
- v dialogu kontroly aktualizaci ukazat duvod, proc automaticka instalace neni dostupna, napriklad chybejici updater, nepublikovany build, nepodporovanou platformu nebo nekompletni metadata manifestu
- v dialogu kontroly aktualizaci zobrazit asset URL a SHA-256 hash, aby rucni instalace sla overit bez dohledavani v manifestu
- v dialogu kontroly aktualizaci zkopirovat cely vysledek vcetne verzi, asset URL a SHA-256 do schranky tlacitkem nebo `Ctrl+Shift+C`; vysledek kopirovani se oznami pristupnym stavovym textem
- pri automaticke instalaci ukazat samostatny dialog `Stahovani aktualizace` s progressbarem, stavem overovani a tlacitkem `Zrusit`; po spusteni Inno Setup instalatoru shell pozada runtime o skutecne ukonceni aplikace, aby Vehimap nezustal schovany v tray a neblokoval update
- pri poskozenem lokalnim desktop manifestu preskocit lokalni override a zkusit bezny vzdaleny manifest, aby testovaci soubor v `update/` nezablokoval kontrolu aktualizaci
- pri selhani kontroly aktualizaci, otevreni release poznamek, otevreni assetu nebo spusteni updater helperu udrzet shell bezici a ukazat chybu ve stavovem textu nebo aktualizacnim dialogu
- otevrit modalni export a obnovu dat a pracovat s novym SQLite `.vehimapbak` formatem, zatimco starsi AHK/C# 1.x zalohy zustavaji importovatelne pres legacy parser
- pri obnoveni zalohy pred prepsanim aktualnich dat vytvorit ochrannou kopii SQLite databaze, pripadnych puvodnich TSV/INI souboru i spravovanych priloh v `data/import-backups/<cas>` a po importu ukazat cestu k teto kopii i pocet obnovenych priloh
- pri selhani obnovy `.vehimapbak` zobrazit cestu k zaloze a konkretni parser detail vcetne chybne radky priloh, pokud je problem v attachment sekci
- generovat verzovane release balicky pro `win-x64`, `linux-x64`, `osx-x64` a `osx-arm64`; Windows verejny artefakt je Inno Setup instalator, macOS/Linux zatim zustavaji archivni balicky
- rozlisovat desktop kanaly `stable`, `beta` a `nightly`; na Windows maji vlastni nazev aplikace, update manifest i systemovou datovou slozku
- pripravit publikovany release pro `.NET` desktop tag `dotnet-v<verze>` pres GitHub Actions
- publikovat runtime-specific desktop manifesty `update/latest-dotnet-<rid>.ini`
- udrzet prechodovy alias `update/latest-dotnet-preview-<rid>.ini`, aby se uz vydane preview buildy dokazaly aktualizovat na prvni stabilni desktop release
- spoustet Windows Appium smoke i v CI nad publish buildem desktop release; CI smoke overuje prvni fokus po startu na seznamu vozidel, dostupnost seznamu pres `Tab` z filtru, navrat `Shift+Tab` z vybrane pracovni karty zpet na seznam, app-level menu `Soubor`, menu `Vozidlo`, menu `Rychle akce`, jejich aktualni action-state, vyvolani hlavniho menu pres `F10` bez automatickeho rozbaleni, zavreni menu druhym `F10` zpet na puvodni fokus, rozbaleni nabidky az sipkou dolu, vynechani menu pri beznem `Tab` / `Shift+Tab`, otevreni aktualniho upozorneni z menu `Rychle akce`, otevreni a zavreni app-level dialogu `Nastaveni`, `O programu` vcetne tlacitka `Podekovat autorovi` a `Zkontrolovat aktualizace`, otevreni a zavreni pristupnych tray akci z menu `Aplikace`, otevreni vsech samostatnych pracovnich oken, zavreni workspace pres `Escape`, navigaci z globalniho hledani, casove osy, terminovych prehledu a nakladu, zakladni ulozeni editoru pripominek, dokladu, historie, tankovani a udrzby v samostatnych oknech, navrat `Shift+Tab` z nazvu vozidla na `Zrusit` a potvrzeni pri zavirani rozpracovane editace, ulozeni voleb automatickych zaloh z dialogu `Nastaveni` vcetne okamziteho vytvoreni `.vehimapbak`, ulozeni volby Dashboardu pri startu vcetne validacni chyby, post-create i rucni `Balicek pro vozidlo`, doporucene servisni sablony a potvrzeni `Splneno` z `Planu udrzby` i Dashboardu, zatimco rozsirena sada nad izolovanou portable kopii testuje kopirovani diagnostiky z `O programu`, detailu kontroly aktualizaci i vyresene cesty spravovane prilohy dokladu do systemove schranky a dalsi realne vytvoreni okamzite automaticke zalohy
- kontrolovat historickou migracni paritu AHK modulu pres `dotnet\build\Get-DotnetMigrationParity.ps1`, aby kazdy odstraneny legacy modul mel pojmenovanou .NET evidence vrstvu; nejde uz o release blocker vazany na aktualni stable manifest

## Lokalni build

```powershell
cd dotnet
dotnet restore
dotnet test
dotnet build
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64 -SkipTests
```

Po jednorázovém otestování řešení lze vytvořit celou lokální desktop nightly matici jedním příkazem:

```powershell
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetNightlyMatrix.ps1
```

Skript používá jednu společnou `nightly.local` verzi pro `win-x64`, `linux-x64`, `osx-x64` a `osx-arm64`, testy spustí jen u prvního RID a každý publish samostatně zabalí a ověří. Na Windows jsou macOS/Linux výstupy cross-publish balíčky pro kontrolu obsahu; jejich skutečné spuštění, VoiceOver/Orca a platformní integrace se musí ověřit na nativním systému.

Celou současnou matici včetně Android APK vytvoří:

```powershell
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Build-DotnetLocalNightlies.ps1
```

Linuxový výstup obsahuje ELF apphost a `.so`, macOS výstup Mach-O apphost a `.dylib`. Soubory `.dll` jsou přenosné spravované .NET assemblies a jejich přítomnost je na obou platformách očekávaná; cílovou platformu určuje apphost, runtime metadata a přibalené nativní knihovny. Android se sestavuje odděleně jako `net10.0-android` APK, nikoli přes desktopový RID.

## Release balicky

Lokalni packaging publish vystupu. Windows RID vytvori Inno Setup instalator, ostatni platformy archiv:

```powershell
cd dotnet
dotnet publish .\src\Vehimap.Desktop\Vehimap.Desktop.csproj -c Release -r win-x64 --self-contained true -p:VehimapReleaseChannel=stable -o .\artifacts\stable\win-x64\app
.\build\Package-DesktopRelease.ps1 -PublishDirectory .\artifacts\stable\win-x64\app -RuntimeIdentifier win-x64 -Version (Get-Content ..\src\VERSION).Trim() -OutputDirectory .\artifacts\stable\win-x64\release -Channel stable
```

Balickovaci skript vynechava `.pdb`, pro Windows vytvori per-user Inno Setup instalator a pro ostatni RID archiv, prida `.sha256` a JSON metadata s `runtimeIdentifier`, `channel`, `assetKind`, nazvem balicku, hashem a velikosti. Korenny `favicon.ico` je zdroj ikon pro desktopove EXE, instalator, odinstalaci i zastupce v nabidce Start a na plose. Windows instalator pri update zustava interaktivni a na konci nabidne checkbox `Spustit Vehimap` / `Spustit Vehimap Beta` / `Spustit Vehimap Nightly`; aplikace pred nim stahuje a overuje setup EXE v samostatnem progress dialogu se zrusenim a po spusteni installeru pozada runtime o skutecne ukonceni aplikace misto schovani do tray. V update rezimu Inno pouzije jazyk predchozi instalace, stale vyzada souhlas s licenci, ale preskoci volbu slozky, zkratky/zastupce i stranku pripravenosti, aby aktualizace po licenci rovnou pokracovala instalaci. Generator desktop update manifestu z techto metadat znovu overuje fyzicky hash i velikost balicku, aby manifest nemohl ukazovat na poskozeny nebo zamereny artefakt. Kontrola aktualizaci umi lokalni manifest pouzit jako override, ale pokud je lokalni soubor poskozeny, pokracuje na vzdaleny manifest. Dialog kontroly aktualizaci navic ukazuje, proc je update jen rucni, pokud automaticka instalace neni dostupna, vypise asset URL i SHA-256 pro overeni stazeneho balicku a umi tyto detaily zkopirovat do schranky tlacitkem nebo `Ctrl+Shift+C`.

Lokalni testovaci vystupy jsou rozdelene podle kanalu, aby tester nemusel hledat mezi technickymi artefakty:

- aktualni nightly aplikace: `dotnet\artifacts\nightly\win-x64\app\Vehimap.exe`
- aktualni nightly instalator: `dotnet\artifacts\nightly\win-x64\release\vehimap-desktop-nightly-<verze>-win-x64-setup.exe`
- Linux nightly aplikace a archiv: `dotnet\artifacts\nightly\linux-x64\app\Vehimap` a `dotnet\artifacts\nightly\linux-x64\release`
- macOS Intel nightly aplikace a archiv: `dotnet\artifacts\nightly\osx-x64\app\Vehimap` a `dotnet\artifacts\nightly\osx-x64\release`
- macOS Apple Silicon nightly aplikace a archiv: `dotnet\artifacts\nightly\osx-arm64\app\Vehimap` a `dotnet\artifacts\nightly\osx-arm64\release`
- Android nightly APK: `dotnet\artifacts\nightly\android\app\Vehimap.apk`; verzovaný APK, SHA-256 a metadata jsou v `dotnet\artifacts\nightly\android\release`
- budouci beta aplikace a instalator: `dotnet\artifacts\beta\win-x64\app` a `dotnet\artifacts\beta\win-x64\release`
- budouci stable aplikace a instalator: `dotnet\artifacts\stable\win-x64\app` a `dotnet\artifacts\stable\win-x64\release`

Stare lokalni slozky jako `desktop-preview`, `desktop-release`, `release-readiness`, `win-x64` nebo `nightly-version-check` jsou historicke/technicke vystupy ze starsich skriptu a pri beznem testovani je lze ignorovat.

CI workflow `.github/workflows/dotnet-desktop.yml` umi:

- otestovat `.NET` vetev na Windows
- publikovat self-contained desktop buildy pro Windows, Linux a macOS
- na Linuxu a macOS před nahráním ověřit právo spuštění, strukturu, metadata, SHA-256 a licenční obsah archivu
- sestavit na `macos-15-intel` samostatné ZIPy pro Intel (`osx-x64`) i Apple Silicon (`osx-arm64`) bez čekání na volný ARM64 runner. `Test-DotnetArchiveSmoke.ps1` porovnává cílovou platformu s metadaty a hlavičkami Mach-O v archivu u aplikace, aktualizátoru a knihoven .NET. Kontrola nenahrazuje spuštění na skutečném Macu s Apple Silicon.
- pred commitem update manifestu overit vsechny ctyri RID, ne jen Windows
- zabalit je do verzovanych artefaktu:
  - `vehimap-desktop-stable-<verze>-win-x64-setup.exe`
  - `vehimap-desktop-beta-<verze>-win-x64-setup.exe`
  - `vehimap-desktop-nightly-<verze>-win-x64-setup.exe`
  - `vehimap-desktop-<verze>-linux-x64.tar.gz`
  - `vehimap-desktop-<verze>-osx-x64.zip`
  - `vehimap-desktop-<verze>-osx-arm64.zip`
- pridat ke kazdemu balicku `.sha256` a `.json` metadata
- pri pushi tagu `dotnet-v<verze>` vytvorit publikovany GitHub release
- pri pushi tagu `dotnet-beta-v<verze>` vytvorit prerelease pro beta kanal
- podle denního plánu (02:17 UTC) nebo při ručním spuštění z `main` s kanálem `nightly` po úspěšných kontrolách nahradit průběžnou nightly
- pro nightly pouzit unikatni efektivni verzi `<verze-ze-src/VERSION>-nightly.<run>.<attempt>`, aby updater poznal kazdy vyzadany novy instalator jako skutecne novejsi build
- po release zapsat runtime-specific desktop manifesty do `update/`
- zapsat i prechodove `latest-dotnet-preview-<rid>.ini` aliasy pro uz vydane preview buildy
- pred commitem vygenerovanych manifestu overit vsechny runtime manifesty pres `Test-DotnetPublishedRelease.ps1 -RuntimeIdentifier <rid> -Channel <kanal> -SkipNetwork`; stable navic hlida prechodovy preview alias
- pred uploadem Windows release artefaktu spustit `Test-DotnetInstallerSmoke.ps1`, aby se setup EXE, `.sha256` a JSON metadata overily uz v publish jobu
- na Windows runneru spustit Appium smoke nad publish buildem desktop release vcetne kontroly app-level menu a dostupnosti rychlych akci; CI instaluje WinAppDriver z pevneho MSI assetu se SHA-256 kontrolou misto anonymniho Appium `install-wad` GitHub API dotazu a UI testy spousti izolovanou aplikaci pres WinAppDriver s pracovnim adresarem testovaci kopie; pokud primarni attach selze, fallback dohleda okno pres Appium `Root` UI Automation session a pripoji se pres `appTopLevelWindow`

### Nightly publication policy

**Vehimap .NET Desktop** is scheduled daily at 02:17 UTC on the default branch
(`main`). A successful run publishes the rolling `dotnet-nightly` prerelease
and updates its manifests. The version is `<version>-nightly.<run>.<attempt>`.
For an additional manual build and release, use **Run workflow** on `main` with
`release_channel=nightly` (or `gh workflow run dotnet-desktop.yml --ref main -f release_channel=nightly`).
The rolling tag is an output, not a release trigger. Publication uses the tested
commit SHA rather than the current branch tip, checks the previous remote tag
before moving it, and serializes scheduled and manual nightly runs. Only
`dotnet-nightly` can be replaced. Beta and stable releases require their
existing version tags and are never deleted by the publication job. Release
checks fetch main without tags and query the remote tag refs directly.
See [RELEASE.md](../RELEASE.md) for the operator checklist.

`New-DotnetDesktopReleaseTag.ps1` is for beta/stable promotion only and rejects
`-Channel nightly`. Normal CI checks and local readiness builds do not publish
a GitHub release or update the public manifest.

Pred vytvorenim tagu lze lokalne spustit stejnou release readiness branu:

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetReleaseReadiness.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetWindowsHardening.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetBetaReadiness.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetStableReadiness.ps1 -RuntimeIdentifier win-x64
```

Skript release readiness postavi solution, spusti unit/compat/UI kontrakty, publikuje self-contained desktop build, vytvori release balicek, `.sha256`, JSON metadata a overi odpovidajici update manifest. Vystup uklada do `dotnet\artifacts\<kanal>\<rid>\app` pro spustitelnou aplikaci a do `dotnet\artifacts\<kanal>\<rid>\release` pro instalator, metadata a checksum. Wrappery `Test-DotnetNightlyReadiness.ps1`, `Test-DotnetBetaReadiness.ps1` a `Test-DotnetStableReadiness.ps1` nastavují kanál bez ručního předávání `-Channel`. Readiness kontrola vybira metadata podle presne sestaveneho kanalu, verze a RID, aby starsi lokalni setup ve slozce `release` nemohl ovlivnit installer smoke ani manifest. Pro `stable` se kontroluje `latest-dotnet-win-x64.ini` bez preview odkazu, pro `nightly` se vytvori lokalni prerelease verzi `src/VERSION-nightly.local.<utc>` a kontroluje `latest-dotnet-nightly-win-x64.ini` proti rolling tagu `dotnet-nightly`.

`Test-DotnetWindowsHardening.ps1` je pred-beta wrapper pro Windows stabilizaci: nejdrive vypise release train status, overi historickou migracni paritu, potom spusti cele `dotnet test` a nasledne nightly readiness. Plny instalacni smoke realneho Inno setupu se spousti automaticky jen v GitHub Actions; lokalne se kvuli ochrane existujici instalace stejneho kanalu drzi bezpecne overeni metadat/checksumu, pokud vedome nepridate `-AllowLocalInstallSmoke`. Po dobehu GitHub Actions lze pridat `-VerifyPublishedNightly`, aby stejny skript overil i publikovany nightly manifest a asset.

Pred samotnym hardeningem lze samostatne spustit i migracni parity kontrolu:

```powershell
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Get-DotnetMigrationParity.ps1 -FailOnBlockers
```

Kontrola nic nemeni. Udrzuje historickou mapu odstranene AHK vetve na konkretni .NET evidence soubory, aby bylo i po retirement commitu jasne, ktery legacy modul nahradila ktera .NET vrstva.

Samotne vytvoreni release tagu je oddelene do bezpecneho skriptu. Ve vychozim rezimu zkontroluje cisty `main`, shodu s `origin/main`, neexistujici tag a spusti release readiness branu; tag na GitHub odesle jen s explicitnim `-Push`.

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\New-DotnetDesktopReleaseTag.ps1 -RuntimeIdentifier win-x64 -DryRun -SkipReadiness
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\New-DotnetDesktopReleaseTag.ps1 -RuntimeIdentifier win-x64 -Channel stable
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\New-DotnetDesktopReleaseTag.ps1 -RuntimeIdentifier win-x64 -Channel stable -Push
```

Prvni prikaz je rychla sucha kontrola bez tagu a bez dlouhe readiness brany. Potom zvolte bud druhy prikaz pro vytvoreni lokalniho anotovaneho tagu `dotnet-v<verze>`, nebo treti prikaz pro vytvoreni tagu a jeho okamzite odeslani na GitHub po uspesne readiness brane.

Pro rychlou lokalni kontrolu nightly pred rucnim workflow dispatch staci:

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64
```

Wrapper vola stejnou release readiness branu s kanalem `nightly`, takze se overi skutecny nightly nazev instalatoru, metadata, hash, velikost, `asset_kind=installer`, `channel=nightly`, manifest pro rolling release `dotnet-nightly` a u Windows balicku i setup EXE pres installer smoke bez tiche instalace.

Windows instalator lze po vytvoreni balicku overit samostatnym smoke skriptem. Bez `-Install` se kontroluji jen soubory, metadata a SHA-256; s `-Install` skript provede tichou instalaci do izolovane slozky, vytvori vedle EXE portable `data`, kratce spusti aplikaci a zase ji odinstaluje.

```powershell
cd dotnet
$release = Get-ChildItem .\artifacts\nightly\win-x64\release\*.json | Select-Object -First 1
$installer = Join-Path $release.DirectoryName ((Get-Content -Raw $release.FullName | ConvertFrom-Json).packageFile)
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetInstallerSmoke.ps1 -InstallerPath $installer -PackageMetadataPath $release.FullName
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetInstallerSmoke.ps1 -InstallerPath $installer -PackageMetadataPath $release.FullName -Install
```

Stejny plny instalacni smoke lze spustit primo v release readiness brane. Pozor: na lokalnim PC muze realna Inno instalace se stejnym `AppId` prepsat uninstall registr a zastupce existujici nightly/beta/stable instalace. Pouzivejte ho bez dalsiho potvrzeni jen v CI nebo ve VM; lokalne pridejte `-AllowLocalInstallSmoke`, pokud riziko vedome prijimate.

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64 -InstallSmoke -AllowLocalInstallSmoke
```

Podepisovani Windows instalatoru se nastavuje bez Inno GUI pres promennou prostredi `VEHIMAP_INNO_SIGNTOOL_COMMAND`. Hodnota musi byt Inno sign tool command s placeholderem `$f`, napr. volani `signtool.exe sign ... $f`; pokud neni nastavena, build zustane nepodepsany a dal projde bez certifikatu.

Při první instalaci kanálu ve Windows se vybraný jazyk předává souborem `installer-preferences.json`, nikoli přes `settings.ini`. Při startu smí tato volba změnit pouze `app/language`; oddělovače, jednotky a měna se doplní, jen když chybí. Český profil používá kilometry, litry, desetinnou čárku, žádný oddělovač tisíců a CZK. Anglický profil používá míle, US galony, desetinnou tečku, čárku pro tisíce a USD. **Aktualizace existující instalace nový soubor nevytváří.** Dřívější jazyk průvodce proto nepřepíše jazyk zvolený v aplikaci ani znovu nevynuluje historii oznámení.

## Promotion tok nightly -> beta -> stable

Bezny vyvoj jde pres tri oddelene kanaly:

- `nightly`: rolling prerelease `dotnet-nightly`, vhodny pro prubezne testovani odvaznych zmen.
- `beta`: verzovany prerelease `dotnet-beta-v<verze>`, povyseny z nightly po zakladnim overeni.
- `stable`: publikovany release `dotnet-v<verze>`, povyseny z beta po realnem testovani.

Branch model je zamerne jednoduchy: dlouhodobe existuje jen `main`. Nightly, beta a stable nejsou oddelene vetve, ale release kanaly nad konkretnimi commity z `main`, oddelene tagy, manifesty, instalatory, AppId a systemovou datovou slozkou. Trvale vetve `beta` a `stable` zatim nezavadet; kratkodobou vetev `release/<verze>` zalozit jen vyjimecne, pokud by bylo potreba udrzovat starsi beta/stable kandidat a soucasne uz rozjet dalsi velke nightly zmeny.

Po vytvoreni beta tagu plati kratky release freeze pro `main`: do stable smi jit jen P0/P1 opravy, dokumentace, release tooling nebo bezpecne overovaci opravy. Nove funkce pockaji az po stable. Pokud beta najde zasadni blocker, oprava jde nejdrive do `main`, potom se zvysi `src/VERSION` a vyda se nova beta s novym tagem; existujici `dotnet-beta-v<verze>` tag se neprepisuje. P2 a drobnosti se odlozi po stable, pokud nejsou vyslovene nutne pro release.

Pred povysenim spustte promotion gate. Nic netaguje ani nemaze, jen zkontroluje stav repozitare a rekne presny dalsi prikaz:

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetReleasePromotion.ps1 -TargetChannel beta -RuntimeIdentifier win-x64 -FailOnBlockers
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetBetaReadiness.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\New-DotnetDesktopReleaseTag.ps1 -RuntimeIdentifier win-x64 -Channel beta -Push

powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetReleasePromotion.ps1 -TargetChannel stable -RuntimeIdentifier win-x64 -FailOnBlockers
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetStableReadiness.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\New-DotnetDesktopReleaseTag.ps1 -RuntimeIdentifier win-x64 -Channel stable -Push
```

Beta promotion vyzaduje existujici rolling tag `dotnet-nightly` i publikovany `update/latest-dotnet-nightly-win-x64.ini` manifest s ocekavanou nightly prerelease verzi, kanalem, hashem, velikosti a odkazem na release asset. Stable promotion stejne vyzaduje existujici beta tag `dotnet-beta-v<verze>` i publikovany beta manifest a predpoklada testerskou vlnu bez P0/P1 blockeru. Tagovaci skript pro `beta` a `stable` vola promotion gate automaticky pred release readiness branou, takze nejde omylem preskocit proces `nightly -> beta -> stable`. Promotion gate po uspesne kontrole vypise i doporuceny wrapper pro lokalni readiness daneho kanalu, aby se beta/stable pred tagem overovaly stejnou cestou jako nightly.

Po dobehnuti GitHub Actions release workflow lze stabilni i nightly kanal overit jednim post-release skriptem:

```powershell
cd dotnet
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Get-DotnetReleaseTrainStatus.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetPublishedNightly.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetPublishedBeta.ps1 -RuntimeIdentifier win-x64
powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\build\Test-DotnetPublishedStable.ps1 -RuntimeIdentifier win-x64
```

Release train status nic netaguje ani nepublikuje. Jen shrne lokalni artefakty `nightly`, `beta` a `stable`, existenci manifestu v `update/`, dostupnost release skriptu, remote tagy a na konci vypise dalsi doporuceny krok. Kanalove wrappery `Test-DotnetPublishedNightly.ps1`, `Test-DotnetPublishedBeta.ps1` a `Test-DotnetPublishedStable.ps1` jen volaji spolecny `Test-DotnetPublishedRelease.ps1` se spravnym kanalem, aby pri rucni kontrole neslo omylem overovat spatny manifest. Nightly wrapper kontroluje `latest-dotnet-nightly-win-x64.ini`, rolling tag `dotnet-nightly`, prerelease verzi, release notes URL, dostupnost assetu, SHA-256, velikost assetu a `channel=nightly`. Stable wrapper navic zkontroluje prechodovy `latest-dotnet-preview-win-x64.ini`. Pokud je potreba jen offline kontrola po commitu manifestu, pridejte `-SkipNetwork`.

AHK aplikace, runtime knihovny a puvodni testy jsou z repozitare odstranene, proto uz release tok nema samostatnou AHK retirement gate. `Get-DotnetMigrationParity.ps1` zustava jako historicky auditni dukaz pokryti a `Vehimap.Storage.Legacy` jako read-only vstup pro migraci dat 1.x a import starych zaloh.
