# CaptureLE

Capture d'écran façon Snagit pour Windows 11 : capture d'une zone, retouche (flou, remplissage), copier / enregistrer.

![Fenêtre de capture](docs/images/capture.png)

![Editor](docs/images/editor.png)

## Utiliser

- Lancer `CaptureLE.exe` : icône dans la zone de notification + fenêtre de capture.
- **Impr. écran** (modifiable dans la fenêtre de capture) : l'écran se fige, tracer la zone. Échap ou clic droit annule.
- Mode (Zone, Fenêtre, Plein écran) choisi dans la fenêtre de capture ou dans la barre en haut de l'écran figé.
- **Capture défilante** (mode Fenêtre) : survoler la fenêtre, cliquer la flèche orange du bas (page entière) ou de droite.
  CaptureLE remonte au début, fait défiler avec la molette et assemble les images ; Échap arrête et garde ce qui est pris.
- **Retardateur** (décompte en bas à droite, un clic dessus arrête) :
  *Délai* attend 1 à 60 s avant de figer l'écran (le temps d'ouvrir un menu) ;
  *Intervalle* reprend la zone choisie toutes les N secondes jusqu'à l'arrêt, les captures arrivent à la fin ;
  *Planifier* fait choisir la zone tout de suite et la prend à l'heure dite (aujourd'hui, sinon demain).
- Options : *Capturer le pointeur*, *Ouvrir l'Editor après capture* (« Copier aussi dans le presse-papiers » et « Ajouter au dossier temporaire » fonctionnent même sans l'Editor ; sans aucune destination, la capture est bloquée), *Lancer au démarrage de Windows*.
- Editor : Sélection, Flèche, Texte, Légende, Forme, Surligneur, Flou, Remplissage, Étape, et dans **Plus** : Loupe, Projecteur, Stylo, Gomme, Tampon, Déplacement, Recadrer, Découper, Image, Effets, Saisir le texte (OCR), Masquage intelligent, Simplifier. Détail : `docs/outils-editor.md`.
  `Ctrl+C` copier, `Ctrl+S` enregistrer (PNG / JPG), `Ctrl+Z` / `Ctrl+Y`, `Suppr` supprime l'objet sélectionné, `Ctrl+molette` zoom.
- Erreurs inattendues : `%LocalAppData%\CaptureLE\erreurs.log`.
- Si Impr. écran est pris par Windows : Paramètres > Accessibilité > Clavier > désactiver « Utiliser Impr. écran pour ouvrir la Capture d'écran », ou choisir un autre raccourci.

Réglages : `%AppData%\CaptureLE\settings.json`.

## Développer

```
dotnet test
dotnet run --project src/CaptureLE
dotnet publish src/CaptureLE -c Release -r win-x64 --self-contained false -o publish
```

Signer (certificat SARL IN SET, SimplySign Desktop connecté) : `.\sign.ps1` après la publication.

Installateur signé (Inno Setup 6, SimplySign connecté) : `.\setup.ps1` publie, signe et produit `installer\Output\CaptureLE-Setup-<version>.exe`.
Installation par utilisateur sans droits administrateur ; propose le téléchargement du runtime .NET 10 Desktop s'il manque.

Nécessite le runtime .NET 10 Desktop et Windows 10 1809+ (OCR : langue installée dans Windows).

## Licence

[GNU Affero General Public License v3.0](LICENSE). © SARL IN SET.
