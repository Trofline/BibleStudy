# Verteilung – was vorbereitet ist und was Elias tun muss

Nichts davon wurde abgeschickt. Alles hier ist Vorbereitung; die Schritte nach außen macht Elias selbst.

| Kanal | Stand | Nächster Schritt (Elias) |
|---|---|---|
| **winget** | Aufgegeben (7.12.2026): Die winget-Maintainer haben den Neuer-Paket-PR microsoft/winget-pkgs#484309 wochenlang nicht bearbeitet, er ist geschlossen. Keine Manifeste mehr im Repo. | Nichts |
| **Scoop** | `packaging/scoop/biblestudy.json` (portable Version, `persist: Data`) | Eigenes Repository `scoop-bucket` anlegen, Datei in `bucket/` legen, `scoop bucket add` testen |
| **Flathub** | `packaging/flatpak/io.github.Trofline.BibleStudy.yml` (Entwurf, ungetestet) | Auf Linux mit `flatpak-builder` bauen; `metainfo.xml`, `.desktop`, Icon und Screenshots ergänzen; Pull Request an `flathub/flathub` |
| **Code-Signierung (SignPath Foundation)** | Antrag für Open-Source-Projekte: https://signpath.org/ → „Apply“ | Antrag stellen (Projektname, GitHub-Link, Lizenz, Beschreibung, Build über GitHub Actions nötig → `release.yml` ist vorbereitet) |
| **Microsoft Store** | Live als „BibleStudy Desktop“ (ID `9NLZBTT5T733`, https://apps.microsoft.com/detail/9NLZBTT5T733), letzte Einreichung 1.9.19. MSIX baut das lokale `build-msix.ps1` (nur auf Elias’ PC). Texte und Screenshots für 2.0.0: `packaging/store/` | Beim nächsten Store-Update: MSIX bauen, im Partner Center neu einreichen, Texte und Screenshots aus `packaging/store/` |

Hinweis: Scoop kann Version, URL und Prüfsumme über `autoupdate` selbst nachziehen.
