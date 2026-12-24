# Boussole

Une petite application Windows qui range tes fenêtres sur un plan en croix, plus grand que l'écran.
Une seule zone est affichée à la fois, et tu passes de l'une à l'autre au clavier ou à la souris.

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
Celles des zones non affichées sont rangées sous les écrans, où elles continuent de tourner.

## Lancer

Il faut Windows 10 ou 11 et le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet publish src\Boussole -c Release -o dist
```

```powershell
.\dist\Boussole.exe
```

## Utiliser

1. Ouvre tes applications, puis Boussole : la carte des cinq zones apparaît.
2. Clique sur **+ Ajouter** dans une zone et choisis une fenêtre.
   Au centre, la première fenêtre prend la grande case à droite, les deux suivantes les cases de gauche.
3. Ajuste la case dans la liste déroulante, ou déplace la fenêtre à la souris : sa place est retenue.

| Raccourci | Effet |
|---|---|
| Ctrl+Alt + flèches | changer de zone |
| Ctrl+Alt + Origine | revenir au centre |
| Ctrl+Alt + Fin | afficher ou cacher la carte |

La carte permet aussi de régler ou couper le son d'une application, de fermer une fenêtre, ou de la retirer
du plan. La combinaison de touches, l'écran utilisé et la navigation en poussant la souris contre un bord
se règlent en haut à droite.

Cliquer sur une application rangée dans la barre des tâches, ou la choisir avec Alt+Tab, mène à sa zone.
Fermer Boussole rend à chaque fenêtre la place qu'elle avait avant.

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
- **Deux écrans** : le plan n'occupe qu'un écran. Le bord qui touche l'autre écran est difficile à atteindre
  avec la souris.

## En cas de problème

Si Boussole est arrêtée brutalement, des fenêtres peuvent rester hors écran. Relancer Boussole les
reprend en main ; sinon, cette commande les ramène toutes :

```powershell
.\dist\Boussole.exe --rescue
```

Les réglages sont dans `%APPDATA%\Boussole\config.json`.

## Développer

```
src/Boussole/Core     le plan : zones, cases, navigation, reconnaissance des fenêtres
src/Boussole/Native   Windows : fenêtres, son, raccourcis
src/Boussole/UI       la carte et l'indicateur de zone
tests/Boussole.Tests  essais, sans aucun paquet externe
```

```powershell
dotnet run --project tests\Boussole.Tests
```

Avec `--windows`, les essais ouvrent en plus quelques vraies fenêtres pendant une trentaine de secondes :

```powershell
dotnet run --project tests\Boussole.Tests -- --windows
```
