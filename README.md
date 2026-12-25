# Boussole

Un bureau plus grand que ton écran. Boussole range tes fenêtres sur cinq écrans disposés en croix : ton écran est
une vue sur ce plan, que tu fais glisser au clavier ou à la souris.

### [⬇ Télécharger Boussole pour Windows](https://github.com/LcsDtz/boussole/releases/latest/download/Boussole.exe)

Un seul fichier d'environ 62 Mo, pour Windows 10 ou 11. [Comment l'installer](#installer).

![Démonstration de Boussole](docs/demo.gif)

La démonstration ne montre rien d'un vrai PC : la carte, le défilement et les questions sont ceux de Boussole, le
bureau et les applications sont inventés.

## Installer

Il faut Windows 10 ou 11 (64 bits), et rien d'autre. Seul Windows 11 a été essayé.

1. [Télécharge `Boussole.exe`](https://github.com/LcsDtz/boussole/releases/latest/download/Boussole.exe). Si le
   navigateur le met de côté comme « pas couramment téléchargé », ouvre le menu **⋯** à côté du fichier, puis
   **Conserver**.
2. Double-clique sur le fichier téléchargé. Si Windows affiche « Windows a protégé votre ordinateur », c'est que le
   programme n'est pas signé : **Informations complémentaires**, puis **Exécuter quand même**.
3. Une présentation s'ouvre. Choisis **Installer** (menu Démarrer, icône sur le Bureau et démarrage avec Windows au
   choix) ou **Utiliser sans installer**. Aucun droit d'administrateur n'est demandé.

Pour mettre à jour : ferme Boussole, lance le nouveau `Boussole.exe` et clique sur **Mettre à jour**.
Pour désinstaller : Paramètres de Windows > Applications > Applications installées > Boussole. Tes scènes sont
gardées, sauf si tu demandes à les effacer.

<img src="docs/bienvenue.png" alt="La présentation au premier lancement" width="420">

## Utiliser

1. Ouvre tes applications, puis Boussole : la carte des cinq écrans apparaît.
2. Clique sur **+ Ajouter** sur un écran et choisis une fenêtre.
3. Glisse d'un écran à l'autre.

| Raccourci d'origine | Effet |
|---|---|
| Ctrl+Alt + flèches, appui bref | avancer d'un cran (un demi-écran par défaut) |
| Ctrl+Alt + flèches, maintenues | faire défiler, et s'arrêter où l'on relâche |
| Ctrl+Alt+Maj + flèches | avancer d'un écran entier d'un coup |
| Ctrl+Alt + Origine | revenir au milieu |
| Ctrl+Alt + L | verrouiller ou libérer le milieu |
| Ctrl+Alt + F1 à F5 | charger une scène |
| Ctrl+Alt + Fin | afficher ou cacher la carte |

Chacun se change avec **Modifier les raccourcis…**.

![La carte, en clair](docs/carte-claire.png)

### La carte

| Geste sur une mini-fenêtre | Effet |
|---|---|
| glisser | la déplacer, même d'un écran à l'autre |
| tirer un bord ou un coin | la redimensionner |
| bouton son, en haut à gauche | régler le volume |
| croix, en haut à droite | fermer l'application |
| double-clic | aller la voir |
| clic droit | tailles toutes prêtes, envoyer ailleurs, retirer du plan sans fermer |

- Le cadre en pointillé montre ce que ton écran affiche.
- **Verrouiller** (écran du centre) : le milieu reste en place, les côtés glissent **par-dessus**.
- **Désactiver** (chaque côté) : on n'y va plus et rien ne passe par ce bord. Utile avec un second écran.
- **Tout remettre comme avant** rend à chaque fenêtre sa place d'origine et vide les cinq écrans, sans rien fermer.
  Fermer Boussole rend aussi les places, mais garde le plan.

Cliquer sur une application rangée dans la barre des tâches, ou la choisir avec Alt+Tab, fait glisser jusqu'à elle.

### Les scènes

Cinq emplacements sous le titre, par exemple « Travail », « Jeu » ou « Stream ».

- Un clic sur un emplacement libre enregistre, sous le nom que tu choisis, la disposition actuelle : la place et la
  taille des fenêtres sur les cinq écrans, le verrou du milieu et les côtés désactivés.
- Un clic sur une scène la met en place. Les fenêtres qui n'en font pas partie sont réduites.
- La disquette remplace la scène par la disposition actuelle ; **⋯** la renomme ou la vide.

S'il manque des applications, Boussole demande **Ouvrir les applications ?** Avec **Oui**, elle les lance et les met
à leur place. Avec **Non**, chacune prendra sa place quand tu l'ouvriras.

<img src="docs/ouvrir-les-applications.png" alt="La question posée quand des applications ne sont pas ouvertes" width="420">

**Navigateurs.** Chrome, Edge, Brave et Vivaldi sont rouverts avec le bon profil et sur la page qui était affichée à
l'enregistrement. Deux profils restent deux fenêtres distinctes, même si elles montrent la même page.

### Clair ou sombre

En haut à droite : **comme Windows**, **claire** ou **sombre**.

![La carte, en sombre](docs/carte-sombre.png)

## Limites

- **Ce qu'une scène rouvre** : l'application, pas son contenu. Les documents, les autres onglets et la partie en
  cours ne sont pas restaurés ; un navigateur ne retrouve que l'onglet affiché.
- **Navigation privée** : la page n'est jamais lue ni enregistrée. Rouverte, la fenêtre est une fenêtre normale.
- **Autres navigateurs** (Firefox, par exemple) : rouverts sans profil ni page. L'essai des profils porte sur
  Chrome ; Edge, Brave et Vivaldi n'ont pas été essayés.
- **Onglets** : un onglet doit être détaché dans sa propre fenêtre avant d'être ajouté au plan.
- **Administrateur** : pour déplacer une application lancée en administrateur (souvent OBS), Boussole doit l'être
  aussi. Un bouton le propose quand c'est nécessaire.
- **Son** : c'est le mélangeur de volume de Windows, donc un seul réglage par application.
- **Fermer** agit comme la croix de la fenêtre : certaines applications restent dans la zone de notification.
- **Taille** : certaines applications refusent de devenir plus petites qu'un minimum et débordent de leur case.
- **Deux écrans** : le plan n'occupe qu'un écran. Certaines applications (Paint, VS Code et le Terminal à l'essai)
  débordent quand même sur l'autre : **désactive le côté** où il se trouve, signalé par « ⚠ écran voisin ».

## En cas de problème

Si Boussole est arrêtée brutalement, des fenêtres peuvent rester hors de l'écran. Relancer Boussole les reprend en
main ; sinon, lancer `Boussole.exe --rescue` les ramène.

Les réglages et les scènes sont dans `%APPDATA%\Boussole\config.json`.

## Développer

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

### Fabriquer Boussole.exe

```powershell
powershell -ExecutionPolicy Bypass -File .\publier.ps1
```

Le résultat est `dist\Boussole.exe` : un seul fichier, qui marche sans rien installer d'autre.

### Organisation

```
src/Boussole/Core     le plan : la vue qui glisse, la carte, les scènes, la reconnaissance des fenêtres
src/Boussole/Native   Windows : fenêtres, navigateurs, lancement, son, raccourcis
src/Boussole/UI       la carte, les mini-fenêtres, les dialogues, le thème
src/Boussole/Setup    installation et désinstallation
tests/Boussole.Tests  essais, sans aucun paquet externe
tools/Atelier         fabrique l'icône, la démonstration et les captures
```

### Essais

```powershell
dotnet run --project tests\Boussole.Tests
```

`--chrome` ouvre en plus Chrome avec deux profils d'essai, dans un dossier temporaire : tes profils ne sont pas
touchés. `--windows` ouvre de vraies fenêtres pendant environ une minute et simule de courts appuis sur les
raccourcis. Ferme Boussole avant et ne touche pas au clavier pendant ce temps.

```powershell
dotnet run --project tests\Boussole.Tests -- --chrome --windows
```

### Refaire la démonstration

Il faut [ffmpeg](https://ffmpeg.org/).

```powershell
dotnet run --project tools\Atelier -c Release -- demo $env:TEMP\boussole-film docs
```

```powershell
ffmpeg -y -framerate 12 -i "$env:TEMP\boussole-film\%04d.png" -vf "scale=1000:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=200:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=3:diff_mode=rectangle" docs\demo.gif
```
