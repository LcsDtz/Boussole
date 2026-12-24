# Boussole

Une petite application Windows qui range tes fenêtres sur un plan en croix, plus grand que l'écran.
Ton écran est une vue sur ce plan : tu la fais glisser au clavier ou à la souris, et le contenu d'à côté entre
pendant que l'autre sort.

```
                 ┌───────────┐
                 │   Haut    │   ex. notes
                 └───────────┘
   ┌─────────┐   ┌───────────┐   ┌─────────┐
   │ Gauche  │   │  Centre   │   │ Droite  │   ex. Twitch · Spotify, Claude, OBS · Google
   └─────────┘   └───────────┘   └─────────┘
                 ┌───────────┐
                 │    Bas    │   ex. Discord
                 └───────────┘
```

Les applications ne sont pas intégrées à Boussole : ce sont leurs vraies fenêtres qui sont déplacées.
Celles que la vue ne touche pas sont rangées sous les écrans, où elles continuent de tourner.

## Lancer

Il faut Windows 10 ou 11 et le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

Pour obtenir un seul `Boussole.exe`, à poser où tu veux :

```powershell
dotnet publish src\Boussole -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o dist
```

```powershell
.\dist\Boussole.exe
```

## Utiliser

1. Ouvre tes applications, puis Boussole : la carte des cinq écrans apparaît.
2. Clique sur **+ Ajouter** sur un écran et choisis une fenêtre. Elle garde à peu près sa taille.
3. Arrange les mini-fenêtres sur la carte.

| Raccourci | Effet |
|---|---|
| Ctrl+Alt + flèches, appui bref | avancer d'un cran (un demi-écran par défaut) |
| Ctrl+Alt + flèches, maintenues | faire défiler, et s'arrêter où l'on relâche |
| Ctrl+Alt + Origine | revenir au centre |
| Ctrl+Alt + Fin | afficher ou cacher la carte |

Sur la carte, chaque application est une mini-fenêtre :

| Geste | Effet |
|---|---|
| glisser | la déplacer, même d'un écran à l'autre |
| tirer un bord ou un coin | la redimensionner |
| bouton son, en haut à gauche | ouvrir le réglage du volume |
| croix, en haut à droite | fermer l'application |
| double-clic | aller la voir |
| clic droit | tailles toutes prêtes, envoyer ailleurs, retirer du plan sans fermer |

Le cadre rouge pointillé montre ce que ton écran affiche. **Clear** rend à chaque fenêtre la place qu'elle avait
avant et vide les cinq écrans, sans rien fermer. Fermer Boussole rend aussi les places, mais garde le plan.

La combinaison de touches, la longueur d'un cran, l'écran utilisé et le défilement en poussant la souris contre
un bord se règlent en haut à droite.

Cliquer sur une application rangée dans la barre des tâches, ou la choisir avec Alt+Tab, fait glisser jusqu'à elle.

## Limites

- **Onglets** : un onglet de navigateur doit être détaché dans sa propre fenêtre avant de l'ajouter.
  Ces fenêtres sont retrouvées d'une fois sur l'autre d'après leur titre.
- **Administrateur** : pour déplacer une application lancée en administrateur (souvent OBS), Boussole doit
  l'être aussi. Un bouton le propose quand c'est nécessaire.
- **Son** : c'est le mélangeur de volume de Windows, donc un seul réglage par application. Deux fenêtres
  Chrome partagent le même ; mettre l'une dans Edge les sépare. Le curseur s'active au premier son émis.
- **Fermer** agit comme la croix de la fenêtre : certaines applications (Discord, par exemple) restent dans
  la zone de notification.
- **Taille** : certaines applications refusent de devenir plus petites qu'un minimum et débordent de leur case.
- **Fluidité** : ce sont de vraies fenêtres qu'on déplace ; une application lourde peut suivre avec un léger retard.
- **Deux écrans** : le plan n'occupe qu'un écran. Ce qui sort du côté de l'autre écran est masqué au bord ; pendant
  qu'elle est à cheval, une fenêtre à bordure Windows classique peut changer un peu d'aspect. Une fenêtre du plan
  emmenée à la main sur l'autre écran y reste jusqu'au prochain défilement.

## En cas de problème

Si Boussole est arrêtée brutalement, des fenêtres peuvent rester hors écran ou coupées. Relancer Boussole les
reprend en main ; sinon, cette commande les ramène :

```powershell
.\dist\Boussole.exe --rescue
```

Les réglages sont dans `%APPDATA%\Boussole\config.json`.

## Développer

```
src/Boussole/Core     le plan : la vue qui glisse, la géométrie de la carte, la reconnaissance des fenêtres
src/Boussole/Native   Windows : fenêtres, son, raccourcis
src/Boussole/UI       la carte, les mini-fenêtres et l'indicateur de position
tests/Boussole.Tests  essais, sans aucun paquet externe
```

```powershell
dotnet run --project tests\Boussole.Tests
```

Avec `--windows`, les essais ouvrent en plus de vraies fenêtres pendant environ une minute et simulent un court
appui sur Ctrl+Alt+→. Ferme Boussole avant et ne touche pas au clavier pendant ce temps :

```powershell
dotnet run --project tests\Boussole.Tests -- --windows
```
