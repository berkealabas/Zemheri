<div align="center">

# ZEMHERİ

**Anatolia's longest night · 1–4 player online co-op horror**

![ZEMHERİ gameplay](docs/zemheri.gif)

[▶ Watch the trailer (MP4)](docs/zemheri_trailer.mp4) · [⬇ Download for Windows](https://github.com/Trager57/SteamGame/releases)

</div>

ZEMHERİ is an online co-op horror game set in a foggy night forest and built on Anatolian folklore. Every night one of four creatures from Turkish legend haunts the woods. The team has to read the clues, find out which creature it is, and use that knowledge to repair the truck and escape before dawn.

Built with **Unity 6 (URP)** and **C#**, with networking on **Netcode for GameObjects** and **Unity Multiplayer Services (Relay)**.

## Screenshots

| | |
|---|---|
| ![Main menu](docs/menu.jpg) | ![Online lobby with join code](docs/lobby.jpg) |
| Main menu | Online lobby with a join code |
| ![Tepegöz at the hunter's cabin](docs/tepegoz.jpg) | ![Hunter's journal](docs/journal.jpg) |
| Tepegöz waiting by the hunter's cabin | The hunter's journal: deduce the creature from clues |

## Features

- **Online co-op for 1–4 players.** Host a game and share a 6-character join code (Unity Relay, no port forwarding), or play over LAN.
- **Four folklore creatures, each with its own rules**
  | Creature | Behaviour | How to survive |
  |---|---|---|
  | **Gulyabani** | Hunts by sound | Move quietly, crouch, hide behind trees and rocks |
  | **Tepegöz** | One-eyed giant that hunts by sight and carries players away | Hide in bushes, blind its eye with a flashlight |
  | **Albastı** | Preys on players who wander off alone | Stay together, carry an iron nail |
  | **Karakoncolos** | Mimics a teammate's voice to lure players | Check before you follow; a flashlight drives it off |
- **Deduction mechanic.** Clues (moans, heavy footsteps, red glints, whispers, cold breath) appear during the night. Players mark them in the hunter's journal and make a team guess; a correct guess halves the engine warm-up in the finale.
- **Quest chain.** Find the key → open the hunter's cabin → carry the battery (two players) → siphon fuel from the wrecked car → survive the engine warm-up while every creature closes in → escape.
- **5-night campaign** with a story, four difficulty levels (Easy, Normal, Hard, Nightmare) and saved progress.
- **Rescue minigames** for teammates caught in traps, hanging from trees or wrapped in cocoons.
- **Atmosphere:** night fog, flashlight with a battery, real recorded footsteps, ambient mist and fireflies.
- **Menus and settings:** main menu, lobby, pause menu, volume, mouse sensitivity, fullscreen and quality options.

## Controls

| Key | Action |
|---|---|
| WASD / Shift | Move / run (running is loud) |
| Ctrl or C | Crouch (quiet, hide in bushes) |
| Space | Jump |
| E | Pick up / drop, interact |
| Left click | Hit, throw, rescue minigame |
| F | Flashlight |
| J | Hunter's journal |
| H | Help |
| Esc | Pause menu |

## Tech

- Unity 6 · Universal Render Pipeline · Input System
- Netcode for GameObjects (server-authoritative NetworkVariables and RPCs)
- Unity Multiplayer Services: Sessions + Relay with anonymous authentication
- Enemy AI with sight cones, hearing radius, cover and concealment checks
- Procedural creature models and custom Blender assets for landmarks

## Project layout

```
Assets/_Game/Scripts/
  Core/      game flow, campaign, settings, networking bootstrap
  Player/    controller, stats, interaction, flashlight, footsteps
  Monsters/  Gulyabani, Tepegöz, Albastı, Karakoncolos, scavenger, concealment
  World/     landmarks, traps, truck, logs
  UI/        HUD, menus, hunter's journal, minigames, world markers
  Feel/      audio, effects, haunt clues
```

## Running from source

1. Open the project with **Unity 6000.6.8f1** in Unity Hub.
2. Open `Assets/_Game/Scenes/Prototype.unity` and press Play.
3. For online play the project must be linked to a Unity Cloud project (Edit → Project Settings → Services).

---

Made by **Berke Alabaş** · [LinkedIn](https://linkedin.com/in/berke-alabaş-2119072b7)
