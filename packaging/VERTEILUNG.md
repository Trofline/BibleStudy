# Verteilung – was vorbereitet ist und was Elias tun muss

Nichts davon wurde abgeschickt. Alles hier ist Vorbereitung; die Schritte nach außen macht Elias selbst.

| Kanal | Stand | Nächster Schritt (Elias) |
|---|---|---|
| **winget** | Noch **nicht** in winget (`winget search Trofline.BibleStudy` findet nichts, Stand 2.12.2026). Offen: Pull Request [microsoft/winget-pkgs#484309](https://github.com/microsoft/winget-pkgs/pull/484309) „New package … 1.9.19“ vom 19.11. (CLA erledigt). Manifeste der aktuellen Version liegen in `packaging/winget/<version>/`. Danach übernimmt `.github/workflows/winget.yml` jede neue Version von selbst. | Im PR #484309 nachsehen, ob ein Label wie `Needs-Author-Feedback` oder ein Validierungsfehler dransteht, und darauf antworten. Nach dem Merge einmal: Secret `WINGET_TOKEN` (klassischer Token, Scope `public_repo`) im Repo anlegen; Fork `Trofline/winget-pkgs` behalten (nicht löschen, sonst schließt sich der PR wie #468401) |
| **Scoop** | `packaging/scoop/biblestudy.json` (portable Version, `persist: Data`) | Eigenes Repository `scoop-bucket` anlegen, Datei in `bucket/` legen, `scoop bucket add` testen |
| **Flathub** | `packaging/flatpak/io.github.Trofline.BibleStudy.yml` (Entwurf, ungetestet) | Auf Linux mit `flatpak-builder` bauen; `metainfo.xml`, `.desktop`, Icon und Screenshots ergänzen; Pull Request an `flathub/flathub` |
| **Code-Signierung (SignPath Foundation)** | Antrag für Open-Source-Projekte: https://signpath.org/ → „Apply“ | Antrag stellen (Projektname, GitHub-Link, Lizenz, Beschreibung, Build über GitHub Actions nötig → `release.yml` ist vorbereitet) |
| **Microsoft Store** | Live als „BibleStudy Desktop“ (ID `9NLZBTT5T733`, https://apps.microsoft.com/detail/9NLZBTT5T733), letzte Einreichung 1.9.19. MSIX baut das lokale `build-msix.ps1` (nur auf Elias’ PC). Texte für 2.0.0: `packaging/store/` | Beim Release 2.0.0: `build-msix.ps1 -Version 2.0.0`, im Partner Center neue Einreichung mit dem MSIX, Texte und Screenshots aus `packaging/store/` |

Hinweis: Die winget-Prüfsumme gilt nur für die jeweilige Setup-Datei. Sobald BibleStudy in winget ist, setzt der Workflow `winget.yml` Version, URL und Prüfsumme bei jedem vollen Release selbst (Vorab-Releases nicht). Scoop kann das über `autoupdate` selbst.
