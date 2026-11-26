using System.Collections.Generic;
using AIToolkit.Common;
using UnityEngine;

namespace AIToolkit {

    public enum AIEventType {
        Action,
        Condition,
        Abort,
        Branch,
        Blackboard,
        Breakpoint,
        Custom
    }

    public struct AIEvent {
        public float time;
        public int tick;
        public AIEventType type;
        public string message;
        public int nodeIndex;
    }

    //One recorded moment of an agent's brain, used for timeline scrubbing
    public class AITraceFrame {
        public float time;
        public int tick;
        public Vector3 position;
        public Quaternion rotation;
        public byte[] nodeStates;
        public int activeAction = -1;
        public int activeBranch = -1;
        public string[] blackboard;
        public bool hasDestination;
        public Vector3 destination;
        public bool targetVisible;
    }

    //Rolling history of what an agent did - the data behind the AI Debugger window.
    public class AIDebugTrace {
        private const byte VisitedFlag = 0x80;

        public int maxFrames = 600;
        public int maxEvents = 400;

        public readonly List<AITraceFrame> Frames = new List<AITraceFrame>();
        public readonly List<AIEvent> Events = new List<AIEvent>();

        //Bumped on every change so editor windows know when to repaint
        public int Version { get; private set; }

        public void AddEvent(AIEventType type, string message, int nodeIndex = -1) {
            Events.Add(new AIEvent {
                time = Time.time,
                tick = Time.frameCount,
                type = type,
                message = message,
                nodeIndex = nodeIndex
            });
            if (Events.Count > maxEvents) Events.RemoveAt(0);
            Version++;
        }

        public void Record(AIAgent agent) {
            BehaviorTreeRunner runner = agent.Runner;

            var frame = new AITraceFrame {
                time = Time.time,
                tick = runner != null ? runner.TickCount : 0,
                position = agent.transform.position,
                rotation = agent.transform.rotation,
                hasDestination = agent.HasDestination,
                destination = agent.Destination,
                targetVisible = agent.TargetVisible,
                blackboard = agent.Blackboard.Snapshot()
            };

            if (runner != null) {
                frame.nodeStates = new byte[runner.Nodes.Count];
                for (int i = 0; i < runner.Nodes.Count; i++) {
                    BTNode n = runner.Nodes[i];
                    if (n != null) frame.nodeStates[i] = Encode(n.state, runner.WasVisitedThisTick(n));
                }
                frame.activeAction = runner.ActiveAction != null ? runner.ActiveAction.index : -1;
                frame.activeBranch = runner.ActiveBranch != null ? runner.ActiveBranch.index : -1;
            }

            Frames.Add(frame);
            if (Frames.Count > maxFrames) Frames.RemoveAt(0);
            Version++;
        }

        public int FrameIndexAtTime(float time) => TimeSeries.IndexAtTime(Frames.Count, i => Frames[i].time, time);

        public static byte Encode(NodeState state, bool visited) => (byte)((byte)state | (visited ? VisitedFlag : 0));
        public static NodeState DecodeState(byte b) => (NodeState)(b & 0x7F);
        public static bool DecodeVisited(byte b) => (b & VisitedFlag) != 0;
    }
}
