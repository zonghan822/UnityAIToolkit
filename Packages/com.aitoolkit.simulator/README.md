# Simulator (AI Toolkit add-on)

Plays player characters for you, so you can test a multiplayer scene alone. Each simulated player gets its own
**virtual keyboard, mouse and gamepad**, and its AI Toolkit behavior tree presses them. The game reads them
through its normal `PlayerInput`, exactly like a person on a real keyboard. Anything that records input
(e.g. a replay system) records bot input too. You can take over any character, and hand it back, at any time.

Works with any game whose players read input through a `PlayerInput` component (Input System).
A separate package (`com.aitoolkit.simulator`) with its own assemblies (`AIToolkit.Simulator*`). It needs the **AI Toolkit**
package (its bots are behavior trees, and it uses the toolkit's `AIToolkit.Common` debug drawing), plus the Input System;
AI Navigation is only needed by the demo. Nothing depends on the Simulator, so removing the package leaves the AI Toolkit working.

## Try the demo

1. Open **Assets/Demos/Simulator/SimulatorDemo.unity**, then turn on **Simulation Mode** in **Tools > Simulator > Simulator Window**
2. Press **Play**. Three bots play from behavior trees; you play *Blue (You)*. Press **J** to spawn (or remove) a fifth player, which a bot picks up as it joins.
3. **F1** free camera · **F2** watch next player · **F3** take / give back control · **F4** HUD · **F5** debug drawing in the Game view
4. **Tools > Simulator > Simulator Window** shows what each player is doing and pressing.

## Set up your own scene

Everything is done in **Tools > Simulator > Simulator Window**; nothing simulator-related is added to your scene.

1. **Set Up This Scene for Simulation**. This makes the scene's **Simulation asset** (`<Scene> Simulation.asset`,
   next to the scene), which holds the list of players to simulate and the Simulator's settings.
2. **Add Selected** / **Add All Players in Scene** for players placed in the scene, or **Add Spawned Player** for ones the game creates while playing (see below).
3. For each player, set its **Behavior Tree** (*New...* creates an example) and, under *Bot Settings*, its **View**:
   the camera (or camera pivot) it looks through, and the control scheme the bot plays with. The move and look actions are
   found automatically (e.g. actions named Move and Look); pick them under *Bot Settings* if the game names them differently.
4. Turn on **Simulation Mode** and press Play. With it off, Play runs the game as normal.
5. Optional: **Sim Points** for *Move To Point*, and a baked NavMesh for pathfinding.

When Play starts in Simulation Mode, the **Simulator** object creates itself (under *DontDestroyOnLoad*), and adds an
**AI Agent** (the brain) and a **Simulated Player** (the hands on the input) to each listed player. All of it goes away
when Play stops. During a normal Play, **Start Simulating Now** in the window starts a simulation there and then.

**Changing things while playing:** the window edits the Simulation asset, so changes made during Play take effect
straight away (a new tree restarts from the top) and are kept afterwards, unlike changes to components.

Scene objects (players, Views, waypoints) are saved in the asset by their hierarchy path, plus an ID that follows
renames while the scene is open in the Editor. If two objects share a path, the first one is used.

Simulation Mode is remembered per project, per person. In a built game, the asset's *Simulate In Builds* (under
**Settings** in the window) decides; those assets are included in the build automatically.

## Spawned players

A setup's **Target** says which player it's for:

| Target | Matches |
|---|---|
| Scene Object | That object in the scene |
| Player Number | The Nth player to join (`PlayerInput.playerIndex`, shown counting from 1), placed or spawned. A player that dies and respawns usually gets the same number back, so the same setup again. |
| Name Contains | Every spawned player whose name contains the text, e.g. *Ghost* |

The Simulator checks for new `PlayerInput`s every frame and gives a matching one its bot straight away.
It makes the virtual devices before the player exists, so a new `PlayerInput` finds them free instead of
coming up empty. For spawned players, set **View Child** (a path under the player, e.g. `CameraRoot/Pivot`)
instead of View. Set the optional **Prefab** to have the window check the setup and list the children to pick from.

Game code can also hand over a player directly:

```csharp
Simulator.Simulate(spawnedPlayer, "Runner");   // the setup's Display Name, or its tree's name
```

## Behavior tree nodes

| Node | Does |
|---|---|
| Input / Press Key | Taps or holds a keyboard key |
| Input / Press Mouse Button | Clicks or holds a mouse button |
| Input / Press Gamepad Button | Presses a gamepad button |
| Input / Press Action | Presses whatever an action (e.g. *Jump*, *Sprint*, *Fire*) is bound to, in the bot's control scheme |
| Input / Set Action Value | Holds a value on a stick or axis action (e.g. *Lean*) for a while |
| Input / Move Input | Pushes the move input in a direction for a while |
| Input / Turn View | Turns the view by some degrees with look input |
| Input / Aim At Target | Aims the view at the target's body (Timeout: give up waiting after a while) |
| Simulation / Move To Point | Walks or runs to a named Sim Point, along the NavMesh if there is one |
| Simulation / Is Watched | True while this is the player the Simulator is watching |

**Input Actions menu:** in the Behavior Editor, *Add → Input Actions* lists every action in the project's Input Actions
assets, and adds a Press Action (buttons) or Set Action Value (sticks, axes) node already set to it.

The AI Toolkit's own nodes also work. *Move To...*, *Chase Target* and *Patrol* become move input, and *Face Target* and
*Look Around* become look input. Everything else is pressed by the tree: e.g. shooting is *Aim At Target* then
*Press Action* (Fire), and sprinting is *Press Action* (Sprint, held until interrupted) in a *Parallel* next to the movement.

## Good to know

- **Debug drawing in the Game view:** the overlays (paths, vision, ranges, labels, what each bot presses) can draw in
  the Game view, the Scene view, or both. Switch each one with **Game View** / **Scene View** under *Debug Drawing* in the
  left panel of the Simulator or AI Debugger (remembered per person), or press **F5** while simulating. No Scene view needs to be open.
  **Through walls** sets whether walls hide the lines in the Game view (*Hidden*) or not (*Shown*). Vision cones lie on the floor,
  so walls in front always hide them; with *Hidden* they also stop where the agent's sight is blocked.
  Labels always show.

- **Look sensitivity is learned.** The bot measures how far the view turns per unit of look input,
  so it adapts to any sensitivity or inverted axis without settings.
- **Input when unfocused:** in the Editor, keyboard and mouse input normally only reaches the game while the Game view
  has focus. While simulating, a temporary copy of the Input System settings lets it through anyway, so bots keep
  playing while you click around the Scene view. The project's settings asset is never changed.
  Turn it off under **Settings** (*Input When Unfocused*).
- **`Keyboard.current` / `Mouse.current`** stay on your real devices. With no real gamepad connected,
  `Gamepad.current` can be a bot's virtual one, so prefer reading input through actions.
- **One camera per player?** Put each player's camera rig in its *Watch Only* list (Bot Settings):
  only the watched player's rig is switched on.
- Game code that uses `Camera.main` for every player only works for the watched one. That's a limitation of the game, not the simulator.
- **Upgrading:** a scene that still has a *Simulator* object from before (with its players listed on it) needs
  setting up again in the window, which offers to delete the old object. Rebuild the demo scene to update it.
