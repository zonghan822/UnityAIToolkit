# AI Toolkit

Behavior trees and utility AI for Unity, with the editor tools to build, watch and debug them.

![Utility scores, the Behavior Editor and the AI Debugger running together](Documentation~/media/utility_ai_plugin.gif)

*A utility soldier scoring its options live in the scene, while the Behavior Editor highlights the running branch and the AI Debugger shows its perception, movement and timeline.*

## Videos

| Milestone 1: Behavior trees and the AI Debugger | Milestone 2: Utility AI, Subtrees, and Simulator|
|---|---|
| [![Milestone 1](https://img.youtube.com/vi/ylDLVlmWuts/hqdefault.jpg)](https://youtu.be/ylDLVlmWuts) | [![Milestone 2](https://img.youtube.com/vi/fOv9l5Ud1kU/hqdefault.jpg)](https://youtu.be/fOv9l5Ud1kU) |

Built for my team's student game project, where it runs the enemies, and also used for the bots in the
[Simulator](Packages/com.aitoolkit.simulator/README.md) add-on.

## Features

**Behavior Editor** (`Tools > AI Toolkit > Behavior Editor`)
- Node-graph editing of `BehaviorTreeAsset`s, with a searchable node menu built from `[BTNodeInfo]` attributes.
- Live view in Play Mode: running, succeeded and failed nodes light up on the selected agent.
- Node summaries (*"Stop at 1.5m"*, *"0.4s wind-up → target"*) so a tree reads without opening each node.
- **New Node Script…** writes a starter C# node with the right base class and attributes.

**Utility AI**
- `Utility Selector` scores its children and runs the best one, with a rescore interval, commitment bonus
  (to stop flip-flopping) and a minimum score.
- Each option is a `Utility Score` made of **considerations**: an input (distance, line of sight, distance to cover, time since hit, blackboard values,
  or any **custom input** from game code) mapped between Min and Max through a response curve, combined by
  Multiply / Average / Lowest / Highest.
- Game code adds inputs with `UtilityInputs.Register("Ammo %", agent => ...)`, so the toolkit never needs to know
  about the game's classes. Registered names show up in a dropdown in the inspector, with a warning for unknown names.

**AI Debugger** (`Tools > AI Toolkit > AI Debugger`)
- Records each agent's history (active nodes, blackboard, position, target) and lets you **scrub back through time**.
- Scene overlays: vision cones, paths, trails, targets, and live **utility scores** for every option, with the
  chosen one highlighted.
- Runtime overlay for builds (`AI Runtime Overlay` component).

**Subtrees**
- `Run Subtree` reuses one tree inside another, with **overrides** for the subtree's node values
  (e.g. the same "Take Cover" subtree with a different search radius per enemy type).

**Node library**

| Category | Nodes |
|---|---|
| Composite | Selector, Sequence, Parallel |
| Decorator | Inverter, Always Succeed, Repeat, Cooldown, Time Limit |
| Condition | Can See Target, Is Target In Range, Has Blackboard Key, Check Blackboard Bool, Random Chance, Was Hit Recently |
| Action | Patrol To Next Waypoint, Chase Target, Move To Blackboard Position, Keep Distance, Take Cover, Attack Target, Face Target, Face Hit Direction, Forget Hit, Look Around, Jump, Wait, Say, Send Message, Set / Clear Blackboard values, Debug Log |
| Animator | Set Bool, Set Float, Set Trigger |
| Utility | Utility Selector, Utility Score |
| Subtree | Run Subtree |

**AI Agent**
- One component for the agent: perception (vision cone, proximity, line of sight, target tags and layers),
  movement (NavMesh with straight-line fallback, jumping across NavMesh links, facing a point while walking),
  Animator parameters and history recording.
- `AI Speech Bubble`: the `Say` node shows lines above the agent, with `{Blackboard}` placeholders.

## Try it

Open this repository as a Unity project (developed on **Unity 6000.6**), then open a scene in `Assets/Demos`:

| Scene | Shows |
|---|---|
| `AIToolkit/UtilityDemo` | Utility soldiers who fight, take cover, grab health packs and retreat. Turn on **Scores** in the AI Debugger to watch them decide. |
| `AIToolkit/AIToolkitDemo` | A guard behavior tree: patrol, chase, investigate the last known position. |
| `Simulator/SimulatorDemo` | Bots that play the game through virtual input devices. See the [Simulator README](Packages/com.aitoolkit.simulator/README.md). |

Tests are in `Packages/com.aitoolkit.core/Tests` (`Window > General > Test Runner`).

## Install in your own project

Add the packages through **Window > Package Manager > + > Install package from git URL**:

```
https://github.com/zonghan822/UnityAIToolkit.git?path=/Packages/com.aitoolkit.core
https://github.com/zonghan822/UnityAIToolkit.git?path=/Packages/com.aitoolkit.simulator
```

Install the AI Toolkit first: Unity doesn't resolve one git package's dependency on another.

## Architecture

```
com.aitoolkit.core
  Runtime/        AIToolkit         agent, blackboard, tree runner, nodes, debug trace
  Editor/         AIToolkit.Editor  Behavior Editor, AI Debugger, inspectors, scene overlay
  Common/         AIToolkit.Common(.Editor)   timeline view, scene drawing, debug draw shared with the Simulator
  Tests/          AIToolkit.Tests
com.aitoolkit.simulator
  Runtime/        AIToolkit.Simulator         simulated players, virtual devices, input nodes
  Editor/         AIToolkit.Simulator.Editor  Simulator window and scene overlay
```

- **The toolkit knows nothing about the game.** Game-specific values reach it through `UtilityInputs.Register`,
  `SendMessage("OnAIAttack")` and small interfaces such as `IAICharacterStats`, so the same package drops into another game.
- **Nodes are plain C# classes** stored with `[SerializeReference]` in a ScriptableObject, so adding a node means
  writing one class, with no editor code needed. Its inspector, menu entry and summary come from the class and its attributes.
- **Debugging is built in rather than added later.** Every node reports its state to the runner, which feeds the
  live editor view, the history trace and the scene overlays from the same data.

### Writing a node

```csharp
[Serializable]
[BTNodeInfo("Action/Reload", "Reloads the weapon. Succeeds when the magazine is full.")]
public class ReloadWeapon : ActionNode {
    public bool standStill = true;

    protected override void OnStart() {
        if (standStill) Agent.StopMoving();
        Agent.GetComponent<Weapon>().StartReload();
    }

    protected override NodeState OnUpdate() =>
        Agent.GetComponent<Weapon>().IsReloading ? NodeState.Running : NodeState.Success;
}
```

### Adding a utility input

```csharp
UtilityInputs.Register("Ammo %", agent => agent.GetComponent<Weapon>().AmmoFraction);
```

## AI declaration

This toolkit was built with the help of generative AI: [Claude Code](https://claude.com/claude-code) by Anthropic
was used throughout development to write and refactor code, debug, and draft documentation.

I designed the toolkit and its features, directed the work, and reviewed and tested the results in Unity.

## License

[MIT](LICENSE)
