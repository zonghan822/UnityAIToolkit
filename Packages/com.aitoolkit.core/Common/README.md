# AI Toolkit Common

Shared editor and debug-drawing building blocks used by the AI Toolkit and the Simulator.
Nothing here knows about any specific plugin or game type.

| Assembly | Folder | Use from |
|---|---|---|
| `AIToolkit.Common` | `Runtime/` | Runtime and editor code |
| `AIToolkit.Common.Editor` | `Editor/` | Editor code only |

Both are auto-referenced, so game scripts without an asmdef can use them directly.
Plugins with their own asmdef add `AIToolkit.Common` / `AIToolkit.Common.Editor` to `references`.

## Runtime (`AIToolkit.Common`)

**`TimeSeries.IndexAtTime(count, timeAt, time)`**: last sample at or before `time`, by binary search.

```csharp
int frame = TimeSeries.IndexAtTime(snapshots.Count, i => snapshots[i].frameTime, 12.5f);
```

## Editor (`AIToolkit.Common.Editor`)

**`TimelineView`**: tracks, markers, cursor, legend and drag-to-scrub. Keep one per window.

```csharp
private readonly TimelineView m_timeline = new TimelineView();

void DrawTimeline(Rect strip) {
    m_timeline.Start = 0f;
    m_timeline.End = recordingLength;
    m_timeline.DrawTrack(strip, frames.Count, i => frames[i].time, i => ToolGUI.CategoryColor(frames[i].team));
    foreach (var shot in shots) m_timeline.DrawMarker(strip, shot.time, ToolGUI.Danger);
    m_timeline.DrawCursor(strip, playheadTime);
    if (m_timeline.HandleScrub(strip, strip, out float t)) SeekTo(t);
}
```

**`SceneDraw`**: Scene view drawing for recorded characters.
`Trail`, `GhostOutline`, `PathTo`, `Label`.

**`ToolGUI`**: `CategoryColor(index)` (stable colour per slot/team/branch), `DrawBorder`, `Section(title)`.

**`EditorPrefToggle`**: a per-user on/off setting (e.g. an overlay toggle) that repaints the Scene view when changed.

**`PlayModeRepaintTimer`**: `if (m_timer.Tick(0.1)) Repaint();` from `EditorApplication.update` to refresh a window while playing.

The AI Toolkit (`AIDebuggerWindow`, `AISceneOverlay`) is a full working example of all of these.
