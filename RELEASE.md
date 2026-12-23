# Vydávání Vehimapu pro počítače

Pro uživatele jsou určeny [český návod](README.md) a [anglický návod](README.en-US.md). Tento postup je určen správcům vydání. Původní `build/release.ps1` není postup pro .NET aplikaci.

## Před vydáním

Verze vychází ze `src/VERSION`. Z kořene repozitáře v PowerShellu 7 na Windows:

```powershell
dotnet test dotnet/Vehimap.sln -c Release
./dotnet/build/Test-DotnetStorageNightlyGate.ps1 -RuntimeIdentifier win-x64
./dotnet/build/Test-DotnetNightlyReadiness.ps1 -RuntimeIdentifier win-x64
./dotnet/build/Test-DotnetLicenseCompliance.ps1 -PublishDirectory dotnet/artifacts/nightly/win-x64/app
```

Lokální sestavení nic nevydává. Spustitelný soubor je `dotnet/artifacts/nightly/win-x64/app/Vehimap.exe`. Zkontrolujte také [otevřené body před betou](dotnet/docs/PRE-BETA-AUDIT.md).

## Veřejná nightly

Workflow [Vehimap .NET Desktop](.github/workflows/dotnet-desktop.yml) běží denně ve 02:17 UTC. Mimořádné vydání spouštějte pouze po ověření, že požadovaný commit je na `main`:

```powershell
gh workflow run dotnet-desktop.yml --ref main -f release_channel=nightly
```

Zkontrolujte testy, UI smoke, balíčky Windows x64, Linux x64 a macOS x64/arm64, vydání a zápis manifestů. Tag `dotnet-nightly` musí ukazovat na sestavovaný commit, ne na pozdější commit s manifesty. Zdrojový kód konkrétního vydání lze dohledat také přes SHA běhu.

Po dokončení načtěte změny do čisté větve `main` a ověřte veřejný instalátor:

```powershell
git pull --ff-only --no-tags origin main
./dotnet/build/Test-DotnetPublishedNightly.ps1 -RuntimeIdentifier win-x64
git ls-remote --tags origin refs/tags/dotnet-nightly
```

## Beta a stabilní vydání

Nejsou součástí vydání nightly. Před povýšením použijte `Get-DotnetReleaseTrainStatus.ps1` a `Test-DotnetReleasePromotion.ps1` s odpovídajícím cílovým kanálem. Postup a ověření najdete ve [vývojářském návodu](dotnet/README.md). Již vydané verze bety a stabilní verze nepřepisujte.

## Licence

Vehimap: `GPL-3.0-or-later`, copyright (C) 2026 Pavel Vlček. Každý binární balíček musí obsahovat `LICENSE`, `COPYING`, `COPYRIGHT-NOTICE.txt`, [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) a složku `LICENSES/`. Viz [kontrolní seznam balení](docs/licensing/RELEASE-PACKAGING-CHECKLIST.md).
