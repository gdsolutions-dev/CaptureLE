# Outils de l'Editor

## Ce que CaptureLE propose (au 2026-10-26)

Poignées autour du canevas, quel que soit l'outil : vers l'intérieur elles recadrent, vers l'extérieur elles agrandissent le canevas (transparent) ; les objets restent modifiables.

### Barre d'outils

| Outil | Ce qu'il fait |
|-------|---------------|
| Sélection | Choisir un objet, le déplacer, tirer ses coins ou ses poignées (bouts de flèche, pointe de légende), Suppr. Double-clic sur un texte ou une légende pour modifier son texte. Le panneau de droite montre les réglages de l'objet. Un objet déplacé ou posé hors de l'image agrandit le canevas (transparent). |
| Flèche | Couleur, épaisseur, bouts (ligne, →, ↔), pointillés, opacité, ombre, styles rapides |
| Texte | Saisie dans l'image. Clic : largeur automatique ; glisser : largeur fixe. Police, taille, gras, italique, alignement, couleur, fond, contour des lettres, ombre, styles rapides |
| Légende | Bulle avec pointe (réglable avec Sélection) et texte centré. Forme, remplissage, contour, texte, ombre, styles rapides |
| Forme | Rectangle, arrondi ou ellipse : contour, remplissage, épaisseur, opacité, ombre, styles rapides |
| Surligneur | Teinte façon fluo, le texte reste lisible |
| Flou | Lisse ou pixelisé, intensité |
| Remplissage | Pot de peinture avec tolérance, transparent possible |
| Étape | Pastilles numérotées (1/A/a), renumérotées automatiquement, styles rapides |

### Menu « Plus »

| Outil | Ce qu'il fait |
|-------|---------------|
| Loupe | Cercle ou rectangle qui grossit (125 à 800 %) la zone en dessous, avec contour |
| Projecteur | Garde une zone nette, assombrit ou floute le reste |
| Stylo | Tracé à main levée, lissé |
| Gomme | Rend transparent ce qui est sous le tracé |
| Tampon | 10 pictogrammes vectoriels : validé, refusé, attention, info, question, important, étoile, cœur, flèche, ajouter |
| Déplacement | Découpe une zone de la capture et la rend déplaçable. Le trou est comblé par la couleur environnante ou laissé transparent. |
| Recadrer | Garde la zone tracée |
| Découper | Retire une bande verticale ou horizontale et recolle les bords |
| Image | Pivoter de 90°, miroir horizontal ou vertical, redimensionner l'image (px ou %), redimensionner le canevas (taille + position de l'image, ajout transparent) |
| Effets | Bordure, bords déchirés, noir et blanc, filigrane, ombre portée (appliquée à la copie et à l'enregistrement) |
| Saisir le texte | Reconnaissance du texte (OCR intégré à Windows) d'une zone ou de toute l'image, copié dans le presse-papiers |
| Masquage intelligent | Repère par OCR les e-mails, téléphones, adresses web, IBAN, cartes bancaires et adresses IP, puis les pixelise |
| Simplifier | Remplace chaque ligne de texte par une barre (style maquette) |

Toutes les actions s'annulent avec Ctrl+Z. Les opérations sur l'image (Recadrer, Découper, Image) intègrent d'abord les annotations dans l'image ; Ctrl+Z les rend à nouveau modifiables.

## Limites connues

- **Masquage intelligent et Simplifier** reposent sur l'OCR de Windows. Ils ne voient que le texte, pas les autres éléments d'interface, et peuvent en oublier : vérifier le résultat.
- **Déplacement** : la zone se choisit à la main. Il n'y a pas de détection automatique des boutons ni de reconstitution « intelligente » du fond.
- **Favoris** (barre d'outils personnalisable) : non repris. Les styles rapides en couvrent l'essentiel.
- **L'ombre portée** n'apparaît pas dans l'Editor, seulement à la copie et à l'enregistrement : elle agrandit l'image.
